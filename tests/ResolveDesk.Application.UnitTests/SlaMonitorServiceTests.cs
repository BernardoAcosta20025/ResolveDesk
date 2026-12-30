using Microsoft.Extensions.Logging.Abstractions;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class SlaMonitorServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.Zero));
    private readonly InMemoryTicketRepository _ticketRepository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeSlaNotificationDispatcher _dispatcher = new();
    private readonly SlaMonitorOptions _options = new()
    {
        Enabled = true,
        IntervalSeconds = 60,
        WarningThresholdPercent = 80.0
    };
    private readonly SlaMonitorService _sut;

    public SlaMonitorServiceTests()
    {
        _sut = new SlaMonitorService(
            _ticketRepository,
            _unitOfWork,
            _dispatcher,
            _timeProvider,
            _options,
            NullLogger<SlaMonitorService>.Instance);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_TicketBelow80Percent_DoesNotSaveOrDispatch()
    {
        var ticket = SeedTicket("TCK-2026-0001", resolutionMinutes: 100);
        _timeProvider.Advance(TimeSpan.FromMinutes(79));

        var result = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(1, result.EvaluatedCount);
        Assert.Equal(0, result.WarningsTriggered);
        Assert.Equal(0, result.BreachesTriggered);
        Assert.Equal(0, result.ConcurrencyConflicts);
        Assert.Equal(0, result.Errors);

        Assert.Null(ticket.SlaWarningSentAtUtc);
        Assert.False(ticket.IsSlaBreached);
        Assert.Null(ticket.SlaBreachedAtUtc);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
        Assert.Empty(_dispatcher.Notifications);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_TicketAtOrAbove80Percent_PersistsWarningAndIsIdempotentOnSecondCycle()
    {
        var agentId = Guid.NewGuid();
        var ticket = SeedTicket("TCK-2026-0002", resolutionMinutes: 100, assignedAgentId: agentId);
        _timeProvider.Advance(TimeSpan.FromMinutes(80));
        var warningTime = _timeProvider.GetUtcNow().UtcDateTime;

        var firstCycle = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(1, firstCycle.EvaluatedCount);
        Assert.Equal(1, firstCycle.WarningsTriggered);
        Assert.Equal(0, firstCycle.BreachesTriggered);
        Assert.Equal(0, firstCycle.ConcurrencyConflicts);
        Assert.Equal(0, firstCycle.Errors);

        Assert.Equal(warningTime, ticket.SlaWarningSentAtUtc);
        Assert.False(ticket.IsSlaBreached);
        Assert.Null(ticket.SlaBreachedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var notification = Assert.Single(_dispatcher.Notifications);
        Assert.Equal(ticket.Id, notification.TicketId);
        Assert.Equal(ticket.Folio, notification.Folio);
        Assert.Equal(agentId, notification.AssignedAgentId);
        Assert.Equal(SlaAlertType.Warning80Percent, notification.AlertType);
        Assert.Equal(80.0, notification.ConsumedPercentage, precision: 4);
        Assert.Equal(warningTime, notification.OccurredAtUtc);

        // Segundo ciclo 5 minutos después (85 %): debe ser completamente idempotente
        _timeProvider.Advance(TimeSpan.FromMinutes(5));
        var secondCycle = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(1, secondCycle.EvaluatedCount);
        Assert.Equal(0, secondCycle.WarningsTriggered);
        Assert.Equal(0, secondCycle.BreachesTriggered);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
        Assert.Single(_dispatcher.Notifications);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_OverdueTicketWithoutPriorWarning_PrioritizesBreachedOnlyAndIsIdempotent()
    {
        var ticket = SeedTicket("TCK-2026-0003", resolutionMinutes: 60);
        _timeProvider.Advance(TimeSpan.FromMinutes(65));
        var breachTime = _timeProvider.GetUtcNow().UtcDateTime;

        var firstCycle = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(1, firstCycle.EvaluatedCount);
        Assert.Equal(0, firstCycle.WarningsTriggered);
        Assert.Equal(1, firstCycle.BreachesTriggered);
        Assert.Equal(0, firstCycle.ConcurrencyConflicts);
        Assert.Equal(0, firstCycle.Errors);

        Assert.True(ticket.IsSlaBreached);
        Assert.Equal(breachTime, ticket.SlaBreachedAtUtc);
        Assert.Null(ticket.SlaWarningSentAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var notification = Assert.Single(_dispatcher.Notifications);
        Assert.Equal(SlaAlertType.Breached, notification.AlertType);
        Assert.Equal(breachTime, notification.OccurredAtUtc);

        // Segundo ciclo tras vencimiento: no reescribe ni reenvía alertas
        _timeProvider.Advance(TimeSpan.FromMinutes(1));
        var secondCycle = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(0, secondCycle.WarningsTriggered);
        Assert.Equal(0, secondCycle.BreachesTriggered);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
        Assert.Single(_dispatcher.Notifications);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_PausedResolvedClosedOrWithoutSlaTickets_AreIgnored()
    {
        var paused = SeedTicket("TCK-2026-0010", resolutionMinutes: 60, status: TicketStatus.EnEsperaCliente);
        paused.SlaPausedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        SeedTicket("TCK-2026-0011", resolutionMinutes: 60, status: TicketStatus.Resuelto);
        SeedTicket("TCK-2026-0012", resolutionMinutes: 60, status: TicketStatus.Cerrado);
        SeedTicket("TCK-2026-0013", resolutionMinutes: null, status: TicketStatus.EnProgreso);

        _timeProvider.Advance(TimeSpan.FromHours(5));

        var result = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(0, result.EvaluatedCount);
        Assert.Equal(0, result.WarningsTriggered);
        Assert.Equal(0, result.BreachesTriggered);
        Assert.Equal(0, result.ConcurrencyConflicts);
        Assert.Equal(0, result.Errors);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
        Assert.Empty(_dispatcher.Notifications);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_OnConcurrencyConflict_CountsConflictSkipsDispatchAndContinuesBatch()
    {
        var firstTicket = SeedTicket("TCK-2026-0020", resolutionMinutes: 60);
        var secondTicket = SeedTicket("TCK-2026-0021", resolutionMinutes: 70);
        _timeProvider.Advance(TimeSpan.FromMinutes(80));

        // Primer SaveChangesAsync falla con ConflictException; el segundo tiene éxito
        _unitOfWork.FailOnSaveCalls.Add(1);

        var result = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(2, result.EvaluatedCount);
        Assert.Equal(0, result.WarningsTriggered);
        Assert.Equal(1, result.BreachesTriggered);
        Assert.Equal(1, result.ConcurrencyConflicts);
        Assert.Equal(0, result.Errors);

        var dispatched = Assert.Single(_dispatcher.Notifications);
        Assert.Equal(secondTicket.Id, dispatched.TicketId);
        Assert.DoesNotContain(_dispatcher.Notifications, n => n.TicketId == firstTicket.Id);
    }

    [Fact]
    public async Task EvaluateActiveTicketsAsync_WhenDispatcherThrows_CountsErrorAndContinuesEvaluatingRemainingTickets()
    {
        var firstTicket = SeedTicket("TCK-2026-0030", resolutionMinutes: 100);
        var secondTicket = SeedTicket("TCK-2026-0031", resolutionMinutes: 100);
        _timeProvider.Advance(TimeSpan.FromMinutes(85));

        _dispatcher.ThrowForTicketIds.Add(firstTicket.Id);

        var result = await _sut.EvaluateActiveTicketsAsync();

        Assert.Equal(2, result.EvaluatedCount);
        Assert.Equal(2, result.WarningsTriggered);
        Assert.Equal(0, result.BreachesTriggered);
        Assert.Equal(0, result.ConcurrencyConflicts);
        Assert.Equal(1, result.Errors);

        Assert.NotNull(firstTicket.SlaWarningSentAtUtc);
        Assert.NotNull(secondTicket.SlaWarningSentAtUtc);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);

        var successfulNotification = Assert.Single(_dispatcher.Notifications);
        Assert.Equal(secondTicket.Id, successfulNotification.TicketId);
    }

    private Ticket SeedTicket(
        string folio,
        int? resolutionMinutes,
        TicketStatus status = TicketStatus.EnProgreso,
        Guid? assignedAgentId = null)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Folio = folio,
            Title = $"Ticket {folio}",
            Description = "Descripción de monitoreo SLA",
            Status = status,
            Priority = TicketPriority.Alta,
            CategoryId = 1,
            RequesterId = Guid.NewGuid(),
            AssignedAgentId = assignedAgentId,
            CreatedAtUtc = now,
            SlaDueAtUtc = resolutionMinutes.HasValue ? now.AddMinutes(resolutionMinutes.Value) : null,
            IsSlaBreached = false
        };

        _ticketRepository.Tickets.Add(ticket);
        return ticket;
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset initialUtcNow) => _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }
        public HashSet<int> FailOnSaveCalls { get; } = [];

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            if (FailOnSaveCalls.Contains(SaveChangesCallCount))
            {
                throw new ConflictException("Conflicto de concurrencia simulado en SaveChangesAsync.");
            }

            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }

    private sealed class FakeSlaNotificationDispatcher : ISlaNotificationDispatcher
    {
        public List<SlaAlertNotification> Notifications { get; } = [];
        public HashSet<Guid> ThrowForTicketIds { get; } = [];

        public Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default)
        {
            if (ThrowForTicketIds.Contains(notification.TicketId))
            {
                throw new InvalidOperationException("Fallo simulado en el despachador de alertas SLA.");
            }

            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryTicketRepository : ITicketRepository
    {
        public List<Ticket> Tickets { get; } = [];

        public Task AddAsync(Ticket ticket, CancellationToken cancellationToken = default)
        {
            Tickets.Add(ticket);
            return Task.CompletedTask;
        }

        public Task<Ticket?> GetByIdAsync(
            Guid id,
            bool includeDetails = false,
            bool asNoTracking = false,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Tickets.FirstOrDefault(t => t.Id == id));

        public Task<Ticket?> GetByFolioAsync(
            string folio,
            bool includeDetails = true,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Tickets.FirstOrDefault(t => t.Folio == folio));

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
            CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<Ticket>, int)>(([], 0));

        public Task<IReadOnlyList<TicketHistory>> GetHistoryAsync(
            Guid ticketId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TicketHistory>>([]);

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

        public void AddHistoryEntries(IEnumerable<TicketHistory> entries) { }

        public void SetOriginalRowVersion(Ticket ticket, uint expectedRowVersion) { }
    }
}
