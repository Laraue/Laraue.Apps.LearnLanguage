using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
using Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.DateTime.Services.Abstractions;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Alphabet;

/// <summary>
/// Quizzes on the letters of a language's alphabets (MIN-66): a letter is shown, and the user picks how it is read.
/// They are kept apart from word quizzes: letters count towards no learned words or the leaderboard, but they are
/// shown on My Progress and keep the day streak (and its achievement) going.
/// </summary>
public interface IAlphabetService
{
    /// <summary>
    /// Every alphabet with the user's progress on each, the alphabets of the default language pair first, or the
    /// current question when an alphabet quiz is going on.
    /// </summary>
    Task OpenAlphabetWindowAsync(ReplyData replyData, AlphabetRequest request, CancellationToken ct = default);

    /// <summary>
    /// The table of the script's letters with the learned ones marked, to look at before a quiz, or the current
    /// question when an alphabet quiz is going on.
    /// </summary>
    Task OpenScriptWindowAsync(ReplyData replyData, AlphabetScriptRequest request, CancellationToken ct = default);

    /// <summary>
    /// Start a quiz on the script and show its first question. An alphabet quiz already going on is resumed.
    /// </summary>
    Task StartQuizAsync(ReplyData replyData, StartAlphabetQuizRequest request, CancellationToken ct = default);

    Task SelectAnswerAsync(ReplyData replyData, SelectLetterAnswerRequest request, CancellationToken ct = default);

    /// <summary>
    /// Skip the questions left and show the results.
    /// </summary>
    Task FinishQuizAsync(ReplyData replyData, CancellationToken ct = default);
}

