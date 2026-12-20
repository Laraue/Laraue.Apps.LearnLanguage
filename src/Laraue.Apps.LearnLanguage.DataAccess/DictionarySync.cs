using System.Security.Cryptography;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Laraue.Apps.LearnLanguage.DataAccess;

/// <summary>
/// Applies translations.json to the words and translations tables, topics.json and wordTopics.json to the topics,
/// topic_names and word_topics tables (LAN-62), and letters.json to the scripts and letters tables (MIN-66). The dictionary used to be seeded with HasData, which put it into every
/// migration's model and made applying a migration need more memory than the production container has. Words,
/// translations, topic links, scripts and letters missing from the files are deleted, together with the users'
/// history for them (the foreign keys cascade).
/// </summary>
public sealed class DictionarySync(DatabaseContext context, ILogger<DictionarySync> logger)
{
    /// <summary>
    /// Everything the synced rows are built from: the words file and the files its names are resolved against.
    /// </summary>
    private static readonly string[] SourceFiles =
        ["translations.json", "topics.json", "wordTopics.json", "languages.json", "partsOfSpeech.json", "letters.json"];

    /// <summary>
    /// The version of what the sync writes, a part of the hash: raise it when the sync starts to write more
    /// columns, so a dictionary file that didn't change is synced again. 2: words.meaning (LAN-55), 3: topics
    /// and their names (LAN-62).
    /// </summary>
    private const int SyncFormat = 3;

