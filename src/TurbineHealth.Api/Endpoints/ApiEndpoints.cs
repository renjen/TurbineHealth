using Microsoft.EntityFrameworkCore;
using TurbineHealth.Api.Alerts;
using TurbineHealth.Api.Data;

namespace TurbineHealth.Api.Endpoints;

/// <summary>
/// All the /api URLs. Program.cs calls app.MapTurbineApi() to register them.
/// </summary>
public static class ApiEndpoints
{
    public static void MapTurbineApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // GET /api/engines
        // Every engine, with how many cycles of data it has.
        api.MapGet("/engines", async (TurbineDbContext db) =>
        {
            var engines = await db.Readings
                .GroupBy(r => r.EngineId)
                .Select(g => new
                {
                    EngineId = g.Key,
                    FirstCycle = g.Min(r => r.Cycle),
                    LastCycle = g.Max(r => r.Cycle),
                    ReadingCount = g.Count(),
                })
                .OrderBy(e => e.EngineId)
                .ToListAsync();

            return Results.Ok(engines);
        });

        // GET /api/engines/{id}/readings?asOfCycle=150
        // One engine's sensor readings, up to the "as of" cycle (all of them if not given).
        api.MapGet("/engines/{id:int}/readings", async (int id, int? asOfCycle, TurbineDbContext db) =>
        {
            if (asOfCycle is < 1)
                return Results.BadRequest(new { error = "asOfCycle must be 1 or more." });

            var exists = await db.Readings.AnyAsync(r => r.EngineId == id);
            if (!exists)
                return Results.NotFound(new { error = $"Engine {id} not found." });

            var limit = asOfCycle ?? int.MaxValue;
            var readings = await db.Readings
                .AsNoTracking()
                .Where(r => r.EngineId == id && r.Cycle <= limit)
                .OrderBy(r => r.Cycle)
                .Select(r => new { r.Cycle, r.Sensor4, r.Sensor11 })
                .ToListAsync();

            return Results.Ok(new { engineId = id, asOfCycle, readings });
        });

        // GET /api/alerts?asOfCycle=150
        // Status for every engine using only data up to the "as of" cycle.
        // If asOfCycle is not given, the latest cycle in the data is used.
        // Sorted most serious first.
        api.MapGet("/alerts", async (int? asOfCycle, TurbineDbContext db, AlertEvaluator evaluator) =>
        {
            if (asOfCycle is < 1)
                return Results.BadRequest(new { error = "asOfCycle must be 1 or more." });

            var all = await db.Readings.AsNoTracking().ToListAsync();
            if (all.Count == 0)
                return Results.Ok(new { asOfCycle = 0, maxCycle = 0, alerts = Array.Empty<EngineAlert>() });

            var maxCycle = all.Max(r => r.Cycle);
            var cutoff = asOfCycle ?? maxCycle;

            // Each engine gets ALL its readings, so the evaluator can tell whether
            // its data has ended; the evaluator itself ignores cycles after the cutoff.
            var alerts = all
                .GroupBy(r => r.EngineId)
                .Select(g => evaluator.EvaluateEngine(g.Key, g, cutoff))
                .OrderByDescending(a => a.Status)
                .ThenBy(a => a.EngineId)
                .ToList();

            return Results.Ok(new { asOfCycle = cutoff, maxCycle, alerts });
        });
    }
}
