namespace Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;

/// <summary>
/// What Telegram shows about the bot: in search, on its profile and before the first /start. Users find the bot
/// mostly through Telegram search, which matches the name, so the name starts with what people search for.
/// Telegram limits: name 64, short description 120, description 512 characters.
/// </summary>
/// <param name="LanguageCode">Two-letter code of the users who see the texts, an empty string for everyone else.</param>
public sealed record BotProfileTexts(string LanguageCode, string Name, string ShortDescription, string Description)
{
    public static IReadOnlyList<BotProfileTexts> All { get; } =
    [
        new(
            LanguageCode: string.Empty,
            Name: "Vocabulary Bot — Learn English Words",
            ShortDescription: "Learn English words in Telegram: quizzes on 6,000 words from A1 to C1 in 10 languages. Free, no signup.",
            Description: """
                A free bot for building your English vocabulary.
                • Short quizzes on nearly 6,000 words from A1 to C1
                • Translations into 10 languages
                • Daily reminders and progress stats
                • Weekly leaderboard and achievements
                No app to install, no account to create — just press Start.
                """),
        new(
            LanguageCode: "ru",
            Name: "Английские слова — Vocabulary Bot",
            ShortDescription: "Учите английские слова в Telegram: квизы на 6000 слов от A1 до C1. Бесплатно, без регистрации.",
            Description: """
                Бесплатный бот, чтобы учить английские слова и пополнять словарный запас.
                • Короткие квизы на почти 6 000 слов от A1 до C1
                • Перевод на русский и ещё 9 языков
                • Ежедневные напоминания и статистика прогресса
                • Еженедельный рейтинг и достижения
                Без установки и регистрации — нажмите «Старт».
                """),
    ];
}
