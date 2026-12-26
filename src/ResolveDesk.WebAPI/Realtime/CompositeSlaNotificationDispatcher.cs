using Microsoft.Extensions.DependencyInjection;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Infrastructure.Sla;

namespace ResolveDesk.WebAPI.Realtime;

public sealed class CompositeSlaNotificationDispatcher : ISlaNotificationDispatcher
{
    private readonly IReadOnlyList<ISlaNotificationDispatcher> _dispatchers;
    private readonly ILogger<CompositeSlaNotificationDispatcher> _logger;

    [ActivatorUtilitiesConstructor]
    public CompositeSlaNotificationDispatcher(
        LoggingSlaNotificationDispatcher loggingDispatcher,
        SignalRSlaNotificationDispatcher signalRDispatcher,
        ILogger<CompositeSlaNotificationDispatcher> logger)
        : this(
            [
                loggingDispatcher ?? throw new ArgumentNullException(nameof(loggingDispatcher)),
                signalRDispatcher ?? throw new ArgumentNullException(nameof(signalRDispatcher))
            ],
            logger)
    {
    }

    public CompositeSlaNotificationDispatcher(
        IEnumerable<ISlaNotificationDispatcher> dispatchers,
        ILogger<CompositeSlaNotificationDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatchers);
        _dispatchers = dispatchers.ToArray();
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        foreach (var dispatcher in _dispatchers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await dispatcher.DispatchAsync(notification, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al despachar la alerta SLA ({AlertType}) para el ticket {TicketId} ({Folio}) mediante {DispatcherType}.",
                    notification.AlertType,
                    notification.TicketId,
                    notification.Folio,
                    dispatcher.GetType().Name);
            }
        }
    }
}
