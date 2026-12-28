namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record AgentWorkloadDto(
    Guid AgentId,
    string AgentName,
    int ActiveTicketCount,
    int ResolvedInPeriodCount);
