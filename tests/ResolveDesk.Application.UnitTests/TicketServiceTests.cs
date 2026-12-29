using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class TicketServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTicketFolioGenerator _folioGenerator = new();
    private readonly InMemoryTicketRepository _ticketRepository = new();
    private readonly InMemoryCategoryRepository _categoryRepository = new();
    private readonly InMemorySlaPolicyRepository _slaPolicyRepository = new();
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly FakeTicketRealtimeNotifier _realtimeNotifier = new();
    private readonly TicketService _sut;

    private readonly User _requester;
    private readonly User _otherRequester;
    private readonly User _agent;
    private readonly User _admin;
    private readonly Category _activeCategory;
    private readonly Category _secondActiveCategory;
    private readonly Category _inactiveCategory;

    public TicketServiceTests()
    {
        _sut = new TicketService(
            _timeProvider,
            _unitOfWork,
            _folioGenerator,
            _ticketRepository,
            _categoryRepository,
            _slaPolicyRepository,
            _userRepository,
            _realtimeNotifier);

        _requester = SeedUser("Solicitante Uno", "solicitante1@resolvedesk.local", UserRole.Solicitante, isActive: true);
        _otherRequester = SeedUser("Solicitante Dos", "solicitante2@resolvedesk.local", UserRole.Solicitante, isActive: true);
        _agent = SeedUser("Agente Soporte", "agente@resolvedesk.local", UserRole.Agente, isActive: true);
        _admin = SeedUser("Admin Sistema", "admin@resolvedesk.local", UserRole.Administrador, isActive: true);

        _activeCategory = SeedCategory(1, "Soporte Técnico", isActive: true);
        _secondActiveCategory = SeedCategory(2, "Accesos y Cuentas", isActive: true);
        _inactiveCategory = SeedCategory(3, "Categoría Obsoleta", isActive: false);

        SeedSlaPolicy(1, TicketPriority.Baja, firstResponseMinutes: 240, resolutionMinutes: 2880, isActive: true);
        SeedSlaPolicy(2, TicketPriority.Media, firstResponseMinutes: 120, resolutionMinutes: 1440, isActive: true);
        SeedSlaPolicy(3, TicketPriority.Alta, firstResponseMinutes: 30, resolutionMinutes: 480, isActive: true);
        SeedSlaPolicy(4, TicketPriority.Critica, firstResponseMinutes: 15, resolutionMinutes: 120, isActive: true);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesTicketInTransactionWithFolioSlaAndInitialHistory()
    {
        var request = new CreateTicketRequest(
            "  Falla en VPN  ",
            "  No conecta desde casa  ",
            _activeCategory.Id,
            TicketPriority.Alta);

        var created = await _sut.CreateAsync(request, _requester.Id);

        var expectedNow = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.Equal("TCK-2026-0001", created.Folio);
        Assert.Equal("Falla en VPN", created.Title);
        Assert.Equal("No conecta desde casa", created.Description);
        Assert.Equal(TicketStatus.Nuevo, created.Status);
        Assert.Equal(TicketPriority.Alta, created.Priority);
        Assert.Equal(_activeCategory.Id, created.CategoryId);
        Assert.Equal(_activeCategory.Name, created.CategoryName);
        Assert.Equal(_requester.Id, created.RequesterId);
        Assert.Equal(_requester.FullName, created.RequesterName);
        Assert.Null(created.AssignedAgentId);
        Assert.Equal(expectedNow, created.CreatedAtUtc);
        Assert.Equal(expectedNow.AddMinutes(480), created.SlaDueAtUtc);
        Assert.False(created.IsSlaBreached);

        Assert.Equal(1, _unitOfWork.TransactionCallCount);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var historyEntry = Assert.Single(_ticketRepository.HistoryEntries);
        Assert.Equal(created.Id, historyEntry.TicketId);
        Assert.Equal(_requester.Id, historyEntry.ChangedById);
        Assert.Equal("Status", historyEntry.FieldName);
        Assert.Null(historyEntry.OldValue);
        Assert.Equal("Nuevo", historyEntry.NewValue);
        Assert.Equal(expectedNow, historyEntry.ChangedAtUtc);
    }

    [Fact]
    public async Task CreateAsync_WhenNoActiveSlaPolicyForPriority_SetsSlaDueAtUtcToNull()
    {
        _slaPolicyRepository.Policies.First(p => p.Priority == TicketPriority.Baja).IsActive = false;

        var created = await _sut.CreateAsync(
            new CreateTicketRequest("Consulta general", "Duda menor", _activeCategory.Id, TicketPriority.Baja),
            _requester.Id);

        Assert.Null(created.SlaDueAtUtc);
        Assert.Equal("TCK-2026-0001", created.Folio);
    }

    [Fact]
    public async Task CreateAsync_WhenCategoryDoesNotExist_ThrowsNotFoundException()
    {
        var request = new CreateTicketRequest("Título", "Descripción", 999, TicketPriority.Media);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateAsync(request, _requester.Id));

        Assert.Empty(_ticketRepository.Tickets);
        Assert.Equal(0, _unitOfWork.TransactionCallCount);
    }

    [Fact]
    public async Task CreateAsync_WhenCategoryIsInactive_ThrowsBusinessRuleException()
    {
        var request = new CreateTicketRequest("Título", "Descripción", _inactiveCategory.Id, TicketPriority.Media);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(request, _requester.Id));

        Assert.Empty(_ticketRepository.Tickets);
        Assert.Equal(0, _unitOfWork.TransactionCallCount);
    }

    [Fact]
    public async Task GetPagedAsync_ForSolicitante_ReturnsOnlyOwnTicketsAndNormalizesPagination()
    {
        SeedTicket(_requester, "TCK-2026-0001", "Ticket propio 1");
        SeedTicket(_requester, "TCK-2026-0002", "Ticket propio 2");
        SeedTicket(_otherRequester, "TCK-2026-0003", "Ticket ajeno");

        var result = await _sut.GetPagedAsync(
            new TicketFilterQuery(Page: 0, PageSize: 500),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(1, result.Page);
        Assert.Equal(100, result.PageSize);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
        Assert.All(result.Items, item => Assert.Equal(_requester.Id, item.RequesterId));
    }

    [Fact]
    public async Task GetPagedAsync_ForAgent_ReturnsAllMatchingTicketsAcrossRequesters()
    {
        SeedTicket(_requester, "TCK-2026-0001", "Error VPN");
        SeedTicket(_otherRequester, "TCK-2026-0002", "Error impresora");

        var result = await _sut.GetPagedAsync(
            new TicketFilterQuery(Search: "error"),
            _agent.Id,
            UserRole.Agente);

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task ReadOperations_WhenSolicitanteAccessesOtherUsersTicket_ThrowForbiddenException()
    {
        var foreignTicket = SeedTicket(_otherRequester, "TCK-2026-0010", "Ticket ajeno");

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.GetByIdAsync(foreignTicket.Id, _requester.Id, UserRole.Solicitante));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.GetByFolioAsync(foreignTicket.Folio, _requester.Id, UserRole.Solicitante));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.GetHistoryAsync(foreignTicket.Id, _requester.Id, UserRole.Solicitante));
    }

    [Fact]
    public async Task ReadOperations_WhenTicketDoesNotExist_ThrowNotFoundException()
    {
        var missingId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.GetByIdAsync(missingId, _admin.Id, UserRole.Administrador));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.GetByFolioAsync("TCK-2026-9999", _admin.Id, UserRole.Administrador));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.GetHistoryAsync(missingId, _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task UpdateAsync_OwnerInNuevo_UpdatesFieldsRecalculatesSlaLogsTruncatedHistoryAndSetsRowVersion()
    {
        var originalLongDescription = new string('A', 620);
        var updatedLongDescription = new string('B', 650);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0001",
            "Título inicial",
            description: originalLongDescription,
            priority: TicketPriority.Baja,
            rowVersion: 42);

        var request = new UpdateTicketRequest(
            "  Título actualizado  ",
            updatedLongDescription,
            _secondActiveCategory.Id,
            TicketPriority.Critica,
            RowVersion: 42);

        var updated = await _sut.UpdateAsync(ticket.Id, request, _requester.Id, UserRole.Solicitante);

        Assert.Equal("Título actualizado", updated.Title);
        Assert.Equal(updatedLongDescription, updated.Description);
        Assert.Equal(_secondActiveCategory.Id, updated.CategoryId);
        Assert.Equal(_secondActiveCategory.Name, updated.CategoryName);
        Assert.Equal(TicketPriority.Critica, updated.Priority);
        Assert.Equal(ticket.CreatedAtUtc.AddMinutes(120), updated.SlaDueAtUtc);

        Assert.Equal((ticket.Id, 42u), _ticketRepository.LastSetOriginalRowVersion);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        Assert.Equal(4, _ticketRepository.HistoryEntries.Count);
        var descHistory = _ticketRepository.HistoryEntries.Single(h => h.FieldName == "Description");
        Assert.Equal(500, descHistory.OldValue!.Length);
        Assert.Equal(500, descHistory.NewValue!.Length);
        Assert.Equal(new string('A', 500), descHistory.OldValue);
        Assert.Equal(new string('B', 500), descHistory.NewValue);
    }

    [Fact]
    public async Task UpdateAsync_WhenSolicitanteEditsNonNuevoTicket_ThrowsBusinessRuleException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Ticket asignado", status: TicketStatus.Asignado, rowVersion: 10);

        var request = new UpdateTicketRequest("Nuevo título", "Nueva desc", _activeCategory.Id, TicketPriority.Media, 10);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.UpdateAsync(ticket.Id, request, _requester.Id, UserRole.Solicitante));
    }

    [Fact]
    public async Task UpdateAsync_WhenSolicitanteEditsForeignTicket_ThrowsForbiddenException()
    {
        var ticket = SeedTicket(_otherRequester, "TCK-2026-0001", "Ajeno", status: TicketStatus.Nuevo, rowVersion: 10);

        var request = new UpdateTicketRequest("Hack", "Hack", _activeCategory.Id, TicketPriority.Media, 10);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.UpdateAsync(ticket.Id, request, _requester.Id, UserRole.Solicitante));
    }

    [Fact]
    public async Task UpdateAsync_WhenTicketIsCerrado_ThrowsBusinessRuleExceptionEvenForAdmin()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Cerrado", status: TicketStatus.Cerrado, rowVersion: 10);

        var request = new UpdateTicketRequest("Nuevo título", "Nueva desc", _activeCategory.Id, TicketPriority.Media, 10);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.UpdateAsync(ticket.Id, request, _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task UpdateAsync_WithStaleRowVersion_ThrowsConflictException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Ticket", status: TicketStatus.Nuevo, rowVersion: 25);

        var request = new UpdateTicketRequest("Editado", "Desc editada", _activeCategory.Id, TicketPriority.Media, RowVersion: 24);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _sut.UpdateAsync(ticket.Id, request, _requester.Id, UserRole.Solicitante));

        Assert.Null(_ticketRepository.LastSetOriginalRowVersion);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task AssignAsync_ValidAgentOnNuevoTicket_AssignsTransitionsToAsignadoSetsFirstResponseAndLogsHistory()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Sin asignar", status: TicketStatus.Nuevo, rowVersion: 7);

        var result = await _sut.AssignAsync(
            ticket.Id,
            new AssignTicketRequest(_agent.Id, RowVersion: 7),
            _admin.Id,
            UserRole.Administrador);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.Equal(_agent.Id, result.AssignedAgentId);
        Assert.Equal(_agent.FullName, result.AssignedAgentName);
        Assert.Equal(TicketStatus.Asignado, result.Status);
        Assert.Equal(now, result.FirstResponseAtUtc);
        Assert.Equal((ticket.Id, 7u), _ticketRepository.LastSetOriginalRowVersion);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        Assert.Contains(_ticketRepository.HistoryEntries, h => h.FieldName == "AssignedAgentId" && h.NewValue == _agent.Id.ToString());
        Assert.Contains(_ticketRepository.HistoryEntries, h => h.FieldName == "Status" && h.OldValue == "Nuevo" && h.NewValue == "Asignado");
    }

    [Fact]
    public async Task AssignAsync_BySolicitante_ThrowsForbiddenException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Ticket", rowVersion: 1);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.AssignAsync(ticket.Id, new AssignTicketRequest(_agent.Id, 1), _requester.Id, UserRole.Solicitante));
    }

    [Fact]
    public async Task AssignAsync_WhenTargetUserIsInvalidInactiveOrSolicitante_ThrowsBusinessRuleException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Ticket", rowVersion: 5);
        var inactiveAgent = SeedUser("Agente Inactivo", "inactivo@resolvedesk.local", UserRole.Agente, isActive: false);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.AssignAsync(ticket.Id, new AssignTicketRequest(Guid.NewGuid(), 5), _admin.Id, UserRole.Administrador));

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.AssignAsync(ticket.Id, new AssignTicketRequest(inactiveAgent.Id, 5), _admin.Id, UserRole.Administrador));

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.AssignAsync(ticket.Id, new AssignTicketRequest(_requester.Id, 5), _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task AssignAsync_WithStaleRowVersion_ThrowsConflictException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Ticket", rowVersion: 9);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _sut.AssignAsync(ticket.Id, new AssignTicketRequest(_agent.Id, RowVersion: 8), _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task ChangeStatusAsync_NuevoToEnProgresoWithoutAgent_AutoAssignsActorSetsFirstResponseAndLogsBoth()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0001", "Incidente", status: TicketStatus.Nuevo, rowVersion: 12);

        var result = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 12),
            _agent.Id,
            UserRole.Agente);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.Equal(TicketStatus.EnProgreso, result.Status);
        Assert.Equal(_agent.Id, result.AssignedAgentId);
        Assert.Equal(_agent.FullName, result.AssignedAgentName);
        Assert.Equal(now, result.FirstResponseAtUtc);
        Assert.Equal((ticket.Id, 12u), _ticketRepository.LastSetOriginalRowVersion);

        Assert.Contains(_ticketRepository.HistoryEntries, h => h.FieldName == "AssignedAgentId" && h.NewValue == _agent.Id.ToString());
        Assert.Contains(_ticketRepository.HistoryEntries, h => h.FieldName == "Status" && h.OldValue == "Nuevo" && h.NewValue == "EnProgreso");
    }

    [Fact]
    public async Task ChangeStatusAsync_PauseAndResumeInEnEsperaCliente_ShiftsSlaDueAtUtcByExactPausedDuration()
    {
        var initialSlaDue = _timeProvider.GetUtcNow().UtcDateTime.AddHours(4);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0001",
            "Ticket con SLA",
            status: TicketStatus.EnProgreso,
            assignedAgent: _agent,
            slaDueAtUtc: initialSlaDue,
            rowVersion: 20);

        // Entrar a EnEsperaCliente -> pausa SLA
        var pausedAt = _timeProvider.GetUtcNow().UtcDateTime;
        var pausedResult = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnEsperaCliente, RowVersion: 20),
            _agent.Id,
            UserRole.Agente);

        Assert.Equal(TicketStatus.EnEsperaCliente, pausedResult.Status);
        Assert.Equal(pausedAt, pausedResult.SlaPausedAtUtc);
        Assert.Equal(initialSlaDue, pausedResult.SlaDueAtUtc);

        // Avanzar reloj 45 minutos y simular nuevo xmin tras actualización previa
        _timeProvider.Advance(TimeSpan.FromMinutes(45));
        ticket.RowVersion = 21;

        // Solicitante dueño responde -> reanuda a EnProgreso desplazando SlaDueAtUtc +45 min
        var resumedResult = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 21),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(TicketStatus.EnProgreso, resumedResult.Status);
        Assert.Null(resumedResult.SlaPausedAtUtc);
        Assert.Equal(initialSlaDue.AddMinutes(45), resumedResult.SlaDueAtUtc);
        Assert.False(resumedResult.IsSlaBreached);
    }

    [Fact]
    public async Task ChangeStatusAsync_ReopenFromResueltoToEnProgreso_ClearsResolvedAtUtc()
    {
        var resolvedAt = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-10);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0001",
            "Ticket resuelto",
            status: TicketStatus.Resuelto,
            assignedAgent: _agent,
            rowVersion: 30);
        ticket.ResolvedAtUtc = resolvedAt;

        var reopened = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 30),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(TicketStatus.EnProgreso, reopened.Status);
        Assert.Null(reopened.ResolvedAtUtc);
        Assert.Equal((ticket.Id, 30u), _ticketRepository.LastSetOriginalRowVersion);
    }

    [Fact]
    public async Task ChangeStatusAsync_CloseAfterSlaDue_SetsClosedAtUtcAndMarksIsSlaBreached()
    {
        var expiredSlaDue = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-5);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0001",
            "Ticket vencido",
            status: TicketStatus.Resuelto,
            assignedAgent: _agent,
            slaDueAtUtc: expiredSlaDue,
            rowVersion: 40);
        ticket.ResolvedAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-1);

        var closed = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.Cerrado, RowVersion: 40),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(TicketStatus.Cerrado, closed.Status);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, closed.ClosedAtUtc);
        Assert.True(closed.IsSlaBreached);
    }

    [Fact]
    public async Task ChangeStatusAsync_WithStaleRowVersion_ThrowsConflictExceptionWithoutMutatingTicket()
    {
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0001",
            "Concurrencia",
            status: TicketStatus.Nuevo,
            rowVersion: 50);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _sut.ChangeStatusAsync(
                ticket.Id,
                new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 49),
                _agent.Id,
                UserRole.Agente));

        Assert.Equal(TicketStatus.Nuevo, ticket.Status);
        Assert.Null(_ticketRepository.LastSetOriginalRowVersion);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangeStatusAsync_PauseAndResumeInEnEsperaCliente_TracksAccumulatedPausedSecondsAndSlaStatus()
    {
        var initialSlaDue = _timeProvider.GetUtcNow().UtcDateTime.AddHours(4);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0101",
            "Ticket con seguimiento de pausa",
            status: TicketStatus.EnProgreso,
            assignedAgent: _agent,
            slaDueAtUtc: initialSlaDue,
            rowVersion: 60);

        var pausedAt = _timeProvider.GetUtcNow().UtcDateTime;
        var paused = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnEsperaCliente, RowVersion: 60),
            _agent.Id,
            UserRole.Agente);

        Assert.Equal(SlaStatus.Paused, paused.SlaStatus);
        Assert.Equal(pausedAt, paused.SlaPausedAtUtc);
        Assert.Equal(0L, paused.SlaAccumulatedPausedSeconds);

        _timeProvider.Advance(TimeSpan.FromMinutes(45));
        ticket.RowVersion = 61;

        var resumed = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 61),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Null(resumed.SlaPausedAtUtc);
        Assert.Equal(2700L, resumed.SlaAccumulatedPausedSeconds);
        Assert.Equal(initialSlaDue.AddMinutes(45), resumed.SlaDueAtUtc);
        Assert.False(resumed.IsSlaBreached);
        Assert.Equal(SlaStatus.OnTrack, resumed.SlaStatus);
    }

    [Fact]
    public async Task UpdateAsync_ChangePriority_PreservesAccumulatedPausedSecondsAndClearsWarningWhenBelowThreshold()
    {
        var createdAt = _timeProvider.GetUtcNow().UtcDateTime;
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0102",
            "Ticket en advertencia",
            status: TicketStatus.EnProgreso,
            priority: TicketPriority.Critica,
            assignedAgent: _agent,
            slaDueAtUtc: createdAt.AddMinutes(120).AddSeconds(1800),
            rowVersion: 70);
        ticket.SlaAccumulatedPausedSeconds = 1800; // 30 min pausados previos
        ticket.SlaWarningSentAtUtc = createdAt.AddMinutes(126); // 96 min activos = 80 %

        // 130 min totales - 30 min pausados = 100 min activos (83.33 % en Crítica, < 80 % en Media)
        _timeProvider.Advance(TimeSpan.FromMinutes(130));

        var updated = await _sut.UpdateAsync(
            ticket.Id,
            new UpdateTicketRequest(
                ticket.Title,
                ticket.Description,
                ticket.CategoryId,
                TicketPriority.Media,
                RowVersion: 70),
            _admin.Id,
            UserRole.Administrador);

        Assert.Equal(1800L, updated.SlaAccumulatedPausedSeconds);
        Assert.Equal(createdAt.AddMinutes(1440).AddSeconds(1800), updated.SlaDueAtUtc);
        Assert.Null(updated.SlaWarningSentAtUtc);
        Assert.False(updated.IsSlaBreached);
        Assert.Null(updated.SlaBreachedAtUtc);
        Assert.Equal(SlaStatus.OnTrack, updated.SlaStatus);
    }

    [Fact]
    public async Task UpdateAsync_ChangePriorityOnAlreadyBreachedTicket_DoesNotRevertBreachOrClearBreachedTimestamp()
    {
        var createdAt = _timeProvider.GetUtcNow().UtcDateTime;
        var breachedAt = createdAt.AddMinutes(125);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0103",
            "Ticket ya vencido",
            status: TicketStatus.EnProgreso,
            priority: TicketPriority.Critica,
            assignedAgent: _agent,
            slaDueAtUtc: createdAt.AddMinutes(120).AddSeconds(600),
            rowVersion: 75);
        ticket.SlaAccumulatedPausedSeconds = 600;
        ticket.IsSlaBreached = true;
        ticket.SlaBreachedAtUtc = breachedAt;

        _timeProvider.Advance(TimeSpan.FromMinutes(140));

        var updated = await _sut.UpdateAsync(
            ticket.Id,
            new UpdateTicketRequest(
                ticket.Title,
                ticket.Description,
                ticket.CategoryId,
                TicketPriority.Baja,
                RowVersion: 75),
            _admin.Id,
            UserRole.Administrador);

        Assert.Equal(createdAt.AddMinutes(2880).AddSeconds(600), updated.SlaDueAtUtc);
        Assert.True(updated.IsSlaBreached);
        Assert.Equal(breachedAt, updated.SlaBreachedAtUtc);
        Assert.Equal(SlaStatus.Breached, updated.SlaStatus);
    }

    [Fact]
    public async Task ChangeStatusAsync_CloseAfterSlaDueWhenResolvedOnTime_PreservesCompletedStatusAndNonBreached()
    {
        var createdAt = _timeProvider.GetUtcNow().UtcDateTime;
        var slaDue = createdAt.AddMinutes(120);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0104",
            "Resuelto en tiempo y cerrado después",
            status: TicketStatus.Resuelto,
            priority: TicketPriority.Critica,
            assignedAgent: _agent,
            slaDueAtUtc: slaDue,
            rowVersion: 80);
        ticket.ResolvedAtUtc = createdAt.AddMinutes(90); // Resuelto 30 min antes del límite

        // El cliente confirma el cierre 5 horas después (ya pasado SlaDueAtUtc)
        _timeProvider.Advance(TimeSpan.FromHours(5));

        var closed = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.Cerrado, RowVersion: 80),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(TicketStatus.Cerrado, closed.Status);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, closed.ClosedAtUtc);
        Assert.False(closed.IsSlaBreached);
        Assert.Null(closed.SlaBreachedAtUtc);
        Assert.Equal(SlaStatus.Completed, closed.SlaStatus);
    }

    [Fact]
    public async Task ChangeStatusAsync_ReopenFromResueltoToEnProgreso_ShiftsSlaDueAndAccumulatesResolvedTimeWithoutFalseBreach()
    {
        var createdAt = _timeProvider.GetUtcNow().UtcDateTime;
        var initialSlaDue = createdAt.AddMinutes(120);
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0105",
            "Ticket resuelto y reabierto",
            status: TicketStatus.Resuelto,
            priority: TicketPriority.Critica,
            assignedAgent: _agent,
            slaDueAtUtc: initialSlaDue,
            rowVersion: 90);
        ticket.ResolvedAtUtc = createdAt.AddMinutes(60); // Quedaban 60 min de SLA al resolver

        // Pasan 180 min en estado Resuelto (reloj en +240 min, superando el SlaDue original)
        _timeProvider.Advance(TimeSpan.FromMinutes(240));

        var reopened = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 90),
            _requester.Id,
            UserRole.Solicitante);

        Assert.Equal(TicketStatus.EnProgreso, reopened.Status);
        Assert.Null(reopened.ResolvedAtUtc);
        Assert.Equal(10800L, reopened.SlaAccumulatedPausedSeconds);
        Assert.Equal(initialSlaDue.AddMinutes(180), reopened.SlaDueAtUtc);
        Assert.False(reopened.IsSlaBreached);
        Assert.Null(reopened.SlaBreachedAtUtc);
        Assert.Equal(SlaStatus.OnTrack, reopened.SlaStatus);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_EmitsTicketCreatedEventAfterTransactionCompletes()
    {
        bool? wasInTransactionAtNotify = null;
        int? saveChangesCountAtNotify = null;
        _realtimeNotifier.OnNotify = () =>
        {
            wasInTransactionAtNotify = _unitOfWork.IsInTransaction;
            saveChangesCountAtNotify = _unitOfWork.SaveChangesCallCount;
        };

        var created = await _sut.CreateAsync(
            new CreateTicketRequest("Error en impresora", "No imprime red", _activeCategory.Id, TicketPriority.Media),
            _requester.Id);

        Assert.False(wasInTransactionAtNotify);
        Assert.Equal(1, saveChangesCountAtNotify);

        var createdEvent = Assert.Single(_realtimeNotifier.CreatedEvents);
        Assert.Equal(created, createdEvent.Ticket);
        Assert.Equal(_requester.Id, createdEvent.ActorUserId);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, createdEvent.OccurredAtUtc);
    }

    [Fact]
    public async Task UpdateAsync_WhenFieldsChange_EmitsTicketUpdatedEventWithChangedFields()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0201", "Título original", "Descripción original", rowVersion: 10);

        var updated = await _sut.UpdateAsync(
            ticket.Id,
            new UpdateTicketRequest("Título actualizado", "Descripción original", _secondActiveCategory.Id, TicketPriority.Alta, RowVersion: 10),
            _agent.Id,
            UserRole.Agente);

        var updatedEvent = Assert.Single(_realtimeNotifier.UpdatedEvents);
        Assert.Equal(updated, updatedEvent.Ticket);
        Assert.Equal(_agent.Id, updatedEvent.ActorUserId);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, updatedEvent.OccurredAtUtc);
        Assert.Equal(["Title", "CategoryId", "Priority"], updatedEvent.ChangedFields);
    }

    [Fact]
    public async Task UpdateAsync_WhenNoFieldsChange_DoesNotEmitTicketUpdatedEvent()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0202", "Sin cambios", "Misma descripción", priority: TicketPriority.Media, rowVersion: 11);

        await _sut.UpdateAsync(
            ticket.Id,
            new UpdateTicketRequest("Sin cambios", "Misma descripción", _activeCategory.Id, TicketPriority.Media, RowVersion: 11),
            _agent.Id,
            UserRole.Agente);

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
        Assert.Empty(_realtimeNotifier.UpdatedEvents);
    }

    [Fact]
    public async Task AssignAsync_InitialAndReassignment_EmitsTicketAssignedEventWithPreviousAgentId()
    {
        var secondAgent = SeedUser("Segundo Agente", "agente2@resolvedesk.local", UserRole.Agente, isActive: true);
        var ticket = SeedTicket(_requester, "TCK-2026-0203", "Ticket para asignar", status: TicketStatus.Nuevo, rowVersion: 12);

        var firstAssign = await _sut.AssignAsync(
            ticket.Id,
            new AssignTicketRequest(_agent.Id, RowVersion: 12),
            _admin.Id,
            UserRole.Administrador);

        var reassigned = await _sut.AssignAsync(
            ticket.Id,
            new AssignTicketRequest(secondAgent.Id, RowVersion: 12),
            _admin.Id,
            UserRole.Administrador);

        Assert.Equal(2, _realtimeNotifier.AssignedEvents.Count);

        var firstEvent = _realtimeNotifier.AssignedEvents[0];
        Assert.Equal(firstAssign, firstEvent.Ticket);
        Assert.Null(firstEvent.PreviousAgentId);
        Assert.Equal(_agent.Id, firstEvent.AssignedAgentId);
        Assert.Equal(_admin.Id, firstEvent.ActorUserId);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, firstEvent.OccurredAtUtc);

        var secondEvent = _realtimeNotifier.AssignedEvents[1];
        Assert.Equal(reassigned, secondEvent.Ticket);
        Assert.Equal(_agent.Id, secondEvent.PreviousAgentId);
        Assert.Equal(secondAgent.Id, secondEvent.AssignedAgentId);
        Assert.Equal(_admin.Id, secondEvent.ActorUserId);
    }

    [Fact]
    public async Task AssignAsync_WhenSameAgentAndAlreadyAssigned_DoesNotEmitTicketAssignedEvent()
    {
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0204",
            "Ticket ya asignado",
            status: TicketStatus.Asignado,
            assignedAgent: _agent,
            rowVersion: 13);

        await _sut.AssignAsync(
            ticket.Id,
            new AssignTicketRequest(_agent.Id, RowVersion: 13),
            _admin.Id,
            UserRole.Administrador);

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
        Assert.Empty(_realtimeNotifier.AssignedEvents);
    }

    [Fact]
    public async Task ChangeStatusAsync_ValidTransition_EmitsTicketStatusChangedEvent()
    {
        var ticket = SeedTicket(
            _requester,
            "TCK-2026-0205",
            "Ticket en curso",
            status: TicketStatus.Asignado,
            assignedAgent: _agent,
            rowVersion: 14);

        var updated = await _sut.ChangeStatusAsync(
            ticket.Id,
            new ChangeTicketStatusRequest(TicketStatus.EnProgreso, RowVersion: 14),
            _agent.Id,
            UserRole.Agente);

        var statusEvent = Assert.Single(_realtimeNotifier.StatusChangedEvents);
        Assert.Equal(updated, statusEvent.Ticket);
        Assert.Equal(TicketStatus.Asignado, statusEvent.PreviousStatus);
        Assert.Equal(TicketStatus.EnProgreso, statusEvent.NewStatus);
        Assert.Equal(_agent.Id, statusEvent.ActorUserId);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, statusEvent.OccurredAtUtc);
    }

    [Fact]
    public async Task EnsureCanAccessTicketAsync_WhenTicketDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.EnsureCanAccessTicketAsync(Guid.NewGuid(), _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task EnsureCanAccessTicketAsync_SolicitanteOnForeignTicket_ThrowsForbiddenException()
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0206", "Ticket privado");

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.EnsureCanAccessTicketAsync(ticket.Id, _otherRequester.Id, UserRole.Solicitante));
    }

    [Theory]
    [InlineData(UserRole.Solicitante)]
    [InlineData(UserRole.Agente)]
    [InlineData(UserRole.Administrador)]
    public async Task EnsureCanAccessTicketAsync_AuthorizedActor_AllowsAccessUsingLightweightQuery(UserRole role)
    {
        var ticket = SeedTicket(_requester, "TCK-2026-0207", "Ticket accesible");
        var actorId = role switch
        {
            UserRole.Solicitante => _requester.Id,
            UserRole.Agente => _agent.Id,
            UserRole.Administrador => _admin.Id,
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };

        await _sut.EnsureCanAccessTicketAsync(ticket.Id, actorId, role);

        Assert.Equal((false, true), _ticketRepository.LastGetByIdFlags);
    }

    [Fact]
    public async Task GetAssignableAgentsAsync_ReturnsOnlyActiveAgentsAndAdminsOrderedByFullNameThenEmail()
    {
        var secondAgent = SeedUser("Ana López", "ana.z@resolvedesk.local", UserRole.Agente, isActive: true);
        var tieBreakerAgent = SeedUser("Ana López", "ana.a@resolvedesk.local", UserRole.Administrador, isActive: true);
        SeedUser("Carlos Inactivo", "carlos.inactivo@resolvedesk.local", UserRole.Agente, isActive: false);
        SeedUser("Admin Inactivo", "admin.inactivo@resolvedesk.local", UserRole.Administrador, isActive: false);
        SeedUser("Beto Solicitante", "beto.sol@resolvedesk.local", UserRole.Solicitante, isActive: true);

        var result = await _sut.GetAssignableAgentsAsync();

        Assert.Equal(4, result.Count);
        Assert.Equal(
            [
                _admin.Id,
                _agent.Id,
                tieBreakerAgent.Id,
                secondAgent.Id
            ],
            result.Select(a => a.Id).ToArray());

        Assert.All(result, agent =>
            Assert.True(agent.Role is UserRole.Agente or UserRole.Administrador));
        Assert.Equal("Admin Sistema", result[0].FullName);
        Assert.Equal("Agente Soporte", result[1].FullName);
        Assert.Equal("ana.a@resolvedesk.local", result[2].Email);
        Assert.Equal("ana.z@resolvedesk.local", result[3].Email);
    }

    [Fact]
    public async Task GetPagedAsync_WithUnassignedOnlyTrue_PropagatesFilterAndReturnsOnlyUnassignedTickets()
    {
        var unassignedTicket = SeedTicket(_requester, "TCK-2026-0301", "Sin agente", assignedAgent: null);
        SeedTicket(_otherRequester, "TCK-2026-0302", "Ya asignado", status: TicketStatus.Asignado, assignedAgent: _agent);

        var result = await _sut.GetPagedAsync(
            new TicketFilterQuery(UnassignedOnly: true),
            _agent.Id,
            UserRole.Agente);

        Assert.True(_ticketRepository.LastUnassignedOnly);
        Assert.Null(_ticketRepository.LastRequesterId);
        var item = Assert.Single(result.Items);
        Assert.Equal(unassignedTicket.Id, item.Id);
        Assert.Null(item.AssignedAgentId);
    }

    [Fact]
    public async Task GetPagedAsync_ForSolicitanteWithUnassignedOnlyTrue_StillForcesOwnRequesterId()
    {
        var ownUnassigned = SeedTicket(_requester, "TCK-2026-0303", "Propio sin asignar", assignedAgent: null);
        SeedTicket(_otherRequester, "TCK-2026-0304", "Ajeno sin asignar", assignedAgent: null);
        SeedTicket(_requester, "TCK-2026-0305", "Propio asignado", status: TicketStatus.Asignado, assignedAgent: _agent);

        var result = await _sut.GetPagedAsync(
            new TicketFilterQuery(UnassignedOnly: true),
            _requester.Id,
            UserRole.Solicitante);

        Assert.True(_ticketRepository.LastUnassignedOnly);
        Assert.Equal(_requester.Id, _ticketRepository.LastRequesterId);
        var item = Assert.Single(result.Items);
        Assert.Equal(ownUnassigned.Id, item.Id);
    }

    [Fact]
    public async Task GetPagedAsync_WhenUnassignedOnlyCombinedWithAssignedAgentId_ThrowsBusinessRuleException()
    {
        var exception = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.GetPagedAsync(
                new TicketFilterQuery(AssignedAgentId: _agent.Id, UnassignedOnly: true),
                _agent.Id,
                UserRole.Agente));

        Assert.Equal(
            "No se puede combinar el filtro de tickets sin asignar con un agente asignado específico.",
            exception.Message);
    }

    private User SeedUser(string fullName, string email, UserRole role, bool isActive)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email,
            NormalizedEmail = email.ToLowerInvariant(),
            PasswordHash = "HASH",
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };

        _userRepository.Users.Add(user);
        return user;
    }

    private Category SeedCategory(int id, string name, bool isActive)
    {
        var category = new Category
        {
            Id = id,
            Name = name,
            NormalizedName = name.ToLowerInvariant(),
            Description = $"Descripción {name}",
            IsActive = isActive
        };

        _categoryRepository.Categories.Add(category);
        return category;
    }

    private void SeedSlaPolicy(int id, TicketPriority priority, int firstResponseMinutes, int resolutionMinutes, bool isActive)
    {
        _slaPolicyRepository.Policies.Add(new SlaPolicy
        {
            Id = id,
            Priority = priority,
            FirstResponseMinutes = firstResponseMinutes,
            ResolutionMinutes = resolutionMinutes,
            IsActive = isActive
        });
    }

    private Ticket SeedTicket(
        User requester,
        string folio,
        string title,
        string description = "Descripción del incidente",
        TicketStatus status = TicketStatus.Nuevo,
        TicketPriority priority = TicketPriority.Media,
        User? assignedAgent = null,
        DateTime? slaDueAtUtc = null,
        uint rowVersion = 1)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Folio = folio,
            Title = title,
            Description = description,
            Status = status,
            Priority = priority,
            CategoryId = _activeCategory.Id,
            Category = _activeCategory,
            RequesterId = requester.Id,
            Requester = requester,
            AssignedAgentId = assignedAgent?.Id,
            AssignedAgent = assignedAgent,
            CreatedAtUtc = now,
            SlaDueAtUtc = slaDueAtUtc ?? now.AddMinutes(1440),
            IsSlaBreached = false,
            RowVersion = rowVersion
        };

        _ticketRepository.Tickets.Add(ticket);
        return ticket;
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }
        public int TransactionCallCount { get; private set; }
        public bool IsInTransaction { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default)
        {
            TransactionCallCount++;
            IsInTransaction = true;
            try
            {
                await action(cancellationToken);
            }
            finally
            {
                IsInTransaction = false;
            }
        }

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default)
        {
            TransactionCallCount++;
            IsInTransaction = true;
            try
            {
                return await action(cancellationToken);
            }
            finally
            {
                IsInTransaction = false;
            }
        }
    }

    private sealed class FakeTicketFolioGenerator : ITicketFolioGenerator
    {
        private readonly Dictionary<int, int> _counters = new();

        public Task<string> GenerateNextFolioAsync(int year, CancellationToken cancellationToken = default)
        {
            var next = _counters.TryGetValue(year, out var current) ? current + 1 : 1;
            _counters[year] = next;
            return Task.FromResult($"TCK-{year}-{next:D4}");
        }
    }

    private sealed class InMemoryTicketRepository : ITicketRepository
    {
        public List<Ticket> Tickets { get; } = new();
        public List<TicketHistory> HistoryEntries { get; } = new();
        public (Guid TicketId, uint RowVersion)? LastSetOriginalRowVersion { get; private set; }
        public (bool IncludeDetails, bool AsNoTracking)? LastGetByIdFlags { get; private set; }
        public bool? LastUnassignedOnly { get; private set; }
        public Guid? LastRequesterId { get; private set; }

        public Task AddAsync(Ticket ticket, CancellationToken cancellationToken = default)
        {
            Tickets.Add(ticket);
            return Task.CompletedTask;
        }

        public Task<Ticket?> GetByIdAsync(
            Guid id,
            bool includeDetails = false,
            bool asNoTracking = false,
            CancellationToken cancellationToken = default)
        {
            LastGetByIdFlags = (includeDetails, asNoTracking);
            return Task.FromResult(Tickets.FirstOrDefault(t => t.Id == id));
        }

        public Task<Ticket?> GetByFolioAsync(
            string folio,
            bool includeDetails = true,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Tickets.FirstOrDefault(t => string.Equals(t.Folio, folio, StringComparison.OrdinalIgnoreCase)));

        public Task<(IReadOnlyList<Ticket> Items, int TotalCount)> GetPagedAsync(
            TicketStatus? status,
            TicketPriority? priority,
            int? categoryId,
            Guid? assignedAgentId,
            Guid? requesterId,
            string? search,
            int page,
            int pageSize,
            bool? unassignedOnly = null,
            CancellationToken cancellationToken = default)
        {
            LastUnassignedOnly = unassignedOnly;
            LastRequesterId = requesterId;

            IEnumerable<Ticket> query = Tickets;

            if (status.HasValue)
            {
                query = query.Where(t => t.Status == status.Value);
            }

            if (priority.HasValue)
            {
                query = query.Where(t => t.Priority == priority.Value);
            }

            if (categoryId.HasValue)
            {
                query = query.Where(t => t.CategoryId == categoryId.Value);
            }

            if (assignedAgentId.HasValue)
            {
                query = query.Where(t => t.AssignedAgentId == assignedAgentId.Value);
            }

            if (unassignedOnly == true)
            {
                query = query.Where(t => t.AssignedAgentId == null);
            }

            if (requesterId.HasValue)
            {
                query = query.Where(t => t.RequesterId == requesterId.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(t =>
                    t.Folio.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || t.Title.Contains(search, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = query
                .OrderByDescending(t => t.CreatedAtUtc)
                .ThenByDescending(t => t.Id)
                .ToList();

            IReadOnlyList<Ticket> items = filtered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            return Task.FromResult((items, filtered.Count));
        }

        public Task<IReadOnlyList<TicketHistory>> GetHistoryAsync(
            Guid ticketId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<TicketHistory> entries = HistoryEntries
                .Where(h => h.TicketId == ticketId)
                .OrderBy(h => h.ChangedAtUtc)
                .ThenBy(h => h.Id)
                .ToList();

            return Task.FromResult(entries);
        }

        public Task<IReadOnlyList<Guid>> GetActiveTicketIdsForSlaMonitoringAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Guid> ids = Tickets
                .Where(t =>
                    (t.Status == TicketStatus.Nuevo
                        || t.Status == TicketStatus.Asignado
                        || t.Status == TicketStatus.EnProgreso)
                    && t.SlaPausedAtUtc is null
                    && t.SlaDueAtUtc is not null
                    && (!t.IsSlaBreached || t.SlaWarningSentAtUtc is null))
                .OrderBy(t => t.SlaDueAtUtc)
                .ThenBy(t => t.Id)
                .Select(t => t.Id)
                .ToList();

            return Task.FromResult(ids);
        }

        public void AddHistoryEntries(IEnumerable<TicketHistory> entries)
        {
            HistoryEntries.AddRange(entries);
        }

        public void SetOriginalRowVersion(Ticket ticket, uint expectedRowVersion)
        {
            LastSetOriginalRowVersion = (ticket.Id, expectedRowVersion);
        }
    }

    private sealed class InMemoryCategoryRepository : ICategoryRepository
    {
        public List<Category> Categories { get; } = new();

        public Task<IReadOnlyList<Category>> GetAllAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Category>>(
                Categories.Where(c => includeInactive || c.IsActive).ToList());

        public Task<Category?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Categories.FirstOrDefault(c => c.Id == id));

        public Task<bool> ExistsByNormalizedNameAsync(
            string normalizedName,
            int? excludeId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Categories.Any(c => c.NormalizedName == normalizedName && (!excludeId.HasValue || c.Id != excludeId.Value)));

        public Task AddAsync(Category category, CancellationToken cancellationToken = default)
        {
            Categories.Add(category);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemorySlaPolicyRepository : ISlaPolicyRepository
    {
        public List<SlaPolicy> Policies { get; } = new();

        public Task<IReadOnlyList<SlaPolicy>> GetAllOrderedByPriorityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SlaPolicy>>(Policies.OrderBy(p => p.Priority).ToList());

        public Task<SlaPolicy?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Policies.FirstOrDefault(p => p.Id == id));

        public Task<SlaPolicy?> GetActiveByPriorityAsync(TicketPriority priority, CancellationToken cancellationToken = default) =>
            Task.FromResult(Policies.FirstOrDefault(p => p.Priority == priority && p.IsActive));
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        public List<User> Users { get; } = new();

        public Task<IReadOnlyList<User>> GetAllAsync(
            UserRole? role = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<User>>(Users.ToList());

        public Task<IReadOnlyList<User>> GetActiveByRolesAsync(
            IReadOnlyCollection<UserRole> roles,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<User> result = Users
                .Where(u => u.IsActive && roles.Contains(u.Role))
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.Email)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

        public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

        public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Any(u => u.NormalizedEmail == normalizedEmail));

        public Task<int> CountActiveByRoleAsync(UserRole role, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Count(u => u.Role == role && u.IsActive));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }
    }
}
