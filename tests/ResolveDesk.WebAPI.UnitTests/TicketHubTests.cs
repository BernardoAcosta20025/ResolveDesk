using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.JsonWebTokens;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class TicketHubTests
{
    private readonly FakeTicketService _ticketService = new();
    private readonly RecordingLogger<TicketHub> _logger = new();
    private readonly FakeGroupManager _groups = new();

    [Fact]
    public async Task OnConnectedAsync_Solicitante_JoinsOnlyPersonalUserGroup()
    {
        var userId = Guid.NewGuid();
        var hub = CreateHub("conn-sol", userId, UserRole.Solicitante);

        await hub.OnConnectedAsync();

        var added = Assert.Single(_groups.Added);
        Assert.Equal(("conn-sol", TicketHubGroups.User(userId)), added);
    }

    [Fact]
    public async Task OnConnectedAsync_Agente_JoinsPersonalAndStaffGroups()
    {
        var userId = Guid.NewGuid();
        var hub = CreateHub("conn-agent", userId, UserRole.Agente);

        await hub.OnConnectedAsync();

        Assert.Equal(2, _groups.Added.Count);
        Assert.Contains(("conn-agent", TicketHubGroups.User(userId)), _groups.Added);
        Assert.Contains(("conn-agent", TicketHubGroups.RoleStaff), _groups.Added);
        Assert.DoesNotContain(("conn-agent", TicketHubGroups.RoleAdmin), _groups.Added);
    }

    [Fact]
    public async Task OnConnectedAsync_Administrador_JoinsPersonalStaffAndAdminGroups()
    {
        var userId = Guid.NewGuid();
        var hub = CreateHub("conn-admin", userId, UserRole.Administrador);

        await hub.OnConnectedAsync();

        Assert.Equal(3, _groups.Added.Count);
        Assert.Contains(("conn-admin", TicketHubGroups.User(userId)), _groups.Added);
        Assert.Contains(("conn-admin", TicketHubGroups.RoleStaff), _groups.Added);
        Assert.Contains(("conn-admin", TicketHubGroups.RoleAdmin), _groups.Added);
    }

    [Fact]
    public async Task JoinTicketGroup_WhenTicketDoesNotExist_ThrowsHubExceptionWithoutJoiningGroups()
    {
        var userId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        _ticketService.OnEnsureCanAccessTicketAsync = (_, _, _, _) =>
            throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        var hub = CreateHub("conn-missing", userId, UserRole.Agente);

        var exception = await Assert.ThrowsAsync<HubException>(() => hub.JoinTicketGroup(ticketId));

        Assert.Contains(ticketId.ToString(), exception.Message);
        Assert.Empty(_groups.Added);
    }

    [Fact]
    public async Task JoinTicketGroup_WhenSolicitanteForbidden_ThrowsHubExceptionWithoutJoiningGroups()
    {
        var userId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        _ticketService.OnEnsureCanAccessTicketAsync = (_, _, _, _) =>
            throw new ForbiddenException("No tienes permisos para consultar un ticket que no te pertenece.");

        var hub = CreateHub("conn-forbidden", userId, UserRole.Solicitante);

        var exception = await Assert.ThrowsAsync<HubException>(() => hub.JoinTicketGroup(ticketId));

        Assert.Contains("No tienes permisos", exception.Message);
        Assert.Empty(_groups.Added);
    }

    [Fact]
    public async Task JoinTicketGroup_SolicitanteAuthorized_JoinsOnlyPublicTicketGroup()
    {
        var userId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var hub = CreateHub("conn-owner", userId, UserRole.Solicitante);

        await hub.JoinTicketGroup(ticketId);

        Assert.Equal([(ticketId, userId, UserRole.Solicitante)], _ticketService.AccessChecks);
        var added = Assert.Single(_groups.Added);
        Assert.Equal(("conn-owner", TicketHubGroups.Ticket(ticketId)), added);
        Assert.DoesNotContain(_groups.Added, g => g.GroupName == TicketHubGroups.TicketStaff(ticketId));
    }

    [Theory]
    [InlineData(UserRole.Agente)]
    [InlineData(UserRole.Administrador)]
    public async Task JoinTicketGroup_StaffAuthorized_JoinsPublicAndStaffTicketGroups(UserRole role)
    {
        var userId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var hub = CreateHub("conn-staff", userId, role);

        await hub.JoinTicketGroup(ticketId);

        Assert.Equal([(ticketId, userId, role)], _ticketService.AccessChecks);
        Assert.Equal(2, _groups.Added.Count);
        Assert.Contains(("conn-staff", TicketHubGroups.Ticket(ticketId)), _groups.Added);
        Assert.Contains(("conn-staff", TicketHubGroups.TicketStaff(ticketId)), _groups.Added);
    }

    [Fact]
    public async Task LeaveTicketGroup_RemovesConnectionFromPublicAndStaffTicketGroups()
    {
        var userId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var hub = CreateHub("conn-leave", userId, UserRole.Agente);

        await hub.LeaveTicketGroup(ticketId);

        Assert.Equal(2, _groups.Removed.Count);
        Assert.Contains(("conn-leave", TicketHubGroups.Ticket(ticketId)), _groups.Removed);
        Assert.Contains(("conn-leave", TicketHubGroups.TicketStaff(ticketId)), _groups.Removed);
    }

    private TicketHub CreateHub(string connectionId, Guid userId, UserRole role)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString("D")),
            new Claim("role", role.ToString())
        ], "Bearer"));

        return new TicketHub(_ticketService, _logger)
        {
            Context = new FakeHubCallerContext(connectionId, principal),
            Groups = _groups
        };
    }
}