    public async Task SyncAsync(CancellationToken ct = default)
    {
        var hash = ComputeSourceHash();

        var version = await context.DictionaryVersions.SingleOrDefaultAsync(ct);
        if (version?.Hash == hash)
        {
            logger.LogInformation("Dictionary is up to date, hash {Hash}", hash);
            return;
        }

        var words = DefaultContextData.GetWords();
        var partsOfSpeech = DefaultContextData.GetPartOfSpeeches();
        var topics = DefaultContextData.GetTopics();
        var topicIds = topics.ToDictionary(x => x.Name, x => x.Id);
        var wordTopicLinks = DefaultContextData.GetWordTopicLinks();
        var languages = DefaultContextData.GetWordLanguages();
        var scriptsData = DefaultContextData.GetScripts();

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();

        // Primary keys make a duplicate in the file fail the sync instead of being applied twice.
        await ExecuteAsync(connection, """
            CREATE TEMP TABLE sync_words (
                id bigint PRIMARY KEY,
                text text NOT NULL,
                transcription text,
                cefr_level_id bigint,
                part_of_speech_id bigint NOT NULL,
                meaning text
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_translations (
                word_id bigint,
                language_id bigint,
                text text NOT NULL,
                transcription text,
                PRIMARY KEY (word_id, language_id)
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_topics (
                id bigint PRIMARY KEY,
                name text NOT NULL,
                "order" integer NOT NULL,
                is_enabled boolean NOT NULL
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_topic_names (
                topic_id bigint,
                language text,
                text text NOT NULL,
                PRIMARY KEY (topic_id, language)
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_word_topics (
                word_id bigint,
                topic_id bigint,
                PRIMARY KEY (word_id, topic_id)
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_scripts (
                id bigint PRIMARY KEY,
                name text NOT NULL,
                language_id bigint NOT NULL
            ) ON COMMIT DROP;
            CREATE TEMP TABLE sync_letters (
                id bigint PRIMARY KEY,
                script_id bigint NOT NULL,
                text text NOT NULL,
                name text NOT NULL,
                "order" integer NOT NULL,
                "row" integer NOT NULL
            ) ON COMMIT DROP;
            """, ct);

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_words (id, text, transcription, cefr_level_id, part_of_speech_id, meaning) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var word in words)
            {
                await import.StartRowAsync(ct);
                await import.WriteAsync((long)word.Id, NpgsqlDbType.Bigint, ct);
                await import.WriteAsync(word.Word, NpgsqlDbType.Text, ct);
                await WriteNullableAsync(import, word.Transcription, NpgsqlDbType.Text, ct);
                await WriteNullableAsync(
                    import,
                    word.CefrLevel is not null ? DefaultContextData.CefrLevels.GetId(word.CefrLevel) : null,
                    NpgsqlDbType.Bigint,
                    ct);
                await import.WriteAsync(partsOfSpeech.GetId(word.PartOfSpeech), NpgsqlDbType.Bigint, ct);
                await WriteNullableAsync(import, CutMeaning(word.Meaning), NpgsqlDbType.Text, ct);
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_translations (word_id, language_id, text, transcription) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var word in words)
            {
                foreach (var translation in word.Translations)
                {
                    await import.StartRowAsync(ct);
                    await import.WriteAsync((long)word.Id, NpgsqlDbType.Bigint, ct);
                    await import.WriteAsync(languages.GetId(translation.Language), NpgsqlDbType.Bigint, ct);
                    await import.WriteAsync(translation.Text, NpgsqlDbType.Text, ct);
                    await WriteNullableAsync(import, translation.Transcription, NpgsqlDbType.Text, ct);
                }
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_word_topics (word_id, topic_id) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var link in wordTopicLinks)
            {
                foreach (var topic in link.Topics.Distinct())
                {
                    if (!topicIds.TryGetValue(topic, out var topicId))
                        throw new InvalidOperationException(
                            $"Word {link.WordId} has topic {topic} that is not in topics.json");

                    await import.StartRowAsync(ct);
                    await import.WriteAsync(link.WordId, NpgsqlDbType.Bigint, ct);
                    await import.WriteAsync(topicId, NpgsqlDbType.Bigint, ct);
                }
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_topics (id, name, \"order\", is_enabled) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var topic in topics)
            {
                await import.StartRowAsync(ct);
                await import.WriteAsync(topic.Id, NpgsqlDbType.Bigint, ct);
                await import.WriteAsync(topic.Name, NpgsqlDbType.Text, ct);
                await import.WriteAsync(topic.Order, NpgsqlDbType.Integer, ct);
                await import.WriteAsync(topic.Enabled, NpgsqlDbType.Boolean, ct);
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_topic_names (topic_id, language, text) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var topic in topics)
            {
                foreach (var (language, text) in topic.Names)
                {
                    await import.StartRowAsync(ct);
                    await import.WriteAsync(topic.Id, NpgsqlDbType.Bigint, ct);
                    await import.WriteAsync(language, NpgsqlDbType.Text, ct);
                    await import.WriteAsync(text, NpgsqlDbType.Text, ct);
                }
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_scripts (id, name, language_id) FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var script in scriptsData.Scripts)
            {
                await import.StartRowAsync(ct);
                await import.WriteAsync(script.Id, NpgsqlDbType.Bigint, ct);
                await import.WriteAsync(script.Name, NpgsqlDbType.Text, ct);
                await import.WriteAsync(script.LanguageId, NpgsqlDbType.Bigint, ct);
            }

            await import.CompleteAsync(ct);
        }

        await using (var import = await connection.BeginBinaryImportAsync(
            "COPY sync_letters (id, script_id, text, name, \"order\", \"row\") FROM STDIN (FORMAT BINARY)",
            ct))
        {
            foreach (var letter in scriptsData.Letters)
            {
                await import.StartRowAsync(ct);
                await import.WriteAsync(letter.Id, NpgsqlDbType.Bigint, ct);
                await import.WriteAsync(letter.ScriptId, NpgsqlDbType.Bigint, ct);
                await import.WriteAsync(letter.Text, NpgsqlDbType.Text, ct);
                await import.WriteAsync(letter.Name, NpgsqlDbType.Text, ct);
                await import.WriteAsync(letter.Order, NpgsqlDbType.Integer, ct);
                await import.WriteAsync(letter.Row, NpgsqlDbType.Integer, ct);
            }

            await import.CompleteAsync(ct);
        }

        // A topic missing from the file is deleted with its word links and the users' selections. The topics go
        // first: a topic changes its name only by the id, so the names never clash on the unique index.
        var deletedTopics = await ExecuteAsync(connection, """
            DELETE FROM topics t
            WHERE NOT EXISTS (SELECT 1 FROM sync_topics s WHERE s.id = t.id)
            """, ct);

        var upsertedTopics = await ExecuteAsync(connection, """
            INSERT INTO topics (id, name, "order", is_enabled)
            SELECT id, name, "order", is_enabled FROM sync_topics
            ON CONFLICT (id) DO UPDATE SET
                name = EXCLUDED.name,
                "order" = EXCLUDED."order",
                is_enabled = EXCLUDED.is_enabled
            WHERE (topics.name, topics."order", topics.is_enabled)
                IS DISTINCT FROM (EXCLUDED.name, EXCLUDED."order", EXCLUDED.is_enabled)
            """, ct);

        var deletedTopicNames = await ExecuteAsync(connection, """
            DELETE FROM topic_names n
            WHERE NOT EXISTS (SELECT 1 FROM sync_topic_names s WHERE s.topic_id = n.topic_id AND s.language = n.language)
            """, ct);

        var upsertedTopicNames = await ExecuteAsync(connection, """
            INSERT INTO topic_names (topic_id, language, text)
            SELECT topic_id, language, text FROM sync_topic_names
            ON CONFLICT (topic_id, language) DO UPDATE SET text = EXCLUDED.text
            WHERE topic_names.text IS DISTINCT FROM EXCLUDED.text
            """, ct);

        var deletedWordTopics = await ExecuteAsync(connection, """
            DELETE FROM word_topics t
            WHERE NOT EXISTS (SELECT 1 FROM sync_word_topics s WHERE s.word_id = t.word_id AND s.topic_id = t.topic_id)
            """, ct);

        var deletedTranslations = await ExecuteAsync(connection, """
            DELETE FROM translations t
            WHERE NOT EXISTS (SELECT 1 FROM sync_translations s WHERE s.word_id = t.word_id AND s.language_id = t.language_id)
            """, ct);

        var deletedWords = await ExecuteAsync(connection, """
            DELETE FROM words w
            WHERE NOT EXISTS (SELECT 1 FROM sync_words s WHERE s.id = w.id)
            """, ct);

        // Only the columns that come from the file are written, so the computed translation columns
        // (average_attempts, difficulty) keep their values. Unchanged rows are not touched.
        var upsertedWords = await ExecuteAsync(connection, """
            INSERT INTO words (id, text, transcription, cefr_level_id, part_of_speech_id, meaning)
            SELECT id, text, transcription, cefr_level_id, part_of_speech_id, meaning FROM sync_words
            ON CONFLICT (id) DO UPDATE SET
                text = EXCLUDED.text,
                transcription = EXCLUDED.transcription,
                cefr_level_id = EXCLUDED.cefr_level_id,
                part_of_speech_id = EXCLUDED.part_of_speech_id,
                meaning = EXCLUDED.meaning
            WHERE (words.text, words.transcription, words.cefr_level_id, words.part_of_speech_id, words.meaning)
                IS DISTINCT FROM (EXCLUDED.text, EXCLUDED.transcription, EXCLUDED.cefr_level_id, EXCLUDED.part_of_speech_id, EXCLUDED.meaning)
            """, ct);

        var upsertedTranslations = await ExecuteAsync(connection, """
            INSERT INTO translations (word_id, language_id, text, transcription)
            SELECT word_id, language_id, text, transcription FROM sync_translations
            ON CONFLICT (word_id, language_id) DO UPDATE SET
                text = EXCLUDED.text,
                transcription = EXCLUDED.transcription
            WHERE (translations.text, translations.transcription)
                IS DISTINCT FROM (EXCLUDED.text, EXCLUDED.transcription)
            """, ct);

        var insertedWordTopics = await ExecuteAsync(connection, """
            INSERT INTO word_topics (word_id, topic_id)
            SELECT word_id, topic_id FROM sync_word_topics
            ON CONFLICT DO NOTHING
            """, ct);

        var deletedLetters = await ExecuteAsync(connection, """
            DELETE FROM letters l
            WHERE NOT EXISTS (SELECT 1 FROM sync_letters s WHERE s.id = l.id)
            """, ct);

        var deletedScripts = await ExecuteAsync(connection, """
            DELETE FROM scripts c
            WHERE NOT EXISTS (SELECT 1 FROM sync_scripts s WHERE s.id = c.id)
            """, ct);

        var upsertedScripts = await ExecuteAsync(connection, """
            INSERT INTO scripts (id, name, language_id)
            SELECT id, name, language_id FROM sync_scripts
            ON CONFLICT (id) DO UPDATE SET
                name = EXCLUDED.name,
                language_id = EXCLUDED.language_id
            WHERE (scripts.name, scripts.language_id) IS DISTINCT FROM (EXCLUDED.name, EXCLUDED.language_id)
            """, ct);

        // A letter may take a name another letter of its script has now (two answers swapped, or one renamed to
        // the old name of the next): the unique index on (script_id, name) is checked row by row, so the changed
        // letters first get a temporary name of their own.
        await ExecuteAsync(connection, """
            UPDATE letters l
            SET name = '#' || l.id
            FROM sync_letters s
            WHERE s.id = l.id
                AND (l.script_id, l.name) IS DISTINCT FROM (s.script_id, s.name)
            """, ct);

        var upsertedLetters = await ExecuteAsync(connection, """
            INSERT INTO letters (id, script_id, text, name, "order", "row")
            SELECT id, script_id, text, name, "order", "row" FROM sync_letters
            ON CONFLICT (id) DO UPDATE SET
                script_id = EXCLUDED.script_id,
                text = EXCLUDED.text,
                name = EXCLUDED.name,
                "order" = EXCLUDED."order",
                "row" = EXCLUDED."row"
            WHERE (letters.script_id, letters.text, letters.name, letters."order", letters."row")
                IS DISTINCT FROM (EXCLUDED.script_id, EXCLUDED.text, EXCLUDED.name, EXCLUDED."order", EXCLUDED."row")
            """, ct);

        if (version is null)
        {
            version = new DictionaryVersion { Id = DictionaryVersion.SingleRowId, Hash = hash };
            context.DictionaryVersions.Add(version);
        }
        else
        {
            version.Hash = hash;
        }

        version.SyncedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Dictionary synced, hash {Hash}. Words: {UpsertedWords} inserted or updated, {DeletedWords} deleted. " +
            "Translations: {UpsertedTranslations} inserted or updated, {DeletedTranslations} deleted. " +
            "Topics: {UpsertedTopics} inserted or updated, {DeletedTopics} deleted. " +
            "Topic names: {UpsertedTopicNames} inserted or updated, {DeletedTopicNames} deleted. " +
            "Word topics: {InsertedWordTopics} inserted, {DeletedWordTopics} deleted. " +
            "Scripts: {UpsertedScripts} inserted or updated, {DeletedScripts} deleted. " +
            "Letters: {UpsertedLetters} inserted or updated, {DeletedLetters} deleted",
            hash,
            upsertedWords,
            deletedWords,
            upsertedTranslations,
            deletedTranslations,
            upsertedTopics,
            deletedTopics,
            upsertedTopicNames,
            deletedTopicNames,
            insertedWordTopics,
            deletedWordTopics,
            upsertedScripts,
            deletedScripts,
            upsertedLetters,
            deletedLetters);
    }

    /// <summary>
    /// The meaning as the column takes it: a longer one is cut.
    /// </summary>
    private static string? CutMeaning(string? meaning) =>
        string.IsNullOrWhiteSpace(meaning)
            ? null
            : meaning.Length <= Word.MeaningMaxLength ? meaning : meaning[..Word.MeaningMaxLength];

    private static string ComputeSourceHash()
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(BitConverter.GetBytes(SyncFormat));
        foreach (var file in SourceFiles)
        {
            sha.AppendData(File.ReadAllBytes(DefaultContextData.GetJsonFilePath(file)));
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static Task WriteNullableAsync(
        NpgsqlBinaryImporter import,
        string? value,
        NpgsqlDbType type,
        CancellationToken ct)
    {
        return value is null ? import.WriteNullAsync(ct) : import.WriteAsync(value, type, ct);
    }

    private static Task WriteNullableAsync(
        NpgsqlBinaryImporter import,
        long? value,
        NpgsqlDbType type,
        CancellationToken ct)
    {
        return value is null ? import.WriteNullAsync(ct) : import.WriteAsync(value.Value, type, ct);
    }
}
