namespace Laraue.Apps.LearnLanguage.AppServices;

public static class TelegramRoutes
{
    public const string CurrentQuiz = "quiz";
    public const string QuizLanguagePairs = "quiz/pairs";
    public const string StartQuiz = "sq";
    public const string StartFirstQuiz = "sfq";
    public const string ReviewQuiz = "rvq";
    public const string FinishQuiz = "fq";
    public const string SelectQuizAnswer = "sa";
    public const string TopicSelection = "ts";
    public const string TopicsClear = "ts/c";
    public const string CefrLevelSelection = "cs";
    public const string QuizAdditional = "qa";
    public const string QuizDirection = "qd";
    public const string QuizMeanings = "qm";
    
    public const string Alphabet = "ab";
    public const string AlphabetScript = "ab/t";
    public const string StartAlphabetQuiz = "ab/s";
    public const string SelectLetterAnswer = "ab/a";
    public const string FinishAlphabetQuiz = "ab/f";

    // AI texts to repeat recently learned words (LAN-55)
    public const string Texts = "tx";
    public const string TextsPage = "tx/p";
    public const string TextsToggle = "tx/t";
    public const string TextsGenerate = "tx/g";
    public const string TextsList = "tx/l";
    public const string TextsOpen = "tx/o";
    public const string TextsLanguage = "tx/lg";
    public const string TextsSetLanguage = "tx/ls";

    public const string Stat = "stat";
    public const string Leaderboard = "lb";
    public const string AchievementLeaderboard = "lb/a";
    public const string Achievements = "achs";
    public const string AchievementTitles = "achs/t";
    public const string AchievementsLocked = "achs/l";
    public const string Menu = "m";
    public const string OtherModes = "om";
    public const string Results = "rs";
    public const string DropMessage = "d";
    public const string AchievementMessagesOff = "ach/off";
    
    public const string Settings = "s";
    public const string InterfaceLanguageSettings = "s/ils";
    public const string LearnLanguageSettings = "s/lls";
    public const string RemindersSettings = "s/rem";
    public const string LeaderboardNameSettings = "s/lbn";
    public const string AchievementMessagesSettings = "s/ach";
    
    // Commands section
    public const string Start = "/start(.*)";
}