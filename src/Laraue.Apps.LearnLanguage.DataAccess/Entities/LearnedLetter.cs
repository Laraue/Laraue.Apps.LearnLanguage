namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The user's progress on a letter: learned after several correct answers in a row, like a word.
/// </summary>
public class LearnedLetter
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    public long LetterId { get; set; }
    public Letter? Letter { get; set; }

    public int WinStreakCount { get; set; }
    public DateTime? LearnedAt { get; set; }
}
