using Laraue.Telegram.NET.Abstractions.Request;

namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

public record TextsRequest
{
    [FromQuery(ParameterNames.Page)]
    public int Page { get; init; }

    [FromQuery(ParameterNames.WordId)]
    public long WordId { get; init; }

    /// <summary>
    /// <see cref="Laraue.Apps.LearnLanguage.DataAccess.Entities.GeneratedTextKind"/> as a number.
    /// </summary>
    [FromQuery(ParameterNames.TextKind)]
    public int Kind { get; init; }

    [FromQuery(ParameterNames.TextId)]
    public long TextId { get; init; }

    /// <summary>
    /// The learning pair picked on the language screen (LAN-58).
    /// </summary>
    [FromQuery(ParameterNames.LanguageToLearn)]
    public long? LanguageToLearnId { get; init; }
}
