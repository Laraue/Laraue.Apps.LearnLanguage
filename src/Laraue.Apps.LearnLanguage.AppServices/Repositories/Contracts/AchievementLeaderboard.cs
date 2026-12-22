using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.Contracts.Enums;

namespace Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;

/// <summary>
/// Users ranked by achievement points, all time (LAN-66).
/// </summary>
/// <param name="Top">The best users, best first.</param>
/// <param name="Me">The viewer's own row, null when they have no achievements.</param>
/// <param name="PlayersCount">How many users have points.</param>
public record AchievementLeaderboard(
    IReadOnlyList<AchievementLeaderboardRow> Top,
    AchievementLeaderboardRow? Me,
    int PlayersCount);

/// <param name="Rank">1-based place.</param>
/// <param name="UserId">The user the row is about.</param>
/// <param name="Profile">The user's Telegram names.</param>
/// <param name="NameMode">What of <paramref name="Profile"/> others see.</param>
/// <param name="Title">The achievement level the user shows next to their name, if any.</param>
/// <param name="Points">Achievement points.</param>
/// <param name="Trophies">Seasonal trophies by place, best place first; empty without any.</param>
public record AchievementLeaderboardRow(
    int Rank,
    Guid UserId,
    TelegramProfile Profile,
    LeaderboardNameMode NameMode,
    AchievementLevel? Title,
    int Points,
    IReadOnlyList<TrophyCount> Trophies);

/// <param name="Place">1, 2 or 3.</param>
/// <param name="Count">How many times the user took it.</param>
public record TrophyCount(byte Place, int Count);
