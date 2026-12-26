using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.WebAPI.Authorization;

namespace ResolveDesk.WebAPI.Realtime;

[Authorize]
public sealed class TicketHub : Hub<ITicketHubClient>
{
    private readonly ITicketService _ticketService;
    private readonly ILogger<TicketHub> _logger;

    public TicketHub(ITicketService ticketService, ILogger<TicketHub> logger)
    {
        _ticketService = ticketService ?? throw new ArgumentNullException(nameof(ticketService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task OnConnectedAsync()
    {
        if (Context.User is null)
        {
            throw new HubException("El contexto de usuario autenticado no está disponible.");
        }

        var (userId, role) = Context.User.GetCurrentActor();

        await Groups.AddToGroupAsync(Context.ConnectionId, TicketHubGroups.User(userId), Context.ConnectionAborted);

        if (role is UserRole.Agente or UserRole.Administrador)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TicketHubGroups.RoleStaff, Context.ConnectionAborted);
        }

        if (role == UserRole.Administrador)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TicketHubGroups.RoleAdmin, Context.ConnectionAborted);
        }

        _logger.LogInformation(
            "Conexión SignalR {ConnectionId} establecida para el usuario {UserId} con rol {Role}.",
            Context.ConnectionId,
            userId,
            role);

        await base.OnConnectedAsync();
    }

    public async Task JoinTicketGroup(Guid ticketId)
    {
        if (ticketId == Guid.Empty)
        {
            throw new HubException("El identificador del ticket es obligatorio.");
        }

        if (Context.User is null)
        {
            throw new HubException("El contexto de usuario autenticado no está disponible.");
        }

        Guid userId;
        UserRole role;
        try
        {
            (userId, role) = Context.User.GetCurrentActor();
        }
        catch (UnauthorizedException ex)
        {
            throw new HubException(ex.Message);
        }

        try
        {
            await _ticketService.EnsureCanAccessTicketAsync(ticketId, userId, role, Context.ConnectionAborted);
        }
        catch (NotFoundException ex)
        {
            throw new HubException(ex.Message);
        }
        catch (ForbiddenException ex)
        {
            throw new HubException(ex.Message);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, TicketHubGroups.Ticket(ticketId), Context.ConnectionAborted);

        if (role is UserRole.Agente or UserRole.Administrador)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TicketHubGroups.TicketStaff(ticketId), Context.ConnectionAborted);
        }

        _logger.LogDebug(
            "Conexión SignalR {ConnectionId} (usuario {UserId}, rol {Role}) unida al ticket {TicketId}.",
            Context.ConnectionId,
            userId,
            role,
            ticketId);
    }

    public async Task LeaveTicketGroup(Guid ticketId)
    {
        if (ticketId == Guid.Empty)
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TicketHubGroups.Ticket(ticketId), Context.ConnectionAborted);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TicketHubGroups.TicketStaff(ticketId), Context.ConnectionAborted);

        _logger.LogDebug(
            "Conexión SignalR {ConnectionId} removida de los grupos del ticket {TicketId}.",
            Context.ConnectionId,
            ticketId);
    }
}
