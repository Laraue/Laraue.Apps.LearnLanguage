using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
            throw new AiTextGenerationException("The DeepSeek API key is not set.");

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

            var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var usage = json.TryGetProperty("usage", out var u) ? u.ToString() : "?";
            logger.LogInformation("DeepSeek text generated, model {Model}, usage {Usage}", settings.Model, usage);

            var text = json.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(text))
                throw new AiTextGenerationException("DeepSeek answered with an empty text.");

            return text.Trim();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException
                                      or InvalidOperationException or TaskCanceledException
                                  && !ct.IsCancellationRequested)
        {
            logger.LogError(e, "DeepSeek request failed");
            throw new AiTextGenerationException("DeepSeek request failed.", e);
        }
    }

    private static string Describe(GeneratedTextKind kind) => kind switch
    {
        GeneratedTextKind.Comedy => "a funny story with a humorous twist",
        GeneratedTextKind.Adventure => "an exciting adventure story",
        GeneratedTextKind.Fantasy => "a fantasy story with magic and fantastic creatures",
        GeneratedTextKind.Detective => "a detective story with a mystery and a clever solution",
        GeneratedTextKind.Horror => "a scary horror story with suspense and a creepy atmosphere, without graphic violence",
        GeneratedTextKind.SciFi => "a science fiction story set in the future or in space",
        GeneratedTextKind.Romance => "a sweet romantic story",
        _ => "a short story about everyday life",
    };

    internal static string BuildPrompt(
        GeneratedTextKind kind,
        string translationLanguage,
        IReadOnlyList<TextWord> words)
    {
        var form = $"{Describe(kind)}, 120 to 200 words";

        var builder = new StringBuilder();
        // The fixed instructions go first and the words last, so the start of every request is the same and
        // DeepSeek's context cache can serve it at the cheaper rate.
        builder.AppendLine("I am learning English. Write the text in English for a beginner.");
        builder.AppendLine("Use every word from the list at the end, in a form that fits the sentence.");
        builder.AppendLine("Every other word, one that is not in the list, must be as easy as possible: the most common basic English words (A1 level), short and simple, no rare words. Use only as many of them as the text needs to stay natural and readable.");
        builder.AppendLine("Each word comes with its translation, which tells you the meaning to use.");
        builder.AppendLine("Write in plain, literal language: no idioms, no metaphors, no figurative or poetic expressions. Every sentence must mean exactly what it says, so a learner can understand it without guessing.");
        builder.AppendLine("Use a natural mix of tenses, not only the present simple: mostly the past simple for the events, and where it fits the past continuous, the present perfect, the future simple and the present tenses in dialogue. Keep the sentences short and the grammar clear.");
        builder.AppendLine("Wrap every word from the list, in the form you used it, in double asterisks, like **word**. Do not mark any other word.");
        builder.AppendLine("Answer with the text only: no title, no other markdown, no translations, no comments.");
        builder.AppendLine();
        builder.AppendLine($"Kind of text: {form}.");
        builder.AppendLine($"Translation language: {translationLanguage}.");
        builder.AppendLine("Words:");
        foreach (var word in words)
            builder.AppendLine($"- {word.Word} — {word.Translation}");

        return builder.ToString();
    }
}
