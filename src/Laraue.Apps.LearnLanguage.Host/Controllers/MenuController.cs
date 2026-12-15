using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Services;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Routing.Attributes;

namespace Laraue.Apps.LearnLanguage.Host.Controllers;

public class MenuController(IMenuService service) : TelegramController
{
    [TelegramCallbackRoute(TelegramRoutes.Menu)]
    public Task SendMenuAsync(RequestContext request, CancellationToken ct)
    {
        return service.SendMenuAsync(ReplyData.FromRequest(request), ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.OtherModes)]
    public Task SendOtherModesAsync(RequestContext request, CancellationToken ct)
    {
        return service.SendOtherModesAsync(ReplyData.FromRequest(request), ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.Results)]
    public Task SendResultsAsync(RequestContext request, CancellationToken ct)
    {
        return service.SendResultsAsync(ReplyData.FromRequest(request), ct);
    }
}