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
        request.Content = JsonContent.Create(new
        {
            model = settings.Model,
            max_tokens = settings.MaxTokens,
            stream = false,
            messages = new[] { new { role = "user", content = BuildPrompt(kind, translationLanguage, words) } },
        });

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

    internal static string BuildPrompt(
        GeneratedTextKind kind,
        string translationLanguage,
        IReadOnlyList<TextWord> words)
    {
        var form = kind == GeneratedTextKind.Poem
            ? "a short rhyming poem of 8 to 16 lines"
            : "a short story of 120 to 200 words";

        var builder = new StringBuilder();
        builder.AppendLine($"I am learning English. Write {form} in English for a learner of A2-B1 level.");
        builder.AppendLine("Use every word from the list below, in a form that fits the sentence. You may add other simple words to keep the text natural and readable.");
        builder.AppendLine($"Each word comes with its {translationLanguage} translation, which tells you the meaning to use.");
        builder.AppendLine("Answer with the text only: plain text, no title, no markdown, no translations, no comments.");
        builder.AppendLine();
        builder.AppendLine("Words:");
        foreach (var word in words)
            builder.AppendLine($"- {word.Word} — {word.Translation}");

        return builder.ToString();
    }
}
