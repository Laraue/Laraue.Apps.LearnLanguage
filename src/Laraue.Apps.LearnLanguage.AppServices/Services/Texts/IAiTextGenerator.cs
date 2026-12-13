using Laraue.Apps.LearnLanguage.DataAccess.Entities;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

/// <summary>
/// A word to repeat with its part of speech, English meaning and translation from the dictionary, so the model
/// doesn't have to guess which of the word's meanings is meant.
/// </summary>
public record TextWord(string Word, string Translation, string? PartOfSpeech = null, string? Meaning = null);

public interface IAiTextGenerator
{
    /// <summary>
    /// Writes an English text of the kind that uses the words.
    /// </summary>
    /// <exception cref="AiTextGenerationException">The model didn't answer with a text.</exception>
    Task<string> GenerateAsync(
        GeneratedTextKind kind,
        string translationLanguage,
        IReadOnlyList<TextWord> words,
        CancellationToken ct = default);
}

/// <summary>
/// Why a text wasn't generated. A label of the failed-texts metric, so keep the values few.
/// </summary>
public enum AiTextFailureReason
{
    /// <summary>The API key is not set.</summary>
    NotConfigured = 1,

    /// <summary>The request failed: network, timeout, an error status or an unreadable answer.</summary>
    Request = 2,

    /// <summary>The model answered with no text.</summary>
    Empty = 3,

    /// <summary>The model stopped at the token limit, so the text is cut off.</summary>
    Truncated = 4,
}

public class AiTextGenerationException(AiTextFailureReason reason, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public AiTextFailureReason Reason { get; } = reason;
}
