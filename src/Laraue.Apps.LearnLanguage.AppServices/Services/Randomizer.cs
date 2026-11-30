namespace Laraue.Apps.LearnLanguage.AppServices.Services;

public interface IRandomizer
{
    IQueryable<NewQuestionDto> InRandomOrder(IQueryable<NewQuestionDto> queryable);
    IEnumerable<NewQuestionDto> InRandomOrder(IEnumerable<NewQuestionDto> enumerable);
    int NextRandomValue(int minValue, int maxValue);

    /// <summary>
    /// Puts the items in a random order, in place.
    /// </summary>
    void Shuffle<T>(IList<T> items);

    /// <summary>
    /// <paramref name="count"/> different items in a random order, or all of them when there are fewer.
    /// </summary>
    T[] Pick<T>(IReadOnlyList<T> items, int count);
}

public class Randomizer : IRandomizer
{
    public IQueryable<NewQuestionDto> InRandomOrder(IQueryable<NewQuestionDto> queryable)
    {
        return queryable
            .OrderBy(x => Guid.NewGuid());
    }

    public IEnumerable<NewQuestionDto> InRandomOrder(IEnumerable<NewQuestionDto> enumerable)
    {
        return enumerable
            .OrderBy(x => Guid.NewGuid());
    }

    public int NextRandomValue(int minValue, int maxValue)
    {
        return Random.Shared.Next(minValue, maxValue);
    }

    public void Shuffle<T>(IList<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    public T[] Pick<T>(IReadOnlyList<T> items, int count)
    {
        var shuffled = items.ToArray();
        Random.Shared.Shuffle(shuffled);
        return shuffled.Take(count).ToArray();
    }
}