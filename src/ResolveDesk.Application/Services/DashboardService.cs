using ResolveDesk.Application.DTOs.Dashboard;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class DashboardService : IDashboardService
{
    private const int DefaultWindowDays = 30;
    private const double MaxRangeDays = 366.0;
    private const int MinAtRiskLimit = 1;
    private const int MaxAtRiskLimit = 50;
    private const double SlaTargetPercentage = 90.0;

    private static readonly TicketStatus[] AllStatuses =
        Enum.GetValues<TicketStatus>().OrderBy(static status => (int)status).ToArray();

    private static readonly TicketPriority[] AllPriorities =
        Enum.GetValues<TicketPriority>().OrderBy(static priority => (int)priority).ToArray();

    private readonly IDashboardQueryRepository _dashboardQueryRepository;
    private readonly TimeProvider _timeProvider;
    private readonly SlaMonitorOptions _slaMonitorOptions;

    public DashboardService(
        IDashboardQueryRepository dashboardQueryRepository,
        TimeProvider timeProvider,
        SlaMonitorOptions? slaMonitorOptions = null)
    {
        _dashboardQueryRepository = dashboardQueryRepository ?? throw new ArgumentNullException(nameof(dashboardQueryRepository));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _slaMonitorOptions = slaMonitorOptions ?? new SlaMonitorOptions();
    }

    public async Task<DashboardMetricsDto> GetMetricsAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        int atRiskLimit = 10,
        CancellationToken cancellationToken = default)
    {
        if (atRiskLimit < MinAtRiskLimit || atRiskLimit > MaxAtRiskLimit)
        {
            throw new BusinessRuleException(
                $"El parámetro atRiskLimit debe estar entre {MinAtRiskLimit} y {MaxAtRiskLimit}.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        DateTime resolvedFromUtc;
        DateTime resolvedToUtc;

        if (!fromUtc.HasValue && !toUtc.HasValue)
        {
            resolvedToUtc = nowUtc;
            resolvedFromUtc = nowUtc.AddDays(-DefaultWindowDays);
        }
        else if (!fromUtc.HasValue)
        {
            resolvedToUtc = NormalizeToUtc(toUtc!.Value);
            resolvedFromUtc = resolvedToUtc.AddDays(-DefaultWindowDays);
        }
        else if (!toUtc.HasValue)
        {
            resolvedFromUtc = NormalizeToUtc(fromUtc.Value);
            resolvedToUtc = nowUtc;
        }
        else
        {
            resolvedFromUtc = NormalizeToUtc(fromUtc.Value);
            resolvedToUtc = NormalizeToUtc(toUtc.Value);
        }

        if (resolvedFromUtc > resolvedToUtc)
        {
            throw new BusinessRuleException(
                "La fecha de inicio (fromUtc) no puede ser posterior a la fecha de fin (toUtc).");
        }

        var duration = resolvedToUtc - resolvedFromUtc;
        if (duration.TotalDays > MaxRangeDays)
        {
            throw new BusinessRuleException(
                $"El rango de fechas no puede superar los {(int)MaxRangeDays} días.");
        }

        var previousDuration = duration == TimeSpan.Zero ? TimeSpan.FromDays(1) : duration;
        var previousToUtc = resolvedFromUtc;
        var previousFromUtc = resolvedFromUtc - previousDuration;

        var warningThresholdPercent = (int)Math.Round(
            _slaMonitorOptions.WarningThresholdPercent,
            MidpointRounding.AwayFromZero);

        var snapshot = await _dashboardQueryRepository.GetMetricsSnapshotAsync(
            resolvedFromUtc,
            resolvedToUtc,
            previousFromUtc,
            previousToUtc,
            nowUtc,
            warningThresholdPercent,
            atRiskLimit,
            cancellationToken);

        var statusCounts = snapshot.TicketsByStatus
            .GroupBy(static item => item.Status)
            .ToDictionary(static group => group.Key, static group => group.Sum(static item => item.Count));

        IReadOnlyList<TicketStatusCountDto> ticketsByStatus = AllStatuses
            .Select(status => new TicketStatusCountDto(status, statusCounts.GetValueOrDefault(status, 0)))
            .ToList();

        var priorityCounts = snapshot.TicketsByPriority
            .GroupBy(static item => item.Priority)
            .ToDictionary(static group => group.Key, static group => group.Sum(static item => item.Count));

        IReadOnlyList<TicketPriorityCountDto> ticketsByPriority = AllPriorities
            .Select(priority => new TicketPriorityCountDto(priority, priorityCounts.GetValueOrDefault(priority, 0)))
            .ToList();

        var slaCompliancePercentage = snapshot.SlaEvaluatedTickets == 0
            ? 0.0
            : Math.Round(snapshot.SlaCompliantTickets * 100.0 / snapshot.SlaEvaluatedTickets, 1);

        var slaBreachedPercentage = snapshot.TotalTickets == 0
            ? 0.0
            : Math.Round(snapshot.SlaBreachedTickets * 100.0 / snapshot.TotalTickets, 1);

        double? averageFirstResponseMinutes = snapshot.AverageFirstResponseMinutes.HasValue
            ? Math.Round(snapshot.AverageFirstResponseMinutes.Value, 1)
            : null;

        double? averageResolutionHours = snapshot.AverageResolutionHours.HasValue
            ? Math.Round(snapshot.AverageResolutionHours.Value, 1)
            : null;

        double? previousPeriodAverageResolutionHours = snapshot.PreviousPeriodAverageResolutionHours.HasValue
            ? Math.Round(snapshot.PreviousPeriodAverageResolutionHours.Value, 1)
            : null;

        double? resolutionHoursDelta = averageResolutionHours.HasValue && previousPeriodAverageResolutionHours.HasValue
            ? Math.Round(averageResolutionHours.Value - previousPeriodAverageResolutionHours.Value, 1)
            : null;

        IReadOnlyList<CategoryDistributionDto> ticketsByCategory = snapshot.TicketsByCategory
            .Select(category => new CategoryDistributionDto(
                category.CategoryId,
                category.CategoryName,
                category.Count,
                snapshot.TotalTickets == 0
                    ? 0.0
                    : Math.Round(category.Count * 100.0 / snapshot.TotalTickets, 1)))
            .ToList();

        IReadOnlyList<SlaAtRiskTicketDto> slaAtRiskTickets = snapshot.SlaAtRiskTickets
            .Select(ticket => ticket with
            {
                RemainingMinutes = Math.Round(ticket.RemainingMinutes, 1),
                ConsumedPercentage = Math.Round(ticket.ConsumedPercentage, 1)
            })
            .ToList();

        return new DashboardMetricsDto(
            FromUtc: resolvedFromUtc,
            ToUtc: resolvedToUtc,
            PreviousPeriodFromUtc: previousFromUtc,
            PreviousPeriodToUtc: previousToUtc,
            GeneratedAtUtc: nowUtc,
            TotalTickets: snapshot.TotalTickets,
            TicketsByStatus: ticketsByStatus,
            TicketsByPriority: ticketsByPriority,
            SlaEvaluatedTickets: snapshot.SlaEvaluatedTickets,
            SlaCompliantTickets: snapshot.SlaCompliantTickets,
            SlaBreachedTickets: snapshot.SlaBreachedTickets,
            SlaCompliancePercentage: slaCompliancePercentage,
            SlaTargetPercentage: SlaTargetPercentage,
            SlaBreachedPercentage: slaBreachedPercentage,
            AverageFirstResponseMinutes: averageFirstResponseMinutes,
            AverageResolutionHours: averageResolutionHours,
            PreviousPeriodAverageResolutionHours: previousPeriodAverageResolutionHours,
            ResolutionHoursDelta: resolutionHoursDelta,
            ActiveTicketsTotal: snapshot.ActiveTicketsTotal,
            UnassignedActiveTicketsCount: snapshot.UnassignedActiveTicketsCount,
            WorkloadByAgent: snapshot.WorkloadByAgent,
            TicketsByCategory: ticketsByCategory,
            SlaAtRiskTotalCount: snapshot.SlaAtRiskTotalCount,
            SlaAtRiskTickets: slaAtRiskTickets);
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
