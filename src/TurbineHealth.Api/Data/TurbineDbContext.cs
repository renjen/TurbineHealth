using Microsoft.EntityFrameworkCore;

namespace TurbineHealth.Api.Data;

/// <summary>
/// The EF Core "session" with the database. Each DbSet is a table.
/// </summary>
public class TurbineDbContext(DbContextOptions<TurbineDbContext> options) : DbContext(options)
{
    public DbSet<SensorReading> Readings => Set<SensorReading>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // An engine can only have one reading per cycle, so (EngineId, Cycle)
        // is the primary key. The database itself will reject duplicates.
        modelBuilder.Entity<SensorReading>()
            .HasKey(r => new { r.EngineId, r.Cycle });
    }
}
