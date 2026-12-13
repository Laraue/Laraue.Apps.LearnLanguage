using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The dictionary sync writes the words' English meanings (LAN-55).
/// </summary>
public class DictionarySyncMeaningTests : IntegrationTest
{
    [Fact]
    public void Sync_ShouldWriteMeaningOfEveryWord_CutToTheColumnSize()
    {
        using var host = GetTelegramTestHost();

        var meanings = host.GetFromDb(db => db.Words.Select(w => w.Meaning).ToArray());

        Assert.NotEmpty(meanings);
        Assert.All(meanings, m => Assert.False(string.IsNullOrWhiteSpace(m)));
        Assert.All(meanings, m => Assert.True(m!.Length <= Word.MeaningMaxLength));
    }
}
