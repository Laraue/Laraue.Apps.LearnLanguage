using System.Diagnostics.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Identity;
using Laraue.Apps.LearnLanguage.AppServices.Metrics;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Apps.LearnLanguage.Host;
using Laraue.Apps.Identity.Internal.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

[Collection("IntegrationTest")]
public class MetricsTests : IAsyncLifetime
{
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddJsonFile("appsettings.json");
        builder
            .AddTelegramOptions("Telegram")
            .AddIdentityServices()
            .AddApplicationServices()
            .AddDatabaseServices("Postgre");
        builder.Services.Replace(
            ServiceDescriptor.Singleton<UserIdentityService.UserIdentityServiceClient, FakeUserIdentityServiceClient>());
        builder.Services.AddSingleton<LearnLanguageStateMetrics>();
        _provider = builder.Services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DictionarySync>().SyncAsync();
        await db.Users.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseContext>().Users.ExecuteDeleteAsync();
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task StateMetrics_CountUsersAndActivityByWindow()
    {
        var now = DateTime.UtcNow;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var language = await db.Languages.OrderBy(x => x.Id).FirstAsync();
            var word = await db.Words.OrderBy(x => x.Id).FirstAsync();
            var translation = await db.Translations.Where(x => x.WordId == word.Id).FirstAsync();

            // Started a quiz and answered a question today.
            var today = NewUser(1, now);
            // Started (and finished) a quiz 10 days ago.
            var tenDaysAgo = NewUser(2, now.AddDays(-40));
            // Learned a word 40 days ago.
            var longAgo = NewUser(3, now.AddDays(-40));
            // Registered, did nothing.
            var idle = NewUser(4, now.AddDays(-40));
            db.Users.AddRange(today, tenDaysAgo, longAgo, idle);
            await db.SaveChangesAsync();

            db.UserQuizzes.Add(new UserQuiz
            {
                UserId = today.Id,
                LanguageId = language.Id,
                Status = UserQuizStatus.Active,
                CreatedAt = now,
                UserQuizQuestions =
                [
                    new UserQuizQuestion { WordId = word.Id, Status = UserQuizQuestionStatus.Correct, AnsweredAt = now },
                ],
            });
            db.UserQuizzes.Add(new UserQuiz
            {
                UserId = tenDaysAgo.Id,
                LanguageId = language.Id,
                Status = UserQuizStatus.Finished,
                CreatedAt = now.AddDays(-10),
                FinishedAt = now.AddDays(-10),
            });
            db.LearnedTranslations.Add(new LearnedTranslation
            {
                UserId = longAgo.Id,
                WordId = translation.WordId,
                LanguageId = translation.LanguageId,
                WinStreakCount = 3,
                LearnedAt = now.AddDays(-40),
            });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();

        Assert.Equal(4, measurements["learnlanguage.users"][""]);
        Assert.Equal(1, measurements["learnlanguage.active_users"]["1d"]);
        Assert.Equal(1, measurements["learnlanguage.active_users"]["7d"]);
        Assert.Equal(2, measurements["learnlanguage.active_users"]["30d"]);
        Assert.Equal(1, measurements["learnlanguage.quizzes_started_in_window"]["1d"]);
        Assert.Equal(2, measurements["learnlanguage.quizzes_started_in_window"]["30d"]);
        Assert.Equal(1, measurements["learnlanguage.quizzes"]["active"]);
        Assert.Equal(1, measurements["learnlanguage.quizzes"]["finished"]);
        Assert.Equal(0, measurements["learnlanguage.quizzes"]["cancelled"]);
        Assert.Equal(1, measurements["learnlanguage.words_learned"][""]);
        Assert.Equal(0, measurements["learnlanguage.words_learned_in_window"]["30d"]);
    }

