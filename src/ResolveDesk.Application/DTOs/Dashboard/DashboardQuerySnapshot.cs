namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record DashboardQuerySnapshot(
    int TotalTickets,
    int SlaEvaluatedTickets,
    int SlaCompliantTickets,
    int SlaBreachedTickets,
    double? AverageFirstResponseMinutes,
    double? AverageResolutionHours,
    double? PreviousPeriodAverageResolutionHours,
    int ActiveTicketsTotal,
    int UnassignedActiveTicketsCount,
    IReadOnlyList<TicketStatusCountDto> TicketsByStatus,
    IReadOnlyList<TicketPriorityCountDto> TicketsByPriority,
    IReadOnlyList<AgentWorkloadDto> WorkloadByAgent,
    IReadOnlyList<CategoryDistributionDto> TicketsByCategory,
    int SlaAtRiskTotalCount,
    IReadOnlyList<SlaAtRiskTicketDto> SlaAtRiskTickets);
