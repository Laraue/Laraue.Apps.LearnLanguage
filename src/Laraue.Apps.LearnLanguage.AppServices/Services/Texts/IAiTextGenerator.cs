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

public class AiTextGenerationException(string message, Exception? inner = null) : Exception(message, inner);
