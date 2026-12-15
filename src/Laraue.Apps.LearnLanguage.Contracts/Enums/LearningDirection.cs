namespace Laraue.Apps.LearnLanguage.Contracts.Enums;

/// <summary>
/// What a quiz question shows and what the options are (LAN-59). Only the display differs: the progress of a word
/// is the same in both directions.
/// </summary>
public enum LearningDirection : byte
{
    /// <summary>
    /// The question is the English word, the options are its translations. The default.
    /// </summary>
    EnglishToLanguage = 0,

    /// <summary>
    /// The question is the translation, the options are English words.
    /// </summary>
    LanguageToEnglish = 1,
}
