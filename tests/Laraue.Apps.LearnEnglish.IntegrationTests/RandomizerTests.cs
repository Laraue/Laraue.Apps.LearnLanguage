using Laraue.Apps.LearnLanguage.AppServices.Services;
using Xunit;

namespace Laraue.Apps.LearnEnglish.IntegrationTests;

/// <summary>
/// The real <see cref="Randomizer"/>; the integration tests use a fixed order instead.
/// </summary>
public class RandomizerTests
{
    private readonly Randomizer _randomizer = new();

    [Fact]
    public void Pick_ReturnsDifferentItemsOfTheList()
    {
        int[] items = [1, 2, 3, 4, 5, 6];

        var picked = _randomizer.Pick(items, 3);

        Assert.Equal(3, picked.Distinct().Count());
        Assert.All(picked, x => Assert.Contains(x, items));
    }

    [Fact]
    public void Pick_ReturnsAllItems_WhenThereAreFewer()
    {
        Assert.Equal([1, 2], _randomizer.Pick([1, 2], 3).Order());
    }

    [Fact]
    public void Pick_CanReturnEveryItem_TheLastOneToo()
    {
        // Word options never got the last item of their pool when the bound of the random index was off by one.
        var seen = Enumerable.Range(0, 1000).Select(_ => _randomizer.Pick([1, 2, 3], 1)[0]).ToHashSet();

        Assert.Equal([1, 2, 3], seen.Order());
    }

    [Fact]
    public void Shuffle_KeepsTheItems()
    {
        var items = Enumerable.Range(1, 20).ToList();

        _randomizer.Shuffle(items);

        Assert.Equal(Enumerable.Range(1, 20), items.Order());
    }
}
