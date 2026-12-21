using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Telegram.NET.Abstractions.Request;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;

public record ChangeShowMeaningsRequest : WithSelectedTranslationRequest
{
    [FromQuery(ParameterNames.Enable)]
    public bool Enable { get; init; }
}
