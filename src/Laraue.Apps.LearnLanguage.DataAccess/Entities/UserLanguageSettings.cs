using Laraue.Apps.LearnLanguage.Contracts.Enums;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The settings of a user for one learning pair (LAN-59), next to the CEFR levels and topics selected for it. A pair
/// without a row has the defaults.
/// </summary>
public class UserLanguageSettings
{
    public Guid UserId { get; set; }

    public User? User { get; set; }

    public long LanguageId { get; set; }

    public WordLanguage? Language { get; set; }

    /// <summary>
    /// Whether the quiz asks the English word or its translation.
    /// </summary>
    public LearningDirection Direction { get; set; }

    /// <summary>
    /// Whether the quiz question shows the English definition of the meaning (LAN-69). Off by default.
    /// </summary>
    public bool ShowMeanings { get; set; }
}
