using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Apps.LearnLanguage.Contracts.Enums;
using Laraue.Telegram.NET.Abstractions.Request;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Quiz;

public record ChangeDirectionRequest : WithSelectedTranslationRequest
{
    [FromQuery(ParameterNames.Direction)]
    public LearningDirection Direction { get; init; }
}
