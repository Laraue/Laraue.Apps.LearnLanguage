using System.Diagnostics.Metrics;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;

namespace Laraue.Apps.LearnLanguage.AppServices.Metrics;

/// <summary>
/// Language Bot's event counters. Every label has a few values at most: never a user, word or quiz id.
/// State that must survive a restart (how many users there are, how many were active this week) is a gauge
/// read from the database, see <see cref="LearnLanguageStateMetrics"/>. A counter is recorded after the row
/// is saved.
/// </summary>
public sealed class LearnLanguageMetrics
{
    public const string MeterName = "Laraue.Apps.LearnLanguage";

    private readonly Counter<long> _quizzesStarted;
    private readonly Counter<long> _quizzesFinished;
    private readonly Counter<long> _quizAnswers;
    private readonly Counter<long> _remindersSent;
    private readonly Counter<long> _textsGenerated;
    private readonly Counter<long> _textsFailed;

    public LearnLanguageMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _quizzesStarted = meter.CreateCounter<long>(
            "learnlanguage.quizzes.started",
            description: "Quizzes started.");

        _quizzesFinished = meter.CreateCounter<long>(
            "learnlanguage.quizzes.finished",
            description: "Quizzes finished (every question answered or skipped, or finished by the user).");

        _quizAnswers = meter.CreateCounter<long>(
            "learnlanguage.quiz.answers",
            description: "Quiz questions answered, by result (correct, incorrect, skipped).");

        _remindersSent = meter.CreateCounter<long>(
            "learnlanguage.reminders.sent",
            description: "Reminders sent, by kind (daily, abandonedquiz).");

        _textsGenerated = meter.CreateCounter<long>(
            "learnlanguage.texts.generated",
            description: "AI texts generated from the learning words (LAN-55), by genre.");

        _textsFailed = meter.CreateCounter<long>(
            "learnlanguage.texts.failed",
            description: "AI texts that were not generated (LAN-55), by reason: notconfigured, request, empty, " +
                "truncated (the model stopped at the token limit).");
    }

    public void RecordTextFailed(AiTextFailureReason reason) =>
        _textsFailed.Add(1, new KeyValuePair<string, object?>("reason", reason.ToString().ToLowerInvariant()));

    public void RecordTextGenerated(GeneratedTextKind kind) =>
        _textsGenerated.Add(1, new KeyValuePair<string, object?>("genre", kind.ToString().ToLowerInvariant()));

    public void RecordQuizStarted() => _quizzesStarted.Add(1);

    public void RecordQuizFinished() => _quizzesFinished.Add(1);

    public void RecordReminderSent(ReminderKind kind) =>
        _remindersSent.Add(1, new KeyValuePair<string, object?>("kind", kind.ToString().ToLowerInvariant()));

    public void RecordQuizAnswer(UserQuizQuestionStatus status)
    {
        if (status == UserQuizQuestionStatus.New)
        {
            return;
        }

        _quizAnswers.Add(1, new KeyValuePair<string, object?>("result", status.ToString().ToLowerInvariant()));
    }
}
