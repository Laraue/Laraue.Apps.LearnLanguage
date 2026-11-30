namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

public class LetterQuizQuestion : BaseEntity
{
    public long QuizId { get; set; }
    public LetterQuiz Quiz { get; set; } = null!;

    public long LetterId { get; set; }
    public Letter Letter { get; set; } = null!;

    public DateTime? AnsweredAt { get; set; }
    public UserQuizQuestionStatus Status { get; set; }

    /// <summary>
    /// The letter ids offered as answers, the asked letter among them.
    /// </summary>
    public long[] OptionIds { get; set; } = [];
}
