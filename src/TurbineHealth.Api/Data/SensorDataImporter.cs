using System.Globalization;

namespace TurbineHealth.Api.Data;

/// <summary>
/// Loads the NASA C-MAPSS training file into the database.
/// File format: space-separated, no header, 26 columns per line:
///   1 engine id, 2 cycle, 3-5 operating settings, 6-26 sensors 1-21.
/// </summary>
public static class SensorDataImporter
{
    private const int ExpectedColumns = 26;

    // Zero-based positions in a split line.
    private const int EngineIdIndex = 0;
    private const int CycleIndex = 1;
    private const int Sensor4Index = 8;   // column 9  = 5 + 4
    private const int Sensor11Index = 15; // column 16 = 5 + 11

    /// <summary>
    /// Imports the file if the table is empty. Returns how many rows were added
    /// (0 if the data was already there).
    /// </summary>
    public static int Import(TurbineDbContext db, string filePath)
    {
        // Running the import twice must not create duplicates.
        if (db.Readings.Any())
            return 0;

        var readings = new List<SensorReading>();
        var lineNumber = 0;

        foreach (var line in File.ReadLines(filePath))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            readings.Add(ParseLine(line, lineNumber));
        }

        db.Readings.AddRange(readings);
        db.SaveChanges(); // one transaction: all rows are saved, or none are
        return readings.Count;
    }

    /// <summary>Turns one line of the file into a SensorReading.</summary>
    public static SensorReading ParseLine(string line, int lineNumber)
    {
        // Lines end with trailing spaces, so drop empty pieces.
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != ExpectedColumns)
            throw new FormatException(
                $"Line {lineNumber}: expected {ExpectedColumns} values but found {parts.Length}.");

        return new SensorReading
        {
            EngineId = int.Parse(parts[EngineIdIndex], CultureInfo.InvariantCulture),
            Cycle = int.Parse(parts[CycleIndex], CultureInfo.InvariantCulture),
            Sensor4 = double.Parse(parts[Sensor4Index], CultureInfo.InvariantCulture),
            Sensor11 = double.Parse(parts[Sensor11Index], CultureInfo.InvariantCulture),
        };
    }
}
