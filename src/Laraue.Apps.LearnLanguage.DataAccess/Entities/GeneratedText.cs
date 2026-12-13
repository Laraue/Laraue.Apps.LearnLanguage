namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// An AI-written text the user asked for to repeat words they learned or met recently (LAN-55).
/// </summary>
public sealed class GeneratedText : BaseEntity
{
    public Guid UserId { get; set; }

    public User? User { get; set; }

    public GeneratedTextKind Kind { get; set; }

    /// <summary>
    /// The language of the translations the words were shown with, the user's learning pair.
    /// </summary>
    public long LanguageId { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// The words the user picked for the text. The text may contain other words too.
    /// </summary>
    public long[] WordIds { get; set; } = [];

    public DateTime CreatedAt { get; set; }
}

public enum GeneratedTextKind
{
    Poem,
    Story,
}
