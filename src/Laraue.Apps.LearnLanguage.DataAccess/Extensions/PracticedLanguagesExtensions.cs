namespace Laraue.Apps.LearnLanguage.DataAccess.Extensions;

public static class PracticedLanguagesExtensions
{
    /// <summary>
    /// The languages the user has practised: those with a word quiz or a letter quiz of one of their alphabets.
    /// </summary>
    public static IQueryable<long> PracticedLanguageIds(this DatabaseContext context, Guid userId)
    {
        return context.UserQuizzes
            .Where(q => q.UserId == userId)
            .Select(q => q.LanguageId)
            .Union(context.LetterQuizzes
                .Where(q => q.UserId == userId)
                .Select(q => q.Script!.LanguageId));
    }
}
