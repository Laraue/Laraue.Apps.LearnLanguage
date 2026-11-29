using Laraue.Apps.Identity.Internal.Contracts;
using Laraue.Apps.LearnLanguage.AppServices.Identity;
using Laraue.Apps.LearnLanguage.AppServices.Options;
using Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;
using Laraue.Apps.LearnLanguage.DataAccess;
using Laraue.Apps.LearnLanguage.Host;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
/// The bot's name and descriptions are set from code when the host starts, and what was set is kept in the
/// database, so a restart with nothing changed makes no Telegram calls.
/// </summary>
[Collection("IntegrationTest")]
public class BotProfileTests : IAsyncLifetime
{
    private static readonly int FieldsCount = BotProfileTexts.All.Count * 3;

    private readonly FakeBotClient _bot = new();
    private readonly BotProfileOptions _options = new() { MaxRetryAfter = TimeSpan.FromSeconds(5) };
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddJsonFile("appsettings.json");
        builder
            .AddTelegramOptions("Telegram")
            .AddIdentityServices()
            .AddApplicationServices()
            .AddDatabaseServices("Postgre");
        builder.Services
            .Replace(ServiceDescriptor.Singleton<UserIdentityService.UserIdentityServiceClient, FakeUserIdentityServiceClient>())
            .Replace(ServiceDescriptor.Singleton<ITelegramBotClient>(_bot))
            .Replace(ServiceDescriptor.Singleton(Microsoft.Extensions.Options.Options.Create(_options)));
        _provider = builder.Services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DatabaseContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DictionarySync>().SyncAsync();
        await db.BotProfileStates.ExecuteDeleteAsync();
    }

    public async Task DisposeAsync()
    {
        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseContext>().BotProfileStates.ExecuteDeleteAsync();
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task SetsEveryTextOnTheFirstStartAndKeepsIt()
    {
        await ApplyAsync();

        Assert.Equal(FieldsCount, _bot.Requests);
        foreach (var texts in BotProfileTexts.All)
        {
            Assert.Equal(texts.Name, _bot.Names[texts.LanguageCode]);
            Assert.Equal(texts.ShortDescription, _bot.ShortDescriptions[texts.LanguageCode]);
            Assert.Equal(texts.Description, _bot.Descriptions[texts.LanguageCode]);
        }

        var states = GetFromDb(db => db.BotProfileStates.ToArray());
        Assert.Equal(BotProfileTexts.All.Count, states.Length);
        Assert.All(states, state => Assert.Equal(
            BotProfileTexts.All.Single(t => t.LanguageCode == state.LanguageCode),
            new BotProfileTexts(state.LanguageCode, state.Name!, state.ShortDescription!, state.Description!)));
    }

    [Fact]
    public async Task MakesNoCallsWhenNothingChanged()
    {
        await ApplyAsync();
        _bot.Requests = 0;

        await ApplyAsync();

        Assert.Equal(0, _bot.Requests);
    }

    [Fact]
    public async Task SetsOnlyTheFieldThatChanged()
    {
        await ApplyAsync();
        _bot.Requests = 0;
        var edited = BotProfileTexts.All
            .Select(t => t.LanguageCode == "ru" ? t with { Name = "Новое имя — Vocabulary Bot" } : t)
            .ToArray();

        await ApplyAsync(edited);

        Assert.Equal(1, _bot.Requests);
        Assert.Equal("Новое имя — Vocabulary Bot", _bot.Names["ru"]);
    }

    [Fact]
    public async Task WaitsForAShortRetryAfter()
    {
        _bot.RetryAfterOnRequest = (2, 1);

        await ApplyAsync();

        Assert.Equal(FieldsCount + 1, _bot.Requests);
        Assert.Equal(BotProfileTexts.All.Count, GetFromDb(db => db.BotProfileStates.Count()));
    }

    [Fact]
    public async Task StopsOnALongRetryAfterAndGoesOnFromThereNextStart()
    {
        _bot.RetryAfterOnRequest = (2, 3600);

        await Assert.ThrowsAsync<ApiRequestException>(() => ApplyAsync());
        // The first field was accepted and kept.
        Assert.Equal(BotProfileTexts.All[0].Name, GetFromDb(db => db.BotProfileStates.Single()).Name);

        _bot.RetryAfterOnRequest = null;
        _bot.Requests = 0;
        await ApplyAsync();

        Assert.Equal(FieldsCount - 1, _bot.Requests);
    }

    [Fact]
    public async Task LeavesTheBotAloneWhenApplyIsOff()
    {
        _options.Apply = false;

        await RunServiceAsync();

        Assert.Equal(0, _bot.Requests);
    }

    [Fact]
    public async Task KeepsTheBotRunningWhenTelegramRefuses()
    {
        _options.Apply = true;
        _bot.RetryAfterOnRequest = (1, 3600);

        // The service logs the refusal and finishes instead of throwing.
        await RunServiceAsync();

        Assert.Equal(1, _bot.Requests);
    }

    [Fact]
    public void HasTextsForEveryTranslationLanguage()
    {
        var languages = GetFromDb(db => db.Languages.Select(l => l.Name).Where(n => n != "en").ToArray());

        Assert.Equal(
            languages.Append(string.Empty).Order(),
            BotProfileTexts.All.Select(t => t.LanguageCode).Order());
    }

    [Fact]
    public void FitsTelegramLimits()
    {
        Assert.All(BotProfileTexts.All, texts =>
        {
            Assert.InRange(texts.Name.Length, 1, 64);
            Assert.InRange(texts.ShortDescription.Length, 1, 120);
            Assert.InRange(texts.Description.Length, 1, 512);
        });
    }

    private async Task ApplyAsync(IReadOnlyList<BotProfileTexts>? texts = null)
    {
        await using var scope = _provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BotProfileUpdater>().ApplyAsync(texts ?? BotProfileTexts.All);
    }

    private async Task RunServiceAsync()
    {
        var service = new BotProfileService(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(_options),
            NullLogger<BotProfileService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;
        await service.StopAsync(CancellationToken.None);
    }

    private T GetFromDb<T>(Func<DatabaseContext, T> query)
    {
        using var scope = _provider.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<DatabaseContext>());
    }

    /// <summary>
    /// Keeps the texts per language like Telegram does. <see cref="RetryAfterOnRequest"/> answers 429 with that
    /// many seconds to the request with that number (from 1), once.
    /// </summary>
    private sealed class FakeBotClient : ITelegramBotClient
    {
        public Dictionary<string, string> Names { get; } = [];
        public Dictionary<string, string> ShortDescriptions { get; } = [];
        public Dictionary<string, string> Descriptions { get; } = [];

        public (int Request, int Seconds)? RetryAfterOnRequest { get; set; }
        public int Requests { get; set; }

        public Task<TResponse> SendRequest<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Requests++;
            if (RetryAfterOnRequest is { } refuse && refuse.Request == Requests)
            {
                RetryAfterOnRequest = refuse.Seconds > 60 ? refuse : null;
                throw new ApiRequestException(
                    $"Too Many Requests: retry after {refuse.Seconds}",
                    429,
                    new ResponseParameters { RetryAfter = refuse.Seconds });
            }

            object response = request switch
            {
                SetMyNameRequest r => Set(Names, r.LanguageCode, r.Name),
                SetMyShortDescriptionRequest r => Set(ShortDescriptions, r.LanguageCode, r.ShortDescription),
                SetMyDescriptionRequest r => Set(Descriptions, r.LanguageCode, r.Description),
                _ => throw new NotSupportedException(request.GetType().Name),
            };

            return Task.FromResult((TResponse)response);
        }

        private static bool Set(Dictionary<string, string> texts, string? languageCode, string? text)
        {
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
