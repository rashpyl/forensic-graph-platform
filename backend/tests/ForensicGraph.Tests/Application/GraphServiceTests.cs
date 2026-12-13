using ForensicGraph.Application.Common;
using ForensicGraph.Application.Graph;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

public class GraphServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Roles_of_one_person_in_one_event_become_one_edge()
    {
        var repo = new StubGraphRepository();
        var ev = repo.AddEvent(depth: 0);
        var person = repo.AddPerson(depth: 1);
        repo.Involvements.Add(EventPerson.Create(ev.EntityId, person.EntityId, EventRole.Witness, Now));
        repo.Involvements.Add(EventPerson.Create(ev.EntityId, person.EntityId, EventRole.Suspect, Now));

        var graph = await Neighborhood(repo, ev);

        var edge = Assert.Single(graph.Edges);
        Assert.Equal($"involvedIn:{person}|{ev}", edge.Id);
        Assert.Equal([EventRole.Suspect, EventRole.Witness], edge.Roles);
    }

    [Fact]
    public async Task Links_in_both_directions_become_one_edge()
    {
        var repo = new StubGraphRepository();
        var a = repo.AddEvent(depth: 0);
        var b = repo.AddEvent(depth: 1);
        repo.Links.Add(EventLink.Create(a.EntityId, b.EntityId, "Same car", Now));
        repo.Links.Add(EventLink.Create(b.EntityId, a.EntityId, null, Now));

        var graph = await Neighborhood(repo, a);

        var edge = Assert.Single(graph.Edges);
        Assert.Equal(GraphEdgeTypes.LinkedTo, edge.Type);
        Assert.Equal("Same car", edge.Note);
    }

    [Fact]
    public async Task Limit_keeps_the_nearest_nodes_and_flags_truncation()
    {
        var repo = new StubGraphRepository();
        var start = repo.AddEvent(depth: 0);
        var near = Enumerable.Range(0, 5).Select(_ => repo.AddPerson(depth: 1)).ToList();
        Enumerable.Range(0, 6).ToList().ForEach(_ => repo.AddPerson(depth: 2));

        var graph = await Neighborhood(repo, start, limit: 10);

        Assert.True(graph.Truncated);
        Assert.Equal(10, graph.Nodes.Count);
        Assert.All(near, n => Assert.Contains(graph.Nodes, x => x.Id == n.ToString()));
        Assert.Equal(10, repo.RequestedNodes!.Count);
    }

    [Fact]
    public async Task Edges_leaving_the_graph_are_dropped_and_counted_as_hidden()
    {
        var repo = new StubGraphRepository();
        var ev = repo.AddEvent(depth: 0);
        var inside = repo.AddPerson(depth: 1);
        repo.Involvements.Add(EventPerson.Create(ev.EntityId, inside.EntityId, EventRole.Victim, Now));
        repo.Involvements.Add(EventPerson.Create(ev.EntityId, Guid.NewGuid(), EventRole.Suspect, Now));
        repo.Degrees[ev] = 2;
        repo.Degrees[inside] = 1;

        var graph = await Neighborhood(repo, ev);

        Assert.Equal(inside.ToString(), Assert.Single(graph.Edges).Source);
        Assert.Equal(1, graph.Nodes.Single(n => n.Id == ev.ToString()).HiddenNeighbours);
        Assert.Equal(0, graph.Nodes.Single(n => n.Id == inside.ToString()).HiddenNeighbours);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("event")]
    [InlineData("crime:3f2a6c1e-0000-4000-8000-000000000001")]
    [InlineData("event:not-a-guid")]
    public async Task Malformed_node_is_rejected(string? node)
    {
        var service = new GraphService(new StubGraphRepository());

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            service.GetNeighborhoodAsync(new GraphNeighborhoodQuery { Node = node }, CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 150)]
    [InlineData(4, 150)]
    [InlineData(1, 9)]
    [InlineData(1, 301)]
    public async Task Depth_or_limit_out_of_range_is_rejected(int depth, int limit)
    {
        var repo = new StubGraphRepository();
        var ev = repo.AddEvent(depth: 0);

        await Assert.ThrowsAsync<ValidationFailedException>(() => Neighborhood(repo, ev, depth, limit));
    }

    [Fact]
    public async Task Unknown_node_throws_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Neighborhood(new StubGraphRepository(), GraphNodeRef.Person(Guid.NewGuid())));
    }

    [Fact]
    public async Task Timeout_asks_to_reduce_the_depth()
    {
        var repo = new StubGraphRepository { TimesOut = true };
        var ev = repo.AddEvent(depth: 0);

        var ex = await Assert.ThrowsAsync<QueryTimeoutException>(() => Neighborhood(repo, ev));

        Assert.Equal(GraphService.NeighborhoodTooLarge, ex.Message);
    }

    [Fact]
    public async Task Path_is_the_shortest_one_in_order_from_start_to_end()
    {
        var repo = new StubGraphRepository();
        var start = repo.AddPerson(depth: 0);
        var end = repo.AddPerson(depth: 0);
        var shortcut = repo.AddEvent(depth: 0);
        var chain = new[] { repo.AddEvent(depth: 0), repo.AddPerson(depth: 0), repo.AddEvent(depth: 0) };
        repo.Connect(start, chain[0]);
        repo.Connect(chain[0], chain[1]);
        repo.Connect(chain[1], chain[2]);
        repo.Connect(chain[2], end);
        repo.Connect(start, shortcut);
        repo.Connect(shortcut, end);

        var path = await Path(repo, start, end);

        Assert.True(path.Found);
        Assert.Equal([start.ToString(), shortcut.ToString(), end.ToString()], path.Nodes.Select(n => n.Id));
        Assert.Equal([0, 1, 2], path.Nodes.Select(n => n.Depth));
    }

    [Fact]
    public async Task No_path_within_max_depth_is_not_found()
    {
        var repo = new StubGraphRepository();
        var start = repo.AddPerson(depth: 0);
        var middle = new[] { repo.AddEvent(depth: 0), repo.AddPerson(depth: 0) };
        var end = repo.AddEvent(depth: 0);
        repo.Connect(start, middle[0]);
        repo.Connect(middle[0], middle[1]);
        repo.Connect(middle[1], end);

        var tooShort = await Path(repo, start, end, maxDepth: 2);
        var enough = await Path(repo, start, end, maxDepth: 3);

        Assert.False(tooShort.Found);
        Assert.Empty(tooShort.Nodes);
        Assert.Empty(tooShort.Edges);
        Assert.True(enough.Found);
        Assert.Equal(4, enough.Nodes.Count);
    }

    [Fact]
    public async Task Path_to_itself_is_the_node_alone()
    {
        var repo = new StubGraphRepository();
        var node = repo.AddPerson(depth: 0);

        var path = await Path(repo, node, node);

        Assert.True(path.Found);
        Assert.Equal(node.ToString(), Assert.Single(path.Nodes).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task Max_depth_out_of_range_is_rejected(int maxDepth)
    {
        var repo = new StubGraphRepository();
        var a = repo.AddPerson(depth: 0);
        var b = repo.AddPerson(depth: 0);

        await Assert.ThrowsAsync<ValidationFailedException>(() => Path(repo, a, b, maxDepth));
    }

    [Fact]
    public async Task Unknown_path_end_throws_NotFound()
    {
        var repo = new StubGraphRepository();
        var start = repo.AddPerson(depth: 0);

        await Assert.ThrowsAsync<NotFoundException>(() => Path(repo, start, GraphNodeRef.Event(Guid.NewGuid())));
    }

    [Fact]
    public async Task Path_timeout_asks_to_reduce_the_depth()
    {
        var repo = new StubGraphRepository { TimesOut = true };
        var a = repo.AddPerson(depth: 0);
        var b = repo.AddPerson(depth: 0);

        var ex = await Assert.ThrowsAsync<QueryTimeoutException>(() => Path(repo, a, b));

        Assert.Equal(GraphService.PathSearchTooLarge, ex.Message);
    }

    private static Task<GraphPathDto> Path(StubGraphRepository repo, GraphNodeRef from, GraphNodeRef to, int maxDepth = 4) =>
        new GraphService(repo).GetPathAsync(
            new GraphPathQuery { From = from.ToString(), To = to.ToString(), MaxDepth = maxDepth },
            CancellationToken.None);

    private static Task<GraphDto> Neighborhood(StubGraphRepository repo, GraphNodeRef node, int depth = 2, int limit = 150) =>
        new GraphService(repo).GetNeighborhoodAsync(
            new GraphNeighborhoodQuery { Node = node.ToString(), Depth = depth, Limit = limit },
            CancellationToken.None);

    /// <summary>
    /// In-memory repository. <see cref="GetEdgesAsync"/> returns every stored relation
    /// unfiltered, so the tests see what the service itself drops. <see cref="ExpandAsync"/>
    /// follows the pairs added by <see cref="Connect"/>.
    /// </summary>
    private sealed class StubGraphRepository : IGraphRepository
    {
        private readonly List<GraphWalkRow> _walk = [];
        private readonly List<GraphEventRow> _events = [];
        private readonly List<GraphPersonRow> _persons = [];
        private readonly List<GraphStepRow> _steps = [];

        public List<EventPerson> Involvements { get; } = [];
        public List<EventLink> Links { get; } = [];
        public List<PersonAssociation> Associations { get; } = [];
        public Dictionary<GraphNodeRef, int> Degrees { get; } = [];
        public IReadOnlyCollection<GraphNodeRef>? RequestedNodes { get; private set; }
        public bool TimesOut { get; init; }

        public GraphNodeRef AddEvent(int depth)
        {
            var node = GraphNodeRef.Event(Guid.NewGuid());
            _walk.Add(new GraphWalkRow(node, depth));
            _events.Add(new GraphEventRow(node.EntityId, "Event", EventType.Theft, 3, Now, null));
            return node;
        }

        public GraphNodeRef AddPerson(int depth)
        {
            var node = GraphNodeRef.Person(Guid.NewGuid());
            _walk.Add(new GraphWalkRow(node, depth));
            _persons.Add(new GraphPersonRow(node.EntityId, "Anna", "Test"));
            return node;
        }

        public void Connect(GraphNodeRef a, GraphNodeRef b)
        {
            _steps.Add(new GraphStepRow(a, b));
            _steps.Add(new GraphStepRow(b, a));
        }

        public Task<bool> ExistsAsync(GraphNodeRef node, CancellationToken cancellationToken) =>
            Task.FromResult(_walk.Any(w => w.Node == node));

        public Task<IReadOnlyList<GraphWalkRow>> WalkAsync(
            GraphNodeRef start, int maxDepth, int take, CancellationToken cancellationToken) =>
            TimesOut
                ? throw new QueryTimeoutException("Timed out.")
                : Task.FromResult<IReadOnlyList<GraphWalkRow>>(_walk.OrderBy(w => w.Depth).Take(take).ToList());

        public Task<IReadOnlyList<GraphStepRow>> ExpandAsync(
            IReadOnlyCollection<GraphNodeRef> frontier, SkipPlacesAndOfficers? skip, CancellationToken cancellationToken) =>
            TimesOut
                ? throw new QueryTimeoutException("Timed out.")
                : Task.FromResult<IReadOnlyList<GraphStepRow>>(_steps.Where(s => frontier.Contains(s.From)).ToList());

        public Task<GraphNodeData> GetNodesAsync(
            IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken)
        {
            RequestedNodes = nodes;
            return Task.FromResult(new GraphNodeData(
                _events.Where(e => nodes.Contains(GraphNodeRef.Event(e.Id))).ToList(),
                _persons.Where(p => nodes.Contains(GraphNodeRef.Person(p.Id))).ToList(),
                []));
        }

        public Task<GraphEdgeData> GetEdgesAsync(
            IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
            Task.FromResult(new GraphEdgeData(Involvements, Links, Associations));

        public Task<IReadOnlyDictionary<GraphNodeRef, int>> CountNeighboursAsync(
            IReadOnlyCollection<GraphNodeRef> nodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<GraphNodeRef, int>>(Degrees);
    }
}
