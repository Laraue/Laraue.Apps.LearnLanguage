using Laraue.Apps.LearnLanguage.AppServices.Extensions;
using Laraue.Apps.LearnLanguage.AppServices.Resources;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Telegram.NET.Core.Extensions;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Utils;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;

/// <summary>
/// What every kind of quiz shares: how an answer is judged and when an item counts as learned. Word quizzes
/// (<see cref="QuizService"/>) and letter quizzes (<see cref="Alphabet.AlphabetService"/>) keep their own data.
/// </summary>
public static class QuizAnswer
{
    /// <summary>
    /// The option id an answer button sends for "Skip".
    /// </summary>
    public const long SkipOptionId = 0;

    /// <summary>
    /// Correct answers in a row after which a word or a letter is learned.
    /// </summary>
    public const int WinStreakToLearn = 3;

    public static UserQuizQuestionStatus GetStatus(long selectedOptionId, long correctOptionId)
    {
        return selectedOptionId == SkipOptionId
            ? UserQuizQuestionStatus.Skipped
            : selectedOptionId == correctOptionId
                ? UserQuizQuestionStatus.Correct
                : UserQuizQuestionStatus.Incorrect;
    }

    /// <summary>
    /// ✅, ❌ or ⏭ for an answer.
    /// </summary>
    public static string GetMark(UserQuizQuestionStatus status)
    {
        return QuizMode.ResourceManager.GetString($"QuizAnswer_{status}") ?? string.Empty;
    }
}

/// <summary>
/// The quiz screens every kind of quiz shows the same way: a question with its answer buttons, the line about the
/// previous answer above it, and the results of a finished quiz.
/// </summary>
public static class QuizMessages
{
    public sealed record Option(long Id, string Text);

    public sealed record ResultRow(UserQuizQuestionStatus Status, string Prompt, string Answer);

    /// <summary>
    /// "✅ prompt — answer" for the previous answer, an optional line with more about it, and a divider.
    /// </summary>
    public static TelegramMessageBuilder AppendAnswerFeedback(
        this TelegramMessageBuilder tmb,
        UserQuizQuestionStatus status,
        string prompt,
        string answer,
        string? details = null)
    {
        tmb
            .Append(QuizAnswer.GetMark(status))
            .Append(" ")
            .Append(prompt)
            .Append(" — ")
            .AppendRow(answer);

        if (details is not null)
            tmb.AppendRow(details);

        return tmb
            .AppendRow()
            .AppendRow(CommonStrings.Divider);
    }

    /// <summary>
    /// "Question n/m", the prompt in bold with an optional line under it, the options two in a row, then Skip,
    /// Finish quiz and Back to the menu.
    /// </summary>
    /// <param name="answerRoute">The POST route an option is sent to, with the question and the option ids.</param>
    /// <param name="finishRoute">The POST route that finishes the quiz.</param>
    public static TelegramMessageBuilder AppendQuestion(
        this TelegramMessageBuilder tmb,
        int number,
        int total,
        string prompt,
        string? details,
        IEnumerable<Option> options,
        long questionId,
        string answerRoute,
        string finishRoute)
    {
        tmb
            .AppendRow($"{QuizMode.Question} {number}/{total}")
            .AppendRow();

        if (details is null)
            tmb.Append($"<b>{prompt}</b>");
        else
            tmb.AppendRow($"<b>{prompt}</b>").Append(details);

        foreach (var row in options.Chunk(2))
        {
            tmb.AddInlineKeyboardButtons(row
                .Select(option => AnswerPath(answerRoute, questionId, option.Id)
                    .ToInlineKeyboardButton(option.Text)));
        }

        return tmb
            .AddInlineKeyboardButtons([
                AnswerPath(answerRoute, questionId, QuizAnswer.SkipOptionId)
                    .ToInlineKeyboardButton(QuizMode.SkipButtonName)
            ])
            .AddInlineKeyboardButtons([
                new CallbackRoutePath(finishRoute, RouteMethod.Post)
                    .ToInlineKeyboardButton(QuizMode.FinishQuiz)
            ])
            .AddBackMenuButton(TelegramRoutes.Menu);
    }

    /// <summary>
    /// The title, a line per question, and "This session" with the answer counts. The lines about learned and
    /// in-progress items are added only when given; what follows is up to the quiz.
    /// </summary>
    public static TelegramMessageBuilder AppendResults(
        this TelegramMessageBuilder tmb,
        IReadOnlyList<ResultRow> rows,
        string? learnedLine,
        string? inProgressLine)
    {
        tmb
            .AppendRow(QuizMode.QuizFinishedTitle)
            .AppendRow();

        foreach (var row in rows)
            tmb.AppendRow($"{QuizAnswer.GetMark(row.Status)} {row.Prompt} — {row.Answer}");

        var correctCount = rows.Count(r => r.Status == UserQuizQuestionStatus.Correct);
        var skippedCount = rows.Count(r => r.Status == UserQuizQuestionStatus.Skipped);

        tmb
            .AppendRow()
            .AppendRow(CommonStrings.Divider)
            .AppendRow(QuizMode.ThisSession);

        if (rows.Count > 0 && correctCount == rows.Count)
            tmb.AppendRow(QuizMode.Perfect);

        tmb
            .AppendRow($"{QuizMode.CorrectAnswers}: {correctCount}")
            .AppendRow($"{QuizMode.IncorrectAnswers}: {rows.Count - correctCount - skippedCount}")
            .AppendRow($"{QuizMode.SkippedAnswers}: {skippedCount}");

        if (learnedLine is not null)
            tmb.AppendRow(learnedLine);

        if (inProgressLine is not null)
            tmb.AppendRow(inProgressLine);

        return tmb;
    }

    private static CallbackRoutePath AnswerPath(string answerRoute, long questionId, long optionId)
    {
        return new CallbackRoutePath(answerRoute, RouteMethod.Post)
            .WithQueryParameter(ParameterNames.QuestionId, questionId)
            .WithQueryParameter(ParameterNames.AnswerWordId, optionId);
    }
}
