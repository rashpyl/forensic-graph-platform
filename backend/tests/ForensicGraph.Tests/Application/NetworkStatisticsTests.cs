using ForensicGraph.Application.Analysis;

namespace ForensicGraph.Tests.Application;

public sealed class NetworkStatisticsTests
{
    private static readonly Guid E1 = Id(1), E2 = Id(2), E3 = Id(3), E4 = Id(4), E5 = Id(5);
    private static readonly Guid P1 = Id(11), P2 = Id(12), P3 = Id(13), P4 = Id(14);

    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    // E1–P1–E2 (P1 in two events), E2→E3 (event link), P2 in E3, P2–P3 (association);
    // E4–P4 alone; E5 with nobody.
    private static readonly NetworkData Network = new(
        Events: [E1, E2, E3, E4, E5],
        Persons: [P1, P2, P3, P4],
        Participations: [(E1, P1), (E2, P1), (E3, P2), (E4, P4)],
        EventLinks: [(E2, E3)],
        Associations: [(P2, P3)]);

    [Fact]
    public void Components_are_joined_by_participations_links_and_associations()
    {
        var c = NetworkStatistics.Components(Network);

        Assert.Equal(9, c.Nodes);
        Assert.Equal(3, c.Count);      // {E1,E2,E3,P1,P2,P3}, {E4,P4}, {E5}
        Assert.Equal(6, c.Largest);
        Assert.Equal(1, c.Isolated);
        Assert.Equal(new[] { 1, 1, 1, 0, 0 }, c.Sizes.Select(s => s.Components));
        Assert.Equal(new[] { 1, 2, 6, 0, 0 }, c.Sizes.Select(s => s.Nodes));
        Assert.Equal(c.Nodes, c.Sizes.Sum(s => s.Nodes));
    }

    [Fact]
    public void Empty_network_has_no_components()
    {
        var c = NetworkStatistics.Components(new NetworkData([], [], [], [], []));

        Assert.Equal(0, c.Count);
        Assert.Equal(0, c.Largest);
    }

    [Fact]
    public void Top_persons_are_ordered_by_degree_then_events_then_id()
    {
        var top = NetworkStatistics.TopPersons(Network, 10);

        // P1: 2 events; P2: 1 event + 1 association; P3: 1 association; P4: 1 event (more events than P3).
        Assert.Equal(new[] { P1, P2, P4, P3 }, top.Select(p => p.PersonId));
        Assert.Equal((P2, 1, 1), top[1]);
        Assert.Equal(new[] { P1, P2 }, NetworkStatistics.TopPersons(Network, 2).Select(p => p.PersonId));
    }

    [Fact]
    public void Months_are_filled_from_the_first_to_the_last_with_zeros()
    {
        var months = AnalysisService.Months([(2025, 11, 4), (2026, 2, 1)]);

        Assert.Equal(
            new[] { new DateOnly(2025, 11, 1), new DateOnly(2025, 12, 1), new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1) },
            months.Select(m => m.Month));
        Assert.Equal(new[] { 4, 0, 0, 1 }, months.Select(m => m.Count));
        Assert.Empty(AnalysisService.Months([]));
    }
}
