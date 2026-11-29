using Laraue.Apps.LearnLanguage.AppServices.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;

/// <summary>
/// Runs <see cref="BotProfileUpdater"/> once when the host starts, if <see cref="BotProfileOptions.Apply"/> is on.
/// A failure (a rate limit, Telegram unavailable) is logged and does not stop the bot: the texts are applied on
/// the next start.
/// </summary>
public sealed class BotProfileService(
    IServiceScopeFactory scopeFactory,
    IOptions<BotProfileOptions> options,
    ILogger<BotProfileService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Apply)
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider
                .GetRequiredService<BotProfileUpdater>()
                .ApplyAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Setting the bot name and descriptions failed");
        }
    }
}
