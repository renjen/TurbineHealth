namespace TurbineHealth.Api.Alerts;

/// <summary>
/// Alert settings, read from the "AlertSettings" section of appsettings.json.
/// The defaults here are only used if a value is missing from the file.
/// </summary>
public class AlertOptions
{
    /// <summary>How many of an engine's first cycles count as its "healthy" baseline.</summary>
    public int BaselineCycles { get; set; } = 20;

    /// <summary>How many of the latest cycles are averaged and compared to the baseline.</summary>
    public int RecentCycles { get; set; } = 5;

    /// <summary>Standard deviations from baseline at which the status becomes Warning.</summary>
    public double WarningThreshold { get; set; } = 2.0;

    /// <summary>Standard deviations from baseline at which the status becomes Critical.</summary>
    public double CriticalThreshold { get; set; } = 3.0;
}
