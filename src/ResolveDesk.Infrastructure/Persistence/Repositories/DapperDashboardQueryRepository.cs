using Dapper;
using ResolveDesk.Application.DTOs.Dashboard;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Persistence.Repositories;

public sealed class DapperDashboardQueryRepository : IDashboardQueryRepository
{
    private const string MetricsSql = """
        -- 1. Agregados escalares del periodo actual
        SELECT
            COUNT(*)::int AS "TotalTickets",
            COUNT(*) FILTER (WHERE "SlaDueAtUtc" IS NOT NULL)::int AS "SlaEvaluatedTickets",
            COUNT(*) FILTER (
                WHERE "SlaDueAtUtc" IS NOT NULL
                  AND NOT (
                      "IsSlaBreached" = TRUE
                      OR ("Status" IN (1, 2, 3, 4) AND COALESCE("SlaPausedAtUtc", @NowUtc) > "SlaDueAtUtc")
                  )
            )::int AS "SlaCompliantTickets",
            COUNT(*) FILTER (
                WHERE "SlaDueAtUtc" IS NOT NULL
                  AND (
                      "IsSlaBreached" = TRUE
                      OR ("Status" IN (1, 2, 3, 4) AND COALESCE("SlaPausedAtUtc", @NowUtc) > "SlaDueAtUtc")
                  )
            )::int AS "SlaBreachedTickets",
            AVG(
                GREATEST(0.0, EXTRACT(EPOCH FROM ("FirstResponseAtUtc" - "CreatedAtUtc")) / 60.0)
            ) FILTER (WHERE "FirstResponseAtUtc" IS NOT NULL)::double precision AS "AverageFirstResponseMinutes",
            AVG(
                GREATEST(0.0, EXTRACT(EPOCH FROM ("ResolvedAtUtc" - "CreatedAtUtc")) - "SlaAccumulatedPausedSeconds") / 3600.0
            ) FILTER (WHERE "ResolvedAtUtc" IS NOT NULL)::double precision AS "AverageResolutionHours"
        FROM tickets
        WHERE "CreatedAtUtc" >= @FromUtc
          AND "CreatedAtUtc" <= @ToUtc;

        -- 2. MTTR neto del periodo anterior equivalente (rango semiabierto)
        SELECT
            AVG(
                GREATEST(0.0, EXTRACT(EPOCH FROM ("ResolvedAtUtc" - "CreatedAtUtc")) - "SlaAccumulatedPausedSeconds") / 3600.0
            )::double precision AS "PreviousPeriodAverageResolutionHours"
        FROM tickets
        WHERE "CreatedAtUtc" >= @PreviousFromUtc
          AND "CreatedAtUtc" < @PreviousToUtc
          AND "ResolvedAtUtc" IS NOT NULL;

        -- 3. Conteo global de tickets activos y sin asignar
        SELECT
            COUNT(*)::int AS "ActiveTicketsTotal",
            COUNT(*) FILTER (WHERE "AssignedAgentId" IS NULL)::int AS "UnassignedActiveTicketsCount"
        FROM tickets
        WHERE "Status" IN (1, 2, 3, 4);

        -- 4. Distribución por estado en el periodo
        SELECT
            "Status" AS "Status",
            COUNT(*)::int AS "Count"
        FROM tickets
        WHERE "CreatedAtUtc" >= @FromUtc
          AND "CreatedAtUtc" <= @ToUtc
        GROUP BY "Status"
        ORDER BY "Status";

        -- 5. Distribución por prioridad en el periodo
        SELECT
            "Priority" AS "Priority",
            COUNT(*)::int AS "Count"
        FROM tickets
        WHERE "CreatedAtUtc" >= @FromUtc
          AND "CreatedAtUtc" <= @ToUtc
        GROUP BY "Priority"
        ORDER BY "Priority";

        -- 6. Carga de tickets activos y resueltos en el periodo por agente
        SELECT
            u."Id" AS "AgentId",
            u."FullName" AS "AgentName",
            COUNT(t."Id") FILTER (WHERE t."Status" IN (1, 2, 3, 4))::int AS "ActiveTicketCount",
            COUNT(t."Id") FILTER (
                WHERE t."ResolvedAtUtc" IS NOT NULL
                  AND t."ResolvedAtUtc" >= @FromUtc
                  AND t."ResolvedAtUtc" <= @ToUtc
            )::int AS "ResolvedInPeriodCount"
        FROM users u
        LEFT JOIN tickets t ON t."AssignedAgentId" = u."Id"
        WHERE (u."Role" IN (2, 3) AND u."IsActive" = TRUE)
           OR t."Status" IN (1, 2, 3, 4)
           OR (t."ResolvedAtUtc" IS NOT NULL AND t."ResolvedAtUtc" >= @FromUtc AND t."ResolvedAtUtc" <= @ToUtc)
        GROUP BY u."Id", u."FullName", u."Role", u."IsActive"
        HAVING COUNT(t."Id") FILTER (WHERE t."Status" IN (1, 2, 3, 4)) > 0
            OR COUNT(t."Id") FILTER (
                   WHERE t."ResolvedAtUtc" IS NOT NULL
                     AND t."ResolvedAtUtc" >= @FromUtc
                     AND t."ResolvedAtUtc" <= @ToUtc
               ) > 0
            OR (u."Role" = 2 AND u."IsActive" = TRUE)
        ORDER BY "ActiveTicketCount" DESC, "ResolvedInPeriodCount" DESC, u."FullName" ASC;

        -- 7. Distribución por categoría en el periodo
        SELECT
            c."Id" AS "CategoryId",
            c."Name" AS "CategoryName",
            COUNT(*)::int AS "Count"
        FROM tickets t
        INNER JOIN categories c ON c."Id" = t."CategoryId"
        WHERE t."CreatedAtUtc" >= @FromUtc
          AND t."CreatedAtUtc" <= @ToUtc
        GROUP BY c."Id", c."Name"
        ORDER BY "Count" DESC, c."Name" ASC;

        -- 8. Total de tickets en ventana crítica / vencidos de SLA
        WITH sla_candidates AS (
            SELECT
                t."IsSlaBreached",
                t."SlaDueAtUtc",
                t."SlaWarningSentAtUtc",
                CASE
                    WHEN (EXTRACT(EPOCH FROM (t."SlaDueAtUtc" - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds") <= 0.0
                        THEN 100.0
                    ELSE (
                        GREATEST(0.0, EXTRACT(EPOCH FROM (@NowUtc - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds")
                        / (EXTRACT(EPOCH FROM (t."SlaDueAtUtc" - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds")
                    ) * 100.0
                END AS "ConsumedPercentage"
            FROM tickets t
            WHERE t."Status" IN (1, 2, 3)
              AND t."SlaPausedAtUtc" IS NULL
              AND t."SlaDueAtUtc" IS NOT NULL
        )
        SELECT COUNT(*)::int
        FROM sla_candidates
        WHERE "IsSlaBreached" = TRUE
           OR "SlaDueAtUtc" <= @NowUtc
           OR "SlaWarningSentAtUtc" IS NOT NULL
           OR "ConsumedPercentage" >= @WarningThresholdPercent;

        -- 9. Top tickets próximos a vencer o vencidos de SLA
        WITH sla_candidates AS (
            SELECT
                t."Id" AS "TicketId",
                t."Folio" AS "Folio",
                t."Title" AS "Title",
                t."Priority" AS "Priority",
                t."Status" AS "Status",
                t."AssignedAgentId" AS "AssignedAgentId",
                t."SlaDueAtUtc" AS "SlaDueAtUtc",
                t."SlaWarningSentAtUtc" AS "SlaWarningSentAtUtc",
                t."IsSlaBreached" AS "IsSlaBreached",
                (EXTRACT(EPOCH FROM (t."SlaDueAtUtc" - @NowUtc)) / 60.0)::double precision AS "RemainingMinutes",
                (
                    CASE
                        WHEN (EXTRACT(EPOCH FROM (t."SlaDueAtUtc" - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds") <= 0.0
                            THEN 100.0
                        ELSE (
                            GREATEST(0.0, EXTRACT(EPOCH FROM (@NowUtc - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds")
                            / (EXTRACT(EPOCH FROM (t."SlaDueAtUtc" - t."CreatedAtUtc")) - t."SlaAccumulatedPausedSeconds")
                        ) * 100.0
                    END
                )::double precision AS "ConsumedPercentage",
                (t."IsSlaBreached" = TRUE OR t."SlaDueAtUtc" <= @NowUtc) AS "IsBreached"
            FROM tickets t
            WHERE t."Status" IN (1, 2, 3)
              AND t."SlaPausedAtUtc" IS NULL
              AND t."SlaDueAtUtc" IS NOT NULL
        )
        SELECT
            sc."TicketId",
            sc."Folio",
            sc."Title",
            sc."Priority",
            sc."Status",
            sc."AssignedAgentId",
            u."FullName" AS "AssignedAgentName",
            sc."SlaDueAtUtc",
            sc."RemainingMinutes",
            sc."ConsumedPercentage",
            sc."IsBreached"
        FROM sla_candidates sc
        LEFT JOIN users u ON u."Id" = sc."AssignedAgentId"
        WHERE sc."IsBreached" = TRUE
           OR sc."SlaWarningSentAtUtc" IS NOT NULL
           OR sc."ConsumedPercentage" >= @WarningThresholdPercent
        ORDER BY sc."SlaDueAtUtc" ASC
        LIMIT @AtRiskLimit;
        """;

