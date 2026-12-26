using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Application.UnitTests;

internal sealed class FakeTicketRealtimeNotifier : ITicketRealtimeNotifier
{
    public List<TicketCreatedEvent> CreatedEvents { get; } = [];
    public List<TicketUpdatedEvent> UpdatedEvents { get; } = [];
    public List<TicketAssignedEvent> AssignedEvents { get; } = [];
    public List<TicketStatusChangedEvent> StatusChangedEvents { get; } = [];
    public List<TicketCommentAddedEvent> CommentAddedEvents { get; } = [];
    public List<TicketAttachmentUploadedEvent> AttachmentUploadedEvents { get; } = [];

    public Action? OnNotify { get; set; }
    public Exception? ExceptionToThrow { get; set; }

    public Task NotifyTicketCreatedAsync(TicketCreatedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        CreatedEvents.Add(notification);
        return Task.CompletedTask;
    }

    public Task NotifyTicketUpdatedAsync(TicketUpdatedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        UpdatedEvents.Add(notification);
        return Task.CompletedTask;
    }

    public Task NotifyTicketAssignedAsync(TicketAssignedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        AssignedEvents.Add(notification);
        return Task.CompletedTask;
    }

    public Task NotifyTicketStatusChangedAsync(TicketStatusChangedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        StatusChangedEvents.Add(notification);
        return Task.CompletedTask;
    }

    public Task NotifyTicketCommentAddedAsync(TicketCommentAddedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        CommentAddedEvents.Add(notification);
        return Task.CompletedTask;
    }

    public Task NotifyTicketAttachmentUploadedAsync(TicketAttachmentUploadedEvent notification, CancellationToken cancellationToken = default)
    {
        OnNotify?.Invoke();
        ThrowIfConfigured();
        AttachmentUploadedEvents.Add(notification);
        return Task.CompletedTask;
    }

    private void ThrowIfConfigured()
    {
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }
    }
}
