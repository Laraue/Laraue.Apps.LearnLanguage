using System.Runtime.CompilerServices;
using System.Text.Json;
using Laraue.Apps.LearnLanguage.Contracts;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Laraue.Core.Exceptions.Web;

namespace Laraue.Apps.LearnLanguage.DataAccess;

public class DefaultContextData
{
    public static string GetJsonFilePath(string fileName)
    {
        var assemblyDirectory = Path.GetDirectoryName(typeof(DatabaseContext).Assembly.Location)!;
        
        return Path.Combine(assemblyDirectory, fileName);
    }

    public static T[] GetJsonData<T>(string fileName)
    {
        using var stream = File.OpenRead(GetJsonFilePath(fileName));
        return JsonSerializer.Deserialize<T[]>(stream, Constants.TranslationFileJsonOptions)!;
    }
    
    public static DictionaryMap<CefrLevel> CefrLevels = new (
    [
        new () { Id = 1, Name = "A0" },
        new () { Id = 2, Name = "A1" },
        new () { Id = 3, Name = "A2" },
        new () { Id = 4, Name = "B1" },
        new () { Id = 5, Name = "B2" },
        new () { Id = 6, Name = "C1" },
        new () { Id = 7, Name = "C2" }
    ]);

    public static DictionaryMap<PartOfSpeech> GetPartOfSpeeches()
    {
        return new(GetJsonData<PartOfSpeech>("partsOfSpeech.json"));
    }
    
    public static DictionaryMap<WordLanguage> GetWordLanguages()
    {
        return new (GetJsonData<WordLanguage>("languages.json"));
    }
    
    /// <summary>
    /// The topics of topics.json with their names in the interface languages.
    /// </summary>
    public static ImportingTopic[] GetTopics()
    {
        var topics = GetJsonData<ImportingTopic>("topics.json");

        var duplicate = topics.GroupBy(x => x.Name).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Topic {duplicate.Key} is in topics.json twice");

        return topics;
    }

    public static DictionaryMap<Topic> GetWordTopics()
    {
        return new (GetTopics().Select(x => new Topic
        {
            Id = x.Id,
            Name = x.Name,
            Order = x.Order,
            IsEnabled = x.Enabled,
        }).ToArray());
    }

    /// <summary>
    /// The topics of the words from wordTopics.json: the keys of topics.json for every word.
    /// </summary>
    public static ImportingWordTopics[] GetWordTopicLinks()
    {
        return GetJsonData<ImportingWordTopics>("wordTopics.json");
    }

    /// <summary>
    /// A topic of topics.json. The description is for the tagging script (tools/tag_word_topics.py), the sync ignores it.
    /// </summary>
    public sealed record ImportingTopic(
        long Id,
        string Name,
        int Order,
        Dictionary<string, string> Names,
        bool Enabled = true,
        string? Description = null);

    public sealed record ImportingWordTopics(long WordId, string[] Topics);
    
    public static ImportingWord[] GetWords()
    {
        return GetJsonData<ImportingWord>("translations.json");
    }

    /// <summary>
    /// The alphabets and their letters from letters.json (MIN-66). A letter's id is its script's id * 100 plus its
    /// place in the alphabet, so appending letters keeps the ids of the others (and the users' progress on them).
    /// </summary>
    public static ScriptsData GetScripts()
    {
        var languages = GetWordLanguages();
        var importing = GetJsonData<ImportingScript>("letters.json");

        var scripts = importing
            .Select(s => new Script { Id = s.Id, Name = s.Name, LanguageId = languages.GetId(s.Language) })
            .ToArray();

        var letters = importing
            .SelectMany(s =>
            {
                var rows = GetRows(s);
                return s.Letters.Select((letter, index) => new Letter
                {
                    Id = s.Id * LettersPerScript + index + 1,
                    ScriptId = s.Id,
                    Text = letter.Text,
                    Name = letter.Name,
                    Order = index + 1,
                    Row = rows[index],
                });
            })
            .ToArray();

        return new ScriptsData { Scripts = scripts, Letters = letters };
    }

    /// <summary>
    /// The contents of letters.json: the scripts and the letters of all of them.
    /// </summary>
    public sealed class ScriptsData
    {
        public required Script[] Scripts { get; init; }
        public required Letter[] Letters { get; init; }
    }

    private const int LettersPerScript = 100;

    private const int DefaultRowLength = 6;

    /// <summary>
    /// The table row of each letter: by the script's "rows" (how many letters each row has, in order), or rows of
    /// <see cref="DefaultRowLength"/> without them.
    /// </summary>
    private static int[] GetRows(ImportingScript script)
    {
        if (script.Rows is not { } lengths)
        {
            return Enumerable.Range(0, script.Letters.Length).Select(i => i / DefaultRowLength + 1).ToArray();
        }

        if (lengths.Sum() != script.Letters.Length)
        {
            throw new InvalidOperationException(
                $"The rows of script {script.Name} have {lengths.Sum()} letters, the script has {script.Letters.Length}");
        }

        return lengths.SelectMany((length, row) => Enumerable.Repeat(row + 1, length)).ToArray();
    }

    private sealed record ImportingScript(
        long Id,
        string Language,
        string Name,
        ImportingLetter[] Letters,
        int[]? Rows);

    private sealed record ImportingLetter(string Text, string Name);

    public sealed class DictionaryMap<TEntity> where TEntity : IDictionaryEntity
    {
        public TEntity[] Items { get; }
        private Dictionary<long, string> ItemsById { get; }
        private Dictionary<string, long> ItemsByCode { get; }

        public DictionaryMap(TEntity[] items)
        {
            Items = items;
            ItemsById = Items.ToDictionary(x => x.Id, x => x.Name);
            ItemsByCode = Items.ToDictionary(x => x.Name, x => x.Id);
        }

        public string GetName(long id, [CallerMemberName] string propertyName = "")
        {
            var entity = Items.FirstOrDefault(l => l.Id == id);
            return entity?.Name ?? 
                throw new BadRequestException(propertyName, $"Unknown id: {id} has been passed for entity {typeof(TEntity)}");
        }
        
        public long GetId(string name, [CallerMemberName] string propertyName = "")
        {
            var entity = Items.FirstOrDefault(l => l.Name == name);
            return entity?.Id ?? 
                   throw new InvalidOperationException($"Unknown name: {name} has been passed for entity {typeof(TEntity)}");
        }
        
        public void EnsureExists(string name, [CallerMemberName] string propertyName = "")
        {
            _ = GetId(name);
        }
    }
}