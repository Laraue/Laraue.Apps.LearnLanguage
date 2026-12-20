using Laraue.Core.DataAccess.Contracts;

namespace Laraue.Apps.LearnLanguage.AutoTranslator.Services;

public class GetWordsRequest : IPaginatedRequest
{
    public string? Search { get; init; }

    public PaginationData Pagination { get; init; } = new();
}