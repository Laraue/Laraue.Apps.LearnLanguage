using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Repositories.Contracts;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Testing;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// Every interface language has every text, with the same placeholders as English.
/// </summary>
public class InterfaceLanguageTests : IntegrationTest
{
    private const string ResourcesNamespace = "Laraue.Apps.LearnLanguage.AppServices.Resources.";

    private static readonly Regex Placeholder = new(@"\{\d+\}");

    // The texts of the bot: every .resx in AppServices/Resources, by its base name.
    private static string[] ResourceNames() => typeof(InterfaceLanguage).Assembly
        .GetManifestResourceNames()
        .Where(name => name.StartsWith(ResourcesNamespace) && name.EndsWith(".resources"))
        .Select(name => name[..^".resources".Length])
        .ToArray();

    public static TheoryData<string, string> LanguagesAndResources()
    {
        var data = new TheoryData<string, string>();
        foreach (var language in InterfaceLanguage.Available.Where(l => l != InterfaceLanguage.Default))
            foreach (var resource in ResourceNames())
                data.Add(language.Code, resource);
        return data;
    }

    [Fact]
    public void FindsTheResources()
    {
        Assert.Contains(ResourcesNamespace + "Buttons", ResourceNames());
        Assert.Contains(ResourcesNamespace + "PartsOfSpeech", ResourceNames());
    }

    [Theory]
    [MemberData(nameof(LanguagesAndResources))]
    public void HasEveryTextWithTheSamePlaceholders(string languageCode, string resource)
    {
        var manager = new ResourceManager(resource, typeof(InterfaceLanguage).Assembly);
        var english = Texts(manager, CultureInfo.InvariantCulture);
        var translated = Texts(manager, new CultureInfo(languageCode));

        // A text without letters (✅, ❌) may stay out: the English one is used then.
        Assert.Empty(english.Where(x => x.Value.Any(char.IsLetter)).Select(x => x.Key).Except(translated.Keys));
        foreach (var (key, text) in english.Where(x => translated.ContainsKey(x.Key)))
        {
            Assert.False(string.IsNullOrWhiteSpace(translated[key]), $"{resource}.{key} is empty in {languageCode}");
            Assert.True(
                Placeholders(text).SequenceEqual(Placeholders(translated[key])),
                $"{resource}.{key} in {languageCode} has other placeholders: \"{translated[key]}\"");
        }
    }

    [Theory]
    [InlineData("uz", "uz")]
    [InlineData("ar", "ar")]
    [InlineData("ar-SA", "ar")]
    [InlineData("AR", "ar")]
    [InlineData("fa", "fa")]
    [InlineData("fa-IR", "fa")]
    [InlineData("ru-RU", "ru")]
    [InlineData("de", "en")]
    [InlineData(null, "en")]
    public void ForCode_TakesTheLanguagePartOfTheTag(string? telegramLanguageCode, string expected)
    {
        Assert.Equal(expected, InterfaceLanguage.ForCode(telegramLanguageCode).Code);
    }

    [Theory]
    [InlineData("uz", "uz", "Savol 1/")]
    [InlineData("fa-IR", "fa", "سؤال 1/")]
    public async Task QuizQuestion_UsesTheTelegramInterfaceLanguage(
        string telegramLanguageCode,
        string pair,
        string expectedQuestionPrefix)
    {
        using var telegramTestHost = GetTelegramTestHost();
        var languageId = DefaultContextData.GetWordLanguages().GetId(pair);

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = new User { Id = DefaultUser.Id, Username = DefaultUser.Username, LanguageCode = telegramLanguageCode },
                Data = new CallbackRoutePath(TelegramRoutes.StartFirstQuiz, RouteMethod.Post)
                    .WithTranslationDirection(new SelectedTranslation(languageId)),
                Message = new Message { Id = 1 },
            },
        });

        var text = telegramTestHost.Requests().Single<EditMessageTextRequest>().Text;
        Assert.StartsWith(expectedQuestionPrefix, text);
    }

    private static Dictionary<string, string> Texts(ResourceManager manager, CultureInfo culture) =>
        manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(x => (string)x.Key, x => (string)x.Value!);

    private static string[] Placeholders(string text) =>
        Placeholder.Matches(text).Select(m => m.Value).Order().ToArray();
}
