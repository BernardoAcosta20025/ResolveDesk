using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Services;

public static class SlaCalculator
{
    public const double DefaultWarningThresholdPercent = 80.0;

    public static long CalculatePausedSeconds(DateTime pausedAtUtc, DateTime resumedAtUtc)
    {
        var duration = resumedAtUtc - pausedAtUtc;
        if (duration <= TimeSpan.Zero)
        {
            return 0L;
        }

        return (long)Math.Round(duration.TotalSeconds, MidpointRounding.AwayFromZero);
    }

    public static double CalculateConsumedPercentage(Ticket ticket, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (!ticket.SlaDueAtUtc.HasValue)
        {
            return 0.0;
        }

        var effectiveNow = ticket.SlaPausedAtUtc ?? utcNow;
        var totalEffectiveSeconds = (ticket.SlaDueAtUtc.Value - ticket.CreatedAtUtc).TotalSeconds
            - ticket.SlaAccumulatedPausedSeconds;

        if (totalEffectiveSeconds <= 0.0)
        {
            return 100.0;
        }

        var activeElapsedSeconds = Math.Max(
            0.0,
            (effectiveNow - ticket.CreatedAtUtc).TotalSeconds - ticket.SlaAccumulatedPausedSeconds);

        return (activeElapsedSeconds / totalEffectiveSeconds) * 100.0;
    }

    public static SlaStatus EvaluateStatus(
        Ticket ticket,
        DateTime utcNow,
        double warningThresholdPercent = DefaultWarningThresholdPercent)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (!ticket.SlaDueAtUtc.HasValue)
        {
            return SlaStatus.None;
        }

        if (ticket.Status is TicketStatus.Resuelto or TicketStatus.Cerrado)
        {
            return ticket.IsSlaBreached ? SlaStatus.Breached : SlaStatus.Completed;
        }

        var effectiveNow = ticket.SlaPausedAtUtc ?? utcNow;
        if (ticket.IsSlaBreached || effectiveNow > ticket.SlaDueAtUtc.Value)
        {
            return SlaStatus.Breached;
        }

        if (ticket.Status == TicketStatus.EnEsperaCliente || ticket.SlaPausedAtUtc.HasValue)
        {
            return SlaStatus.Paused;
        }

        if (ticket.SlaWarningSentAtUtc.HasValue
            || CalculateConsumedPercentage(ticket, utcNow) >= warningThresholdPercent)
        {
            return SlaStatus.Warning;
        }

        return SlaStatus.OnTrack;
    }
}
