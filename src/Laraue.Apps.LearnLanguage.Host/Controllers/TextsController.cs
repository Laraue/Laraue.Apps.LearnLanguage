using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Services.Texts;
using Laraue.Telegram.NET.Abstractions.Request;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Routing.Attributes;

namespace Laraue.Apps.LearnLanguage.Host.Controllers;

public class TextsController(ITextsService service) : TelegramController
{
    [TelegramCallbackRoute(TelegramRoutes.Texts)]
    public Task OpenAsync(RequestContext context, CancellationToken ct)
    {
        return service.OpenAsync(ReplyData.FromRequest(context), ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsPage)]
    public Task OpenPageAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.OpenPageAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsToggle, RouteMethod.Post)]
    public Task ToggleWordAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.ToggleWordAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsGenerate, RouteMethod.Post)]
    public Task GenerateAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.GenerateAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsList)]
    public Task ListAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.ListAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsLanguage)]
    public Task OpenLanguageAsync(RequestContext context, CancellationToken ct)
    {
        return service.OpenLanguageAsync(ReplyData.FromRequest(context), ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsSetLanguage, RouteMethod.Post)]
    public Task SetLanguageAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.SetLanguageAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.TextsOpen)]
    public Task OpenTextAsync(RequestContext context, [FromQuery] TextsRequest request, CancellationToken ct)
    {
        return service.OpenTextAsync(ReplyData.FromRequest(context), request, ct);
    }
}
