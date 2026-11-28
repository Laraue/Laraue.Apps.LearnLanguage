using System.Globalization;
using System.Resources;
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
/// Parts of speech are shown in the user's interface language (MIN-61).
/// </summary>
public class PartOfSpeechLabelTests : IntegrationTest
{
    private static readonly ResourceManager Resources = new(
        "Laraue.Apps.LearnLanguage.AppServices.Resources.PartsOfSpeech",
        typeof(PartOfSpeechLabel).Assembly);

    public static TheoryData<string> PartOfSpeechNames()
    {
        var data = new TheoryData<string>();
        foreach (var item in DefaultContextData.GetPartOfSpeeches().Items)
            data.Add(item.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(PartOfSpeechNames))]
    public void EveryPartOfSpeech_ShouldHaveEnglishAndRussianLabel(string name)
    {
        var key = PartOfSpeechLabel.ToKey(name);

        Assert.Equal(name, Resources.GetString(key, CultureInfo.InvariantCulture));

        var russian = Resources.GetResourceSet(new CultureInfo("ru"), createIfNotExists: true, tryParents: false)!
            .GetString(key);
        Assert.False(string.IsNullOrEmpty(russian), $"No Russian label for '{name}'");
        Assert.NotEqual(name, russian);
    }

    [Theory]
    [InlineData("ru", "noun", "сущ.")]
    [InlineData("ru", "auxiliary verb", "вспом. гл.")]
    [InlineData("en", "noun", "noun")]
    [InlineData("ru", "not a part of speech", "not a part of speech")]
    public void Get_ShouldReturnLabelInInterfaceLanguage(string languageCode, string name, string expected)
    {
        using var _ = InterfaceCulture.Use(languageCode);

        Assert.Equal(expected, PartOfSpeechLabel.Get(name));
    }

    [Fact]
    public async Task QuizQuestion_ShouldShowPartOfSpeechInRussian_ForRussianUser()
    {
        using var telegramTestHost = GetTelegramTestHost();
        var ruLanguageId = DefaultContextData.GetWordLanguages().GetId("ru");

        await telegramTestHost.SendUpdateAsync(new Update
        {
            CallbackQuery = new CallbackQuery
            {
                From = new User { Id = DefaultUser.Id, Username = DefaultUser.Username, LanguageCode = "ru" },
                Data = new CallbackRoutePath(TelegramRoutes.StartFirstQuiz, RouteMethod.Post)
                    .WithTranslationDirection(new SelectedTranslation(ruLanguageId)),
                Message = new Message { Id = 1 },
            },
        });

        var firstQuestionPartOfSpeech = telegramTestHost.GetFromDb(db => db.UserQuizQuestions
            .OrderBy(q => q.Id)
            .Select(q => q.Word.PartOfSpeech!.Name)
            .First());

        string expected;
        using (InterfaceCulture.Use("ru"))
            expected = PartOfSpeechLabel.Get(firstQuestionPartOfSpeech);

        var text = telegramTestHost.Requests().Single<EditMessageTextRequest>().Text;
        Assert.Contains($"\n{expected}", text);
        Assert.DoesNotContain($"\n{firstQuestionPartOfSpeech}", text);
    }
}
