using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Application.Services;

public sealed class NullTicketRealtimeNotifier : ITicketRealtimeNotifier
{
    public Task NotifyTicketCreatedAsync(TicketCreatedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyTicketUpdatedAsync(TicketUpdatedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyTicketAssignedAsync(TicketAssignedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyTicketStatusChangedAsync(TicketStatusChangedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyTicketCommentAddedAsync(TicketCommentAddedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyTicketAttachmentUploadedAsync(TicketAttachmentUploadedEvent notification, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
