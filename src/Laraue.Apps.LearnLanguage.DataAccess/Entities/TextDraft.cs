namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The words a user ticked on the texts screen. Telegram callbacks carry no state, so the selection is kept here,
/// one row per user (LAN-55).
/// </summary>
public sealed class TextDraft
{
    public Guid UserId { get; set; }

    public long[] WordIds { get; set; } = [];

    public DateTime UpdatedAt { get; set; }
}
