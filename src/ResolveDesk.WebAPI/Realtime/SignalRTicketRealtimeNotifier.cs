using Microsoft.AspNetCore.SignalR;
using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.WebAPI.Realtime;

public sealed class SignalRTicketRealtimeNotifier : ITicketRealtimeNotifier
{
    private readonly IHubContext<TicketHub, ITicketHubClient> _hubContext;
    private readonly ILogger<SignalRTicketRealtimeNotifier> _logger;

    public SignalRTicketRealtimeNotifier(
        IHubContext<TicketHub, ITicketHubClient> hubContext,
        ILogger<SignalRTicketRealtimeNotifier> logger)
    {
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task NotifyTicketCreatedAsync(TicketCreatedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var groups = new[]
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.User(notification.Ticket.RequesterId)
        };

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketCreated),
            notification.Ticket.Id,
            groups,
            client => client.TicketCreated(notification),
            cancellationToken);
    }

    public Task NotifyTicketUpdatedAsync(TicketUpdatedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var groups = new[]
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.Ticket(notification.Ticket.Id),
            TicketHubGroups.User(notification.Ticket.RequesterId)
        };

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketUpdated),
            notification.Ticket.Id,
            groups,
            client => client.TicketUpdated(notification),
            cancellationToken);
    }

    public Task NotifyTicketAssignedAsync(TicketAssignedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var groups = new List<string>(5)
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.Ticket(notification.Ticket.Id),
            TicketHubGroups.User(notification.Ticket.RequesterId),
            TicketHubGroups.User(notification.AssignedAgentId)
        };

        if (notification.PreviousAgentId.HasValue)
        {
            groups.Add(TicketHubGroups.User(notification.PreviousAgentId.Value));
        }

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketAssigned),
            notification.Ticket.Id,
            groups,
            client => client.TicketAssigned(notification),
            cancellationToken);
    }

    public Task NotifyTicketStatusChangedAsync(TicketStatusChangedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var groups = new[]
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.Ticket(notification.Ticket.Id),
            TicketHubGroups.User(notification.Ticket.RequesterId)
        };

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketStatusChanged),
            notification.Ticket.Id,
            groups,
            client => client.TicketStatusChanged(notification),
            cancellationToken);
    }

    public Task NotifyTicketCommentAddedAsync(TicketCommentAddedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        IReadOnlyList<string> groups = notification.Comment.IsInternalNote
            ? [TicketHubGroups.RoleStaff, TicketHubGroups.TicketStaff(notification.TicketId)]
            : [
                TicketHubGroups.RoleStaff,
                TicketHubGroups.Ticket(notification.TicketId),
                TicketHubGroups.User(notification.RequesterId)
              ];

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketCommentAdded),
            notification.TicketId,
            groups,
            client => client.TicketCommentAdded(notification),
            cancellationToken);
    }

    public Task NotifyTicketAttachmentUploadedAsync(TicketAttachmentUploadedEvent notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var groups = new[]
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.Ticket(notification.TicketId),
            TicketHubGroups.User(notification.RequesterId)
        };

        return SendSafelyAsync(
            nameof(ITicketHubClient.TicketAttachmentUploaded),
            notification.TicketId,
            groups,
            client => client.TicketAttachmentUploaded(notification),
            cancellationToken);
    }

    private async Task SendSafelyAsync(
        string eventName,
        Guid ticketId,
        IEnumerable<string> groups,
        Func<ITicketHubClient, Task> sendAction,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var distinctGroups = groups
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctGroups.Length == 0)
        {
            return;
        }

        try
        {
            await sendAction(_hubContext.Clients.Groups(distinctGroups));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error al emitir el evento SignalR {EventName} para el ticket {TicketId}.",
                eventName,
                ticketId);
        }
    }
}
