using ResolveDesk.Application.DTOs.Dashboard;

namespace ResolveDesk.Application.Interfaces;

public interface IDashboardQueryRepository
{
    Task<DashboardQuerySnapshot> GetMetricsSnapshotAsync(
        DateTime fromUtc,
        DateTime toUtc,
        DateTime previousFromUtc,
        DateTime previousToUtc,
        DateTime nowUtc,
        int warningThresholdPercent,
        int atRiskLimit,
        CancellationToken cancellationToken = default);
}
