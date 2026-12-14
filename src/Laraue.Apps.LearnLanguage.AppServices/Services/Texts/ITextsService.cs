namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

public interface ITextsService
{
    /// <summary>
    /// Whether the menu offers the texts: the feature is on and the user either has written texts or has the words
    /// for one (10 in the last 24 hours, which the second quiz brings).
    /// </summary>
    Task<bool> IsAvailableAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Whether to tell the user the texts are available now: <see cref="IsAvailableAsync"/> and no story written yet.
    /// </summary>
    Task<bool> ShouldAnnounceAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The entry from the main menu: the words of the last 24 hours with the 10 newest ticked.
    /// </summary>
    Task OpenAsync(ReplyData replyData, CancellationToken ct = default);

    /// <summary>
    /// The words screen at a page, keeping the ticked words.
    /// </summary>
    Task OpenPageAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);

    Task ToggleWordAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);

    Task GenerateAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);

    Task ListAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);

    Task OpenTextAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);

    /// <summary>
    /// The screen to switch the learning pair the words and the texts belong to (LAN-58).
    /// </summary>
    Task OpenLanguageAsync(ReplyData replyData, CancellationToken ct = default);

    Task SetLanguageAsync(ReplyData replyData, TextsRequest request, CancellationToken ct = default);
}
