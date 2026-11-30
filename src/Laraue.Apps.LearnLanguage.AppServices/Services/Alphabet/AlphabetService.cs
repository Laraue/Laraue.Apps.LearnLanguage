using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Services.Achievements;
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
    /// The alphabets of the language with the user's progress on each, or the current question when an alphabet
    /// quiz is going on.
    /// </summary>
    Task OpenAlphabetWindowAsync(ReplyData replyData, AlphabetRequest request, CancellationToken ct = default);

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

    private const long SkipOptionId = 0;
    private const int WinStreakToLearn = 3;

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

        var languageName = await context.Languages
            .Where(l => l.Id == languageId)
            .Select(l => l.Description)
            .FirstOrDefaultAsyncEF(ct);

        var scripts = await GetScriptProgressAsync(replyData.UserId, languageId, ct);

        var tmb = new TelegramMessageBuilder()
            .AppendRow(string.Format(Resources.Alphabet.Title, languageName))
            .AppendRow()
            .AppendRow(Resources.Alphabet.Intro)
            .AppendRow()
            .Append(string.Join(Environment.NewLine, scripts.Select(FormatProgress)));

        foreach (var script in scripts)
        {
            tmb.AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.StartAlphabetQuiz, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.ScriptId, script.Id)
                    .ToInlineKeyboardButton(string.Format(Resources.Alphabet.StartButton, GetScriptName(script.Name)))
            ]);
        }

        tmb
            .AddBackMenuButton(new CallbackRoutePath(TelegramRoutes.CurrentQuiz)
                .WithTranslationDirection(new SelectedTranslation(languageId)))
            .AddMainMenuButton();

        await client.EditMessageTextAsync(replyData, tmb, ParseMode.Html, cancellationToken: ct);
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

        var status = request.SelectedLetterId == SkipOptionId
            ? UserQuizQuestionStatus.Skipped
            : request.SelectedLetterId == question.LetterId
                ? UserQuizQuestionStatus.Correct
                : UserQuizQuestionStatus.Incorrect;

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

        var askedLetterIds = Shuffle(notLearned.Take(newCount).Concat(learned.Take(reviewCount)).ToList());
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
        var options = new List<long> { letterId };
        var others = allLetterIds.Where(id => id != letterId).ToList();

        while (options.Count < OptionsCount && others.Count > 0)
        {
            var index = NextIndex(others.Count);
            options.Add(others[index]);
            others.RemoveAt(index);
        }

        return options.ToArray();
    }

    private List<long> Shuffle(List<long> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = NextIndex(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }

        return items;
    }

    /// <summary>
    /// A random index below <paramref name="count"/>, whether the randomizer's upper bound is inclusive or not.
    /// </summary>
    private int NextIndex(int count)
    {
        return Math.Clamp(randomizer.NextRandomValue(0, count), 0, count - 1);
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
        {
            tmb
                .Append(GetStatusMark(previousAnswer.Status))
                .Append(" ")
                .Append(previousAnswer.Text)
                .Append(" — ")
                .AppendRow(previousAnswer.Name)
                .AppendRow()
                .AppendRow(CommonStrings.Divider);
        }

        var question = (await GetCurrentQuestionAsync(quiz.Id, ct))!;

        var options = await context.Letters
            .Where(l => question.OptionIds.Contains(l.Id))
            .OrderBy(l => l.Order)
            .Select(l => new { l.Id, l.Name })
            .ToArrayAsyncEF(ct);

        tmb
            .AppendRow($"{QuizMode.Question} {quiz.AnsweredQuestions + 1}/{quiz.TotalQuestions}")
            .AppendRow()
            .Append($"<b>{question.Text}</b>");

        foreach (var row in options.Chunk(2))
        {
            tmb.AddInlineKeyboardButtons(row
                .Select(option => new CallbackRoutePath(TelegramRoutes.SelectLetterAnswer, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.QuestionId, question.Id)
                    .WithQueryParameter(ParameterNames.AnswerWordId, option.Id)
                    .ToInlineKeyboardButton(option.Name)));
        }

        tmb
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.SelectLetterAnswer, RouteMethod.Post)
                    .WithQueryParameter(ParameterNames.QuestionId, question.Id)
                    .WithQueryParameter(ParameterNames.AnswerWordId, SkipOptionId)
                    .ToInlineKeyboardButton(QuizMode.SkipButtonName)
            ])
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(TelegramRoutes.FinishAlphabetQuiz, RouteMethod.Post)
                    .ToInlineKeyboardButton(QuizMode.FinishQuiz)
            ])
            .AddBackMenuButton(TelegramRoutes.Menu);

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
                q.Letter.Text,
                q.Letter.Name,
                WinStreak = context.LearnedLetters
                    .Where(l => l.UserId == replyData.UserId && l.LetterId == q.LetterId)
                    .Select(l => l.WinStreakCount)
                    .FirstOrDefault(),
            })
            .ToArrayAsyncEF(ct);

        var tmb = new TelegramMessageBuilder()
            .AppendRow(QuizMode.QuizFinishedTitle)
            .AppendRow();

        foreach (var question in questions)
        {
            tmb.AppendRow($"{GetStatusMark(question.Status)} {question.Text} — {question.Name}");
        }

        var correct = questions.Where(q => q.Status == UserQuizQuestionStatus.Correct).ToArray();
        var correctCount = correct.Length;
        var skippedCount = questions.Count(q => q.Status == UserQuizQuestionStatus.Skipped);
        var learnedCount = correct.Count(q => q.WinStreak == WinStreakToLearn);
        var inProgressCount = correct.Count(q => q.WinStreak < WinStreakToLearn);

        tmb
            .AppendRow()
            .AppendRow(CommonStrings.Divider)
            .AppendRow(QuizMode.ThisSession);

        if (questions.Length > 0 && correctCount == questions.Length)
            tmb.AppendRow(QuizMode.Perfect);

        tmb
            .AppendRow($"{QuizMode.CorrectAnswers}: {correctCount}")
            .AppendRow($"{QuizMode.IncorrectAnswers}: {questions.Length - correctCount - skippedCount}")
            .AppendRow($"{QuizMode.SkippedAnswers}: {skippedCount}");

        if (learnedCount > 0)
            tmb.AppendRow(string.Format(Resources.Alphabet.LearnedInSession, learnedCount));

        if (inProgressCount > 0)
            tmb.AppendRow(string.Format(Resources.Alphabet.InProgress, inProgressCount));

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
                LearnedAt = increase && 1 >= WinStreakToLearn ? now : null,
            })
            .UpdateWhenMatched((o, n) => new LearnedLetter
            {
                WinStreakCount = increase ? o.WinStreakCount + 1 : 0,
                LearnedAt = increase && o.WinStreakCount + 1 >= WinStreakToLearn ? now : null,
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
            .Select(q => new CurrentQuestion(q.Id, q.LetterId, q.Letter.Text, q.Letter.Name, q.OptionIds))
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
                    l.UserId == userId && l.Letter.ScriptId == s.Id && l.LearnedAt != null)))
            .ToArrayAsyncEF(ct);
    }

    private static string FormatProgress(ScriptProgress script)
    {
        return string.Format(
            Resources.Alphabet.ScriptProgress,
            GetScriptName(script.Name),
            script.Learned,
            script.Total);
    }

    private static string GetScriptName(string code)
    {
        return Resources.Alphabet.ResourceManager.GetString($"Script_{code}") ?? code;
    }

    private static string GetStatusMark(UserQuizQuestionStatus status)
    {
        return QuizMode.ResourceManager.GetString($"QuizAnswer_{status}") ?? string.Empty;
    }

    private sealed record ActiveQuiz(long Id, long ScriptId, int TotalQuestions, int AnsweredQuestions);

    private sealed record CurrentQuestion(long Id, long LetterId, string Text, string Name, long[] OptionIds);

    private sealed record ScriptProgress(long Id, string Name, int Total, int Learned);

    private sealed record AnsweredQuestion(UserQuizQuestionStatus Status, string Text, string Name);
}
