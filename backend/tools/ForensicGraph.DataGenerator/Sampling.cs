using System.Runtime.InteropServices;

namespace ForensicGraph.DataGenerator;

/// <summary>Picks items with probability proportional to their weights.</summary>
internal sealed class WeightedPicker<T>
{
    private readonly T[] _items;
    private readonly double[] _cumulative;

    public WeightedPicker(IEnumerable<(T Item, double Weight)> weighted)
    {
        var pairs = weighted.ToArray();
        _items = new T[pairs.Length];
        _cumulative = new double[pairs.Length];
        var total = 0.0;
        for (var i = 0; i < pairs.Length; i++)
        {
            _items[i] = pairs[i].Item;
            total += pairs[i].Weight;
            _cumulative[i] = total;
        }

        if (pairs.Length == 0 || total <= 0)
        {
            throw new ArgumentException("At least one positive weight is required.", nameof(weighted));
        }
    }

    public T Next(Random rng)
    {
        var x = rng.NextDouble() * _cumulative[^1];
        var index = Array.BinarySearch(_cumulative, x);
        index = index < 0 ? ~index : index + 1;
        return _items[Math.Min(index, _items.Length - 1)];
    }
}

/// <summary>
/// Hands items out in shuffled order and reshuffles when all have been used, so
/// every item comes up once before any item repeats.
/// </summary>
internal sealed class Deck<T>
{
    private readonly List<T> _items;
    private int _next;

    public Deck(IEnumerable<T> items, Random rng)
    {
        _items = items.ToList();
        if (_items.Count == 0)
        {
            throw new ArgumentException("A deck needs at least one item.", nameof(items));
        }

        Shuffle(rng);
    }

    public int Count => _items.Count;

    public T Draw(Random rng)
    {
        if (_next == _items.Count)
        {
            Shuffle(rng);
        }

        return _items[_next++];
    }

    private void Shuffle(Random rng)
    {
        rng.Shuffle(CollectionsMarshal.AsSpan(_items));
        _next = 0;
    }
}

internal static class RandomExtensions
{
    /// <summary>
    /// A Pareto(α) sample, at least 1. With α = 2 most values are close to 1 and a few
    /// are large: the "few are very active, most appear once or twice" shape.
    /// </summary>
    public static double Pareto(this Random rng, double alpha) => Math.Pow(1 - rng.NextDouble(), -1 / alpha);

    public static bool Chance(this Random rng, double probability) => rng.NextDouble() < probability;

    public static T Pick<T>(this Random rng, IReadOnlyList<T> items) => items[rng.Next(items.Count)];
}
