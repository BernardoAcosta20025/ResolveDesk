using ResolveDesk.Application.DTOs.Sla;

namespace ResolveDesk.Application.Interfaces;

public interface ISlaMonitorService
{
    Task<SlaEvaluationCycleResult> EvaluateActiveTicketsAsync(CancellationToken cancellationToken = default);
}
