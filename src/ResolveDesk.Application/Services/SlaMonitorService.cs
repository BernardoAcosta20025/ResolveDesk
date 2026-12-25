using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class SlaMonitorService : ISlaMonitorService
{
    private readonly ITicketRepository _ticketRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISlaNotificationDispatcher _notificationDispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly SlaMonitorOptions _options;
    private readonly ILogger<SlaMonitorService> _logger;

    public SlaMonitorService(
        ITicketRepository ticketRepository,
        IUnitOfWork unitOfWork,
        ISlaNotificationDispatcher notificationDispatcher,
        TimeProvider timeProvider,
        SlaMonitorOptions options,
        ILogger<SlaMonitorService> logger)
    {
        _ticketRepository = ticketRepository ?? throw new ArgumentNullException(nameof(ticketRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _notificationDispatcher = notificationDispatcher ?? throw new ArgumentNullException(nameof(notificationDispatcher));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<SlaEvaluationCycleResult> EvaluateActiveTicketsAsync(
        CancellationToken cancellationToken = default)
    {
        var candidateIds = await _ticketRepository.GetActiveTicketIdsForSlaMonitoringAsync(cancellationToken);

        var evaluatedCount = 0;
        var warningsTriggered = 0;
        var breachesTriggered = 0;
        var concurrencyConflicts = 0;
        var errors = 0;
        var warningThresholdPercent = _options.WarningThresholdPercent;

        foreach (var ticketId in candidateIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var ticket = await _ticketRepository.GetByIdAsync(
                    ticketId,
                    includeDetails: false,
                    asNoTracking: false,
                    cancellationToken);

                if (ticket is null
                    || ticket.Status is not (TicketStatus.Nuevo or TicketStatus.Asignado or TicketStatus.EnProgreso)
                    || ticket.SlaPausedAtUtc.HasValue
                    || !ticket.SlaDueAtUtc.HasValue)
                {
                    continue;
                }

                evaluatedCount++;

                var now = _timeProvider.GetUtcNow().UtcDateTime;
                var consumedPercentage = SlaCalculator.CalculateConsumedPercentage(ticket, now);
                SlaAlertNotification? notification = null;

                if (now > ticket.SlaDueAtUtc.Value)
                {
                    if (!ticket.IsSlaBreached)
                    {
                        ticket.IsSlaBreached = true;
                        ticket.SlaBreachedAtUtc = now;

                        notification = new SlaAlertNotification(
                            ticket.Id,
                            ticket.Folio,
                            ticket.Title,
                            ticket.AssignedAgentId,
                            ticket.RequesterId,
                            ticket.Priority,
                            ticket.SlaDueAtUtc.Value,
                            SlaAlertType.Breached,
                            consumedPercentage,
                            now);
                    }
                }
                else if (!ticket.IsSlaBreached
                    && !ticket.SlaWarningSentAtUtc.HasValue
                    && consumedPercentage >= warningThresholdPercent)
                {
                    ticket.SlaWarningSentAtUtc = now;

                    notification = new SlaAlertNotification(
                        ticket.Id,
                        ticket.Folio,
                        ticket.Title,
                        ticket.AssignedAgentId,
                        ticket.RequesterId,
                        ticket.Priority,
                        ticket.SlaDueAtUtc.Value,
                        SlaAlertType.Warning80Percent,
                        consumedPercentage,
                        now);
                }

                if (notification is null)
                {
                    continue;
                }

                await _unitOfWork.SaveChangesAsync(cancellationToken);

                if (notification.AlertType == SlaAlertType.Breached)
                {
                    breachesTriggered++;
                }
                else
                {
                    warningsTriggered++;
                }

                try
                {
                    await _notificationDispatcher.DispatchAsync(notification, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    errors++;
                    _logger.LogError(
                        ex,
                        "Error al despachar la notificación SLA ({AlertType}) para el ticket {TicketId} ({Folio}).",
                        notification.AlertType,
                        ticket.Id,
                        ticket.Folio);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ConflictException ex)
            {
                concurrencyConflicts++;
                _logger.LogWarning(
                    ex,
                    "Conflicto de concurrencia al actualizar el SLA del ticket {TicketId}. Se reevaluará en el siguiente ciclo.",
                    ticketId);
            }
            catch (Exception ex)
            {
                errors++;
                _logger.LogError(
                    ex,
                    "Error inesperado al evaluar el SLA del ticket {TicketId}.",
                    ticketId);
            }
        }

        return new SlaEvaluationCycleResult(
            evaluatedCount,
            warningsTriggered,
            breachesTriggered,
            concurrencyConflicts,
            errors);
    }
}
