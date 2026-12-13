namespace Laraue.Apps.LearnLanguage.AppServices.Services.Texts;

public interface ITextsService
{
    /// <summary>
    /// Whether to tell the user the texts are available now: the feature is on, the user has the words for it (10 in
    /// the last 24 hours, which the second quiz brings) and hasn't written a story yet. Used on the quiz results.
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
}
