using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.Contracts.Enums;

namespace Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;

/// <summary>
/// Users ranked by points for a period, all language pairs together.
/// </summary>
/// <param name="Top">The best users, best first.</param>
/// <param name="Me">The viewer's own row, null when they haven't answered in the period.</param>
/// <param name="PlayersCount">How many users answered in the period.</param>
public record Leaderboard(
    IReadOnlyList<LeaderboardRow> Top,
    LeaderboardRow? Me,
    int PlayersCount);

/// <param name="Rank">1-based place.</param>
/// <param name="UserId">The user the row is about.</param>
/// <param name="Profile">The user's Telegram names.</param>
/// <param name="NameMode">What of <paramref name="Profile"/> others see.</param>
/// <param name="Title">The achievement level the user shows next to their name, if any.</param>
/// <param name="Correct">Right answers in the period.</param>
/// <param name="Wrong">Wrong answers in the period; skipped questions aren't answers.</param>
/// <param name="PreviousRank">The place before today (LAN-56); null when the user wasn't on the board then.</param>
/// <param name="IsNew">True when the board had players before today and the user wasn't one of them.</param>
public record LeaderboardRow(
    int Rank,
    Guid UserId,
    TelegramProfile Profile,
    LeaderboardNameMode NameMode,
    AchievementLevel? Title,
    int Correct,
    int Wrong,
    int? PreviousRank = null,
    bool IsNew = false)
{
    /// <summary>
    /// Points for a right answer. With 4 options, random clicking gets 1 right per 3 wrong and averages 0.
    /// </summary>
    public const int PointsPerCorrect = 3;

    /// <summary>
    /// Points taken for a wrong answer.
    /// </summary>
    public const int PointsPerWrong = 1;

    public int Points => Correct * PointsPerCorrect - Wrong * PointsPerWrong;

    public int Answers => Correct + Wrong;
}
