using System.ComponentModel.DataAnnotations;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// An alphabet of a language to learn, e.g. hiragana or katakana for Japanese (MIN-66). Seeded from letters.json.
/// </summary>
public sealed class Script : BaseEntity
{
    /// <summary>
    /// The script code, e.g. "hiragana". The interface shows its localized name by it.
    /// </summary>
    [MaxLength(20)]
    public required string Name { get; init; }

    public long LanguageId { get; init; }
    public WordLanguage Language { get; set; } = null!;

    public ICollection<Letter> Letters { get; set; } = null!;
}
