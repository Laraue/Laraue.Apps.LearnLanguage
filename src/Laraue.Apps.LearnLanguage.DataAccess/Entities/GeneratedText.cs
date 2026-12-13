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

/// <summary>
/// The genre of the story. 0 was a poem, which was dropped, so it has no member.
/// </summary>
public enum GeneratedTextKind
{
    Everyday = 1,
    Comedy = 2,
    Adventure = 3,
    Fantasy = 4,
    Detective = 5,
    Horror = 6,
    SciFi = 7,
    Romance = 8,
}
