using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;

/// <summary>
/// Keeps the users' achievement points (LAN-66) in line with the achievements they have.
/// </summary>
public interface IAchievementScores
{
    /// <summary>
    /// Calculates the points of one user again.
    /// </summary>
    Task RecalculateAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Calculates the points of every user again: for achievements earned before points existed, or when a level
    /// becomes worth a different number of points.
    /// </summary>
    Task RecalculateAllAsync(CancellationToken ct = default);
}

public sealed class AchievementScores(DatabaseContext context) : IAchievementScores
{
    /// <inheritdoc />
    public Task RecalculateAsync(Guid userId, CancellationToken ct = default) =>
        MergeAsync(context.UserAchievements.Where(a => a.UserId == userId), ct);

    /// <inheritdoc />
    public Task RecalculateAllAsync(CancellationToken ct = default) => MergeAsync(context.UserAchievements, ct);

    // Counted and written in one statement. Rows that are already right aren't written again.
    private Task MergeAsync(IQueryable<UserAchievement> achievements, CancellationToken ct) =>
        context.UserAchievementScores
            .Merge()
            .Using(achievements
                .GroupBy(a => a.UserId)
                .Select(g => new UserAchievementScore
                {
                    UserId = g.Key,
                    Points = g.Count() * AchievementCatalog.PointsPerLevel,
                    ReachedAt = g.Max(a => a.AchievedAt),
                })
                .ToLinqToDB())
            .On(x => x.UserId, x => x.UserId)
            .InsertWhenNotMatched()
            .UpdateWhenMatchedAnd(
                (o, n) => o.Points != n.Points || o.ReachedAt != n.ReachedAt,
                (o, n) => new UserAchievementScore { Points = n.Points, ReachedAt = n.ReachedAt })
            .MergeAsync(ct);
}
