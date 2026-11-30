using System.ComponentModel.DataAnnotations;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// A letter of a <see cref="Script"/>, asked in alphabet quizzes (MIN-66).
/// </summary>
public sealed class Letter : BaseEntity
{
    public long ScriptId { get; init; }
    public Script Script { get; set; } = null!;

    /// <summary>
    /// How the letter is written, e.g. "あ" or "Б б".
    /// </summary>
    [MaxLength(10)]
    public required string Text { get; init; }

    /// <summary>
    /// The answer for the letter, in Latin letters: its sound ("ka") or, where several letters sound alike, its
    /// name ("ṣād"). Unique within the script.
    /// </summary>
    [MaxLength(20)]
    public required string Name { get; init; }

    /// <summary>
    /// The place of the letter in the alphabet, from 1. New letters are asked in this order.
    /// </summary>
    public int Order { get; init; }
}
