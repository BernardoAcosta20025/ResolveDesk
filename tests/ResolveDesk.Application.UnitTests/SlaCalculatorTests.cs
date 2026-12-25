using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.UnitTests;

public sealed class SlaCalculatorTests
{
    private static readonly DateTime BaseUtc = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-120, 0)]
    [InlineData(1, 1)]
    [InlineData(2700, 2700)]
    public void CalculatePausedSeconds_WholeSecondsAndNonPositiveDurations_ReturnsExpectedSeconds(
        int deltaSeconds,
        long expectedSeconds)
    {
        var resumedAt = BaseUtc.AddSeconds(deltaSeconds);

        var result = SlaCalculator.CalculatePausedSeconds(BaseUtc, resumedAt);

        Assert.Equal(expectedSeconds, result);
    }

    [Theory]
    [InlineData(45.4, 45)]
    [InlineData(45.5, 46)]
    [InlineData(45.6, 46)]
    [InlineData(0.4, 0)]
    public void CalculatePausedSeconds_FractionalPositiveDuration_RoundsAwayFromZero(
        double deltaSeconds,
        long expectedSeconds)
    {
        var resumedAt = BaseUtc.AddSeconds(deltaSeconds);

        var result = SlaCalculator.CalculatePausedSeconds(BaseUtc, resumedAt);

        Assert.Equal(expectedSeconds, result);
    }

    [Fact]
    public void CalculateConsumedPercentage_WithoutPauses_ReturnsExactPercentage()
    {
        var ticket = CreateTicket(resolutionMinutes: 100);

        Assert.Equal(0.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc), precision: 4);
        Assert.Equal(50.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(50)), precision: 4);
        Assert.Equal(80.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(80)), precision: 4);
        Assert.Equal(125.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(125)), precision: 4);
    }

    [Fact]
    public void CalculateConsumedPercentage_WithAccumulatedPauses_ExcludesPausedTimeFromElapsedAndTotal()
    {
        // Política de 100 min + 30 min (1800 s) pausados -> SlaDueAtUtc desplazado a +130 min
        var ticket = CreateTicket(resolutionMinutes: 100);
        ticket.SlaDueAtUtc = BaseUtc.AddMinutes(130);
        ticket.SlaAccumulatedPausedSeconds = 1800;

        // A los 110 min desde creación (80 min activos + 30 min pausados) debe reportar 80 %
        var percentage = SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(110));

        Assert.Equal(80.0, percentage, precision: 4);
    }

    [Fact]
    public void CalculateConsumedPercentage_WhenTicketIsPaused_UsesSlaPausedAtUtcAsEffectiveNow()
    {
        var ticket = CreateTicket(resolutionMinutes: 100, status: TicketStatus.EnEsperaCliente);
        ticket.SlaPausedAtUtc = BaseUtc.AddMinutes(30);

        // Aunque el reloj actual avance 5 horas, el porcentaje permanece congelado en 30 %
        var percentage = SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddHours(5));

        Assert.Equal(30.0, percentage, precision: 4);
    }

    [Fact]
    public void CalculateConsumedPercentage_WhenEffectiveDurationIsNonPositive_Returns100()
    {
        var ticket = CreateTicket(resolutionMinutes: 60);
        ticket.SlaDueAtUtc = BaseUtc; // totalEffectiveSeconds == 0

        Assert.Equal(100.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(10)), precision: 4);

        ticket.SlaDueAtUtc = BaseUtc.AddMinutes(10);
        ticket.SlaAccumulatedPausedSeconds = 1200; // totalEffectiveSeconds == -600

        Assert.Equal(100.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddMinutes(5)), precision: 4);
    }

    [Fact]
    public void CalculateConsumedPercentage_WhenSlaDueAtUtcIsNull_ReturnsZero()
    {
        var ticket = CreateTicket(resolutionMinutes: null);

        Assert.Equal(0.0, SlaCalculator.CalculateConsumedPercentage(ticket, BaseUtc.AddHours(2)), precision: 4);
    }

    [Fact]
    public void EvaluateStatus_WhenSlaDueAtUtcIsNull_ReturnsNone()
    {
        var ticket = CreateTicket(resolutionMinutes: null);

        var status = SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddMinutes(30));

        Assert.Equal(SlaStatus.None, status);
    }

    [Fact]
    public void EvaluateStatus_ActiveTicketBelowThreshold_ReturnsOnTrack()
    {
        var ticket = CreateTicket(resolutionMinutes: 100);

        var status = SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddMinutes(79));

        Assert.Equal(SlaStatus.OnTrack, status);
    }

    [Fact]
    public void EvaluateStatus_PausedTicketWithinDeadline_ReturnsPaused()
    {
        var ticketByStatus = CreateTicket(resolutionMinutes: 100, status: TicketStatus.EnEsperaCliente);
        ticketByStatus.SlaPausedAtUtc = BaseUtc.AddMinutes(20);

        Assert.Equal(SlaStatus.Paused, SlaCalculator.EvaluateStatus(ticketByStatus, BaseUtc.AddHours(4)));

        var ticketByTimestampOnly = CreateTicket(resolutionMinutes: 100, status: TicketStatus.EnProgreso);
        ticketByTimestampOnly.SlaPausedAtUtc = BaseUtc.AddMinutes(20);

        Assert.Equal(SlaStatus.Paused, SlaCalculator.EvaluateStatus(ticketByTimestampOnly, BaseUtc.AddHours(4)));
    }

    [Fact]
    public void EvaluateStatus_ActiveTicketAtOrAboveWarningThreshold_ReturnsWarning()
    {
        var ticket = CreateTicket(resolutionMinutes: 100);

        Assert.Equal(SlaStatus.Warning, SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddMinutes(80)));
        Assert.Equal(SlaStatus.Warning, SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddMinutes(95)));
    }

    [Fact]
    public void EvaluateStatus_WhenSlaWarningSentAtUtcIsSet_ReturnsWarningEvenBelowThreshold()
    {
        var ticket = CreateTicket(resolutionMinutes: 100);
        ticket.SlaWarningSentAtUtc = BaseUtc.AddMinutes(10);

        var status = SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddMinutes(15));

        Assert.Equal(SlaStatus.Warning, status);
    }

    [Fact]
    public void EvaluateStatus_WhenBreachedByFlagOrExceededDeadline_ReturnsBreached()
    {
        var breachedByFlag = CreateTicket(resolutionMinutes: 100);
        breachedByFlag.IsSlaBreached = true;

        Assert.Equal(SlaStatus.Breached, SlaCalculator.EvaluateStatus(breachedByFlag, BaseUtc.AddMinutes(5)));

        var breachedByClock = CreateTicket(resolutionMinutes: 100);

        Assert.Equal(SlaStatus.Breached, SlaCalculator.EvaluateStatus(breachedByClock, BaseUtc.AddMinutes(101)));
    }

    [Theory]
    [InlineData(TicketStatus.Resuelto, false, SlaStatus.Completed)]
    [InlineData(TicketStatus.Cerrado, false, SlaStatus.Completed)]
    [InlineData(TicketStatus.Resuelto, true, SlaStatus.Breached)]
    [InlineData(TicketStatus.Cerrado, true, SlaStatus.Breached)]
    public void EvaluateStatus_ResolvedOrClosedTicket_ReturnsCompletedOrBreachedBasedOnFlag(
        TicketStatus ticketStatus,
        bool isSlaBreached,
        SlaStatus expectedSlaStatus)
    {
        var ticket = CreateTicket(resolutionMinutes: 100, status: ticketStatus);
        ticket.IsSlaBreached = isSlaBreached;

        // Incluso consultando mucho después de SlaDueAtUtc, Resuelto/Cerrado depende de IsSlaBreached
        var status = SlaCalculator.EvaluateStatus(ticket, BaseUtc.AddDays(3));

        Assert.Equal(expectedSlaStatus, status);
    }

    private static Ticket CreateTicket(
        int? resolutionMinutes,
        TicketStatus status = TicketStatus.EnProgreso)
    {
        return new Ticket
        {
            Id = Guid.NewGuid(),
            Folio = "TCK-2026-0001",
            Title = "Ticket SLA",
            Description = "Descripción de prueba",
            Status = status,
            Priority = TicketPriority.Media,
            CreatedAtUtc = BaseUtc,
            SlaDueAtUtc = resolutionMinutes.HasValue ? BaseUtc.AddMinutes(resolutionMinutes.Value) : null,
            IsSlaBreached = false
        };
    }
}
