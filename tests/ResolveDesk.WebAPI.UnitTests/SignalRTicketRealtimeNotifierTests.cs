using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Enums;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class SignalRTicketRealtimeNotifierTests
{
    private readonly FakeHubContext _hubContext = new();
    private readonly RecordingLogger<SignalRTicketRealtimeNotifier> _logger = new();
    private readonly SignalRTicketRealtimeNotifier _sut;

    public SignalRTicketRealtimeNotifierTests()
    {
        _sut = new SignalRTicketRealtimeNotifier(_hubContext, _logger);
    }

    [Fact]
    public async Task NotifyTicketCreatedAsync_SendsToStaffAndRequester()
    {
        var ticket = CreateSampleTicket(out var ticketId, out var requesterId);
        var notification = new TicketCreatedEvent(ticket, requesterId, DateTime.UtcNow);

        await _sut.NotifyTicketCreatedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketCreated), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal([TicketHubGroups.RoleStaff, TicketHubGroups.User(requesterId)], call.Groups);
    }

    [Fact]
    public async Task NotifyTicketUpdatedAsync_SendsToStaffTicketAndRequester()
    {
        var ticket = CreateSampleTicket(out var ticketId, out var requesterId);
        var notification = new TicketUpdatedEvent(ticket, ["Title", "Priority"], Guid.NewGuid(), DateTime.UtcNow);

        await _sut.NotifyTicketUpdatedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketUpdated), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.Ticket(ticketId), TicketHubGroups.User(requesterId)],
            call.Groups);
    }

    [Fact]
    public async Task NotifyTicketAssignedAsync_WithPreviousAgent_SendsToStaffTicketRequesterAssignedAndPreviousAgent()
    {
        var ticket = CreateSampleTicket(out var ticketId, out var requesterId);
        var previousAgentId = Guid.NewGuid();
        var assignedAgentId = Guid.NewGuid();
        var notification = new TicketAssignedEvent(ticket, previousAgentId, assignedAgentId, Guid.NewGuid(), DateTime.UtcNow);

        await _sut.NotifyTicketAssignedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketAssigned), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal(
            [
                TicketHubGroups.RoleStaff,
                TicketHubGroups.Ticket(ticketId),
                TicketHubGroups.User(requesterId),
                TicketHubGroups.User(assignedAgentId),
                TicketHubGroups.User(previousAgentId)
            ],
            call.Groups);
    }

    [Fact]
    public async Task NotifyTicketAssignedAsync_WithoutPreviousAgentAndWhenAgentEqualsRequester_DeduplicatesGroups()
    {
        var ticket = CreateSampleTicket(out var ticketId, out var requesterId);
        var notification = new TicketAssignedEvent(ticket, PreviousAgentId: null, AssignedAgentId: requesterId, Guid.NewGuid(), DateTime.UtcNow);

        await _sut.NotifyTicketAssignedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.Ticket(ticketId), TicketHubGroups.User(requesterId)],
            call.Groups);
    }

    [Fact]
    public async Task NotifyTicketStatusChangedAsync_SendsToStaffTicketAndRequester()
    {
        var ticket = CreateSampleTicket(out var ticketId, out var requesterId);
        var notification = new TicketStatusChangedEvent(ticket, TicketStatus.Asignado, TicketStatus.EnProgreso, Guid.NewGuid(), DateTime.UtcNow);

        await _sut.NotifyTicketStatusChangedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketStatusChanged), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.Ticket(ticketId), TicketHubGroups.User(requesterId)],
            call.Groups);
    }

    [Fact]
    public async Task NotifyTicketCommentAddedAsync_PublicComment_SendsToStaffTicketAndRequester()
    {
        var ticketId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var comment = new TicketCommentDto(Guid.NewGuid(), ticketId, agentId, "Agente", "Respuesta pública", IsInternalNote: false, DateTime.UtcNow);
        var notification = new TicketCommentAddedEvent(ticketId, "TCK-2026-0001", requesterId, agentId, comment, DateTime.UtcNow);

        await _sut.NotifyTicketCommentAddedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketCommentAdded), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.Ticket(ticketId), TicketHubGroups.User(requesterId)],
            call.Groups);
    }

    [Fact]
    public async Task NotifyTicketCommentAddedAsync_InternalNote_SendsExclusivelyToStaffAndTicketStaffNeverToPublicOrRequester()
    {
        var ticketId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var comment = new TicketCommentDto(Guid.NewGuid(), ticketId, agentId, "Agente", "Nota privada interna", IsInternalNote: true, DateTime.UtcNow);
        var notification = new TicketCommentAddedEvent(ticketId, "TCK-2026-0002", requesterId, agentId, comment, DateTime.UtcNow);

        await _sut.NotifyTicketCommentAddedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketCommentAdded), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal([TicketHubGroups.RoleStaff, TicketHubGroups.TicketStaff(ticketId)], call.Groups);
        Assert.DoesNotContain(TicketHubGroups.Ticket(ticketId), call.Groups);
        Assert.DoesNotContain(TicketHubGroups.User(requesterId), call.Groups);
    }

    [Fact]
    public async Task NotifyTicketAttachmentUploadedAsync_SendsToStaffTicketAndRequester()
    {
        var ticketId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var attachment = new TicketAttachmentDto(Guid.NewGuid(), ticketId, requesterId, "Solicitante", "captura.png", "image/png", 1024, DateTime.UtcNow);
        var notification = new TicketAttachmentUploadedEvent(ticketId, "TCK-2026-0003", requesterId, AssignedAgentId: null, attachment, DateTime.UtcNow);

        await _sut.NotifyTicketAttachmentUploadedAsync(notification);

        var call = Assert.Single(_hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.TicketAttachmentUploaded), call.EventName);
        Assert.Equal(notification, call.Payload);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.Ticket(ticketId), TicketHubGroups.User(requesterId)],
            call.Groups);
    }

    [Fact]
    public async Task Notify_WhenHubContextThrows_LogsErrorAndDoesNotRethrow()
    {
        _hubContext.ExceptionToThrow = new InvalidOperationException("Error simulado en backplane SignalR");
        var ticket = CreateSampleTicket(out _, out var requesterId);
        var notification = new TicketCreatedEvent(ticket, requesterId, DateTime.UtcNow);

        var exception = await Record.ExceptionAsync(() => _sut.NotifyTicketCreatedAsync(notification));

        Assert.Null(exception);
        var logEntry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, logEntry.Level);
        Assert.IsType<InvalidOperationException>(logEntry.Exception);
    }

    private static TicketDetailDto CreateSampleTicket(out Guid ticketId, out Guid requesterId)
    {
        ticketId = Guid.NewGuid();
        requesterId = Guid.NewGuid();
        return new TicketDetailDto(
            ticketId,
            "TCK-2026-0001",
            "Falla VPN",
            "No conecta",
            TicketStatus.Nuevo,
            TicketPriority.Alta,
            1,
            "Redes",
            requesterId,
            "Solicitante Uno",
            null,
            null,
            DateTime.UtcNow,
            null,
            null,
            null,
            DateTime.UtcNow.AddHours(8),
            null,
            0,
            null,
            null,
            false,
            SlaStatus.OnTrack,
            1);
    }
}
