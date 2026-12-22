using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using System.Globalization;
using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Services.Contracts;
using Laraue.Core.DateTime.Services.Abstractions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Apps.LearnLanguage.AppServices.Repositories;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Utils;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Laraue.Apps.LearnLanguage.AppServices.Services;

public class StatsService(
    ITelegramBotClient client,
    IStatsRepository statsRepository,
    IAdminRepository adminRepository,
    IDateTimeProvider dateTimeProvider,
    IBotUsernameProvider botUsernameProvider,
    IAchievementService achievementService) : IStatsService
{
    private const int BarLength = 10;
    private const int LeaderboardSize = 10;

    // Fewer players than this and a ranking means little, so the board invites to play instead.
    private const int MinLeaderboardPlayers = 3;

    public async Task SendStatsAsync(ReplyData replyData, StatsRequest request, CancellationToken ct = default)
    {
        var progress = await statsRepository.GetProgressAsync(
            replyData.UserId,
            request.LanguageToLearnId,
            dateTimeProvider.UtcNow,
            ct);

        var tmb = new TelegramMessageBuilder();
        if (progress is null)
        {
            tmb.AppendRow(Stats.NoPractice)
                .AddInlineKeyboardButtons([
                    InlineKeyboardButton.WithCallbackData(QuizMode.ButtonName, TelegramRoutes.CurrentQuiz)
                ])
                .AddBackMenuButton(TelegramRoutes.Results)
                .AddMainMenuButton();
            await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
            return;
        }

        tmb.AppendRow($"<b>{string.Format(Stats.Title, LanguageNames.Pair(progress.LanguageCode))}</b>")
            .AppendRow();

        if (progress.StreakDays > 0)
            tmb.AppendRow(string.Format(Stats.Streak, progress.StreakDays));
        tmb.AppendRow(string.Format(
            Stats.Achievements,
            await achievementService.CountHeldAsync(replyData.UserId, ct),
            AchievementCatalog.LevelsCount));
        if (progress.WeekQuizzes > 0 || progress.WeekAnswers > 0)
            tmb.AppendRow(string.Format(
                Stats.Week,
                progress.WeekQuizzes,
                progress.WeekAnswers,
                Percent(progress.WeekCorrectAnswers, progress.WeekAnswers)));

        tmb.AppendRow()
            .AppendRow(string.Format(Stats.Learned, Number(progress.Learned)))
            .AppendRow(string.Format(Stats.InProgress, Number(progress.InProgress)))
            .AppendRow(string.Format(Stats.NotStarted, Number(progress.Total - progress.Learned - progress.InProgress)))
            .AppendRow()
            .AppendRow(Stats.ByLevel);

        // Monospace, so the bars and numbers line up.
        var totalWidth = progress.Levels.Max(l => l.Total.ToString().Length);
        var levelRows = progress.Levels.Select(l =>
        {
            var percent = l.Total == 0 ? 0 : l.Learned * 100.0 / l.Total;
            var filled = (int)Math.Round(percent / 100 * BarLength);
            var bar = new string('▓', filled) + new string('░', BarLength - filled);
            var counts = $"{l.Learned}/{l.Total}".PadLeft(totalWidth * 2 + 1);
            // A decimal below 10%, so the first learned words don't show as 0%.
            var shownPercent = percent is > 0 and < 10
                ? percent.ToString("0.0", CultureInfo.CurrentUICulture)
                : percent.ToString("0", CultureInfo.CurrentUICulture);
            return $"{l.Level} {bar} {shownPercent + "%",5} {counts}";
        });
        tmb.AppendRow($"<pre>{string.Join("\n", levelRows)}</pre>")
            .AppendRow()
            .AppendRow(Stats.PerDay)
            .AppendRow(string.Join(" · ", progress.LastDays.Select(d =>
                $"{CultureInfo.CurrentUICulture.DateTimeFormat.GetShortestDayName(d.Date.DayOfWeek)} {d.Learned}")));

        if (progress.Alphabets.Count > 0)
        {
            tmb.AppendRow()
                .AppendRow(Resources.Alphabet.Heading);
            foreach (var alphabet in progress.Alphabets)
            {
                tmb.AppendRow(string.Format(
                    Resources.Alphabet.ScriptProgress,
                    Resources.Alphabet.ResourceManager.GetString($"Script_{alphabet.ScriptName}") ?? alphabet.ScriptName,
                    alphabet.Learned,
                    alphabet.Total));
            }
        }

        if (progress.MostMissed.Count > 0)
        {
            tmb.AppendRow()
                .AppendRow(string.Format(
                    Stats.MostMissed,
                    string.Join(" · ", progress.MostMissed.Select(w => $"{w.Word} ✗{w.Misses}"))));
        }

        var pair = new SelectedTranslation(progress.LanguageId);
        var quizButtons = new List<InlineKeyboardButton>();
        if (progress.MostMissed.Count > 0)
        {
            quizButtons.Add(new CallbackRoutePath(TelegramRoutes.ReviewQuiz, RouteMethod.Post)
                .WithTranslationDirection(pair)
                .ToInlineKeyboardButton(Buttons.ReviewMissed));
        }
        quizButtons.Add(new CallbackRoutePath(TelegramRoutes.StartQuiz, RouteMethod.Post)
            .WithTranslationDirection(pair)
            .ToInlineKeyboardButton(QuizMode.ButtonName));
        tmb.AddInlineKeyboardButtons(quizButtons);

        if (progress.Alphabets.Count > 0)
        {
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.Alphabet)
                    .WithTranslationDirection(pair)
                    .ToInlineKeyboardButton(Resources.Alphabet.ButtonName)
            ]);
        }

        if (await botUsernameProvider.GetUsernameAsync(ct) is { } botUsername)
        {
            tmb.AddInlineKeyboardButtons([
                InlineKeyboardButton.WithUrl(Buttons.ShareProgress, GetShareUrl(progress, botUsername))
            ]);
        }

        // Other pairs the user has practised, to switch the screen to them.
        foreach (var other in LanguageNames.OrderByName(
                     progress.PracticedPairs.Where(p => p.LanguageId != progress.LanguageId),
                     p => p.LanguageCode))
        {
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.Stat)
                    .WithTranslationDirection(new SelectedTranslation(other.LanguageId))
                    .ToInlineKeyboardButton($"📊 {LanguageNames.Pair(other.LanguageCode)}")
            ]);
        }

        tmb.AddBackMenuButton(TelegramRoutes.Results).AddMainMenuButton();
        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task SendLeaderboardAsync(
        ReplyData replyData,
        LeaderboardRequest request,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(dateTimeProvider.UtcNow);
        var since = request.Month
            ? new DateOnly(today.Year, today.Month, 1)
            : today.AddDays(-((7 + (int)today.DayOfWeek - (int)DayOfWeek.Monday) % 7));
        var board = await statsRepository.GetLeaderboardAsync(
            replyData.UserId,
            since.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            LeaderboardSize,
            ct);

        // A rich message (MIN-49): the board is a table, so places, points and percents line up in columns.
        var tmb = new TelegramMessageBuilder();
        // The title is plain text, like on the achievements screen.
        tmb.AppendRow(string.Format(
                Stats.Leaderboard_Title,
                request.Month ? Stats.Leaderboard_Month : Stats.Leaderboard_Week))
            .AppendRow($"<p>{Stats.Leaderboard_Scoring}</p>");

        var rows = new List<string>();
        if (board.PlayersCount < MinLeaderboardPlayers)
        {
            tmb.AppendRow($"<p>{Stats.Leaderboard_FewPlayers}</p>");
            if (board.Me is { } me)
                rows.Add(LeaderboardRow(me, replyData.UserId));
        }
        else
        {
            rows.AddRange(board.Top.Select(row => LeaderboardRow(row, replyData.UserId)));
            // Below the shown rows, or tied with the last of them but listed after.
            if (board.Me is { } me && board.Top.All(r => r.UserId != me.UserId))
            {
                rows.Add("<tr><td colspan=\"5\" align=\"center\">…</td></tr>");
                rows.Add(LeaderboardRow(me, replyData.UserId));
            }
        }

        if (rows.Count > 0)
        {
            tmb.AppendRow("<table bordered compact>")
                .AppendRow($"<tr><th>#</th><th>Δ</th><th>{Stats.Leaderboard_Player}</th>" +
                           $"<th align=\"right\">{Stats.Leaderboard_Points}</th>" +
                           $"<th align=\"right\">{Stats.Leaderboard_Correct}</th></tr>")
                .AppendRows(rows)
                .AppendRow("</table>");
        }

        if (board.Me is { } my && LeaderboardNames.GetName(my.NameMode, my.Profile) is null)
            tmb.AppendRow($"<footer>{Stats.Leaderboard_NameHidden}</footer>");

        AddLeaderboardButtons(tmb, request.Month ? LeaderboardTab.Month : LeaderboardTab.Week);

        await client.EditRichMessageAsync(replyData, tmb, cancellationToken: ct);
    }

    public async Task SendAchievementLeaderboardAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var board = await statsRepository.GetAchievementLeaderboardAsync(replyData.UserId, LeaderboardSize, ct);

        var tmb = new TelegramMessageBuilder();
        tmb.AppendRow(string.Format(Stats.Leaderboard_Title, Stats.Leaderboard_Achievements))
            .AppendRow($"<p>{string.Format(Stats.Leaderboard_AchievementScoring, AchievementCatalog.PointsPerLevel)}</p>");

        var rows = new List<string>();
        if (board.PlayersCount < MinLeaderboardPlayers)
        {
            tmb.AppendRow($"<p>{Stats.Leaderboard_FewPlayers}</p>");
            if (board.Me is { } me)
                rows.Add(AchievementRow(me, replyData.UserId));
        }
        else
        {
            rows.AddRange(board.Top.Select(row => AchievementRow(row, replyData.UserId)));
            if (board.Me is { } me && board.Top.All(r => r.UserId != me.UserId))
            {
                rows.Add("<tr><td colspan=\"4\" align=\"center\">…</td></tr>");
                rows.Add(AchievementRow(me, replyData.UserId));
            }
        }

        if (rows.Count > 0)
        {
            tmb.AppendRow("<table bordered compact>")
                .AppendRow($"<tr><th>#</th><th>{Stats.Leaderboard_Player}</th><th>🏆</th>" +
                           $"<th align=\"right\">{Stats.Leaderboard_Points}</th></tr>")
                .AppendRows(rows)
                .AppendRow("</table>");
        }

        if (board.Me is { } my && LeaderboardNames.GetName(my.NameMode, my.Profile) is null)
            tmb.AppendRow($"<footer>{Stats.Leaderboard_NameHidden}</footer>");

        AddLeaderboardButtons(tmb, LeaderboardTab.Achievements);

        await client.EditRichMessageAsync(replyData, tmb, cancellationToken: ct);
    }

    private enum LeaderboardTab
    {
        Week,
        Month,
        Achievements,
    }

    // The boards to switch between, then the way out: the same under each of them.
    private static void AddLeaderboardButtons(TelegramMessageBuilder tmb, LeaderboardTab current)
    {
        var periodPath = new CallbackRoutePath(TelegramRoutes.Leaderboard);
        tmb.AddInlineKeyboardButtons([
            periodPath
                .WithQueryParameter(ParameterNames.Month, false)
                .ToInlineKeyboardButton(Selected(Buttons.Leaderboard_Week, current == LeaderboardTab.Week)),
            periodPath
                .WithQueryParameter(ParameterNames.Month, true)
                .ToInlineKeyboardButton(Selected(Buttons.Leaderboard_Month, current == LeaderboardTab.Month)),
            InlineKeyboardButton.WithCallbackData(
                Selected(Buttons.Leaderboard_Achievements, current == LeaderboardTab.Achievements),
                TelegramRoutes.AchievementLeaderboard),
        ]);
        tmb.AddInlineKeyboardButtons([
            InlineKeyboardButton.WithCallbackData(Buttons.Stat, TelegramRoutes.Stat)
        ]);
        tmb.AddBackMenuButton(TelegramRoutes.Results).AddMainMenuButton();
    }

    private static string AchievementRow(AchievementLeaderboardRow row, Guid viewerId)
    {
        var name = NameCell(row.UserId == viewerId, row.NameMode, row.Profile, row.Title);
        var trophies = string.Join(" ", row.Trophies.Select(t => $"{Place(t.Place)}{t.Count}"));

        return $"<tr><td align=\"center\">{Place(row.Rank)}</td><td>{name}</td>" +
               $"<td align=\"center\">{trophies}</td><td align=\"right\">{Number(row.Points)}</td></tr>";
    }

    private static string Place(int place) => place switch
    {
        1 => "🥇",
        2 => "🥈",
        3 => "🥉",
        _ => place.ToString(CultureInfo.InvariantCulture),
    };

    private static string NameCell(
        bool isViewer,
        LeaderboardNameMode nameMode,
        TelegramProfile profile,
        AchievementLevel? title)
    {
        // The viewer sees their own name as others do, to know how they look on the board.
        var name = LeaderboardNames.Format(nameMode, profile);
        if (isViewer)
            name += $" <b>{Stats.Leaderboard_You}</b>";
        // The title is on the next line under the name, in the same cell and so in the same table row.
        if (title is not null)
            name += $"<br>{AchievementCatalog.ShortTitle(title.Achievement, title.Level)}";
        return name;
    }

    private static string LeaderboardRow(LeaderboardRow row, Guid viewerId)
    {
        var place = Place(row.Rank);
        var name = NameCell(row.UserId == viewerId, row.NameMode, row.Profile, row.Title);

        // Moves since yesterday (LAN-56): places gained or lost, a new icon for a player who wasn't on the board.
        // A column of its own (the header is the delta sign, no translation): on mobile a change after the place
        // wraps and the two lines don't align.
        var change = row.IsNew
            ? "🆕"
            : row.PreviousRank is { } previous && previous != row.Rank
                ? previous > row.Rank ? $"↑{previous - row.Rank}" : $"↓{row.Rank - previous}"
                : "";

        return $"<tr><td align=\"center\">{place}</td><td align=\"center\">{change}</td><td>{name}</td>" +
               $"<td align=\"right\">{Number(row.Points)}</td>" +
               $"<td align=\"right\">{Percent(row.Correct, row.Answers)}%</td></tr>";
    }

    private static string Selected(string title, bool selected) => selected ? $"✅ {title}" : title;

    /// <summary>
    /// A Telegram share link: Telegram opens its share dialog with this message and a link to the bot. The link's
    /// start parameter is the UTM label source=share, so users who join through it show up in the funnel.
    /// </summary>
    private static string GetShareUrl(ProgressStats progress, string botUsername)
    {
        var text = progress.Learned switch
        {
            0 => string.Format(Stats.ShareTextNoWords, botUsername),
            1 => string.Format(Stats.ShareTextFirstWord, botUsername),
            _ => string.Format(Stats.ShareText, Number(progress.Learned), botUsername),
        };
        if (progress.StreakDays > 1)
            text += string.Format(Stats.ShareStreak, progress.StreakDays);

        return ShareLinks.Create(botUsername, UtmSources.Share, text);
    }

    // 100% only when every answer is right and 0% only when none is (MIN-60): 208 of 209 is 99%, not 100%.
    private static int Percent(int part, int total) => total == 0
        ? 0
        : Math.Clamp((int)Math.Round(part * 100.0 / total), part == 0 ? 0 : 1, part == total ? 100 : 99);

    private static string Number(int value) => value.ToString("N0", CultureInfo.CurrentUICulture);

    public async Task SendAdminStatsAsync(ChatId telegramId, CancellationToken ct = default)
    {
        var stats = await adminRepository.GetStatsAsync(ct);
        
        var tmb = new TelegramMessageBuilder();
        tmb.AppendRow($"<b>{Stats.AdminStats_Title}</b>");
        tmb.AppendRow();
        
        tmb.AppendRow($"<b>{string.Format(Stats.AdminStats_TotalUsers, stats.TotalUsersCount)}</b>");
        foreach (var registeredUsers in stats.RegisteredUsers)
        {
            tmb.AppendRow($"{registeredUsers.Date:d} (+{registeredUsers.Count})");
        }
        
        tmb
            .AppendRow()
            .AppendRow($"<b>Total users started quiz: {stats.UsersHaveAnyQuizCount}</b>")
            .AppendRow($"<b>Total users started quiz this week: {stats.ActiveWeekUsersCount}</b>");
        
        await client.SendTextMessageAsync(telegramId, tmb, parseMode: ParseMode.Html, cancellationToken: ct);
    }
}