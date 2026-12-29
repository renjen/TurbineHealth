using TurbineHealth.Api.Data;

namespace TurbineHealth.Api.Alerts;

/// <summary>
/// Decides whether an engine is Normal, Warning or Critical by comparing its
/// latest readings with its own early ("baseline") readings.
/// </summary>
public class AlertEvaluator
{
    // Differences smaller than this are treated as zero (avoids floating-point noise).
    private const double Tolerance = 1e-9;

    private readonly AlertOptions _options;

    public AlertEvaluator(AlertOptions options)
    {
        if (options.BaselineCycles < 2)
            throw new ArgumentException("BaselineCycles must be at least 2 to calculate a standard deviation.");
        if (options.RecentCycles < 1)
            throw new ArgumentException("RecentCycles must be at least 1.");
        if (options.WarningThreshold <= 0 || options.CriticalThreshold <= options.WarningThreshold)
            throw new ArgumentException("Thresholds must satisfy 0 < WarningThreshold < CriticalThreshold.");

        _options = options;
    }

    /// <summary>
    /// Evaluates one engine using only readings up to and including asOfCycle.
    /// </summary>
    public EngineAlert EvaluateEngine(int engineId, IEnumerable<SensorReading> readings, int asOfCycle)
    {
        var allReadings = readings.OrderBy(r => r.Cycle).ToList();

        // No looking into the future: ignore anything after the "as of" cycle.
        var visible = allReadings.Where(r => r.Cycle <= asOfCycle).ToList();

        var lastCycleInData = allReadings.Count > 0 ? allReadings[^1].Cycle : 0;
        var lastCycleUsed = visible.Count > 0 ? visible[^1].Cycle : 0;
        var dataEnded = lastCycleInData < asOfCycle;

        var sensor4 = Evaluate(visible.Select(r => r.Sensor4).ToList());
        var sensor11 = Evaluate(visible.Select(r => r.Sensor11).ToList());

        // The engine's status is the worse of its two sensors.
        var status = (AlertStatus)Math.Max((int)sensor4.Status, (int)sensor11.Status);

        return new EngineAlert(engineId, asOfCycle, lastCycleUsed, dataEnded, sensor4, sensor11, status);
    }

    /// <summary>
    /// The main calculation for one sensor.
    /// values = one sensor's readings for one engine, already sorted by cycle and
    /// already cut off at the "as of" cycle.
    /// </summary>
    public SensorAlert Evaluate(IReadOnlyList<double> values)
    {
        // 1. Too little data: we need a full baseline AND a full recent window,
        //    with no overlap between them.
        if (values.Count < _options.BaselineCycles + _options.RecentCycles)
            return new SensorAlert(AlertStatus.InsufficientData, null);

        // 2. Baseline = the engine's first cycles, when it is assumed healthy.
        var baseline = values.Take(_options.BaselineCycles).ToList();
        var baselineMean = baseline.Average();
        var baselineStd = SampleStandardDeviation(baseline, baselineMean);

        // 3. Recent = the engine's latest cycles. Averaging smooths out sensor noise.
        var recentMean = values.TakeLast(_options.RecentCycles).Average();
        var difference = recentMean - baselineMean;

        // 4. Zero spread in the baseline: a z-score would divide by zero.
        if (baselineStd < Tolerance)
        {
            return Math.Abs(difference) < Tolerance
                ? new SensorAlert(AlertStatus.Normal, 0)       // nothing has changed
                : new SensorAlert(AlertStatus.Critical, null); // a perfectly flat sensor has moved
        }

        // 5. How many standard deviations has the recent average moved?
        //    The sign doesn't matter: drifting up or down are both abnormal.
        var z = difference / baselineStd;
        var size = Math.Abs(z);

        // Check the most serious level first.
        var status = size >= _options.CriticalThreshold ? AlertStatus.Critical
                   : size >= _options.WarningThreshold ? AlertStatus.Warning
                   : AlertStatus.Normal;

        return new SensorAlert(status, z);
    }

    /// <summary>
    /// Sample standard deviation (divides by n - 1), because the baseline cycles
    /// are a small sample of the engine's healthy behavior, not all of it.
    /// </summary>
    private static double SampleStandardDeviation(IReadOnlyList<double> values, double mean)
    {
        var sumOfSquares = values.Sum(v => (v - mean) * (v - mean));
        return Math.Sqrt(sumOfSquares / (values.Count - 1));
    }
}
