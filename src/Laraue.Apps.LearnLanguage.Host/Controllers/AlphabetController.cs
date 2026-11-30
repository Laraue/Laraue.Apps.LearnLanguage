using Laraue.Apps.LearnLanguage.AppServices;
using Laraue.Apps.LearnLanguage.AppServices.Services.Alphabet;
using Laraue.Telegram.NET.Abstractions.Request;
using Laraue.Telegram.NET.Core.Routing;
using Laraue.Telegram.NET.Core.Routing.Attributes;

namespace Laraue.Apps.LearnLanguage.Host.Controllers;

public class AlphabetController(IAlphabetService service) : TelegramController
{
    [TelegramCallbackRoute(TelegramRoutes.Alphabet)]
    public Task OpenAlphabetWindowAsync(
        RequestContext context,
        [FromQuery] AlphabetRequest request,
        CancellationToken ct)
    {
        return service.OpenAlphabetWindowAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.AlphabetScript)]
    public Task OpenScriptWindowAsync(
        RequestContext context,
        [FromQuery] AlphabetScriptRequest request,
        CancellationToken ct)
    {
        return service.OpenScriptWindowAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.StartAlphabetQuiz, RouteMethod.Post)]
    public Task StartQuizAsync(
        RequestContext context,
        [FromQuery] StartAlphabetQuizRequest request,
        CancellationToken ct)
    {
        return service.StartQuizAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.SelectLetterAnswer, RouteMethod.Post)]
    public Task SelectAnswerAsync(
        RequestContext context,
        [FromQuery] SelectLetterAnswerRequest request,
        CancellationToken ct)
    {
        return service.SelectAnswerAsync(ReplyData.FromRequest(context), request, ct);
    }

    [TelegramCallbackRoute(TelegramRoutes.FinishAlphabetQuiz, RouteMethod.Post)]
    public Task FinishQuizAsync(
        RequestContext context,
        CancellationToken ct)
    {
        return service.FinishQuizAsync(ReplyData.FromRequest(context), ct);
    }
}
