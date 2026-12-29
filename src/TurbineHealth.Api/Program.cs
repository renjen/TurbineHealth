using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using TurbineHealth.Api.Alerts;
using TurbineHealth.Api.Data;
using TurbineHealth.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// Store the SQLite file in the project folder, no matter where the app is started from.
var dbPath = Path.Combine(builder.Environment.ContentRootPath, "turbine.db");
builder.Services.AddDbContext<TurbineDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

// Read the alert limits from appsettings.json and create one shared AlertEvaluator.
var alertOptions = builder.Configuration.GetSection("AlertSettings").Get<AlertOptions>() ?? new AlertOptions();
builder.Services.AddSingleton(new AlertEvaluator(alertOptions));

// Send statuses as text ("Critical") instead of numbers (3) in JSON.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// On startup: create the database if needed, then import the data file once.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TurbineDbContext>();
    db.Database.EnsureCreated();

    var dataFile = Path.Combine(app.Environment.ContentRootPath, app.Configuration["DataFile"]!);
    var added = SensorDataImporter.Import(db, dataFile);
    app.Logger.LogInformation("Import: {Added} new readings added from {File}", added, dataFile);
}

// Serve the dashboard (wwwroot/index.html) at "/".
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapTurbineApi();

app.Run();
