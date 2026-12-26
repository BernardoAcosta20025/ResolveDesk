using Microsoft.AspNetCore.SignalR;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.WebAPI.Realtime;

public sealed class SignalRSlaNotificationDispatcher : ISlaNotificationDispatcher
{
    private readonly IHubContext<TicketHub, ITicketHubClient> _hubContext;

    public SignalRSlaNotificationDispatcher(IHubContext<TicketHub, ITicketHubClient> hubContext)
    {
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
    }

    public Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        cancellationToken.ThrowIfCancellationRequested();

        var groups = new List<string>(3)
        {
            TicketHubGroups.RoleStaff,
            TicketHubGroups.TicketStaff(notification.TicketId)
        };

        if (notification.AssignedAgentId.HasValue)
        {
            groups.Add(TicketHubGroups.User(notification.AssignedAgentId.Value));
        }

        var distinctGroups = groups.Distinct(StringComparer.Ordinal).ToArray();
        return _hubContext.Clients.Groups(distinctGroups).SlaAlertTriggered(notification);
    }
}
