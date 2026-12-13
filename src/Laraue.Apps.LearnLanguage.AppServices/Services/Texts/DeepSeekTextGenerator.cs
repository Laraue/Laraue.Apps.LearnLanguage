using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

/// <summary>
/// Asks DeepSeek's OpenAI-compatible chat completions API. The answer isn't validated and isn't retried: the text
/// may miss a word, that's accepted.
/// </summary>
public class DeepSeekTextGenerator(
    HttpClient httpClient,
    IOptions<DeepSeekOptions> options,
    ILogger<DeepSeekTextGenerator> logger) : IAiTextGenerator
{
    public async Task<string> GenerateAsync(
        GeneratedTextKind kind,
        string translationLanguage,
        IReadOnlyList<TextWord> words,
        CancellationToken ct = default)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new AiTextGenerationException(AiTextFailureReason.NotConfigured, "The DeepSeek API key is not set.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
        request.Headers.Authorization = new("Bearer", settings.ApiKey);
        var body = new Dictionary<string, object>
        {
            ["model"] = settings.Model,
            ["max_tokens"] = settings.MaxTokens,
            ["stream"] = false,
            ["messages"] = new[] { new { role = "user", content = BuildPrompt(kind, translationLanguage, words) } },
            // DeepSeek thinks unless told not to.
            ["thinking"] = new { type = settings.Thinking ? "enabled" : "disabled" },
        };

        if (settings.Thinking)
            body["reasoning_effort"] = settings.ReasoningEffort;
        else
            body["temperature"] = settings.Temperature;

        request.Content = JsonContent.Create(body);

        try
        {
            using var response = await httpClient.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();

            var completion = await response.Content.ReadFromJsonAsync<ChatCompletion>(ct);
            var usage = completion?.Usage?.ToString() ?? "?";
            logger.LogInformation("DeepSeek text generated, model {Model}, usage {Usage}", settings.Model, usage);

            var choice = completion?.Choices?.FirstOrDefault();
            var text = choice?.Message?.Content;
            if (string.IsNullOrWhiteSpace(text))
                throw new AiTextGenerationException(AiTextFailureReason.Empty, "DeepSeek answered with an empty text.");

            // The model hit max_tokens: the text ends mid-sentence, so it is not used.
            if (choice!.FinishReason == "length")
            {
                logger.LogWarning("DeepSeek text was cut off at the token limit, usage {Usage}", usage);
                throw new AiTextGenerationException(
                    AiTextFailureReason.Truncated, "DeepSeek stopped at the token limit, the text is cut off.");
            }

            return text.Trim();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException
                                  && !ct.IsCancellationRequested)
        {
            logger.LogError(e, "DeepSeek request failed");
            throw new AiTextGenerationException(AiTextFailureReason.Request, "DeepSeek request failed.", e);
        }
    }

    // The part of the chat completions answer that is read. A missing property is null, a wrong shape is a JsonException.
    private sealed record ChatCompletion(
        [property: JsonPropertyName("choices")] List<Choice>? Choices,
        [property: JsonPropertyName("usage")] JsonElement? Usage);

    private sealed record Choice(
        [property: JsonPropertyName("message")] Message? Message,
        [property: JsonPropertyName("finish_reason")] string? FinishReason);

    private sealed record Message([property: JsonPropertyName("content")] string? Content);

    private static string Genre(GeneratedTextKind kind) => kind switch
    {
        GeneratedTextKind.Comedy => "a funny story",
        GeneratedTextKind.Detective => "a detective story with a crime, a killer and an investigation",
        GeneratedTextKind.Horror => "a scary horror story",
        _ => "a story about everyday life",
    };

    /// <summary>
    /// How long the story is, in words. A plot with several steps needs room: in too short a text the model
    /// crams everything in and rushes.
    /// </summary>
    private static string Length(GeneratedTextKind kind) => kind switch
    {
        GeneratedTextKind.Detective => "300 to 450",
        GeneratedTextKind.Comedy or GeneratedTextKind.Horror => "250 to 350",
        _ => "200 to 300",
    };

    /// <summary>
    /// The plan the story follows, so each genre has the shape readers expect from it.
    /// </summary>
    private static string[] Structure(GeneratedTextKind kind) => kind switch
    {
        GeneratedTextKind.Comedy =>
        [
            "Introduce a funny main character with a simple goal.",
            "A misunderstanding or a silly mistake starts a chain of problems.",
            "Every attempt to fix it makes things worse, and the situation becomes more and more absurd.",
            "End with a surprising, funny twist, a punchline. The humor comes from the situations and the dialogue, not from wordplay.",
        ],
        GeneratedTextKind.Detective =>
        [
            "Introduce the detective and the place, for example a house, a hotel or a small town.",
            "A real crime happens: a murder, described without graphic details. Show who was killed and when.",
            "The detective questions three or four suspects. Each of them has a motive and says something suspicious, and the detective finds one or two clues.",
            "At the end the detective gathers everyone and reveals who the killer is, explains how the crime was done and which clues proved it. The killer must be one of the suspects introduced earlier, and is named only in this final scene.",
        ],
        GeneratedTextKind.Horror =>
        [
            "Start calmly: a normal person in a normal place.",
            "Something strange begins to happen: a sound, a shadow, a cold wind, a door that opens by itself.",
            "The fear grows with small scary details, and the character understands that they are not alone.",
            "A frightening discovery or a sudden scare as the climax.",
            "End with a creepy twist or an unresolved threat. Build suspense, with no blood or gore.",
        ],
        _ =>
        [
            "Introduce a character and an ordinary day in their life.",
            "A small event or problem happens, for example at home, at work, at school or in a shop.",
            "The character solves the problem, talking with other people.",
            "End calmly with how the day finished and what the character feels.",
        ],
    };

    /// <summary>
    /// "- coach (verb) — тренировать. Meaning: To train someone."
    /// </summary>
    private static string Describe(TextWord word)
    {
        var line = new StringBuilder($"- {word.Word}");
        if (!string.IsNullOrWhiteSpace(word.PartOfSpeech))
            line.Append($" ({word.PartOfSpeech})");

        line.Append($" — {word.Translation}");
        if (!string.IsNullOrWhiteSpace(word.Meaning))
            line.Append($". Meaning: {word.Meaning.Trim()}");

        return line.ToString();
    }

    internal static string BuildPrompt(
        GeneratedTextKind kind,
        string translationLanguage,
        IReadOnlyList<TextWord> words)
    {
        var builder = new StringBuilder();
        // The fixed instructions go first and the words last, so the start of every request is the same and
        // DeepSeek's context cache can serve it at the cheaper rate.
        builder.AppendLine("I am learning English. Write a story in English for a beginner.");
        builder.AppendLine("Use every word from the list at the end, in a form that fits the sentence.");
        builder.AppendLine("Every other word, one that is not in the list, must be as easy as possible: the most common basic English words (A1 level), short and simple, no rare words. Use only as many of them as the text needs to stay natural and readable.");
        builder.AppendLine("Each word comes with its part of speech, its translation and its meaning in English. Use every word only in that meaning and as that part of speech. Many words have other meanings, do not use them.");
        builder.AppendLine("Write in plain, literal language: no idioms, no metaphors, no figurative or poetic expressions. Every sentence must mean exactly what it says, so a learner can understand it without guessing.");
        builder.AppendLine("Use a natural mix of tenses, not only the present simple: mostly the past simple for the events, and where it fits the past continuous, the present perfect, the future simple and the present tenses in dialogue. Keep the sentences short and the grammar clear.");
        builder.AppendLine("Wrap every word from the list, in the form you used it, in double asterisks, like **word**. Do not mark any other word.");
        builder.AppendLine("Answer with the text only: no title, no other markdown, no translations, no comments.");
        builder.AppendLine();
        builder.AppendLine($"Write {Genre(kind)}, {Length(kind)} words. Follow this structure:");
        foreach (var (index, step) in Structure(kind).Index())
            builder.AppendLine($"{index + 1}. {step}");

        builder.AppendLine("Give every step its own two to four sentences, so the story is not rushed and nothing is crammed in.");
        builder.AppendLine();
        builder.AppendLine($"Translation language: {translationLanguage}.");
        builder.AppendLine("Words:");
        foreach (var word in words)
            builder.AppendLine(Describe(word));

        return builder.ToString();
    }
}