    private readonly IPostgresConnectionFactory _connectionFactory;

    public DapperDashboardQueryRepository(IPostgresConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<DashboardQuerySnapshot> GetMetricsSnapshotAsync(
        DateTime fromUtc,
        DateTime toUtc,
        DateTime previousFromUtc,
        DateTime previousToUtc,
        DateTime nowUtc,
        int warningThresholdPercent,
        int atRiskLimit,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);

        var parameters = new
        {
            FromUtc = fromUtc,
            ToUtc = toUtc,
            PreviousFromUtc = previousFromUtc,
            PreviousToUtc = previousToUtc,
            NowUtc = nowUtc,
            WarningThresholdPercent = (double)warningThresholdPercent,
            AtRiskLimit = atRiskLimit
        };

        var command = new CommandDefinition(
            MetricsSql,
            parameters,
            cancellationToken: cancellationToken);

        await using var multi = await connection.QueryMultipleAsync(command);

        var periodSummary = await multi.ReadSingleAsync<PeriodSummaryRow>();
        var previousResolutionHours = await multi.ReadSingleOrDefaultAsync<double?>();
        var activeSummary = await multi.ReadSingleAsync<ActiveSummaryRow>();
        var statusRows = (await multi.ReadAsync<StatusCountRow>()).ToList();
        var priorityRows = (await multi.ReadAsync<PriorityCountRow>()).ToList();
        var agentRows = (await multi.ReadAsync<AgentWorkloadRow>()).ToList();
        var categoryRows = (await multi.ReadAsync<CategoryCountRow>()).ToList();
        var slaAtRiskTotalCount = await multi.ReadSingleAsync<int>();
        var atRiskRows = (await multi.ReadAsync<SlaAtRiskRow>()).ToList();

        return new DashboardQuerySnapshot(
            TotalTickets: periodSummary.TotalTickets,
            SlaEvaluatedTickets: periodSummary.SlaEvaluatedTickets,
            SlaCompliantTickets: periodSummary.SlaCompliantTickets,
            SlaBreachedTickets: periodSummary.SlaBreachedTickets,
            AverageFirstResponseMinutes: periodSummary.AverageFirstResponseMinutes,
            AverageResolutionHours: periodSummary.AverageResolutionHours,
            PreviousPeriodAverageResolutionHours: previousResolutionHours,
            ActiveTicketsTotal: activeSummary.ActiveTicketsTotal,
            UnassignedActiveTicketsCount: activeSummary.UnassignedActiveTicketsCount,
            TicketsByStatus: statusRows
                .Select(static r => new TicketStatusCountDto((TicketStatus)r.Status, r.Count))
                .ToList(),
            TicketsByPriority: priorityRows
                .Select(static r => new TicketPriorityCountDto((TicketPriority)r.Priority, r.Count))
                .ToList(),
            WorkloadByAgent: agentRows
                .Select(static r => new AgentWorkloadDto(
                    r.AgentId,
                    r.AgentName,
                    r.ActiveTicketCount,
                    r.ResolvedInPeriodCount))
                .ToList(),
            TicketsByCategory: categoryRows
                .Select(static r => new CategoryDistributionDto(
                    r.CategoryId,
                    r.CategoryName,
                    r.Count,
                    0.0))
                .ToList(),
            SlaAtRiskTotalCount: slaAtRiskTotalCount,
            SlaAtRiskTickets: atRiskRows
                .Select(static r => new SlaAtRiskTicketDto(
                    r.TicketId,
                    r.Folio,
                    r.Title,
                    (TicketPriority)r.Priority,
                    (TicketStatus)r.Status,
                    r.AssignedAgentId,
                    r.AssignedAgentName,
                    r.SlaDueAtUtc,
                    r.RemainingMinutes,
                    r.ConsumedPercentage,
                    r.IsBreached))
                .ToList());
    }

