using Laraue.Apps.LearnLanguage.AppServices.Services.LearnModes;
using Laraue.Telegram.NET.Abstractions.Request;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Alphabet;

/// <summary>
/// Open the alphabets of the language to learn.
/// </summary>
public record AlphabetRequest : WithSelectedTranslationRequest
{
}

public record StartAlphabetQuizRequest
{
    [FromQuery(ParameterNames.ScriptId)]
    public long ScriptId { get; init; }
}

public record SelectLetterAnswerRequest
{
    [FromQuery(ParameterNames.QuestionId)]
    public long QuestionId { get; init; }

    [FromQuery(ParameterNames.AnswerWordId)]
    public long SelectedLetterId { get; init; }
}
