using System.Diagnostics.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DateTime.Services.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Laraue.Apps.LearnLanguage.AppServices.Metrics;

/// <summary>
/// Gauges of the bot's state, read from the database: how many users there are, how many were active in the
/// last day, week and month, and how many quizzes were started and words learned in those windows. They answer
/// "what is true now" and survive a restart, which event counters cannot. Refreshed in the background, a scrape
/// only reads the last snapshot. With several replicas each publishes the same numbers, so query them with
/// <c>max()</c>.
/// </summary>
public sealed class LearnLanguageStateMetrics : BackgroundService
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);

    private static readonly (string Label, TimeSpan Window)[] Windows =
    [
        ("1d", TimeSpan.FromDays(1)),
        ("7d", TimeSpan.FromDays(7)),
        ("30d", TimeSpan.FromDays(30)),
    ];

    /// <summary>
    /// Sign-up windows of the new user funnel. A day is too short for anyone to come back.
    /// </summary>
    private static readonly (string Label, TimeSpan Window)[] FunnelWindows =
    [
        ("7d", TimeSpan.FromDays(7)),
        ("30d", TimeSpan.FromDays(30)),
    ];

    /// <summary>
    /// The most common sign-up sources get their own label value, the rest are reported as "other".
    /// </summary>
    private const int MaxFunnelSources = 10;

    private const string OtherSource = "other";

    /// <summary>
    /// A reminder counts as followed when the user did something within this time after it.
    /// </summary>
    private static readonly TimeSpan ReminderFollowUp = TimeSpan.FromHours(24);

    /// <summary>
    /// The most common Telegram languages of new users get their own label value, the rest are "other".
    /// </summary>
    private const int MaxTelegramLanguages = 10;

    /// <summary>
    /// Words are English, so English speakers have no pair "of their own"; their language is reported as
    /// supported="source".
    /// </summary>
    private const string SourceLanguage = "en";

    private const string UnknownLanguage = "unknown";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<LearnLanguageStateMetrics> _logger;

    private volatile Snapshot _snapshot = Snapshot.Empty;

    public LearnLanguageStateMetrics(
        IMeterFactory meterFactory,
        IServiceScopeFactory scopeFactory,
        IDateTimeProvider dateTimeProvider,
        ILogger<LearnLanguageStateMetrics> logger)
    {
        _scopeFactory = scopeFactory;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;

        var meter = meterFactory.Create(LearnLanguageMetrics.MeterName);

        meter.CreateObservableGauge(
            "learnlanguage.users",
            () => new Measurement<long>(_snapshot.Users),
            description: "Users registered in the bot.");

        meter.CreateObservableGauge(
            "learnlanguage.active_users",
            () => Measurements(_snapshot.ActiveUsers, "window"),
            description: "Distinct users who started a quiz, answered a quiz question or learned a word in the last day, 7 days and 30 days.");

        meter.CreateObservableGauge(
            "learnlanguage.quizzes",
            () => Measurements(_snapshot.Quizzes, "status"),
            description: "Quizzes ever started, by status (active, finished, cancelled). The total is the sum.");

        meter.CreateObservableGauge(
            "learnlanguage.quizzes_started_in_window",
            () => Measurements(_snapshot.QuizzesStarted, "window"),
            description: "Quizzes started in the last day, 7 days and 30 days.");

        meter.CreateObservableGauge(
            "learnlanguage.words_learned",
            () => new Measurement<long>(_snapshot.WordsLearned),
            description: "Translations learned by users (answered correctly in a row enough times), all time.");

        meter.CreateObservableGauge(
            "learnlanguage.words_learned_in_window",
            () => Measurements(_snapshot.WordsLearnedInWindow, "window"),
            description: "Translations learned in the last day, 7 days and 30 days.");

        meter.CreateObservableGauge(
            "learnlanguage.new_user_funnel",
            () => _snapshot.Funnel.Select(x => new Measurement<long>(
                x.Count,
                new KeyValuePair<string, object?>("window", x.Window),
                new KeyValuePair<string, object?>("step", x.Step),
                new KeyValuePair<string, object?>("source", x.Source))),
            description: "Users who signed up in the last 7 and 30 days, by how far they got: signed_up, " +
                "started_quiz, answered (at least one correct or incorrect answer), finished_quiz (reached the " +
                "results screen), returned (a quiz, an answer or a learned word on a later UTC day than the sign-up). " +
                "source is where the user came from (the /start link's source label), none without one.");

        meter.CreateObservableGauge(
            "learnlanguage.new_user_funnel_by_language",
            () => Measurements(_snapshot.FunnelByLanguage),
            description: "The same funnel as new_user_funnel, by the language of the user's Telegram app instead of " +
                "the source: telegram_language is the language part of the IETF tag, unknown without one, other " +
                "outside the 10 languages with the most sign-ups in the widest window (MIN-64).");

        meter.CreateObservableGauge(
            "learnlanguage.reminder_subscribers",
            () => new Measurement<long>(_snapshot.ReminderSubscribers),
            description: "Users with the daily reminder on who haven't blocked the bot.");

        meter.CreateObservableGauge(
            "learnlanguage.reminders_in_window",
            () => _snapshot.Reminders.Select(x => new Measurement<long>(
                x.Count,
                new KeyValuePair<string, object?>("window", x.Window),
                new KeyValuePair<string, object?>("kind", x.Kind),
                new KeyValuePair<string, object?>("outcome", x.Outcome))),
            description: "Reminders sent in the last 7 and 30 days, by kind, and how many of them were followed " +
                "(outcome=followed) by a quiz started or a question answered within 24 hours.");

        meter.CreateObservableGauge(
            "learnlanguage.active_users_by_language",
            () => Measurements(_snapshot.Languages.ActiveUsers),
            description: "Distinct users who started a quiz or answered a question in the last day, 7 days and 30 " +
                "days, by the language pair of the quiz (language is the translation language, e.g. ru for " +
                "English -> Russian). A user practising two pairs is counted in both.");

        meter.CreateObservableGauge(
            "learnlanguage.quizzes_started_by_language",
            () => Measurements(_snapshot.Languages.QuizzesStarted),
            description: "Quizzes started in the last day, 7 days and 30 days, by language pair.");

        meter.CreateObservableGauge(
            "learnlanguage.words_learned_by_language",
            () => Measurements(_snapshot.Languages.WordsLearned),
            description: "Translations learned in the last day, 7 days and 30 days, by language pair.");

        meter.CreateObservableGauge(
            "learnlanguage.users_by_language_pair",
            () => Measurements(_snapshot.Languages.UsersByPair),
            description: "Users by their default language pair, none when it isn't set. New users get the pair " +
                "of their Telegram language, so compare with active_users_by_language for what is really used.");

        meter.CreateObservableGauge(
            "learnlanguage.new_users_by_telegram_language",
            () => Measurements(_snapshot.Languages.NewUsersByTelegramLanguage),
            description: "Users who signed up in the last 7 and 30 days, by the language of their Telegram app " +
                "(the language part of the IETF tag, unknown without one, other outside the top 10). supported " +
                "is true when the bot has translations to it, false when not, source for English, unknown for unknown " +
                "and other.");

        meter.CreateObservableGauge(
            "learnlanguage.reminder_subscribers_by_origin",
            () => Measurements(_snapshot.ReminderOrigins.Subscribers),
            description: "Users with the daily reminder on who haven't blocked the bot, by how it was turned on " +
                "(MIN-81): chosen by the user, or default, turned on by the bot after the first quiz. The default " +
                "ones did not ask for it, so reminder_subscribers no longer shows interest by itself.");

        meter.CreateObservableGauge(
            "learnlanguage.daily_reminders_by_origin_in_window",
            () => Measurements(_snapshot.ReminderOrigins.Reminders),
            description: "Daily reminders sent in the last 7 and 30 days, and how many were followed (outcome=" +
                "followed) by a quiz started or a question answered within 24 hours, by origin (chosen or default) " +
                "of the user's reminder. Users who did not choose reminders follow them less, so don't compare " +
                "the default rate with reminders_in_window.");

        meter.CreateObservableGauge(
            "learnlanguage.users_blocked_bot_in_window",
            () => Measurements(_snapshot.ReminderOrigins.Blocked),
            description: "Users for whom Telegram answered that they blocked the bot in the last 7 and 30 days, by " +
                "origin: default or chosen reminder, or none for users who never had one. The bot learns about a " +
                "block only when a send fails, so it shows when it was noticed.");

        meter.CreateObservableGauge(
            "learnlanguage.reminders_turned_off_in_window",
            () => Measurements(_snapshot.ReminderOrigins.TurnedOff),
            description: "Users who turned the daily reminder off in the last 7 and 30 days, by how it was turned " +
                "on: chosen or default. Only turn-offs since MIN-81 are recorded.");

        meter.CreateObservableGauge(
            "learnlanguage.achievement_messages_off",
            () => new Measurement<long>(_snapshot.AchievementMessagesOff),
            description: "Users who turned off the messages about new achievements. They still earn them.");

        meter.CreateObservableGauge(
            "learnlanguage.user_achievements",
            () => Measurements(_snapshot.Achievements),
            description: "Users holding each level of each achievement, zeros included. A user with a silver " +
                "level also holds the bronze one, so the levels of an achievement don't add up to its holders.");
    }

    private static IEnumerable<Measurement<long>> Measurements(IEnumerable<LabeledValue> values)
        => values.Select(x => new Measurement<long>(x.Count, x.Tags));

    private static IEnumerable<Measurement<long>> Measurements(IReadOnlyDictionary<string, long> values, string label)
        => values.Select(x => new Measurement<long>(x.Value, new KeyValuePair<string, object?>(label, x.Key)));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);

        do
        {
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The gauges keep their last values; the next tick tries again.
                _logger.LogWarning(ex, "Refreshing the Language Bot state metrics failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        var now = _dateTimeProvider.UtcNow;

        var users = await context.Users.LongCountAsync(cancellationToken);

        var quizzes = await context.UserQuizzes
            .GroupBy(x => x.Status)
            .Select(x => new { Status = x.Key, Count = x.LongCount() })
            .ToListAsync(cancellationToken);

        var wordsLearned = await context.LearnedTranslations
            .LongCountAsync(x => x.LearnedAt != null, cancellationToken);

        var activeUsers = new Dictionary<string, long>();
        var quizzesStarted = new Dictionary<string, long>();
        var wordsLearnedInWindow = new Dictionary<string, long>();

        foreach (var (label, window) in Windows)
        {
            var since = now - window;

            var quizStarters = context.UserQuizzes
                .Where(x => x.CreatedAt >= since)
                .Select(x => x.UserId);

            var answerers = context.UserQuizQuestions
                .Where(x => x.AnsweredAt >= since)
                .Select(x => x.Quiz.UserId);

            var learners = context.LearnedTranslations
                .Where(x => x.LearnedAt >= since)
                .Select(x => x.UserId);

            activeUsers[label] = await quizStarters
                .Union(answerers)
                .Union(learners)
                .LongCountAsync(cancellationToken);

            quizzesStarted[label] = await context.UserQuizzes
                .LongCountAsync(x => x.CreatedAt >= since, cancellationToken);

            wordsLearnedInWindow[label] = await context.LearnedTranslations
                .LongCountAsync(x => x.LearnedAt >= since, cancellationToken);
        }

        var (funnel, funnelByLanguage) = await GetFunnelAsync(context, now, cancellationToken);

        var reminderSubscribers = await context.Users
            .LongCountAsync(u => u.ReminderTime != null && u.BotBlockedAt == null, cancellationToken);

        var reminders = new List<ReminderMeasurement>();
        foreach (var (label, window) in FunnelWindows)
        {
            var since = now - window;
            foreach (var kind in Enum.GetValues<ReminderKind>())
            {
                var sent = context.Reminders.Where(r => r.SentAt >= since && r.Kind == kind);
                var kindLabel = kind.ToString().ToLowerInvariant();

                reminders.Add(new ReminderMeasurement(
                    label, kindLabel, "sent", await sent.LongCountAsync(cancellationToken)));
                reminders.Add(new ReminderMeasurement(
                    label,
                    kindLabel,
                    "followed",
                    await sent.LongCountAsync(r =>
                        context.UserQuizzes.Any(q =>
                            q.UserId == r.UserId
                            && q.CreatedAt >= r.SentAt
                            && q.CreatedAt < r.SentAt + ReminderFollowUp)
                        || context.UserQuizQuestions.Any(q =>
                            q.Quiz.UserId == r.UserId
                            && q.AnsweredAt >= r.SentAt
                            && q.AnsweredAt < r.SentAt + ReminderFollowUp),
                        cancellationToken)));
            }
        }

        var reminderOrigins = await GetReminderOriginsAsync(context, now, cancellationToken);

        var languages = await GetLanguageStatsAsync(context, now, cancellationToken);

        var achievementMessagesOff = await context.Users
            .LongCountAsync(u => u.AchievementMessagesOff, cancellationToken);

        var achievements = await GetAchievementsAsync(context, cancellationToken);

        _snapshot = new Snapshot(
            users,
            activeUsers,
            Enum.GetValues<UserQuizStatus>().ToDictionary(
                x => x.ToString().ToLowerInvariant(),
                x => quizzes.SingleOrDefault(q => q.Status == x)?.Count ?? 0),
            quizzesStarted,
            wordsLearned,
            wordsLearnedInWindow,
            funnel,
            funnelByLanguage,
            reminderSubscribers,
            reminders,
            reminderOrigins,
            languages,
            achievementMessagesOff,
            achievements);
    }

    private const string DefaultOrigin = "default";
    private const string ChosenOrigin = "chosen";
    private const string NoReminderOrigin = "none";

    private static string Origin(bool onByDefault) => onByDefault ? DefaultOrigin : ChosenOrigin;

    private static async Task<ReminderOriginStats> GetReminderOriginsAsync(
        DatabaseContext context,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var subscribers = (await context.Users
                .Where(u => u.ReminderTime != null && u.BotBlockedAt == null)
                .GroupBy(u => u.ReminderOnByDefault)
                .Select(g => new { Default = g.Key, Count = g.LongCount() })
                .ToListAsync(cancellationToken))
            .ToDictionary(x => Origin(x.Default), x => x.Count);

        var reminders = new List<LabeledValue>();
        var blocked = new List<LabeledValue>();
        var turnedOff = new List<LabeledValue>();
        foreach (var (label, window) in FunnelWindows)
        {
            var since = now - window;

            var sent = context.Reminders.Where(r => r.SentAt >= since && r.Kind == ReminderKind.Daily);
            foreach (var onByDefault in new[] { false, true })
            {
                var sentToOrigin = sent.Where(r => r.User!.ReminderOnByDefault == onByDefault);
                reminders.Add(LabeledValue.Of(
                    await sentToOrigin.LongCountAsync(cancellationToken),
                    ("window", label), ("outcome", "sent"), ("origin", Origin(onByDefault))));
                reminders.Add(LabeledValue.Of(
                    await sentToOrigin.LongCountAsync(r =>
                        context.UserQuizzes.Any(q =>
                            q.UserId == r.UserId
                            && q.CreatedAt >= r.SentAt
                            && q.CreatedAt < r.SentAt + ReminderFollowUp)
                        || context.UserQuizQuestions.Any(q =>
                            q.Quiz.UserId == r.UserId
                            && q.AnsweredAt >= r.SentAt
                            && q.AnsweredAt < r.SentAt + ReminderFollowUp),
                        cancellationToken),
                    ("window", label), ("outcome", "followed"), ("origin", Origin(onByDefault))));

                turnedOff.Add(LabeledValue.Of(
                    await context.Users.LongCountAsync(
                        u => u.ReminderTurnedOffAt >= since && u.ReminderOnByDefault == onByDefault,
                        cancellationToken),
                    ("window", label), ("origin", Origin(onByDefault))));
            }

            var blockedUsers = context.Users.Where(u => u.BotBlockedAt >= since);
            blocked.Add(LabeledValue.Of(
                await blockedUsers.LongCountAsync(u => u.ReminderOnByDefault, cancellationToken),
                ("window", label), ("origin", DefaultOrigin)));
            blocked.Add(LabeledValue.Of(
                await blockedUsers.LongCountAsync(
                    u => !u.ReminderOnByDefault && (u.ReminderTime != null || u.ReminderTurnedOffAt != null),
                    cancellationToken),
                ("window", label), ("origin", ChosenOrigin)));
            blocked.Add(LabeledValue.Of(
                await blockedUsers.LongCountAsync(
                    u => !u.ReminderOnByDefault && u.ReminderTime == null && u.ReminderTurnedOffAt == null,
                    cancellationToken),
                ("window", label), ("origin", NoReminderOrigin)));
        }

        return new ReminderOriginStats(
            [
                LabeledValue.Of(subscribers.GetValueOrDefault(ChosenOrigin), ("origin", ChosenOrigin)),
                LabeledValue.Of(subscribers.GetValueOrDefault(DefaultOrigin), ("origin", DefaultOrigin)),
            ],
            reminders,
            blocked,
            turnedOff);
    }

    private static async Task<LabeledValue[]> GetAchievementsAsync(
        DatabaseContext context,
        CancellationToken cancellationToken)
    {
        var held = await context.UserAchievements
            .GroupBy(x => new { x.Achievement, x.Level })
            .Select(g => new { g.Key.Achievement, g.Key.Level, Count = g.LongCount() })
            .ToDictionaryAsync(x => (x.Achievement, x.Level), x => x.Count, cancellationToken);

        // Every level of the catalog gets a value, so a level nobody has reached yet shows as zero.
        return AchievementCatalog.All.Values
            .SelectMany(a => Enumerable.Range(1, a.Thresholds.Length).Select(level => LabeledValue.Of(
                held.GetValueOrDefault((a.Achievement, (byte)level)),
                ("achievement", a.Achievement.ToString()),
                ("level", level.ToString()))))
            .ToArray();
    }

    private static async Task<(FunnelMeasurement[] BySource, LabeledValue[] ByLanguage)> GetFunnelAsync(
        DatabaseContext context,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var rowsByWindow = new List<(string Window, FunnelRow[] Rows)>();
        foreach (var (label, window) in FunnelWindows)
        {
            rowsByWindow.Add((label, await GetFunnelRowsAsync(context, now - window, cancellationToken)));
        }

        // Keep the label set small and the same in every window: the sources with the most sign-ups in the
        // widest window.
        var topSources = rowsByWindow[^1].Rows
            .GroupBy(x => x.Source)
            .OrderByDescending(g => g.Sum(x => x.SignedUp))
            .ThenBy(g => g.Key)
            .Take(MaxFunnelSources)
            .Select(g => g.Key)
            .ToHashSet();

        var bySource = rowsByWindow
            .SelectMany(w => w.Rows
                .GroupBy(x => topSources.Contains(x.Source) ? x.Source : OtherSource)
                .SelectMany(g => new[]
                {
                    new FunnelMeasurement(w.Window, "signed_up", g.Key, g.Sum(x => x.SignedUp)),
                    new FunnelMeasurement(w.Window, "started_quiz", g.Key, g.Sum(x => x.StartedQuiz)),
                    new FunnelMeasurement(w.Window, "answered", g.Key, g.Sum(x => x.Answered)),
                    new FunnelMeasurement(w.Window, "finished_quiz", g.Key, g.Sum(x => x.FinishedQuiz)),
                    new FunnelMeasurement(w.Window, "returned", g.Key, g.Sum(x => x.Returned)),
                }))
            .ToArray();

        // The same rule for the languages: the ones with the most sign-ups in the widest window, the rest "other".
        var topLanguages = rowsByWindow[^1].Rows
            .GroupBy(x => x.Language)
            .OrderByDescending(g => g.Sum(x => x.SignedUp))
            .ThenBy(g => g.Key)
            .Take(MaxTelegramLanguages)
            .Select(g => g.Key)
            .ToHashSet();

        var byLanguage = rowsByWindow
            .SelectMany(w => w.Rows
                .GroupBy(x => topLanguages.Contains(x.Language) ? x.Language : OtherSource)
                .SelectMany(g => new (string Step, long Count)[]
                    {
                        ("signed_up", g.Sum(x => x.SignedUp)),
                        ("started_quiz", g.Sum(x => x.StartedQuiz)),
                        ("answered", g.Sum(x => x.Answered)),
                        ("finished_quiz", g.Sum(x => x.FinishedQuiz)),
                        ("returned", g.Sum(x => x.Returned)),
                    }
                    .Select(step => LabeledValue.Of(
                        step.Count,
                        ("window", w.Window),
                        ("step", step.Step),
                        ("telegram_language", g.Key)))))
            .ToArray();

        return (bySource, byLanguage);
    }

    private static async Task<FunnelRow[]> GetFunnelRowsAsync(
        DatabaseContext context,
        DateTime since,
        CancellationToken cancellationToken)
    {
        // The source is User.SignUpSource: the /start link's source label (MIN-47), none without one.
        // Activity is what active_users counts: a quiz started, a question answered or a word learned.
        var sql = $$"""
            WITH cohort AS (
                SELECT u.id, u.created_at,
                    COALESCE(u.sign_up_source, 'none') AS source,
                    -- The language part of the IETF tag, as new_users_by_telegram_language takes it.
                    COALESCE(NULLIF(lower(split_part(u.telegram_language_code, '-', 1)), ''), '{{UnknownLanguage}}') AS language
                FROM users u
                WHERE u.created_at >= @since
            ),
            activity AS (
                SELECT q.user_id, q.created_at AS at FROM user_quizzes q
                UNION ALL
                SELECT q.user_id, qq.answered_at FROM user_quiz_questions qq JOIN user_quizzes q ON q.id = qq.quiz_id
                WHERE qq.answered_at IS NOT NULL
                UNION ALL
                SELECT lt.user_id, lt.learned_at FROM learned_translations lt
                WHERE lt.learned_at IS NOT NULL
            )
            SELECT c.source, c.language,
                count(*),
                count(*) FILTER (WHERE EXISTS (
                    SELECT 1 FROM user_quizzes q WHERE q.user_id = c.id)),
                count(*) FILTER (WHERE EXISTS (
                    SELECT 1 FROM user_quizzes q JOIN user_quiz_questions qq ON qq.quiz_id = q.id
                    WHERE q.user_id = c.id AND qq.status IN ({{(int)UserQuizQuestionStatus.Correct}}, {{(int)UserQuizQuestionStatus.Incorrect}}))),
                count(*) FILTER (WHERE EXISTS (
                    SELECT 1 FROM user_quizzes q WHERE q.user_id = c.id AND q.status = {{(int)UserQuizStatus.Finished}})),
                count(*) FILTER (WHERE EXISTS (
                    SELECT 1 FROM activity a
                    WHERE a.user_id = c.id AND a.at >= date_trunc('day', c.created_at) + interval '1 day'))
            FROM cohort c
            GROUP BY c.source, c.language
            """;

        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "since";
            parameter.Value = since;
            command.Parameters.Add(parameter);

            var rows = new List<FunnelRow>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new FunnelRow(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetInt64(2),
                    reader.GetInt64(3),
                    reader.GetInt64(4),
                    reader.GetInt64(5),
                    reader.GetInt64(6)));
            }

            return rows.ToArray();
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private static async Task<LanguageStats> GetLanguageStatsAsync(
        DatabaseContext context,
        DateTime now,
        CancellationToken cancellationToken)
    {
        // The pairs the bot has translations for; each gets a value in every window, zeros included.
        var pairs = await context.Translations
            .Select(t => new { t.LanguageId, t.Language.Name })
            .Distinct()
            .ToDictionaryAsync(x => x.LanguageId, x => x.Name, cancellationToken);

        var activeUsers = new List<LabeledValue>();
        var quizzesStarted = new List<LabeledValue>();
        var wordsLearned = new List<LabeledValue>();
        foreach (var (label, window) in Windows)
        {
            var since = now - window;

            var users = await context.UserQuizzes
                .Where(q => q.CreatedAt >= since)
                .Select(q => new { q.LanguageId, q.UserId })
                .Union(context.UserQuizQuestions
                    .Where(x => x.AnsweredAt >= since)
                    .Select(x => new { x.Quiz.LanguageId, x.Quiz.UserId }))
                .GroupBy(x => x.LanguageId)
                .Select(g => new { LanguageId = g.Key, Count = g.LongCount() })
                .ToDictionaryAsync(x => x.LanguageId, x => x.Count, cancellationToken);

            var quizzes = await context.UserQuizzes
                .Where(q => q.CreatedAt >= since)
                .GroupBy(q => q.LanguageId)
                .Select(g => new { LanguageId = g.Key, Count = g.LongCount() })
                .ToDictionaryAsync(x => x.LanguageId, x => x.Count, cancellationToken);

            var learned = await context.LearnedTranslations
                .Where(t => t.LearnedAt >= since)
                .GroupBy(t => t.LanguageId)
                .Select(g => new { LanguageId = g.Key, Count = g.LongCount() })
                .ToDictionaryAsync(x => x.LanguageId, x => x.Count, cancellationToken);

            foreach (var (languageId, name) in pairs)
            {
                activeUsers.Add(LabeledValue.Of(users.GetValueOrDefault(languageId), ("window", label), ("language", name)));
                quizzesStarted.Add(LabeledValue.Of(quizzes.GetValueOrDefault(languageId), ("window", label), ("language", name)));
                wordsLearned.Add(LabeledValue.Of(learned.GetValueOrDefault(languageId), ("window", label), ("language", name)));
            }
        }

        var usersByPair = (await context.Users
                .GroupBy(u => u.LanguageToLearnId)
                .Select(g => new { LanguageId = g.Key, Count = g.LongCount() })
                .ToListAsync(cancellationToken))
            .Select(x => LabeledValue.Of(
                x.Count,
                ("language", x.LanguageId is { } id ? pairs.GetValueOrDefault(id, "unknown") : "none")))
            .ToArray();

        // A few hundred rows at most, so the language part of the tag is taken here rather than in SQL.
        var widestWindow = FunnelWindows.Max(x => x.Window);
        var newUsers = await context.Users
            .Where(u => u.CreatedAt >= now - widestWindow)
            .Select(u => new { u.CreatedAt, u.TelegramLanguageCode })
            .ToListAsync(cancellationToken);

        var newUserLanguages = newUsers
            .Select(u => (
                u.CreatedAt,
                Language: string.IsNullOrEmpty(u.TelegramLanguageCode)
                    ? UnknownLanguage
                    : u.TelegramLanguageCode.Split('-')[0].ToLowerInvariant()))
            .ToArray();

        var topLanguages = newUserLanguages
            .GroupBy(x => x.Language)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Take(MaxTelegramLanguages)
            .Select(g => g.Key)
            .ToHashSet();

        var supportedNames = pairs.Values.ToHashSet();
        var newUsersByTelegramLanguage = FunnelWindows
            .SelectMany(w => newUserLanguages
                .Where(x => x.CreatedAt >= now - w.Window)
                .GroupBy(x => topLanguages.Contains(x.Language) ? x.Language : OtherSource)
                .Select(g => LabeledValue.Of(
                    g.LongCount(),
                    ("window", w.Label),
                    ("telegram_language", g.Key),
                    ("supported", g.Key switch
                    {
                        SourceLanguage => "source",
                        UnknownLanguage or OtherSource => "unknown",
                        _ => supportedNames.Contains(g.Key) ? "true" : "false",
                    }))))
            .ToArray();

        return new LanguageStats(
            activeUsers,
            quizzesStarted,
            wordsLearned,
            usersByPair,
            newUsersByTelegramLanguage);
    }

    private sealed record LabeledValue(long Count, KeyValuePair<string, object?>[] Tags)
    {
        public static LabeledValue Of(long count, params (string Key, string Value)[] tags) =>
            new(count, tags.Select(t => new KeyValuePair<string, object?>(t.Key, t.Value)).ToArray());
    }

    private sealed record ReminderOriginStats(
        IReadOnlyList<LabeledValue> Subscribers,
        IReadOnlyList<LabeledValue> Reminders,
        IReadOnlyList<LabeledValue> Blocked,
        IReadOnlyList<LabeledValue> TurnedOff)
    {
        public static readonly ReminderOriginStats Empty = new([], [], [], []);
    }

    private sealed record LanguageStats(
        IReadOnlyList<LabeledValue> ActiveUsers,
        IReadOnlyList<LabeledValue> QuizzesStarted,
        IReadOnlyList<LabeledValue> WordsLearned,
        IReadOnlyList<LabeledValue> UsersByPair,
        IReadOnlyList<LabeledValue> NewUsersByTelegramLanguage)
    {
        public static readonly LanguageStats Empty = new([], [], [], [], []);
    }

    private sealed record FunnelRow(
        string Source,
        string Language,
        long SignedUp,
        long StartedQuiz,
        long Answered,
        long FinishedQuiz,
        long Returned);

    private sealed record FunnelMeasurement(string Window, string Step, string Source, long Count);

    private sealed record ReminderMeasurement(string Window, string Kind, string Outcome, long Count);

    private sealed record Snapshot(
        long Users,
        IReadOnlyDictionary<string, long> ActiveUsers,
        IReadOnlyDictionary<string, long> Quizzes,
        IReadOnlyDictionary<string, long> QuizzesStarted,
        long WordsLearned,
        IReadOnlyDictionary<string, long> WordsLearnedInWindow,
        IReadOnlyList<FunnelMeasurement> Funnel,
        IReadOnlyList<LabeledValue> FunnelByLanguage,
        long ReminderSubscribers,
        IReadOnlyList<ReminderMeasurement> Reminders,
        ReminderOriginStats ReminderOrigins,
        LanguageStats Languages,
        long AchievementMessagesOff,
        IReadOnlyList<LabeledValue> Achievements)
    {
        public static readonly Snapshot Empty = new(
            0,
            new Dictionary<string, long>(),
            new Dictionary<string, long>(),
            new Dictionary<string, long>(),
            0,
            new Dictionary<string, long>(),
            [],
            [],
            0,
            [],
            ReminderOriginStats.Empty,
            LanguageStats.Empty,
            0,
            []);
    }
}
