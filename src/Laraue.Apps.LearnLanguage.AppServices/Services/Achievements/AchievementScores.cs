using Laraue.Apps.LearnLanguage.DataAccess;
using Microsoft.EntityFrameworkCore;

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
        context.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO user_achievement_scores (user_id, points, reached_at)
             SELECT user_id, COUNT(*) * {AchievementCatalog.PointsPerLevel}, MAX(achieved_at)
             FROM user_achievements
             WHERE user_id = {userId}
             GROUP BY user_id
             ON CONFLICT (user_id) DO UPDATE SET points = excluded.points, reached_at = excluded.reached_at
             """,
            ct);

    /// <inheritdoc />
    public Task RecalculateAllAsync(CancellationToken ct = default) =>
        // Rows that are already right aren't written again.
        context.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO user_achievement_scores AS s (user_id, points, reached_at)
             SELECT user_id, COUNT(*) * {AchievementCatalog.PointsPerLevel}, MAX(achieved_at)
             FROM user_achievements
             GROUP BY user_id
             ON CONFLICT (user_id) DO UPDATE SET points = excluded.points, reached_at = excluded.reached_at
             WHERE (s.points, s.reached_at) IS DISTINCT FROM (excluded.points, excluded.reached_at)
             """,
            ct);
}
