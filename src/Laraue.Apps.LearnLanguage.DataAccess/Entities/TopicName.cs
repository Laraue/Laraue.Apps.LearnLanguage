using System.ComponentModel.DataAnnotations;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// The name of a <see cref="Topic"/> in one interface language.
/// </summary>
public sealed class TopicName
{
    public long TopicId { get; init; }

    public Topic? Topic { get; set; }

    /// <summary>
    /// The interface language code, e.g. "ru".
    /// </summary>
    [MaxLength(2)]
    public required string Language { get; init; }

    [MaxLength(100)]
    public required string Text { get; init; }
}
