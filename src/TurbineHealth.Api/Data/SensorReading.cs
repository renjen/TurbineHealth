namespace TurbineHealth.Api.Data;

/// <summary>
/// One row of sensor data: a single engine at a single operating cycle.
/// We only keep the two sensors this project analyzes.
/// </summary>
public class SensorReading
{
    public int EngineId { get; set; }

    public int Cycle { get; set; }

    /// <summary>Sensor 4: turbine outlet temperature.</summary>
    public double Sensor4 { get; set; }

    /// <summary>Sensor 11: compressor outlet static pressure.</summary>
    public double Sensor11 { get; set; }
}
