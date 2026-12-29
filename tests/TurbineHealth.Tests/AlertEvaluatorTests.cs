using TurbineHealth.Api.Alerts;
using TurbineHealth.Api.Data;

namespace TurbineHealth.Tests;

public class AlertEvaluatorTests
{
    // Default settings: 20 baseline cycles, 5 recent cycles, Warning at 2, Critical at 3.
    private readonly AlertEvaluator _evaluator = new(new AlertOptions());

    // Test baseline: ten 9s and ten 11s. Mean = 10.
    // Sample std = sqrt(sum of squared differences / (n - 1)) = sqrt(20 / 19).
    private const double BaselineMean = 10.0;
    private static readonly double BaselineStd = Math.Sqrt(20.0 / 19.0);

    /// <summary>20 baseline values (alternating 9 and 11) followed by 5 recent values.</summary>
    private static List<double> Series(double recentValue)
    {
        var values = new List<double>();
        for (var i = 0; i < 20; i++)
            values.Add(i % 2 == 0 ? 9.0 : 11.0);
        for (var i = 0; i < 5; i++)
            values.Add(recentValue);
        return values;
    }

    /// <summary>A recent value that sits exactly `z` standard deviations from the baseline.</summary>
    private static double ValueAtZ(double z) => BaselineMean + z * BaselineStd;

    // ---------- Normal / Warning / Critical ----------

    [Theory]
    [InlineData(0.0, AlertStatus.Normal)]
    [InlineData(1.5, AlertStatus.Normal)]
    [InlineData(2.5, AlertStatus.Warning)]
    [InlineData(3.5, AlertStatus.Critical)]
    [InlineData(-2.5, AlertStatus.Warning)]  // drifting down counts too
    [InlineData(-3.5, AlertStatus.Critical)]
    public void Evaluate_ReturnsStatusBasedOnDistanceFromBaseline(double z, AlertStatus expected)
    {
        var result = _evaluator.Evaluate(Series(ValueAtZ(z)));

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public void Evaluate_CalculatesZScoreWithSampleStandardDeviation()
    {
        var result = _evaluator.Evaluate(Series(13.0));

        // (13 - 10) / sqrt(20/19) = 2.924...
        Assert.NotNull(result.ZScore);
        Assert.Equal(3.0 / BaselineStd, result.ZScore!.Value, precision: 9);
    }

    [Fact]
    public void Evaluate_UsesThresholdsFromOptions()
    {
        var strict = new AlertEvaluator(new AlertOptions { WarningThreshold = 1.0, CriticalThreshold = 1.5 });
        var relaxed = new AlertEvaluator(new AlertOptions { WarningThreshold = 5.0, CriticalThreshold = 6.0 });
        var values = Series(ValueAtZ(2.5));

        Assert.Equal(AlertStatus.Critical, strict.Evaluate(values).Status);
        Assert.Equal(AlertStatus.Normal, relaxed.Evaluate(values).Status);
    }

    [Fact]
    public void Evaluate_IgnoresCyclesBetweenBaselineAndRecentWindow()
    {
        // A huge spike in the middle should not affect the result:
        // only the first 20 and last 5 values are used.
        var values = Series(BaselineMean);
        values.InsertRange(20, Enumerable.Repeat(1000.0, 30));

        Assert.Equal(AlertStatus.Normal, _evaluator.Evaluate(values).Status);
    }

    // ---------- Too little data ----------

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(24)]
    public void Evaluate_WithFewerThan25Values_ReturnsInsufficientData(int count)
    {
        var values = Enumerable.Repeat(10.0, count).ToList();

        var result = _evaluator.Evaluate(values);

        Assert.Equal(AlertStatus.InsufficientData, result.Status);
        Assert.Null(result.ZScore);
    }

    [Fact]
    public void Evaluate_WithExactly25Values_IsEnough()
    {
        var result = _evaluator.Evaluate(Series(BaselineMean));

        Assert.Equal(25, Series(BaselineMean).Count);
        Assert.Equal(AlertStatus.Normal, result.Status);
    }

    // ---------- Zero standard deviation ----------

    [Fact]
    public void Evaluate_FlatBaselineAndNoChange_ReturnsNormalWithZeroZ()
    {
        var values = Enumerable.Repeat(47.47, 25).ToList();

        var result = _evaluator.Evaluate(values);

        Assert.Equal(AlertStatus.Normal, result.Status);
        Assert.Equal(0, result.ZScore);
    }

