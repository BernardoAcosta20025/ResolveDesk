using ResolveDesk.Application.DTOs.Sla;

namespace ResolveDesk.Application.Interfaces;

public interface ISlaNotificationDispatcher
{
    Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default);
}
