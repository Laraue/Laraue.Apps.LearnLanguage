using Laraue.Apps.LearnLanguage.AppServices.Services.Seasons;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Core.Extensions.Hosting.EfCore;
using Laraue.Core.Extensions.Hosting;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Core.DataAccess.Linq2DB.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Services;
using Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;
using Laraue.Apps.LearnLanguage.AppServices.Services.Reminders;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Laraue.Apps.LearnLanguage.Host;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

const string dbConnectionStringName = "Postgre";

builder
    .AddTelegramOptions("Telegram")
    .AddIdentityServices()
    .AddApplicationServices()
    .AddDatabaseServices(dbConnectionStringName);

builder.Services.AddHealthChecks();
builder.Services.AddHostedService<LearnLanguageStateMetrics>();
builder.Services.AddHostedService<DictionarySyncService>();
builder.Services.AddHostedService<ReminderService>();
builder.Services.AddHostedService<ActivePlayersRefreshService>();
builder.Services.AddBackgroundJob<SeasonJob, EmptyJobData>(SeasonJob.Name);
builder.Services.AddHostedService<AchievementCheckService>();
builder.Services.AddHostedService<BotProfileService>();
builder.Logging.ClearProviders().AddJsonConsole();

builder.Services
    .AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(LearnLanguageMetrics.MeterName, LaraueTelegramTelemetry.SourceName)
        .AddPrometheusExporter());

var app = builder.Build();

app.Services.UseLinq2Db();

using (var scope = app.Services.CreateScope())
{
    await using var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

    await db.Database.MigrateAsync();
    // Backfills the points of achievements earned before they existed (LAN-66).
    await scope.ServiceProvider.GetRequiredService<IAchievementScores>().RecalculateAllAsync();

    app.MapTelegramRequests();
}

app.MapHealthChecks("/_health");
app.MapPrometheusScrapingEndpoint("/_metrics");
app.Run();