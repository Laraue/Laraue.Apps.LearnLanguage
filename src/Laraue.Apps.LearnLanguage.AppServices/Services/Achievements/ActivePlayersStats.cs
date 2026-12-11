using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Core.DateTime.Services.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;

/// <summary>
/// How many active players there are and how many of them hold each achievement level (MIN-50). Rarity is
/// measured among the players who still play, so a crowd of users who tried the bot once and left doesn't make
/// every achievement look rarer than it is.
/// </summary>
public interface IActivePlayersStats
{
    /// <summary>
    /// The last counts. The first call counts, the job refreshes them after that.
    /// </summary>
    Task<ActivePlayers> GetAsync(CancellationToken ct = default);

    /// <summary>
    /// Counts again.
    /// </summary>
    Task RefreshAsync(CancellationToken ct = default);
}

/// <param name="Players">Users active in the last <see cref="ActivePlayersStats.ActiveWindow"/>.</param>
/// <param name="Holders">How many of them hold each achievement level.</param>
public record ActivePlayers(int Players, IReadOnlyDictionary<AchievementLevel, int> Holders)
{
    public static readonly ActivePlayers Empty = new(0, new Dictionary<AchievementLevel, int>());
}

public sealed class ActivePlayersStats(IServiceScopeFactory scopeFactory) : IActivePlayersStats
{
    /// <summary>
    /// The same rule as the active_users metric: a quiz started, a question answered or a word learned.
    /// </summary>
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private ActivePlayers? _current;

    /// <inheritdoc />
    public async Task<ActivePlayers> GetAsync(CancellationToken ct = default)
    {
        if (_current is { } current)
            return current;

        await RefreshAsync(ct);
        return _current!;
    }

    /// <inheritdoc />
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var since = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow - ActiveWindow;

            var activeUserIds = await context.UserQuizzes
                .Where(x => x.CreatedAt >= since)
                .Select(x => x.UserId)
                .Union(context.UserQuizQuestions
                    .Where(x => x.AnsweredAt >= since)
                    .Select(x => x.Quiz.UserId))
                .Union(context.LearnedTranslations
                    .Where(x => x.LearnedAt >= since)
                    .Select(x => x.UserId))
                .ToListAsync(ct);

            var holders = (await context.UserAchievements
                    .Where(a => activeUserIds.Contains(a.UserId))
                    .GroupBy(a => new { a.Achievement, a.Level })
                    .Select(g => new { g.Key.Achievement, g.Key.Level, Count = g.Count() })
                    .ToListAsync(ct))
                .ToDictionary(x => new AchievementLevel(x.Achievement, x.Level), x => x.Count);

            _current = new ActivePlayers(activeUserIds.Count, holders);
        }
        finally
        {
            _lock.Release();
        }
    }
}

/// <summary>
/// Counts the active players now and then, so the messages about achievements don't count them each time.
/// </summary>
public sealed class ActivePlayersRefreshService(IActivePlayersStats stats, ILogger<ActivePlayersRefreshService> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await stats.RefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The next tick tries again; the last counts stay.
                logger.LogWarning(ex, "Counting active players failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
