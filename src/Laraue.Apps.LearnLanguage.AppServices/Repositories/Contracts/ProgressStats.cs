namespace Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;

/// <summary>
/// A user's progress in one language pair, for the My Progress screen.
/// </summary>
public record ProgressStats(
    long LanguageId,
    string LanguageCode,
    IReadOnlyList<PracticedPair> PracticedPairs,
    int StreakDays,
    int WeekQuizzes,
    int WeekAnswers,
    int WeekCorrectAnswers,
    int Learned,
    int InProgress,
    int Total,
    IReadOnlyList<CefrLevelProgress> Levels,
    IReadOnlyList<DayLearned> LastDays,
    IReadOnlyList<MissedWord> MostMissed,
    IReadOnlyList<AlphabetProgress> Alphabets);

public record PracticedPair(long LanguageId, string LanguageCode);

public record CefrLevelProgress(string Level, int Learned, int Total);

public record DayLearned(DateOnly Date, int Learned);

public record MissedWord(long WordId, string Word, int Misses);

/// <summary>
/// Learned letters of an alphabet of the language (MIN-66). Empty when the user hasn't practised its letters.
/// </summary>
public record AlphabetProgress(string ScriptName, int Learned, int Total);