    private sealed class PeriodSummaryRow
    {
        public int TotalTickets { get; init; }
        public int SlaEvaluatedTickets { get; init; }
        public int SlaCompliantTickets { get; init; }
        public int SlaBreachedTickets { get; init; }
        public double? AverageFirstResponseMinutes { get; init; }
        public double? AverageResolutionHours { get; init; }
    }

    private sealed class ActiveSummaryRow
    {
        public int ActiveTicketsTotal { get; init; }
        public int UnassignedActiveTicketsCount { get; init; }
    }

    private sealed class StatusCountRow
    {
        public int Status { get; init; }
        public int Count { get; init; }
    }

    private sealed class PriorityCountRow
    {
        public int Priority { get; init; }
        public int Count { get; init; }
    }

    private sealed class AgentWorkloadRow
    {
        public Guid AgentId { get; init; }
        public string AgentName { get; init; } = string.Empty;
        public int ActiveTicketCount { get; init; }
        public int ResolvedInPeriodCount { get; init; }
    }

    private sealed class CategoryCountRow
    {
        public int CategoryId { get; init; }
        public string CategoryName { get; init; } = string.Empty;
        public int Count { get; init; }
    }

    private sealed class SlaAtRiskRow
    {
        public Guid TicketId { get; init; }
        public string Folio { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public int Priority { get; init; }
        public int Status { get; init; }
        public Guid? AssignedAgentId { get; init; }
        public string? AssignedAgentName { get; init; }
        public DateTime SlaDueAtUtc { get; init; }
        public double RemainingMinutes { get; init; }
        public double ConsumedPercentage { get; init; }
        public bool IsBreached { get; init; }
    }
}
