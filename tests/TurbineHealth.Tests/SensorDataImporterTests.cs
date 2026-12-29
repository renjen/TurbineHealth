using TurbineHealth.Api.Data;

namespace TurbineHealth.Tests;

public class SensorDataImporterTests
{
    // The first line of train_FD001.txt, including its two trailing spaces.
    private const string RealLine =
        "1 1 -0.0007 -0.0004 100.0 518.67 641.82 1589.70 1400.60 14.62 21.61 554.36 2388.06 " +
        "9046.19 1.30 47.47 521.66 2388.02 8138.62 8.4195 0.03 392 2388 100.00 39.06 23.4190  ";

    [Fact]
    public void ParseLine_ReadsTheRightColumns()
    {
        var reading = SensorDataImporter.ParseLine(RealLine, lineNumber: 1);

        Assert.Equal(1, reading.EngineId);
        Assert.Equal(1, reading.Cycle);
        Assert.Equal(1400.60, reading.Sensor4);  // column 9
        Assert.Equal(47.47, reading.Sensor11);   // column 16
    }

    [Fact]
    public void ParseLine_WithWrongNumberOfColumns_ThrowsWithLineNumber()
    {
        var shortLine = "1 1 -0.0007 -0.0004 100.0";

        var error = Assert.Throws<FormatException>(() => SensorDataImporter.ParseLine(shortLine, lineNumber: 42));

        Assert.Contains("Line 42", error.Message);
    }
}
