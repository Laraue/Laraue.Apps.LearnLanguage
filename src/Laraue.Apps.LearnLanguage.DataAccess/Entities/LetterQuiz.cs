namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// A quiz on the letters of a <see cref="Script"/> (MIN-66). Kept apart from <see cref="UserQuiz"/>, so letters
/// count towards no word progress: stats, achievements, the leaderboard and reminders read only word quizzes.
/// </summary>
public class LetterQuiz : BaseEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public long ScriptId { get; set; }
    public Script Script { get; set; } = null!;
    public UserQuizStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public IList<LetterQuizQuestion> Questions { get; set; } = null!;
}