public sealed class AlphabetService(
    DatabaseContext context,
    ITelegramBotClient client,
    IRandomizer randomizer,
    IDateTimeProvider dateTimeProvider,
    IAchievementChecker achievementChecker)
    : IAlphabetService
{
    public const int QuestionsCount = 10;
    public const int OptionsCount = 4;

    /// <summary>
    /// How many learned letters a quiz repeats, when there are new letters to ask as well.
    /// </summary>
    public const int ReviewQuestionsCount = 2;


    public async Task OpenAlphabetWindowAsync(
        ReplyData replyData,
        AlphabetRequest request,
        CancellationToken ct = default)
    {
        if (await GetActiveQuizAsync(replyData.UserId, ct) is not null)
        {
            await OpenNextQuestionWindowAsync(replyData, previousAnswer: null, ct);
            return;
        }

        var languageId = request.LanguageToLearnId ?? await context.Users
            .Where(u => u.Id == replyData.UserId)
            .Select(u => u.LanguageToLearnId)
            .FirstOrDefaultAsyncEF(ct);

        var scripts = await context.Scripts
            .Select(s => new ScriptProgress(
                s.Id,
                s.Name,
                s.Letters.Count,
                context.LearnedLetters.Count(l =>
                    l.UserId == replyData.UserId && l.Letter!.ScriptId == s.Id && l.LearnedAt != null),
                s.LanguageId,
                s.Language!.Name))
            .ToArrayAsyncEF(ct);

        // The alphabets of the pair being learned come first, then the rest by the language name.
        var ordered = LanguageNames.OrderByName(scripts.OrderBy(s => s.Id), s => s.LanguageCode)
            .OrderBy(s => s.LanguageId == languageId ? 0 : 1)
            .ToArray();

        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<b>{Resources.Alphabet.ButtonName}</b>")
            .AppendRow()
            .AppendRow(Resources.Alphabet.Intro)
            .AppendRow()
            .Append(string.Join(Environment.NewLine, ordered.Select(FormatProgress)));

        foreach (var script in ordered)
        {
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.AlphabetScript)
                    .WithQueryParameter(ParameterNames.ScriptId, script.Id)
                    .ToInlineKeyboardButton(string.Format(Resources.Alphabet.ScriptButton, GetScriptLabel(script)))
            ]);
        }

        tmb
            .AddBackMenuButton(TelegramRoutes.OtherModes)
            .AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    public async Task OpenScriptWindowAsync(
        ReplyData replyData,
        AlphabetScriptRequest request,
        CancellationToken ct = default)
    {
        if (await GetActiveQuizAsync(replyData.UserId, ct) is not null)
        {
            await OpenNextQuestionWindowAsync(replyData, previousAnswer: null, ct);
            return;
        }

        var script = await context.Scripts
            .Where(s => s.Id == request.ScriptId)
            .Select(s => new { s.Name, s.LanguageId, LanguageCode = s.Language!.Name })
            .FirstOrDefaultAsyncEF(ct);
        if (script is null)
        {
            await OpenAlphabetWindowAsync(replyData, new AlphabetRequest(), ct);
            return;
        }

        var letters = await context.Letters
            .Where(l => l.ScriptId == request.ScriptId)
            .OrderBy(l => l.Order)
            .Select(l => new
            {
                l.Text,
                l.Name,
                l.Row,
                IsLearned = context.LearnedLetters
                    .Any(x => x.UserId == replyData.UserId && x.LetterId == l.Id && x.LearnedAt != null),
            })
            .ToArrayAsyncEF(ct);

        // A rich message with a table, like the leaderboard: a row of the table is a row of the alphabet, shorter
        // rows are filled up with empty cells.
        var rows = letters.GroupBy(l => l.Row).Select(row => row.ToArray()).ToArray();
        var columns = rows.Max(row => row.Length);
        var tableRows = rows.Select(row =>
            "<tr>" +
            string.Concat(row.Select(l => l.IsLearned
                ? $"<td align=\"center\"><b>{l.Text} {l.Name}</b></td>"
                : $"<td align=\"center\">{l.Text} {l.Name}</td>")) +
            string.Concat(Enumerable.Repeat("<td></td>", columns - row.Length)) +
            "</tr>");

        var learnedCount = letters.Count(l => l.IsLearned);

        var tmb = new TelegramMessageBuilder()
            .AppendRow($"<h3>{string.Format(Resources.Alphabet.ScriptTitle, GetScriptName(script.Name))}</h3>");

        tmb
            .AppendRow($"<p>{FormatProgress(new ScriptProgress(request.ScriptId, script.Name, letters.Length, learnedCount, script.LanguageId, script.LanguageCode))}</p>")
            .AppendRow("<table bordered compact>")
            .AppendRows(tableRows)
            .AppendRow("</table>");

        if (learnedCount > 0)
            tmb.AppendRow($"<footer>{Resources.Alphabet.LearnedInBold}</footer>");

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.StartAlphabetQuiz, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.ScriptId, request.ScriptId)
                    .ToInlineKeyboardButton(Resources.Alphabet.StartQuiz)
            ]);

        tmb
            .AddBackMenuButton(TelegramRoutes.Alphabet)
            .AddMainMenuButton();

        await client.EditRichMessageAsync(replyData, tmb, cancellationToken: ct);
    }

    public async Task StartQuizAsync(
        ReplyData replyData,
        StartAlphabetQuizRequest request,
        CancellationToken ct = default)
    {
        if (await GetActiveQuizAsync(replyData.UserId, ct) is null)
        {
            await CreateQuizAsync(replyData.UserId, request.ScriptId, ct);
        }

        await OpenNextQuestionWindowAsync(replyData, previousAnswer: null, ct);
    }

    public async Task SelectAnswerAsync(
        ReplyData replyData,
        SelectLetterAnswerRequest request,
        CancellationToken ct = default)
    {
        var quiz = await GetActiveQuizAsync(replyData.UserId, ct);
        if (quiz is null)
        {
            return;
        }

        var question = await GetCurrentQuestionAsync(quiz.Id, ct);
        if (question is null || question.Id != request.QuestionId)
        {
            // Race condition: the answer is already processed.
            return;
        }

        var status = QuizAnswer.GetStatus(request.SelectedLetterId, question.LetterId);

        await context.LetterQuizQuestions
            .Where(q => q.Id == question.Id)
            .ExecuteUpdateAsync(u => u
                    .SetProperty(q => q.Status, status)
                    .SetProperty(q => q.AnsweredAt, dateTimeProvider.UtcNow),
                ct);

        await UpdateWinStreakAsync(replyData.UserId, question.LetterId, status == UserQuizQuestionStatus.Correct, ct);

        await OpenNextQuestionWindowAsync(
            replyData,
            new AnsweredQuestion(status, question.Text, question.Name),
            ct);
    }

    public async Task FinishQuizAsync(ReplyData replyData, CancellationToken ct = default)
    {
        var quiz = await GetActiveQuizAsync(replyData.UserId, ct);
        if (quiz is null)
        {
            await OpenAlphabetWindowAsync(replyData, new AlphabetRequest(), ct);
            return;
        }

        await context.LetterQuizQuestions
            .Where(q => q.QuizId == quiz.Id && q.Status == UserQuizQuestionStatus.New)
            .ExecuteUpdateAsync(u => u
                    .SetProperty(q => q.Status, UserQuizQuestionStatus.Skipped)
                    .SetProperty(q => q.AnsweredAt, dateTimeProvider.UtcNow),
                ct);

        await OpenNextQuestionWindowAsync(replyData, previousAnswer: null, ct);
    }

    private async Task CreateQuizAsync(Guid userId, long scriptId, CancellationToken ct)
    {
        var letters = await context.Letters
            .Where(l => l.ScriptId == scriptId)
            .OrderBy(l => l.Order)
            .Select(l => new
            {
                l.Id,
                LearnedAt = context.LearnedLetters
                    .Where(x => x.UserId == userId && x.LetterId == l.Id)
                    .Select(x => x.LearnedAt)
                    .FirstOrDefault(),
            })
            .ToArrayAsyncEF(ct);

        // New letters in the alphabet's order, so the first quizzes teach its first letters; then learned ones,
        // the longest not answered first.
        var notLearned = letters.Where(l => l.LearnedAt is null).Select(l => l.Id).ToArray();
        var learned = letters.Where(l => l.LearnedAt is not null).OrderBy(l => l.LearnedAt).Select(l => l.Id).ToArray();

        var reviewCount = Math.Min(ReviewQuestionsCount, learned.Length);
        var newCount = Math.Min(QuestionsCount - reviewCount, notLearned.Length);
        reviewCount = Math.Min(QuestionsCount - newCount, learned.Length);

        var askedLetterIds = notLearned.Take(newCount).Concat(learned.Take(reviewCount)).ToList();
        randomizer.Shuffle(askedLetterIds);
        var allLetterIds = letters.Select(l => l.Id).ToArray();

        var quiz = new LetterQuiz
        {
            UserId = userId,
            ScriptId = scriptId,
            Status = UserQuizStatus.Active,
            CreatedAt = dateTimeProvider.UtcNow,
            Questions = askedLetterIds
                .Select(letterId => new LetterQuizQuestion
                {
                    LetterId = letterId,
                    Status = UserQuizQuestionStatus.New,
                    OptionIds = GetOptions(letterId, allLetterIds),
                })
                .ToList(),
        };

        context.LetterQuizzes.Add(quiz);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The letter and other letters of the same script, all different.
    /// </summary>
    private long[] GetOptions(long letterId, long[] allLetterIds)
    {
        return [letterId, ..randomizer.Pick(allLetterIds.Where(id => id != letterId).ToArray(), OptionsCount - 1)];
    }

    private async Task OpenNextQuestionWindowAsync(
        ReplyData replyData,
        AnsweredQuestion? previousAnswer,
        CancellationToken ct)
    {
        var quiz = await GetActiveQuizAsync(replyData.UserId, ct);
        if (quiz is null)
        {
            await OpenAlphabetWindowAsync(replyData, new AlphabetRequest(), ct);
            return;
        }

        if (quiz.AnsweredQuestions == quiz.TotalQuestions)
        {
            await OpenResultsWindowAsync(replyData, quiz, ct);
            return;
        }

        var tmb = new TelegramMessageBuilder();

        if (previousAnswer is not null)
            tmb.AppendAnswerFeedback(previousAnswer.Status, previousAnswer.Text, previousAnswer.Name);

        var question = (await GetCurrentQuestionAsync(quiz.Id, ct))!;

        var options = await context.Letters
            .Where(l => question.OptionIds.Contains(l.Id))
            .OrderBy(l => l.Order)
            .Select(l => new { l.Id, l.Name })
            .ToArrayAsyncEF(ct);

        tmb.AppendQuestion(
            quiz.AnsweredQuestions + 1,
            quiz.TotalQuestions,
            question.Text,
            details: null,
            options.Select(o => new QuizMessages.Option(o.Id, o.Name)),
            question.Id,
            TelegramRoutes.SelectLetterAnswer,
            TelegramRoutes.FinishAlphabetQuiz);

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
    }

    private async Task OpenResultsWindowAsync(ReplyData replyData, ActiveQuiz quiz, CancellationToken ct)
    {
        await context.LetterQuizzes
            .Where(q => q.Id == quiz.Id)
            .ExecuteUpdateAsync(u => u
                    .SetProperty(q => q.Status, UserQuizStatus.Finished)
                    .SetProperty(q => q.FinishedAt, dateTimeProvider.UtcNow),
                ct);

        var questions = await context.LetterQuizQuestions
            .Where(q => q.QuizId == quiz.Id)
            .OrderBy(q => q.Id)
            .Select(q => new
            {
                q.Status,
                q.Letter!.Text,
                q.Letter!.Name,
                WinStreak = context.LearnedLetters
                    .Where(l => l.UserId == replyData.UserId && l.LetterId == q.LetterId)
                    .Select(l => l.WinStreakCount)
                    .FirstOrDefault(),
            })
            .ToArrayAsyncEF(ct);

        var correct = questions.Where(q => q.Status == UserQuizQuestionStatus.Correct).ToArray();
        var learnedCount = correct.Count(q => q.WinStreak == QuizAnswer.WinStreakToLearn);
        var inProgressCount = correct.Count(q => q.WinStreak < QuizAnswer.WinStreakToLearn);

        var tmb = new TelegramMessageBuilder().AppendResults(
            questions.Select(q => new QuizMessages.ResultRow(q.Status, q.Text, q.Name)).ToArray(),
            learnedCount > 0 ? string.Format(Resources.Alphabet.LearnedInSession, learnedCount) : null,
            inProgressCount > 0 ? string.Format(Resources.Alphabet.InProgress, inProgressCount) : null);

        var languageId = await context.Scripts
            .Where(s => s.Id == quiz.ScriptId)
            .Select(s => s.LanguageId)
            .FirstAsyncEF(ct);

        var script = (await GetScriptProgressAsync(replyData.UserId, languageId, ct))
            .First(s => s.Id == quiz.ScriptId);

        tmb
            .AppendRow(CommonStrings.Divider)
            .Append(FormatProgress(script));

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.StartAlphabetQuiz, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.ScriptId, quiz.ScriptId)
                    .ToInlineKeyboardButton(Resources.Alphabet.NextRound)
            ])
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.Alphabet)
                    .WithTranslationDirection(new SelectedTranslation(languageId))
                    .ToInlineKeyboardButton(Resources.Alphabet.BackToAlphabet)
            ])
            .AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);

        // A day with letters only still counts for the days-in-a-row achievement.
        await achievementChecker.RequestCheckAsync(replyData.UserId, ct);
    }

    private Task UpdateWinStreakAsync(Guid userId, long letterId, bool increase, CancellationToken ct)
    {
        var now = dateTimeProvider.UtcNow;

        return context.LearnedLetters
            .Merge()
            .Using([new LearnedLetter { UserId = userId, LetterId = letterId }])
            .On(x => new { x.UserId, x.LetterId }, x => new { x.UserId, x.LetterId })
            .InsertWhenNotMatched(x => new LearnedLetter
            {
                UserId = x.UserId,
                LetterId = x.LetterId,
                WinStreakCount = increase ? 1 : 0,
                LearnedAt = increase && 1 >= QuizAnswer.WinStreakToLearn ? now : null,
            })
            .UpdateWhenMatched((o, n) => new LearnedLetter
            {
                WinStreakCount = increase ? o.WinStreakCount + 1 : 0,
                LearnedAt = increase && o.WinStreakCount + 1 >= QuizAnswer.WinStreakToLearn ? now : null,
            })
            .MergeAsync(ct);
    }

    private Task<ActiveQuiz?> GetActiveQuizAsync(Guid userId, CancellationToken ct)
    {
        return context.LetterQuizzes
            .Where(q => q.UserId == userId && q.Status == UserQuizStatus.Active)
            .OrderByDescending(q => q.Id)
            .Select(q => new ActiveQuiz(
                q.Id,
                q.ScriptId,
                q.Questions.Count,
                q.Questions.Count(x => x.Status != UserQuizQuestionStatus.New)))
            .FirstOrDefaultAsyncEF(ct);
    }

    private Task<CurrentQuestion?> GetCurrentQuestionAsync(long quizId, CancellationToken ct)
    {
        return context.LetterQuizQuestions
            .Where(q => q.QuizId == quizId && q.Status == UserQuizQuestionStatus.New)
            .OrderBy(q => q.Id)
            .Select(q => new CurrentQuestion(q.Id, q.LetterId, q.Letter!.Text, q.Letter!.Name, q.OptionIds))
            .FirstOrDefaultAsyncEF(ct);
    }

    private Task<ScriptProgress[]> GetScriptProgressAsync(Guid userId, long? languageId, CancellationToken ct)
    {
        return context.Scripts
            .Where(s => s.LanguageId == languageId)
            .OrderBy(s => s.Id)
            .Select(s => new ScriptProgress(
                s.Id,
                s.Name,
                s.Letters.Count,
                context.LearnedLetters.Count(l =>
                    l.UserId == userId && l.Letter!.ScriptId == s.Id && l.LearnedAt != null),
                s.LanguageId,
                s.Language!.Name))
            .ToArrayAsyncEF(ct);
    }

    private static string FormatProgress(ScriptProgress script)
    {
        return string.Format(
            Resources.Alphabet.ScriptProgress,
            GetScriptLabel(script),
            script.Learned,
            script.Total);
    }

    /// <summary>
    /// The alphabet with its language as a hint: "Katakana (Japanese)", unless both names are the same.
    /// </summary>
    private static string GetScriptLabel(ScriptProgress script)
    {
        var name = GetScriptName(script.Name);
        var language = LanguageNames.Get(script.LanguageCode);

        // "Georgian (Georgian)" tells nothing more than "Georgian".
        return string.Equals(name, language, StringComparison.OrdinalIgnoreCase) ? name : $"{name} ({language})";
    }

    private static string GetScriptName(string code)
    {
        return Resources.Alphabet.ResourceManager.GetString($"Script_{code}") ?? code;
    }


    private sealed record ActiveQuiz(long Id, long ScriptId, int TotalQuestions, int AnsweredQuestions);

    private sealed record CurrentQuestion(long Id, long LetterId, string Text, string Name, long[] OptionIds);

    private sealed record ScriptProgress(long Id, string Name, int Total, int Learned, long LanguageId, string LanguageCode);

    private sealed record AnsweredQuestion(UserQuizQuestionStatus Status, string Text, string Name);
}
