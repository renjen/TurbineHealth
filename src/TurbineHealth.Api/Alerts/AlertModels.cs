namespace TurbineHealth.Api.Alerts;

/// <summary>
/// Health status, ordered from least to most serious so the worse of two
/// statuses can be picked with a simple comparison.
/// </summary>
public enum AlertStatus
{
    InsufficientData = 0,
    Normal = 1,
    Warning = 2,
    Critical = 3,
}

/// <summary>
/// The result for one sensor. ZScore is how many standard deviations the recent
/// average is from the baseline average; it is null when it can't be calculated.
/// </summary>
public record SensorAlert(AlertStatus Status, double? ZScore);

/// <summary>The result for one engine, as of a given cycle.</summary>
public record EngineAlert(
    int EngineId,
    int AsOfCycle,
    int LastCycleUsed,  // the latest cycle that was actually used
    bool DataEnded,     // true if the engine's data stops before AsOfCycle (it has failed)
    SensorAlert Sensor4,
    SensorAlert Sensor11,
    AlertStatus Status); // the worse of the two sensors
