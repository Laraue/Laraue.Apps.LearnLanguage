using System.ComponentModel.DataAnnotations;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The bot's name and descriptions last set in Telegram for one language, so a restart compares with this row
/// instead of asking Telegram. A field is written only after Telegram accepted it; null means it was never set.
/// </summary>
public sealed class BotProfileState
{
    /// <summary>
    /// Two-letter language code, an empty string for the texts everyone else sees.
    /// </summary>
    [Key]
    [MaxLength(8)]
    public required string LanguageCode { get; set; }

    [MaxLength(64)]
    public string? Name { get; set; }

    [MaxLength(120)]
    public string? ShortDescription { get; set; }

    [MaxLength(512)]
    public string? Description { get; set; }

    /// <summary>
    /// When a field of this row was last set (UTC).
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}
