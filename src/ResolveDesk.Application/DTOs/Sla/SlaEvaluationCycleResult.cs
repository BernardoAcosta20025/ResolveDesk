namespace ResolveDesk.Application.DTOs.Sla;

public sealed record SlaEvaluationCycleResult(
    int EvaluatedCount,
    int WarningsTriggered,
    int BreachesTriggered,
    int ConcurrencyConflicts,
    int Errors);