    [Fact]
    public async Task StateMetrics_CountNewUserFunnelBySource()
    {
        var today = DateTime.UtcNow.Date;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var language = await db.Languages.OrderBy(x => x.Id).FirstAsync();
            var word = await db.Words.OrderBy(x => x.Id).FirstAsync();

            // Came from "ads", answered, finished a quiz and came back the next day.
            var engaged = NewUser(1, today.AddDays(-2).AddHours(1));
            engaged.SignUpSource = "ads";
            // No source, started a quiz the same day but only skipped questions.
            var skipper = NewUser(2, today.AddDays(-3).AddHours(1));
            // An old user whose source was backfilled from a label other than source, did nothing.
            var idle = NewUser(3, today.AddDays(-20));
            idle.SignUpSource = "campaign-x";
            // Signed up before both windows.
            var old = NewUser(4, today.AddDays(-40));
            db.Users.AddRange(engaged, skipper, idle, old);
            await db.SaveChangesAsync();

            db.UserQuizzes.AddRange(
                new UserQuiz
                {
                    UserId = engaged.Id,
                    LanguageId = language.Id,
                    Status = UserQuizStatus.Finished,
                    CreatedAt = engaged.CreatedAt.AddMinutes(1),
                    FinishedAt = engaged.CreatedAt.AddMinutes(5),
                    UserQuizQuestions =
                    [
                        new UserQuizQuestion
                        {
                            WordId = word.Id,
                            Status = UserQuizQuestionStatus.Incorrect,
                            AnsweredAt = engaged.CreatedAt.AddMinutes(2),
                        },
                    ],
                },
                new UserQuiz
                {
                    UserId = engaged.Id,
                    LanguageId = language.Id,
                    Status = UserQuizStatus.Active,
                    CreatedAt = engaged.CreatedAt.AddDays(1),
                },
                new UserQuiz
                {
                    UserId = skipper.Id,
                    LanguageId = language.Id,
                    Status = UserQuizStatus.Active,
                    CreatedAt = skipper.CreatedAt.AddMinutes(1),
                    UserQuizQuestions =
                    [
                        new UserQuizQuestion
                        {
                            WordId = word.Id,
                            Status = UserQuizQuestionStatus.Skipped,
                            AnsweredAt = skipper.CreatedAt.AddMinutes(2),
                        },
                    ],
                });
            await db.SaveChangesAsync();
        }

        var funnel = (await CollectStateAsync())["learnlanguage.new_user_funnel"];

        Assert.Equal(1, funnel["7d/signed_up/ads"]);
        Assert.Equal(1, funnel["7d/started_quiz/ads"]);
        Assert.Equal(1, funnel["7d/answered/ads"]);
        Assert.Equal(1, funnel["7d/finished_quiz/ads"]);
        Assert.Equal(1, funnel["7d/returned/ads"]);

        Assert.Equal(1, funnel["7d/signed_up/none"]);
        Assert.Equal(1, funnel["7d/started_quiz/none"]);
        Assert.Equal(0, funnel["7d/answered/none"]);
        Assert.Equal(0, funnel["7d/finished_quiz/none"]);
        Assert.Equal(0, funnel["7d/returned/none"]);

