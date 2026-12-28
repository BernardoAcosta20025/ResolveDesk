using ResolveDesk.Application.DTOs.Dashboard;

namespace ResolveDesk.Application.Interfaces;

public interface IDashboardService
{
    Task<DashboardMetricsDto> GetMetricsAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        int atRiskLimit = 10,
        CancellationToken cancellationToken = default);
}
