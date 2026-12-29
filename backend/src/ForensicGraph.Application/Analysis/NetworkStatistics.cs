namespace ForensicGraph.Application.Analysis;

/// <summary>
/// Degree centrality and connected components of the network of events and persons. Pure: it
/// gets the whole network (<see cref="NetworkData"/>) and returns numbers, so it is tested
/// without a database.
/// </summary>
public static class NetworkStatistics
{
    /// <summary>Size classes of the component table; the last one is open.</summary>
    public static readonly IReadOnlyList<(int From, int? To)> SizeClasses =
        [(1, 1), (2, 5), (6, 20), (21, 100), (101, null)];

    /// <summary>
    /// The <paramref name="limit"/> persons with the highest degree (events + associations),
    /// highest first, ties by more events, then by id. Persons with degree 0 are left out.
    /// </summary>
    public static IReadOnlyList<(Guid PersonId, int Events, int Associations)> TopPersons(NetworkData network, int limit)
    {
        var events = new Dictionary<Guid, int>();
        foreach (var (_, person) in network.Participations)
        {
            events[person] = events.GetValueOrDefault(person) + 1;
        }

        var associations = new Dictionary<Guid, int>();
        foreach (var (a, b) in network.Associations)
        {
            associations[a] = associations.GetValueOrDefault(a) + 1;
            associations[b] = associations.GetValueOrDefault(b) + 1;
        }

        return events.Keys.Union(associations.Keys)
            .Select(p => (PersonId: p, Events: events.GetValueOrDefault(p), Associations: associations.GetValueOrDefault(p)))
            .OrderByDescending(p => p.Events + p.Associations)
            .ThenByDescending(p => p.Events)
            .ThenBy(p => p.PersonId)
            .Take(limit)
            .ToList();
    }

    /// <summary>Connected components (union–find over all edges), summarised by size class.</summary>
    public static ComponentsDto Components(NetworkData network)
    {
        var index = new Dictionary<Guid, int>(network.Events.Count + network.Persons.Count);
        foreach (var id in network.Events.Concat(network.Persons))
        {
            index.TryAdd(id, index.Count);
        }

        var parent = Enumerable.Range(0, index.Count).ToArray();

        int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }

            return x;
        }

        void Union(Guid a, Guid b)
        {
            // An edge to a node outside the network (it cannot happen with foreign keys) is ignored.
            if (index.TryGetValue(a, out var ia) && index.TryGetValue(b, out var ib))
            {
                parent[Find(ia)] = Find(ib);
            }
        }

        foreach (var (e, p) in network.Participations) Union(e, p);
        foreach (var (a, b) in network.EventLinks) Union(a, b);
        foreach (var (a, b) in network.Associations) Union(a, b);

        var sizes = new Dictionary<int, int>();
        for (var i = 0; i < parent.Length; i++)
        {
            var root = Find(i);
            sizes[root] = sizes.GetValueOrDefault(root) + 1;
        }

        var classes = SizeClasses
            .Select(c =>
            {
                var inClass = sizes.Values.Where(s => s >= c.From && (c.To is null || s <= c.To)).ToList();
                return new ComponentSizeDto(c.From, c.To, inClass.Count, inClass.Sum());
            })
            .ToList();
        return new ComponentsDto(
            Nodes: parent.Length,
            Count: sizes.Count,
            Largest: sizes.Count == 0 ? 0 : sizes.Values.Max(),
            Isolated: sizes.Values.Count(s => s == 1),
            Sizes: classes);
    }
}