        Assert.DoesNotContain("7d/signed_up/campaign-x", funnel.Keys);
        Assert.Equal(1, funnel["30d/signed_up/campaign-x"]);
        Assert.Equal(0, funnel["30d/started_quiz/campaign-x"]);
        Assert.Equal(3, funnel.Where(x => x.Key.StartsWith("30d/signed_up/")).Sum(x => x.Value));
    }

    [Fact]
    public async Task StateMetrics_CountNewUserFunnelByTelegramLanguage()
    {
        var today = DateTime.UtcNow.Date;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var language = await db.Languages.OrderBy(x => x.Id).FirstAsync();
            var word = await db.Words.OrderBy(x => x.Id).FirstAsync();

            // Uzbek, from "ads": answered and finished a quiz.
            var uzbek = NewUser(1, today.AddDays(-2));
            uzbek.TelegramLanguageCode = "uz";
            uzbek.SignUpSource = "ads";
            // Arabic, also from "ads": started a quiz and stopped.
            var arabic = NewUser(2, today.AddDays(-2));
            arabic.TelegramLanguageCode = "ar-SA";
            arabic.SignUpSource = "ads";
            // Arabic, did nothing.
            var arabicIdle = NewUser(3, today.AddDays(-3));
            arabicIdle.TelegramLanguageCode = "AR";
            // No Telegram language, signed up three weeks ago.
            var unknown = NewUser(4, today.AddDays(-20));
            db.Users.AddRange(uzbek, arabic, arabicIdle, unknown);
            await db.SaveChangesAsync();

            db.UserQuizzes.AddRange(
                new UserQuiz
                {
                    UserId = uzbek.Id,
                    LanguageId = language.Id,
                    Status = UserQuizStatus.Finished,
                    CreatedAt = uzbek.CreatedAt.AddMinutes(1),
                    UserQuizQuestions =
                    [
                        new UserQuizQuestion
                        {
                            WordId = word.Id,
                            Status = UserQuizQuestionStatus.Correct,
                            AnsweredAt = uzbek.CreatedAt.AddMinutes(2),
                        },
                    ],
                },
                new UserQuiz
                {
                    UserId = arabic.Id,
                    LanguageId = language.Id,
                    Status = UserQuizStatus.Active,
                    CreatedAt = arabic.CreatedAt.AddMinutes(1),
                });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();
        var byLanguage = measurements["learnlanguage.new_user_funnel_by_language"];

        Assert.Equal(1, byLanguage["7d/signed_up/uz"]);
        Assert.Equal(1, byLanguage["7d/answered/uz"]);
        Assert.Equal(1, byLanguage["7d/finished_quiz/uz"]);

        // ar-SA and AR are the same language.
        Assert.Equal(2, byLanguage["7d/signed_up/ar"]);
        Assert.Equal(1, byLanguage["7d/started_quiz/ar"]);
        Assert.Equal(0, byLanguage["7d/answered/ar"]);

        Assert.DoesNotContain("7d/signed_up/unknown", byLanguage.Keys);
        Assert.Equal(1, byLanguage["30d/signed_up/unknown"]);

        // The source funnel still adds the languages of a source up.
        var bySource = measurements["learnlanguage.new_user_funnel"];
        Assert.Equal(2, bySource["7d/signed_up/ads"]);
        Assert.Equal(2, bySource["7d/started_quiz/ads"]);
        Assert.Equal(1, bySource["7d/finished_quiz/ads"]);
    }

    [Fact]
    public async Task StateMetrics_CountRemindersAndTheirFollowUp()
    {
        var now = DateTime.UtcNow;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var language = await db.Languages.OrderBy(x => x.Id).FirstAsync();

            var subscriber = NewUser(1, now.AddDays(-10));
            subscriber.ReminderTime = new TimeOnly(9, 0);
            var blocked = NewUser(2, now.AddDays(-10));
            blocked.ReminderTime = new TimeOnly(9, 0);
            blocked.BotBlockedAt = now.AddDays(-1);
            db.Users.AddRange(subscriber, blocked);
            await db.SaveChangesAsync();

            db.Reminders.AddRange(
                // Followed by a quiz an hour later.
                new Reminder { UserId = subscriber.Id, Kind = ReminderKind.Daily, SentAt = now.AddDays(-3) },
                // Ignored.
                new Reminder { UserId = subscriber.Id, Kind = ReminderKind.Daily, SentAt = now.AddDays(-2) },
                // Outside the 7-day window.
                new Reminder { UserId = blocked.Id, Kind = ReminderKind.AbandonedQuiz, SentAt = now.AddDays(-9) });
            db.UserQuizzes.Add(new UserQuiz
            {
                UserId = subscriber.Id,
                LanguageId = language.Id,
                Status = UserQuizStatus.Finished,
                CreatedAt = now.AddDays(-3).AddHours(1),
            });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();

        Assert.Equal(1, measurements["learnlanguage.reminder_subscribers"][""]);
        var reminders = measurements["learnlanguage.reminders_in_window"];
        Assert.Equal(2, reminders["7d/daily/sent"]);
        Assert.Equal(1, reminders["7d/daily/followed"]);
        Assert.Equal(0, reminders["7d/abandonedquiz/sent"]);
        Assert.Equal(1, reminders["30d/abandonedquiz/sent"]);
        Assert.Equal(0, reminders["30d/abandonedquiz/followed"]);
    }

    [Fact]
    public async Task StateMetrics_SplitReminderUsersByHowTheReminderStarted()
    {
        var now = DateTime.UtcNow;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            var language = await db.Languages.OrderBy(x => x.Id).FirstAsync();

            // Turned the reminder on themselves, and followed one reminder with a quiz.
            var chosen = NewUser(1, now.AddDays(-10));
            chosen.ReminderTime = new TimeOnly(9, 0);
            // The bot turned the reminder on, and the user ignored two.
            var byDefault = NewUser(2, now.AddDays(-10));
            byDefault.ReminderTime = new TimeOnly(9, 0);
            byDefault.ReminderOnByDefault = true;
            // The bot turned it on and the user turned it off two days ago.
            var defaultTurnedOff = NewUser(3, now.AddDays(-10));
            defaultTurnedOff.ReminderOnByDefault = true;
            defaultTurnedOff.ReminderTurnedOffAt = now.AddDays(-2);
            // Chose it and turned it off twenty days ago.
            var chosenTurnedOff = NewUser(4, now.AddDays(-30));
            chosenTurnedOff.ReminderTurnedOffAt = now.AddDays(-20);
            // Blocked the bot: not a subscriber any more, counted by how the reminder started.
            var blockedDefault = NewUser(5, now.AddDays(-10));
            blockedDefault.ReminderTime = new TimeOnly(9, 0);
            blockedDefault.ReminderOnByDefault = true;
            blockedDefault.BotBlockedAt = now.AddDays(-1);
            // Blocked the bot and never had a reminder.
            var blockedNone = NewUser(6, now.AddDays(-10));
            blockedNone.BotBlockedAt = now.AddDays(-1);
            db.Users.AddRange(chosen, byDefault, defaultTurnedOff, chosenTurnedOff, blockedDefault, blockedNone);
            await db.SaveChangesAsync();

            db.Reminders.AddRange(
                new Reminder { UserId = chosen.Id, Kind = ReminderKind.Daily, SentAt = now.AddDays(-3) },
                new Reminder { UserId = byDefault.Id, Kind = ReminderKind.Daily, SentAt = now.AddDays(-3) },
                new Reminder { UserId = byDefault.Id, Kind = ReminderKind.Daily, SentAt = now.AddDays(-2) });
            db.UserQuizzes.Add(new UserQuiz
            {
                UserId = chosen.Id,
                LanguageId = language.Id,
                Status = UserQuizStatus.Finished,
                CreatedAt = now.AddDays(-3).AddHours(1),
            });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();

        var subscribers = measurements["learnlanguage.reminder_subscribers_by_origin"];
        Assert.Equal(1, subscribers["chosen"]);
        Assert.Equal(1, subscribers["default"]);

        var reminders = measurements["learnlanguage.daily_reminders_by_origin_in_window"];
        Assert.Equal(1, reminders["7d/sent/chosen"]);
        Assert.Equal(1, reminders["7d/followed/chosen"]);
        Assert.Equal(2, reminders["7d/sent/default"]);
        Assert.Equal(0, reminders["7d/followed/default"]);

        var blocked = measurements["learnlanguage.users_blocked_bot_in_window"];
        Assert.Equal(1, blocked["7d/default"]);
        Assert.Equal(0, blocked["7d/chosen"]);
        Assert.Equal(1, blocked["7d/none"]);

        var turnedOff = measurements["learnlanguage.reminders_turned_off_in_window"];
        Assert.Equal(1, turnedOff["7d/default"]);
        Assert.Equal(0, turnedOff["7d/chosen"]);
        Assert.Equal(1, turnedOff["30d/default"]);
        Assert.Equal(1, turnedOff["30d/chosen"]);
    }

    [Fact]
    public async Task StateMetrics_CountUsageAndSignUpsByLanguage()
    {
        var now = DateTime.UtcNow;
        long ruId, deId;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
            ruId = await db.Languages.Where(l => l.Name == "ru").Select(l => l.Id).FirstAsync();
            deId = await db.Languages.Where(l => l.Name == "de").Select(l => l.Id).FirstAsync();
            var ruWord = await db.Translations.Where(t => t.LanguageId == ruId).OrderBy(t => t.WordId).FirstAsync();

            // Practises English -> Russian today and learned a word.
            var russian = NewUser(1, now.AddDays(-2));
            russian.TelegramLanguageCode = "ru-RU";
            russian.LanguageToLearnId = ruId;
            // Practised German ten days ago and Russian today: counted in both pairs.
            var german = NewUser(2, now.AddDays(-10));
            german.TelegramLanguageCode = "de";
            german.LanguageToLearnId = deId;
            // Languages we have no pair for, or don't know.
            var portuguese = NewUser(3, now.AddDays(-3));
            portuguese.TelegramLanguageCode = "pt-br";
            var english = NewUser(4, now.AddDays(-1));
            english.TelegramLanguageCode = "en";
            var noCode = NewUser(5, now.AddDays(-20));
            db.Users.AddRange(russian, german, portuguese, english, noCode);
            await db.SaveChangesAsync();

            db.UserQuizzes.AddRange(
                new UserQuiz { UserId = russian.Id, LanguageId = ruId, Status = UserQuizStatus.Active, CreatedAt = now },
                new UserQuiz { UserId = german.Id, LanguageId = deId, Status = UserQuizStatus.Finished, CreatedAt = now.AddDays(-10) },
                new UserQuiz { UserId = german.Id, LanguageId = ruId, Status = UserQuizStatus.Active, CreatedAt = now });
            db.LearnedTranslations.Add(new LearnedTranslation
            {
                UserId = russian.Id,
                WordId = ruWord.WordId,
                LanguageId = ruId,
                WinStreakCount = 3,
                LearnedAt = now,
            });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();

        var active = measurements["learnlanguage.active_users_by_language"];
        Assert.Equal(2, active["1d/ru"]);
        Assert.Equal(0, active["1d/de"]);
        Assert.Equal(0, active["7d/de"]);
        Assert.Equal(1, active["30d/de"]);
        Assert.Equal(0, active["30d/fr"]);
        Assert.DoesNotContain("1d/en", active.Keys);

        Assert.Equal(2, measurements["learnlanguage.quizzes_started_by_language"]["1d/ru"]);
        Assert.Equal(1, measurements["learnlanguage.quizzes_started_by_language"]["30d/de"]);
        Assert.Equal(1, measurements["learnlanguage.words_learned_by_language"]["1d/ru"]);

        var byPair = measurements["learnlanguage.users_by_language_pair"];
        Assert.Equal(1, byPair["ru"]);
        Assert.Equal(1, byPair["de"]);
        Assert.Equal(3, byPair["none"]);

        var byTelegram = measurements["learnlanguage.new_users_by_telegram_language"];
        Assert.Equal(1, byTelegram["7d/ru/true"]);
        Assert.Equal(1, byTelegram["7d/pt/false"]);
        Assert.Equal(1, byTelegram["7d/en/source"]);
        Assert.DoesNotContain("7d/de/true", byTelegram.Keys);
        Assert.Equal(1, byTelegram["30d/de/true"]);
        Assert.Equal(1, byTelegram["30d/unknown/unknown"]);
    }

    [Fact]
    public async Task StateMetrics_CountAchievementsAndMessagesOff()
    {
        var now = DateTime.UtcNow;
        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

            // Silver of words learned and the first quiz, messages off.
            var silent = NewUser(1, now.AddDays(-10));
            silent.AchievementMessagesOff = true;
            // Bronze of words learned and the first quiz.
            var regular = NewUser(2, now.AddDays(-10));
            // No achievements.
            var idle = NewUser(3, now.AddDays(-10));
            db.Users.AddRange(silent, regular, idle);
            await db.SaveChangesAsync();

            db.UserAchievements.AddRange(
                new UserAchievement { UserId = silent.Id, Achievement = Achievement.WordsLearned, Level = 1, AchievedAt = now },
                new UserAchievement { UserId = silent.Id, Achievement = Achievement.WordsLearned, Level = 2, AchievedAt = now },
                new UserAchievement { UserId = silent.Id, Achievement = Achievement.FirstQuiz, Level = 1, AchievedAt = now },
                new UserAchievement { UserId = regular.Id, Achievement = Achievement.WordsLearned, Level = 1, AchievedAt = now },
                new UserAchievement { UserId = regular.Id, Achievement = Achievement.FirstQuiz, Level = 1, AchievedAt = now });
            await db.SaveChangesAsync();
        }

        var measurements = await CollectStateAsync();

        Assert.Equal(1, measurements["learnlanguage.achievement_messages_off"][""]);

        var achievements = measurements["learnlanguage.user_achievements"];
        Assert.Equal(2, achievements["WordsLearned/1"]);
        Assert.Equal(1, achievements["WordsLearned/2"]);
        Assert.Equal(0, achievements["WordsLearned/5"]);
        Assert.Equal(2, achievements["FirstQuiz/1"]);
        Assert.Equal(0, achievements["QuizzesFinished/3"]);
        Assert.DoesNotContain("FirstQuiz/2", achievements.Keys);
    }

    private async Task<Dictionary<string, Dictionary<string, long>>> CollectStateAsync()
    {
        var state = _provider.GetRequiredService<LearnLanguageStateMetrics>();
        await state.RefreshAsync(default);

        var result = new Dictionary<string, Dictionary<string, long>>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == LearnLanguageMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var label = string.Join("/", tags.ToArray().Select(x => (string)x.Value!));
            if (!result.TryGetValue(instrument.Name, out var byLabel))
            {
                result[instrument.Name] = byLabel = new Dictionary<string, long>();
            }

            byLabel[label] = value;
        });
        listener.Start();
        listener.RecordObservableInstruments();

        return result;
    }

    private static User NewUser(long telegramId, DateTime createdAt) => new()
    {
        TelegramId = telegramId,
        GlobalUserId = Guid.NewGuid(),
        CreatedAt = createdAt,
    };
}
