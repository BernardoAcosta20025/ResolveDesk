namespace ResolveDesk.Application.Options;

public sealed class SlaMonitorOptions
{
    public const string SectionName = "SlaMonitor";

    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 60;
    public double WarningThresholdPercent { get; set; } = 80.0;
}
