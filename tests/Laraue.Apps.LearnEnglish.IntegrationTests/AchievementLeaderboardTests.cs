using System.Text.RegularExpressions;
using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Xunit;
using TelegramUser = Telegram.Bot.Types.User;
using User = Laraue.Apps.LearnLanguage.DataAccess.Entities.User;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The leaderboard by achievement points: 10 for every earned level, monthly trophies next to the players
/// (LAN-66).
/// </summary>
public class AchievementLeaderboardTests : IntegrationTest
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task GrantedAchievements_ShouldAddPoints()
    {
        using var host = GetTelegramTestHost();
        var me = AddUser(host, DefaultUser.Id, "Me");
        AddPerfectQuiz(host, me);

        // A perfect first quiz: two levels.
        await GrantAsync(host, me);

        Assert.Equal(20, GetScore(host, me).Points);
    }

    [Fact]
    public async Task RecalculateAll_ShouldCountAchievementsEarnedBeforePoints()
    {
        using var host = GetTelegramTestHost();
        var me = AddUser(host, DefaultUser.Id, "Me");
        AddAchievements(host, me, levels: 3, at: Start);

        await RecalculateAllAsync(host);
        // Again: nothing to change.
        await RecalculateAllAsync(host);

        var score = GetScore(host, me);
        Assert.Equal((30, Start.AddMinutes(2)), (score.Points, score.ReachedAt));
    }

    [Fact]
    public async Task Board_ShouldRankByPointsThenByWhoGotThereFirst_AndShowTrophies()
    {
        using var host = GetTelegramTestHost();
        var me = AddUser(host, DefaultUser.Id, "Me", LeaderboardNameMode.FirstName);
        var late = AddUser(host, 2, "Late", LeaderboardNameMode.FirstName);
        var best = AddUser(host, 3, "Best", LeaderboardNameMode.FirstName, Achievement.WordsLearned);
        AddAchievements(host, me, levels: 2, at: Start);
        AddAchievements(host, late, levels: 2, at: Start.AddDays(1));
        AddAchievements(host, best, levels: 3, at: Start.AddDays(2));
        AddTrophies(host, best, 1, 1, 3);
        await RecalculateAllAsync(host);

        var request = await OpenBoardAsync(host);

        var html = Html(request);
        Assert.StartsWith(
            "🏆 Leaderboard · achievements\n<p>10 points for every achievement level</p>\n",
            html);
        Assert.Equal(
            [
                "# | Player | 🏆 | Points",
                $"🥇 | Best<br>{AchievementCatalog.ShortTitle(Achievement.WordsLearned, 1)} | 🥇2 🥉1 | 30",
                "🥈 | Me <b>(you)</b> |  | 20",
                "🥉 | Late |  | 20",
            ],
            Rows(html));
        Assert.DoesNotContain("🙈", html);

        var buttons = ((InlineKeyboardMarkup)request.ReplyMarkup!).InlineKeyboard.First().ToArray();
        Assert.Equal(["This week", "This month", "✅ Achievements"], buttons.Select(b => b.Text));
    }

    [Fact]
    public async Task Board_ShouldShowTheViewerBelowTheTop()
    {
        using var host = GetTelegramTestHost();
        var me = AddUser(host, DefaultUser.Id, "Me");
        AddAchievements(host, me, levels: 1, at: Start);
        for (var id = 2; id <= 12; id++)
            AddAchievements(host, AddUser(host, id, $"User{id}"), levels: 2, at: Start);
        await RecalculateAllAsync(host);

        var html = Html(await OpenBoardAsync(host));

        var rows = Rows(html);
        Assert.Equal(13, rows.Length);
        Assert.Equal(["…", "12 | ******* <b>(you)</b> |  | 10"], rows[^2..]);
        Assert.Contains("🙈", html);
    }

    [Fact]
    public async Task Board_ShouldInviteToPlay_WhenFewPlayers()
    {
        using var host = GetTelegramTestHost();
        AddUser(host, DefaultUser.Id, "Me");
        AddAchievements(host, AddUser(host, 2, "Other"), levels: 1, at: Start);
        await RecalculateAllAsync(host);

        var html = Html(await OpenBoardAsync(host));

        Assert.Contains("Hardly anyone has played yet.", html);
        Assert.DoesNotContain("<table", html);
    }

    private static async Task<EditMessageTextRequest> OpenBoardAsync(AppTelegramTestHost host)
    {
        await host.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = new TelegramUser { Id = DefaultUser.Id, FirstName = "Me" },
                Data = new CallbackRoutePath(TelegramRoutes.AchievementLeaderboard),
                Message = new Message { Id = 1 },
            },
        });
        return host.Requests().Single<EditMessageTextRequest>();
    }

    private static string Html(EditMessageTextRequest request) =>
        Assert.IsType<InputRichMessage>(request.RichMessage).Html!;

    private static string[] Rows(string html) =>
        Regex.Matches(html, "<tr>(.*?)</tr>")
            .Select(row => string.Join(" | ", Regex.Matches(row.Groups[1].Value, "<t[dh][^>]*>(.*?)</t[dh]>")
                .Select(cell => cell.Groups[1].Value)))
            .ToArray();

    private static async Task GrantAsync(AppTelegramTestHost host, User user)
    {
        using var scope = host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAchievementService>().GrantAsync(user.Id);
    }

    private static async Task RecalculateAllAsync(AppTelegramTestHost host)
    {
        using var scope = host.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAchievementScores>().RecalculateAllAsync();
    }

    private static UserAchievementScore GetScore(AppTelegramTestHost host, User user) =>
        host.GetFromDb(db => db.UserAchievementScores.Single(s => s.UserId == user.Id));

    private static User AddUser(
        AppTelegramTestHost host,
        long telegramId,
        string firstName,
        LeaderboardNameMode nameMode = LeaderboardNameMode.Hidden,
        Achievement? title = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            TelegramId = telegramId,
            GlobalUserId = Guid.NewGuid(),
            TelegramFirstName = firstName,
            LeaderboardName = nameMode,
            TitleAchievement = title,
            TitleLevel = title is null ? null : (byte)1,
        };
        host.InsertIntoDb(user);
        return user;
    }

    private static void AddAchievements(AppTelegramTestHost host, User user, int levels, DateTime at) =>
        host.InsertRangeIntoDb(Enumerable.Range(1, levels).Select(level => new UserAchievement
        {
            UserId = user.Id,
            Achievement = Achievement.WordsLearned,
            Level = (byte)level,
            AchievedAt = at.AddMinutes(level - 1),
        }));

    private static void AddTrophies(AppTelegramTestHost host, User user, params byte[] places)
    {
        for (var i = 0; i < places.Length; i++)
        {
            var startsAt = Start.AddMonths(i);
            host.InsertIntoDb(new UserTrophy
            {
                UserId = user.Id,
                Season = new Season
                {
                    Type = SeasonType.Month,
                    StartsAt = startsAt,
                    EndsAt = startsAt.AddMonths(1),
                    ClosedAt = startsAt.AddMonths(1),
                    Trophies = [],
                },
                Place = places[i],
                AwardedAt = startsAt.AddMonths(1),
            });
        }
    }

    private static void AddPerfectQuiz(AppTelegramTestHost host, User user)
    {
        var wordId = host.GetFromDb(db => db.Words.OrderBy(w => w.Id).First()).Id;
        host.InsertIntoDb(new UserQuiz
        {
            UserId = user.Id,
            LanguageId = DefaultContextData.GetWordLanguages().GetId("ru"),
            Status = UserQuizStatus.Finished,
            CreatedAt = Start,
            FinishedAt = Start,
            UserQuizQuestions =
            [
                new UserQuizQuestion { WordId = wordId, Status = UserQuizQuestionStatus.Correct, AnsweredAt = Start },
            ],
        });
    }
}
