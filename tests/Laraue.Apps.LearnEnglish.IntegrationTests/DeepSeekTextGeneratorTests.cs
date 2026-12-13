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
        Assert.Equal(0.4, body.GetProperty("temperature").GetDouble());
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
        Temperature = 0.4,
        MaxTokens = 1000,
        TimeoutSeconds = 60,
    };

    private static DeepSeekTextGenerator CreateGenerator(CapturingHandler handler, DeepSeekOptions options) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") },
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<DeepSeekTextGenerator>.Instance);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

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
                    """{"choices":[{"message":{"content":"A story"}}],"usage":{"total_tokens":10}}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }
}
