using System.ComponentModel.DataAnnotations;

namespace Laraue.Apps.LearnLanguage.DataAccess.Entities;

/// <summary>
/// A situation the words are learned for: a cafe, a hotel, greetings (LAN-62). The set comes from topics.json
/// through <see cref="DictionarySync"/>, so it can be edited in the file.
/// </summary>
public sealed class Topic : BaseEntity, IDictionaryEntity
{
    /// <summary>
    /// The stable key of the topic. A rename of what the users see changes <see cref="Names"/>, not the key.
    /// </summary>
    [MaxLength(100)]
    public required string Name { get; init; }

    /// <summary>
    /// The place of the topic in the list.
    /// </summary>
    public int Order { get; init; }

    /// <summary>
    /// A disabled topic is not offered to the users, its words and the saved selections stay.
    /// </summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>
    /// What the users see, for every interface language of the topic.
    /// </summary>
    public ICollection<TopicName> Names { get; set; } = [];

    public ICollection<WordTopic> WordTopics { get; set; } = [];

    public ICollection<UserQuizTopic> UserQuizTopics { get; set; } = [];
}
