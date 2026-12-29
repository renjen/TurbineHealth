# Turbine Health Monitor

A small web app that imports engine sensor data, stores it in SQLite, and flags
engines whose sensors have drifted away from their own healthy baseline.

> **About the data:** this project uses **simulated jet engine (turbofan) data** from
> NASA's C-MAPSS dataset. It is not real-world data, and it is not data from
> Solar Turbines or any industrial gas turbine.

## Stack

- ASP.NET Core minimal API (.NET 10 LTS)
- Entity Framework Core with SQLite
- xUnit for unit tests
- A plain HTML/JavaScript dashboard using Chart.js (loaded from a CDN)

## Setup

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and
   check it with `dotnet --list-sdks`.
2. Make sure the data file is at `data/train_FD001.txt` (it is included in this repo).
   It comes from NASA's `CMAPSSData.zip`; see [Data](#data).
3. Run the app:

   ```bash
   dotnet run --project src/TurbineHealth.Api
   ```

   On first start the app creates `src/TurbineHealth.Api/turbine.db` and imports
   the file (20,631 rows, 100 engines). Later starts skip the import.
4. Open http://localhost:5051.
5. Run the tests:

   ```bash
   dotnet test
   ```

To start again from an empty database, stop the app and delete `turbine.db`.

## Project layout

```
data/                         NASA FD001 training file + NASA's readme
src/TurbineHealth.Api/
  Program.cs                  Startup: database, import, settings, endpoints
  appsettings.json            Data file path and alert limits
  Data/                       SensorReading model, DbContext, importer
  Alerts/                     AlertEvaluator (the alert logic), options, result types
  Endpoints/ApiEndpoints.cs   The /api URLs
  wwwroot/                    Dashboard (index.html, css, js)
tests/TurbineHealth.Tests/    Unit tests for the alert logic and the line parser
```

## How the alerts work

Every engine is compared **only with itself**. Each engine starts with different
wear and manufacturing variation, so a fleet-wide "normal" would be misleading.

For each of two sensors (sensor 4, turbine outlet temperature, and sensor 11,
compressor outlet static pressure):

1. **Baseline:** the engine's first 20 cycles, assumed healthy. The app calculates
   their mean and sample standard deviation (dividing by n − 1).
2. **Recent:** the average of the engine's latest 5 cycles. Averaging reduces the
   effect of sensor noise.
3. **z-score:** `(recent average − baseline mean) / baseline standard deviation`,
   i.e. how many standard deviations the sensor has moved. Moving up and moving down
   both count.
4. **Status:** `|z| ≥ 3` is **Critical**, `|z| ≥ 2` is **Warning**, otherwise **Normal**.

The engine's status is the **worse** of its two sensors.

**Edge cases:**

- **Too little data:** fewer than 25 cycles (20 baseline + 5 recent) gives
  **Not enough data**. This keeps the two windows from overlapping.
- **Zero standard deviation:** a z-score would divide by zero. If the recent average
  equals the baseline, the status is Normal (z = 0). If it has moved, the status is
  Critical and z is left empty, since a perfectly steady sensor has changed.
- **Invalid settings** (for example Warning ≥ Critical) stop the app at startup.

All four numbers are in `appsettings.json`:

```json
"AlertSettings": {
  "BaselineCycles": 20,
  "RecentCycles": 5,
  "WarningThreshold": 2.0,
  "CriticalThreshold": 3.0
}
```

### The "as of cycle" slider

Every engine in this file runs until it fails, so looking at the latest data would
just show every engine as Critical. The slider replays history instead: at "as of"
cycle N, statuses use **only readings up to cycle N**, as if it were that moment
in time. Engines whose data stops before cycle N have already failed. They are
dimmed and tagged **"Ended at cycle X"**, and their status is the one from their
final cycle.

## API

| Method and URL | Returns |
|---|---|
| `GET /api/engines` | Every engine with its first cycle, last cycle and reading count |
| `GET /api/engines/{id}/readings?asOfCycle=N` | One engine's sensor 4 and sensor 11 readings up to cycle N (all if omitted). 404 if the engine doesn't exist |
| `GET /api/alerts?asOfCycle=N` | Status for every engine as of cycle N (latest cycle if omitted), most serious first |

`asOfCycle` must be 1 or more; anything else returns 400. Statuses are sent as text
(`"Critical"`).

## Tests

`dotnet test` runs 25 unit tests. They cover every status level (including
drifting downward), the exact z-score, limits read from settings, too little
data, zero standard deviation, invalid settings, the "as of" cutoff, the "data
ended" flag, combining the two sensors, and parsing a real line from the file
(including its trailing spaces).

## Limitations

- **Simulated data, one scenario.** FD001 is simulated turbofan data with one
  operating condition and one fault type (high-pressure compressor wear). Datasets
  with several operating conditions (FD002, FD004) would need readings normalized
  per condition first, or the z-scores would mostly reflect changes in operating
  condition rather than wear.
- **The thresholds are not tuned or validated.** 2 and 3 standard deviations are
  common starting points, not values fitted to this data. I have **not** measured
  how early alerts appear before failure or how many alerts are false alarms, so
  this project makes no accuracy claims.
- **The baseline assumes the first 20 cycles are healthy.** An engine that starts
  worn, or has a faulty sensor early on, gets a misleading baseline.
- **Only two sensors** are used. Other sensors that also show wear are ignored.
- **Import only runs into an empty table.** New cycles for existing engines would not
  be added; that would need an "insert only new (engine, cycle) rows" importer.
- **`/api/alerts` loads all readings into memory** on every request. That is fine for
  20,631 rows but would need pre-computed or database-side aggregation at a larger
  scale.
- **`EnsureCreated()` instead of migrations,** so changing the data model means
  deleting and rebuilding the database.
- **Runs locally only:** no authentication, no HTTPS setup and no deployment. The
  dashboard needs internet access to load Chart.js from the CDN.

## Data

NASA Prognostics Center of Excellence, **Turbofan Engine Degradation Simulation
Data Set** (C-MAPSS), file `train_FD001.txt`. At the time of writing it was
available at `https://data.nasa.gov/docs/legacy/CMAPSSData.zip`.

Columns (space-separated, no header): engine id, cycle, 3 operational settings,
21 sensor measurements.

Reference: A. Saxena, K. Goebel, D. Simon and N. Eklund, "Damage Propagation
Modeling for Aircraft Engine Run-to-Failure Simulation," Proceedings of the 1st
International Conference on Prognostics and Health Management (PHM08), Denver CO,
October 2008.
