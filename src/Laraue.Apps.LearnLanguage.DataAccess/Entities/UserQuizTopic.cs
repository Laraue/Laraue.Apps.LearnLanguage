namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The topics selected for quiz's. All quiz questions will be related to these CEFR levels.
/// </summary>
public class UserQuizTopic
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>
    /// The learning pair the selection belongs to (LAN-58): every pair keeps its own settings.
    /// </summary>
    public long LanguageId { get; set; }
    public WordLanguage Language { get; set; } = null!;
    
    public long TopicId { get; set; }
    public Topic Topic { get; set; } = null!;
}