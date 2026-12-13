using System.Net;
using System.Text;
using System.Text.Json;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Apps.LearnLanguage.DataAccess.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// What is sent to DeepSeek (LAN-55).
/// </summary>
public class DeepSeekTextGeneratorTests
{
    private static readonly TextWord[] Words = [new("cat", "кошка")];

    [Fact]
    public async Task Generate_ShouldDisableThinkingAndSetTemperature_ByDefault()
    {
        var handler = new CapturingHandler();

        var text = await CreateGenerator(handler, Options())
            .GenerateAsync(GeneratedTextKind.Everyday, "Russian", Words);

        Assert.Equal("A story", text);
        var body = handler.Body;
        Assert.Equal("deepseek-flash", body.GetProperty("model").GetString());
        Assert.Equal("disabled", body.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal(0.6, body.GetProperty("temperature").GetDouble());
        Assert.False(body.TryGetProperty("reasoning_effort", out _));
        Assert.Equal("Bearer key", handler.Authorization);
        var prompt = body.GetProperty("messages")[0].GetProperty("content").GetString();
        Assert.Contains("cat — кошка", prompt);
        // Words outside the list must be as easy as possible.
        Assert.Contains("as easy as possible", prompt);
        // Plain language and different tenses.
        Assert.Contains("no idioms, no metaphors", prompt);
        Assert.Contains("mix of tenses, not only the present simple", prompt);
        // The words from the list come back marked.
        Assert.Contains("**word**", prompt);
    }

    [Theory]
    [InlineData(GeneratedTextKind.Detective, "300 to 450 words")]
    [InlineData(GeneratedTextKind.Comedy, "250 to 350 words")]
    [InlineData(GeneratedTextKind.Horror, "250 to 350 words")]
    [InlineData(GeneratedTextKind.Everyday, "200 to 300 words")]
    public async Task Generate_ShouldAskForRoomToDevelopEveryStep(GeneratedTextKind kind, string length)
    {
        var handler = new CapturingHandler();

        await CreateGenerator(handler, Options()).GenerateAsync(kind, "Russian", Words);

        var prompt = handler.Body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains(length, prompt);
        Assert.Contains("Give every step its own two to four sentences", prompt);
        Assert.Equal(1500, handler.Body.GetProperty("max_tokens").GetInt32());
    }

    [Theory]
    [InlineData(GeneratedTextKind.Detective, "a crime, a killer and an investigation", "reveals who the killer is")]
    [InlineData(GeneratedTextKind.Horror, "a scary horror story", "no blood or gore")]
    [InlineData(GeneratedTextKind.Comedy, "a funny story", "punchline")]
    [InlineData(GeneratedTextKind.Everyday, "a story about everyday life", "ordinary day")]
    public async Task Generate_ShouldAskForTheStructureOfTheGenre(GeneratedTextKind kind, string genre, string step)
    {
        var handler = new CapturingHandler();

        await CreateGenerator(handler, Options()).GenerateAsync(kind, "Russian", Words);

        var prompt = handler.Body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains(genre, prompt);
        Assert.Contains("Follow this structure:", prompt);
        Assert.Contains("1. ", prompt);
        Assert.Contains("4. ", prompt);
        Assert.Contains(step, prompt);
    }

    [Fact]
    public async Task Generate_ShouldNameTheKillerOnlyAtTheEndOfADetective()
    {
        var handler = new CapturingHandler();

        await CreateGenerator(handler, Options()).GenerateAsync(GeneratedTextKind.Detective, "Russian", Words);

        var prompt = handler.Body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains("is named only in this final scene", prompt);
        Assert.Contains("one of the suspects introduced earlier", prompt);
    }

    [Fact]
    public async Task Generate_ShouldPassPartOfSpeechAndMeaningOfEveryWord()
    {
        var handler = new CapturingHandler();
        TextWord[] words =
        [
            new("coach", "тренировать", "verb", "To train someone, especially an athlete."),
            new("coach", "тренер", "noun", "A person who trains a person or team."),
            new("cat", "кошка"),
        ];

        await CreateGenerator(handler, Options()).GenerateAsync(GeneratedTextKind.Everyday, "Russian", words);

        var prompt = handler.Body.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains("- coach (verb) — тренировать. Meaning: To train someone, especially an athlete.\n", prompt);
        Assert.Contains("- coach (noun) — тренер. Meaning: A person who trains a person or team.\n", prompt);
        // A word without them is still listed.
        Assert.Contains("- cat — кошка\n", prompt);
        Assert.Contains("Use every word only in that meaning and as that part of speech", prompt);
    }

    [Fact]
    public async Task Generate_ShouldSendEffortWithoutTemperature_WhenThinkingIsOn()
    {
        var handler = new CapturingHandler();

        await CreateGenerator(handler, Options(thinking: true))
            .GenerateAsync(GeneratedTextKind.Horror, "Russian", Words);

        Assert.Equal("enabled", handler.Body.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("low", handler.Body.GetProperty("reasoning_effort").GetString());
        Assert.False(handler.Body.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task Generate_ShouldThrow_WhenApiFails()
    {
        var handler = new CapturingHandler { Status = HttpStatusCode.InternalServerError };

        await Assert.ThrowsAsync<AiTextGenerationException>(() =>
            CreateGenerator(handler, Options())
                .GenerateAsync(GeneratedTextKind.Horror, "Russian", Words));
    }

    // The values the Host's appsettings.json holds.
    private static DeepSeekOptions Options(bool thinking = false) => new()
    {
        ApiKey = "key",
        BaseUrl = "https://api.example.test",
        Model = "deepseek-flash",
        Thinking = thinking,
        ReasoningEffort = "low",
        Temperature = 0.6,
        MaxTokens = 1500,
        TimeoutSeconds = 60,
    };

    [Theory]
    [InlineData("""{"choices":[{"message":{"content":"A story that was cut o"},"finish_reason":"length"}]}""", AiTextFailureReason.Truncated)]
    [InlineData("""{"choices":[{"message":{"content":"  "},"finish_reason":"stop"}]}""", AiTextFailureReason.Empty)]
    [InlineData("""{"choices":[]}""", AiTextFailureReason.Empty)]
    [InlineData("""{"usage":{}}""", AiTextFailureReason.Empty)]
    [InlineData("""{"choices":[{"message":null}]}""", AiTextFailureReason.Empty)]
    [InlineData("""{"choices":"nope"}""", AiTextFailureReason.Request)]
    [InlineData("not json", AiTextFailureReason.Request)]
    public async Task Generate_ShouldFailWithTheReason_WhenTheAnswerIsNotAUsableText(string response, AiTextFailureReason reason)
    {
        var generator = CreateGenerator(new CapturingHandler { Response = response }, Options());

        var exception = await Assert.ThrowsAsync<AiTextGenerationException>(() =>
            generator.GenerateAsync(GeneratedTextKind.Everyday, "Russian", [new("cat", "кошка")]));

        Assert.Equal(reason, exception.Reason);
    }

    [Fact]
    public async Task Generate_ShouldFailAsNotConfigured_WhenThereIsNoKey()
    {
        var options = Options();
        options.ApiKey = "";
        var generator = CreateGenerator(new CapturingHandler(), options);

        var exception = await Assert.ThrowsAsync<AiTextGenerationException>(() =>
            generator.GenerateAsync(GeneratedTextKind.Everyday, "Russian", [new("cat", "кошка")]));

        Assert.Equal(AiTextFailureReason.NotConfigured, exception.Reason);
    }

    private static DeepSeekTextGenerator CreateGenerator(CapturingHandler handler, DeepSeekOptions options) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") },
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<DeepSeekTextGenerator>.Instance);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        public string Response { get; init; } =
            """{"choices":[{"message":{"content":"A story"},"finish_reason":"stop"}],"usage":{"total_tokens":10}}""";

        public JsonElement Body { get; private set; }

        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone();

            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(
                    Response,
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }
}
