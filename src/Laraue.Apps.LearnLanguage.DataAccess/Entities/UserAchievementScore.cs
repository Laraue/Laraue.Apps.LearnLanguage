namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// A user's achievement points, kept for the leaderboard by them (LAN-66). Calculated from
/// <see cref="UserAchievement"/>, so it can be rebuilt at any time.
/// </summary>
public class UserAchievementScore
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    public int Points { get; set; }

    /// <summary>
    /// When the user got to these points: the time of their latest achievement (UTC). Of users with equal
    /// points, the one who got there first is ahead.
    /// </summary>
    public DateTime ReachedAt { get; set; }
}