    [Fact]
    public void Evaluate_FlatBaselineThenChange_ReturnsCriticalWithNullZ()
    {
        var values = Enumerable.Repeat(47.47, 20).Concat(Enumerable.Repeat(48.0, 5)).ToList();

        var result = _evaluator.Evaluate(values);

        Assert.Equal(AlertStatus.Critical, result.Status);
        Assert.Null(result.ZScore); // never Infinity, which JSON can't represent
    }

    // ---------- Bad settings ----------

    [Theory]
    [InlineData(1, 5, 2.0, 3.0)]  // baseline too short for a standard deviation
    [InlineData(20, 0, 2.0, 3.0)] // no recent window
    [InlineData(20, 5, 3.0, 3.0)] // warning not below critical
    [InlineData(20, 5, 0.0, 3.0)] // warning must be positive
    public void Constructor_RejectsInvalidSettings(int baseline, int recent, double warning, double critical)
    {
        var options = new AlertOptions
        {
            BaselineCycles = baseline,
            RecentCycles = recent,
            WarningThreshold = warning,
            CriticalThreshold = critical,
        };

        Assert.Throws<ArgumentException>(() => new AlertEvaluator(options));
    }

    // ---------- Whole engine + "as of" cycle ----------

    /// <summary>
    /// A fake engine with `lastCycle` cycles. Sensor 4 follows the test baseline pattern
    /// and jumps to `spikeValue` from `spikeFromCycle` onward. Sensor 11 stays steady.
    /// </summary>
    private static List<SensorReading> Engine(int lastCycle, int spikeFromCycle, double spikeValue)
    {
        return Enumerable.Range(1, lastCycle).Select(cycle => new SensorReading
        {
            EngineId = 7,
            Cycle = cycle,
            Sensor4 = cycle >= spikeFromCycle ? spikeValue : (cycle % 2 == 0 ? 11.0 : 9.0),
            Sensor11 = cycle % 2 == 0 ? 48.0 : 47.0,
        }).ToList();
    }

    [Fact]
    public void EvaluateEngine_IgnoresReadingsAfterAsOfCycle()
    {
        // Sensor 4 jumps far out of range from cycle 41 onward.
        var readings = Engine(lastCycle: 60, spikeFromCycle: 41, spikeValue: 100.0);

        var before = _evaluator.EvaluateEngine(7, readings, asOfCycle: 40);
        var after = _evaluator.EvaluateEngine(7, readings, asOfCycle: 60);

        Assert.Equal(AlertStatus.Normal, before.Status); // the future spike must not leak in
        Assert.Equal(40, before.LastCycleUsed);
        Assert.Equal(AlertStatus.Critical, after.Status);
    }

    [Fact]
    public void EvaluateEngine_StatusIsTheWorseOfTheTwoSensors()
    {
        var readings = Engine(lastCycle: 60, spikeFromCycle: 41, spikeValue: 100.0);

        var result = _evaluator.EvaluateEngine(7, readings, asOfCycle: 60);

        Assert.Equal(AlertStatus.Critical, result.Sensor4.Status);
        Assert.Equal(AlertStatus.Normal, result.Sensor11.Status);
        Assert.Equal(AlertStatus.Critical, result.Status);
    }

    [Fact]
    public void EvaluateEngine_MarksDataEndedWhenAsOfIsPastLastCycle()
    {
        var readings = Engine(lastCycle: 30, spikeFromCycle: 999, spikeValue: 0);

        var atEnd = _evaluator.EvaluateEngine(7, readings, asOfCycle: 30);
        var pastEnd = _evaluator.EvaluateEngine(7, readings, asOfCycle: 50);

        Assert.False(atEnd.DataEnded);
        Assert.True(pastEnd.DataEnded);
        Assert.Equal(30, pastEnd.LastCycleUsed);
    }

    [Fact]
    public void EvaluateEngine_SortsReadingsByCycle()
    {
        // Same engine as the cutoff test, but given in reverse order.
        var readings = Engine(lastCycle: 60, spikeFromCycle: 41, spikeValue: 100.0);
        readings.Reverse();

        var result = _evaluator.EvaluateEngine(7, readings, asOfCycle: 40);

        Assert.Equal(AlertStatus.Normal, result.Status);
    }
}
