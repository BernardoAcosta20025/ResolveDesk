using ResolveDesk.Application.DTOs.Dashboard;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class DashboardServiceTests
{
    private static readonly DateTime FixedNowUtc = new(2026, 12, 28, 18, 0, 0, DateTimeKind.Utc);

    private readonly FakeDashboardQueryRepository _repository = new();
    private readonly FixedTimeProvider _timeProvider = new(new DateTimeOffset(FixedNowUtc));
    private readonly DashboardService _sut;

    public DashboardServiceTests()
    {
        _sut = new DashboardService(_repository, _timeProvider);
    }

    [Fact]
    public async Task GetMetricsAsync_WithNullDates_UsesDefault30DayWindowAndEquivalentPreviousPeriod()
    {
        var result = await _sut.GetMetricsAsync(fromUtc: null, toUtc: null);

        var expectedFrom = FixedNowUtc.AddDays(-30);
        var expectedPrevFrom = expectedFrom.AddDays(-30);

        Assert.Equal(expectedFrom, result.FromUtc);
        Assert.Equal(FixedNowUtc, result.ToUtc);
        Assert.Equal(expectedPrevFrom, result.PreviousPeriodFromUtc);
        Assert.Equal(expectedFrom, result.PreviousPeriodToUtc);
        Assert.Equal(FixedNowUtc, result.GeneratedAtUtc);

        Assert.Equal(1, _repository.CallCount);
        Assert.Equal(expectedFrom, _repository.LastFromUtc);
        Assert.Equal(FixedNowUtc, _repository.LastToUtc);
        Assert.Equal(expectedPrevFrom, _repository.LastPreviousFromUtc);
        Assert.Equal(expectedFrom, _repository.LastPreviousToUtc);
        Assert.Equal(FixedNowUtc, _repository.LastNowUtc);
        Assert.Equal(80, _repository.LastWarningThresholdPercent);
        Assert.Equal(10, _repository.LastAtRiskLimit);
    }

    [Fact]
    public async Task GetMetricsAsync_WithOnlyToUtcOrOnlyFromUtc_AppliesExpectedDefaults()
    {
        var customTo = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        var onlyTo = await _sut.GetMetricsAsync(fromUtc: null, toUtc: customTo);

        Assert.Equal(customTo.AddDays(-30), onlyTo.FromUtc);
        Assert.Equal(customTo, onlyTo.ToUtc);

        var customFrom = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
        var onlyFrom = await _sut.GetMetricsAsync(fromUtc: customFrom, toUtc: null);

        Assert.Equal(customFrom, onlyFrom.FromUtc);
        Assert.Equal(FixedNowUtc, onlyFrom.ToUtc);
    }

    [Fact]
    public async Task GetMetricsAsync_WithEqualFromAndToUtc_UsesOneDayPreviousPeriod()
    {
        var point = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

        var result = await _sut.GetMetricsAsync(point, point);

        Assert.Equal(point, result.FromUtc);
        Assert.Equal(point, result.ToUtc);
        Assert.Equal(point.AddDays(-1), result.PreviousPeriodFromUtc);
        Assert.Equal(point, result.PreviousPeriodToUtc);
    }

    [Fact]
    public async Task GetMetricsAsync_NormalizesLocalAndUnspecifiedDatesToUtc()
    {
        var localFrom = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Local);
        var unspecifiedTo = new DateTime(2026, 12, 25, 23, 59, 0, DateTimeKind.Unspecified);

        var result = await _sut.GetMetricsAsync(localFrom, unspecifiedTo);

        Assert.Equal(DateTimeKind.Utc, result.FromUtc.Kind);
        Assert.Equal(localFrom.ToUniversalTime(), result.FromUtc);
        Assert.Equal(DateTimeKind.Utc, result.ToUtc.Kind);
        Assert.Equal(DateTime.SpecifyKind(unspecifiedTo, DateTimeKind.Utc), result.ToUtc);
        Assert.Equal(DateTimeKind.Utc, _repository.LastFromUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, _repository.LastToUtc!.Value.Kind);
    }

    [Fact]
    public async Task GetMetricsAsync_WhenFromUtcAfterToUtc_ThrowsBusinessRuleException()
    {
        var from = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.GetMetricsAsync(from, to));
        Assert.Equal(0, _repository.CallCount);
    }

    [Fact]
    public async Task GetMetricsAsync_WhenRangeExceeds366Days_ThrowsBusinessRuleException()
    {
        var from = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddDays(366).AddSeconds(1);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.GetMetricsAsync(from, to));
        Assert.Equal(0, _repository.CallCount);

        var exactMax = await _sut.GetMetricsAsync(from, from.AddDays(366));
        Assert.Equal(from, exactMax.FromUtc);
        Assert.Equal(1, _repository.CallCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(51)]
    [InlineData(100)]
    public async Task GetMetricsAsync_WhenAtRiskLimitOutOfRange_ThrowsBusinessRuleException(int invalidLimit)
    {
        await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.GetMetricsAsync(null, null, atRiskLimit: invalidLimit));

        Assert.Equal(0, _repository.CallCount);
    }

    [Fact]
    public async Task GetMetricsAsync_WhenPeriodHasNoTickets_FillsAll6StatusesAnd4PrioritiesWithZero()
    {
        _repository.NextSnapshot = CreateEmptySnapshot();

        var result = await _sut.GetMetricsAsync(null, null);

        Assert.Equal(0, result.TotalTickets);
        Assert.Equal(0.0, result.SlaCompliancePercentage);
        Assert.Equal(90.0, result.SlaTargetPercentage);
        Assert.Equal(0.0, result.SlaBreachedPercentage);
        Assert.Null(result.AverageFirstResponseMinutes);
        Assert.Null(result.AverageResolutionHours);
        Assert.Null(result.PreviousPeriodAverageResolutionHours);
        Assert.Null(result.ResolutionHoursDelta);

        Assert.Equal(
            [
                TicketStatus.Nuevo,
                TicketStatus.Asignado,
                TicketStatus.EnProgreso,
                TicketStatus.EnEsperaCliente,
                TicketStatus.Resuelto,
                TicketStatus.Cerrado
            ],
            result.TicketsByStatus.Select(s => s.Status).ToArray());
        Assert.All(result.TicketsByStatus, item => Assert.Equal(0, item.Count));

        Assert.Equal(
            [
                TicketPriority.Baja,
                TicketPriority.Media,
                TicketPriority.Alta,
                TicketPriority.Critica
            ],
            result.TicketsByPriority.Select(p => p.Priority).ToArray());
        Assert.All(result.TicketsByPriority, item => Assert.Equal(0, item.Count));
    }

    [Fact]
    public async Task GetMetricsAsync_ComputesSlaPercentagesCategoryRoundingAndNegativeMttrDelta()
    {
        var agentId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();

        _repository.NextSnapshot = new DashboardQuerySnapshot(
            TotalTickets: 184,
            SlaEvaluatedTickets: 171,
            SlaCompliantTickets: 157,
            SlaBreachedTickets: 15,
            AverageFirstResponseMinutes: 24.56,
            AverageResolutionHours: 3.44,
            PreviousPeriodAverageResolutionHours: 4.04,
            ActiveTicketsTotal: 89,
            UnassignedActiveTicketsCount: 12,
            TicketsByStatus:
            [
                new TicketStatusCountDto(TicketStatus.EnProgreso, 42),
                new TicketStatusCountDto(TicketStatus.Resuelto, 61)
            ],
            TicketsByPriority:
            [
                new TicketPriorityCountDto(TicketPriority.Alta, 50),
                new TicketPriorityCountDto(TicketPriority.Critica, 20)
            ],
            WorkloadByAgent:
            [
                new AgentWorkloadDto(agentId, "Laura Gómez", 28, 35)
            ],
            TicketsByCategory:
            [
                new CategoryDistributionDto(1, "Soporte Técnico", 78, 0.0),
                new CategoryDistributionDto(2, "Accesos y Cuentas", 52, 0.0),
                new CategoryDistributionDto(3, "Facturación y Licencias", 34, 0.0),
                new CategoryDistributionDto(4, "General", 20, 0.0)
            ],
            SlaAtRiskTotalCount: 4,
            SlaAtRiskTickets:
            [
                new SlaAtRiskTicketDto(
                    ticketId,
                    "TCK-2026-0044",
                    "Falla crítica",
                    TicketPriority.Critica,
                    TicketStatus.EnProgreso,
                    agentId,
                    "Laura Gómez",
                    FixedNowUtc.AddMinutes(24),
                    24.46,
                    85.67,
                    false)
            ]);

        var result = await _sut.GetMetricsAsync(null, null, atRiskLimit: 15);

        Assert.Equal(90.0, result.SlaTargetPercentage);
        Assert.Equal(91.8, result.SlaCompliancePercentage);
        Assert.Equal(8.2, result.SlaBreachedPercentage);
        Assert.Equal(24.6, result.AverageFirstResponseMinutes);
        Assert.Equal(3.4, result.AverageResolutionHours);
        Assert.Equal(4.0, result.PreviousPeriodAverageResolutionHours);
        Assert.Equal(-0.6, result.ResolutionHoursDelta);

        Assert.Equal(6, result.TicketsByStatus.Count);
        Assert.Equal(0, result.TicketsByStatus.Single(s => s.Status == TicketStatus.Nuevo).Count);
        Assert.Equal(42, result.TicketsByStatus.Single(s => s.Status == TicketStatus.EnProgreso).Count);
        Assert.Equal(61, result.TicketsByStatus.Single(s => s.Status == TicketStatus.Resuelto).Count);

        Assert.Equal(4, result.TicketsByPriority.Count);
        Assert.Equal(0, result.TicketsByPriority.Single(p => p.Priority == TicketPriority.Baja).Count);
        Assert.Equal(50, result.TicketsByPriority.Single(p => p.Priority == TicketPriority.Alta).Count);

        Assert.Equal(42.4, result.TicketsByCategory[0].Percentage);
        Assert.Equal(28.3, result.TicketsByCategory[1].Percentage);
        Assert.Equal(18.5, result.TicketsByCategory[2].Percentage);
        Assert.Equal(10.9, result.TicketsByCategory[3].Percentage);

        var atRisk = Assert.Single(result.SlaAtRiskTickets);
        Assert.Equal(24.5, atRisk.RemainingMinutes);
        Assert.Equal(85.7, atRisk.ConsumedPercentage);
        Assert.Equal(15, _repository.LastAtRiskLimit);
    }

    [Fact]
    public async Task GetMetricsAsync_ComputesPositiveAndNullMttrDeltaAndCustomWarningThreshold()
    {
        var customSut = new DashboardService(
            _repository,
            _timeProvider,
            new SlaMonitorOptions { WarningThresholdPercent = 75.0 });

        _repository.NextSnapshot = CreateEmptySnapshot() with
        {
            TotalTickets = 3,
            AverageResolutionHours = 5.26,
            PreviousPeriodAverageResolutionHours = 4.12,
            TicketsByCategory =
            [
                new CategoryDistributionDto(1, "A", 1, 0.0),
                new CategoryDistributionDto(2, "B", 2, 0.0)
            ]
        };

        var positiveDelta = await customSut.GetMetricsAsync(null, null);

        Assert.Equal(75, _repository.LastWarningThresholdPercent);
        Assert.Equal(5.3, positiveDelta.AverageResolutionHours);
        Assert.Equal(4.1, positiveDelta.PreviousPeriodAverageResolutionHours);
        Assert.Equal(1.2, positiveDelta.ResolutionHoursDelta);
        Assert.Equal(33.3, positiveDelta.TicketsByCategory[0].Percentage);
        Assert.Equal(66.7, positiveDelta.TicketsByCategory[1].Percentage);

        _repository.NextSnapshot = CreateEmptySnapshot() with
        {
            AverageResolutionHours = 2.5,
            PreviousPeriodAverageResolutionHours = null
        };

        var nullDeltaWhenPrevMissing = await customSut.GetMetricsAsync(null, null);
        Assert.Equal(2.5, nullDeltaWhenPrevMissing.AverageResolutionHours);
        Assert.Null(nullDeltaWhenPrevMissing.PreviousPeriodAverageResolutionHours);
        Assert.Null(nullDeltaWhenPrevMissing.ResolutionHoursDelta);

        _repository.NextSnapshot = CreateEmptySnapshot() with
        {
            AverageResolutionHours = null,
            PreviousPeriodAverageResolutionHours = 3.2
        };

        var nullDeltaWhenCurrentMissing = await customSut.GetMetricsAsync(null, null);
        Assert.Null(nullDeltaWhenCurrentMissing.AverageResolutionHours);
        Assert.Equal(3.2, nullDeltaWhenCurrentMissing.PreviousPeriodAverageResolutionHours);
        Assert.Null(nullDeltaWhenCurrentMissing.ResolutionHoursDelta);
    }

    private static DashboardQuerySnapshot CreateEmptySnapshot() =>
        new(
            TotalTickets: 0,
            SlaEvaluatedTickets: 0,
            SlaCompliantTickets: 0,
            SlaBreachedTickets: 0,
            AverageFirstResponseMinutes: null,
            AverageResolutionHours: null,
            PreviousPeriodAverageResolutionHours: null,
            ActiveTicketsTotal: 0,
            UnassignedActiveTicketsCount: 0,
            TicketsByStatus: [],
            TicketsByPriority: [],
            WorkloadByAgent: [],
            TicketsByCategory: [],
            SlaAtRiskTotalCount: 0,
            SlaAtRiskTickets: []);

    private sealed class FakeDashboardQueryRepository : IDashboardQueryRepository
    {
        public DashboardQuerySnapshot NextSnapshot { get; set; } = CreateEmptySnapshot();

        public int CallCount { get; private set; }
        public DateTime? LastFromUtc { get; private set; }
        public DateTime? LastToUtc { get; private set; }
        public DateTime? LastPreviousFromUtc { get; private set; }
        public DateTime? LastPreviousToUtc { get; private set; }
        public DateTime? LastNowUtc { get; private set; }
        public int LastWarningThresholdPercent { get; private set; }
        public int LastAtRiskLimit { get; private set; }

        public Task<DashboardQuerySnapshot> GetMetricsSnapshotAsync(
            DateTime fromUtc,
            DateTime toUtc,
            DateTime previousFromUtc,
            DateTime previousToUtc,
            DateTime nowUtc,
            int warningThresholdPercent,
            int atRiskLimit,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastFromUtc = fromUtc;
            LastToUtc = toUtc;
            LastPreviousFromUtc = previousFromUtc;
            LastPreviousToUtc = previousToUtc;
            LastNowUtc = nowUtc;
            LastWarningThresholdPercent = warningThresholdPercent;
            LastAtRiskLimit = atRiskLimit;

            return Task.FromResult(NextSnapshot);
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
