using ResolveDesk.Application.DTOs.Realtime;

namespace ResolveDesk.Application.Interfaces;

public interface ITicketRealtimeNotifier
{
    Task NotifyTicketCreatedAsync(TicketCreatedEvent notification, CancellationToken cancellationToken = default);

    Task NotifyTicketUpdatedAsync(TicketUpdatedEvent notification, CancellationToken cancellationToken = default);

    Task NotifyTicketAssignedAsync(TicketAssignedEvent notification, CancellationToken cancellationToken = default);

    Task NotifyTicketStatusChangedAsync(TicketStatusChangedEvent notification, CancellationToken cancellationToken = default);

    Task NotifyTicketCommentAddedAsync(TicketCommentAddedEvent notification, CancellationToken cancellationToken = default);

    Task NotifyTicketAttachmentUploadedAsync(TicketAttachmentUploadedEvent notification, CancellationToken cancellationToken = default);
}
