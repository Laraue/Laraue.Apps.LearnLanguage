using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Telegram.Bot;
using Telegram.Bot.Args;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The bot's name and descriptions are set from code when the host starts.
/// </summary>
public class BotProfileTests
{
    [Fact]
    public async Task SetsEveryTextThatDiffers()
    {
        var bot = new FakeBotClient();

        await new BotProfileUpdater(bot).ApplyAsync();

        foreach (var texts in BotProfileTexts.All)
        {
            Assert.Equal(texts.Name, bot.Names[texts.LanguageCode]);
            Assert.Equal(texts.ShortDescription, bot.ShortDescriptions[texts.LanguageCode]);
            Assert.Equal(texts.Description, bot.Descriptions[texts.LanguageCode]);
        }

        Assert.Equal(BotProfileTexts.All.Count * 3, bot.SetRequests);
    }

    [Fact]
    public async Task SetsNothingWhenTheTextsAreAlreadyThere()
    {
        var bot = new FakeBotClient();
        await new BotProfileUpdater(bot).ApplyAsync();
        var setAfterFirstRun = bot.SetRequests;

        await new BotProfileUpdater(bot).ApplyAsync();

        Assert.Equal(setAfterFirstRun, bot.SetRequests);
    }

    [Fact]
    public async Task SetsOnlyTheTextThatChanged()
    {
        var bot = new FakeBotClient();
        await new BotProfileUpdater(bot).ApplyAsync();
        bot.Names["ru"] = "Local testing bot";
        var setBefore = bot.SetRequests;

        await new BotProfileUpdater(bot).ApplyAsync();

        Assert.Equal(setBefore + 1, bot.SetRequests);
        Assert.Equal(BotProfileTexts.All.Single(t => t.LanguageCode == "ru").Name, bot.Names["ru"]);
    }

    [Fact]
    public async Task LeavesTheBotAloneWhenApplyIsOff()
    {
        var bot = new FakeBotClient();

        await RunServiceAsync(bot, new BotProfileOptions { Apply = false });

        Assert.Equal(0, bot.Requests);
    }

    [Fact]
    public async Task AppliesTheTextsWhenApplyIsOn()
    {
        var bot = new FakeBotClient();

        await RunServiceAsync(bot, new BotProfileOptions { Apply = true });

        Assert.Equal(BotProfileTexts.All.Count * 3, bot.SetRequests);
    }

    [Fact]
    public async Task KeepsTheHostRunningWhenTelegramRefuses()
    {
        var bot = new FakeBotClient { Refuse = true };

        // A rate limit must not stop the bot: the service logs it and finishes.
        await RunServiceAsync(bot, new BotProfileOptions { Apply = true });

        Assert.True(bot.Requests > 0);
    }

    [Fact]
    public void FitsTelegramLimits()
    {
        foreach (var texts in BotProfileTexts.All)
        {
            Assert.InRange(texts.Name.Length, 1, 64);
            Assert.InRange(texts.ShortDescription.Length, 1, 120);
            Assert.InRange(texts.Description.Length, 1, 512);
        }
    }

    private static async Task RunServiceAsync(FakeBotClient bot, BotProfileOptions options)
    {
        await using var provider = new ServiceCollection()
            .AddSingleton<ITelegramBotClient>(bot)
            .AddScoped<BotProfileUpdater>()
            .BuildServiceProvider();

        var service = new BotProfileService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<BotProfileService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;
        await service.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// Keeps the texts per language like Telegram does; with <see cref="Refuse"/> answers 429 to everything.
    /// </summary>
    private sealed class FakeBotClient : ITelegramBotClient
    {
        public Dictionary<string, string> Names { get; } = [];
        public Dictionary<string, string> ShortDescriptions { get; } = [];
        public Dictionary<string, string> Descriptions { get; } = [];

        public bool Refuse { get; init; }
        public int Requests { get; private set; }
        public int SetRequests { get; private set; }

        public Task<TResponse> SendRequest<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Requests++;
            if (Refuse)
            {
                throw new ApiRequestException("Too Many Requests: retry after 60", 429);
            }

            object response = request switch
            {
                GetMyNameRequest r => new BotName { Name = Names.GetValueOrDefault(r.LanguageCode ?? string.Empty, string.Empty) },
                GetMyShortDescriptionRequest r => new BotShortDescription { ShortDescription = ShortDescriptions.GetValueOrDefault(r.LanguageCode ?? string.Empty, string.Empty) },
                GetMyDescriptionRequest r => new BotDescription { Description = Descriptions.GetValueOrDefault(r.LanguageCode ?? string.Empty, string.Empty) },
                SetMyNameRequest r => Set(Names, r.LanguageCode, r.Name),
                SetMyShortDescriptionRequest r => Set(ShortDescriptions, r.LanguageCode, r.ShortDescription),
                SetMyDescriptionRequest r => Set(Descriptions, r.LanguageCode, r.Description),
                _ => throw new NotSupportedException(request.GetType().Name),
            };

            return Task.FromResult((TResponse)response);
        }

        private bool Set(Dictionary<string, string> texts, string? languageCode, string? text)
        {
            SetRequests++;
            texts[languageCode ?? string.Empty] = text ?? string.Empty;
            return true;
        }

        public bool LocalBotServer => false;
        public long BotId => 1;
        public TimeSpan Timeout { get; set; }
        public IExceptionParser ExceptionsParser { get; set; } = null!;
        public event AsyncEventHandler<ApiRequestEventArgs>? OnMakingApiRequest { add { } remove { } }
        public event AsyncEventHandler<ApiResponseEventArgs>? OnApiResponseReceived { add { } remove { } }
        public Task<bool> TestApi(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task DownloadFile(string filePath, Stream destination, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DownloadFile(TGFile file, Stream destination, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
