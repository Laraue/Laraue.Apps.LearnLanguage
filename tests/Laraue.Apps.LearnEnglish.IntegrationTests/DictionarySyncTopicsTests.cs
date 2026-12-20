using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The topics are the situations of topics.json, with a name in every interface language (LAN-62).
/// </summary>
public class DictionarySyncTopicsTests : IntegrationTest
{
    private static readonly string[] InterfaceLanguages = InterfaceLanguage.Available.Select(x => x.Code).ToArray();

    [Fact]
    public void TopicsFile_ShouldHaveAUniqueKeyAndNameInEveryInterfaceLanguage()
    {
        var topics = DefaultContextData.GetTopics();

        Assert.NotEmpty(topics);
        Assert.Equal(topics.Length, topics.Select(x => x.Id).Distinct().Count());
        Assert.Equal(topics.Length, topics.Select(x => x.Order).Distinct().Count());
        foreach (var topic in topics)
        {
            Assert.Equal(InterfaceLanguages.Order(), topic.Names.Keys.Order());
            Assert.All(topic.Names.Values, name =>
            {
                Assert.False(string.IsNullOrWhiteSpace(name));
                Assert.True(name.Length <= 100, $"{topic.Name}: the name is too long");
            });
        }
    }

    [Fact]
    public void Sync_ShouldWriteTheTopicsOfTheFileWithTheirNames()
    {
        using var host = GetTelegramTestHost();
        var expected = DefaultContextData.GetTopics();

        var topics = host.GetFromDb(db => db.Topics.OrderBy(t => t.Order).ToArray());
        var names = host.GetFromDb(db => db.TopicNames.ToArray());

        Assert.Equal(expected.Select(x => x.Name), topics.Select(x => x.Name));
        Assert.Equal(expected.Select(x => x.Id), topics.Select(x => x.Id));
        Assert.All(topics, t => Assert.True(t.IsEnabled));
        Assert.Equal(expected.Sum(x => x.Names.Count), names.Length);

        var cafe = expected.Single(x => x.Name == "cafe_restaurant");
        Assert.Equal("Кафе и рестораны", names.Single(n => n.TopicId == cafe.Id && n.Language == "ru").Text);
    }

    [Fact]
    public void Sync_ShouldWriteTheTopicsOfTheWords_AndEveryTopicHasWords()
    {
        using var host = GetTelegramTestHost();
        var links = DefaultContextData.GetWordTopicLinks();

        var written = host.GetFromDb(db => db.WordTopics.ToArray());
        var wordsOfTopic = host.GetFromDb(db => db.Topics
            .Select(t => new TopicWords { Name = t.Name, Count = t.WordTopics.Count })
            .ToArray());

        Assert.Equal(links.Sum(x => x.Topics.Distinct().Count()), written.Length);
        Assert.All(links, x => Assert.InRange(x.Topics.Length, 1, 3));
        // A topic with a handful of words is not worth a button (a topic of topics.json can be disabled instead).
        Assert.All(wordsOfTopic, t => Assert.True(t.Count >= 3, $"{t.Name} has {t.Count} words"));
    }

    private sealed class TopicWords
    {
        public required string Name { get; init; }
        public int Count { get; init; }
    }
}
