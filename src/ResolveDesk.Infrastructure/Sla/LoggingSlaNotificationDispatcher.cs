using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Sla;

public sealed class LoggingSlaNotificationDispatcher : ISlaNotificationDispatcher
{
    private readonly ILogger<LoggingSlaNotificationDispatcher> _logger;

    public LoggingSlaNotificationDispatcher(ILogger<LoggingSlaNotificationDispatcher> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        switch (notification.AlertType)
        {
            case SlaAlertType.Warning80Percent:
                _logger.LogWarning(
                    "Alerta SLA ({AlertType}): ticket {Folio} ({TicketId}) '{Title}' [Prioridad: {Priority}] alcanzó {ConsumedPercentage:F2}% del tiempo SLA (vence {SlaDueAtUtc:O}). Agente: {AssignedAgentId}, Solicitante: {RequesterId}, Detectado: {OccurredAtUtc:O}.",
                    notification.AlertType,
                    notification.Folio,
                    notification.TicketId,
                    notification.Title,
                    notification.Priority,
                    notification.ConsumedPercentage,
                    notification.SlaDueAtUtc,
                    notification.AssignedAgentId,
                    notification.RequesterId,
                    notification.OccurredAtUtc);
                break;

            case SlaAlertType.Breached:
                _logger.LogWarning(
                    "Incumplimiento SLA ({AlertType}): ticket {Folio} ({TicketId}) '{Title}' [Prioridad: {Priority}] superó su vencimiento {SlaDueAtUtc:O} ({ConsumedPercentage:F2}%). Agente: {AssignedAgentId}, Solicitante: {RequesterId}, Detectado: {OccurredAtUtc:O}.",
                    notification.AlertType,
                    notification.Folio,
                    notification.TicketId,
                    notification.Title,
                    notification.Priority,
                    notification.SlaDueAtUtc,
                    notification.ConsumedPercentage,
                    notification.AssignedAgentId,
                    notification.RequesterId,
                    notification.OccurredAtUtc);
                break;

            default:
                _logger.LogWarning(
                    "Evento SLA ({AlertType}) para ticket {Folio} ({TicketId}) a las {OccurredAtUtc:O}.",
                    notification.AlertType,
                    notification.Folio,
                    notification.TicketId,
                    notification.OccurredAtUtc);
                break;
        }

        return Task.CompletedTask;
    }
}
