using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;
using AgentConductor.Orchestration.Planning;

namespace AgentConductor.Orchestration.Tests.Planning;

public class TaskGraphTests
{
    private static Subtask Node(string key, int order, SubtaskStatus status = SubtaskStatus.Pending, params Subtask[] deps) => new()
    {
        Key = key,
        Description = key,
        Order = order,
        Status = status,
        DependsOn = deps.Select(d => d.Id).ToList()
    };

    [Fact]
    public void GetReady_ReturnsIndependentRootsTogether()
    {
        var a = Node("a", 0);
        var b = Node("b", 1);
        var c = Node("c", 2, deps: [a, b]);
        var graph = new TaskGraph([a, b, c]);

        var ready = graph.GetReady();

        Assert.Equal(["a", "b"], ready.Select(s => s.Key));
    }

    [Fact]
    public void GetReady_UnblocksDependentOnlyWhenAllPredecessorsSucceeded()
    {
        var a = Node("a", 0, SubtaskStatus.Succeeded);
        var b = Node("b", 1);
        var c = Node("c", 2, deps: [a, b]);
        var graph = new TaskGraph([a, b, c]);

        Assert.Equal(["b"], graph.GetReady().Select(s => s.Key));

        b.Status = SubtaskStatus.Succeeded;
        Assert.Equal(["c"], graph.GetReady().Select(s => s.Key));
    }

    [Fact]
    public void Constructor_RejectsCycles()
    {
        var a = Node("a", 0);
        var b = Node("b", 1, deps: [a]);
        a.DependsOn.Add(b.Id);

        var ex = Assert.Throws<InvalidTaskGraphException>(() => new TaskGraph([a, b]));
        Assert.Contains(ex.Errors, e => e.Contains("cycle"));
    }

    [Fact]
    public void Constructor_RejectsUnknownDependency()
    {
        var a = Node("a", 0);
        a.DependsOn.Add(Guid.NewGuid());

        var ex = Assert.Throws<InvalidTaskGraphException>(() => new TaskGraph([a]));
        Assert.Contains(ex.Errors, e => e.Contains("unknown"));
    }

    [Fact]
    public void GetDescendants_ReturnsTransitiveDependents()
    {
        var a = Node("a", 0);
        var b = Node("b", 1, deps: [a]);
        var c = Node("c", 2, deps: [b]);
        var d = Node("d", 3);
        var graph = new TaskGraph([a, b, c, d]);

        Assert.Equal(["b", "c"], graph.GetDescendants(a.Id).Select(s => s.Key));
        Assert.Empty(graph.GetDescendants(d.Id));
    }

    [Fact]
    public void Sinks_ReturnsNodesNobodyDependsOn()
    {
        var a = Node("a", 0);
        var b = Node("b", 1, deps: [a]);
        var c = Node("c", 2, deps: [a]);
        var graph = new TaskGraph([a, b, c]);

        Assert.Equal(["b", "c"], graph.Sinks().Select(s => s.Key));
    }

    [Fact]
    public void ReplaceSubgraph_SupersedesFailedAndDescendants_KeepsSucceededUntouched()
    {
        var a = Node("a", 0, SubtaskStatus.Succeeded);
        var b = Node("b", 1, SubtaskStatus.Failed, a);
        var c = Node("c", 2, deps: [b]);
        var d = Node("d", 3, SubtaskStatus.Succeeded, a);
        var nodes = new List<Subtask> { a, b, c, d };
        var graph = new TaskGraph(nodes);

        var r1 = Node("r1", 0, deps: [a]);
        var r2 = Node("r2", 0, deps: [r1, d]);
        graph.ReplaceSubgraph(b, [r1, r2]);

        Assert.Equal(SubtaskStatus.Superseded, b.Status);
        Assert.Equal(SubtaskStatus.Superseded, c.Status);
        Assert.Equal(SubtaskStatus.Succeeded, a.Status);
        Assert.Equal(SubtaskStatus.Succeeded, d.Status);
        Assert.Equal(b.Id, r1.ParentSubtaskId);
        Assert.Equal(6, nodes.Count);
        Assert.Equal(["a", "d", "r1", "r2"], graph.Active.Select(s => s.Key));
        Assert.Equal(["r1"], graph.GetReady().Select(s => s.Key));
        Assert.True(r1.Order > d.Order && r2.Order > r1.Order);
    }

    [Fact]
    public void ReplaceSubgraph_RejectsDependencyOnSupersededNode()
    {
        var a = Node("a", 0, SubtaskStatus.Failed);
        var b = Node("b", 1, deps: [a]);
        var graph = new TaskGraph([a, b]);

        var r1 = Node("r1", 0, deps: [b]);

        Assert.Throws<InvalidTaskGraphException>(() => graph.ReplaceSubgraph(a, [r1]));
        Assert.Equal(SubtaskStatus.Failed, a.Status);
    }

    [Fact]
    public void IsComplete_TrueWhenAllActiveSucceeded_IgnoresSuperseded()
    {
        var a = Node("a", 0, SubtaskStatus.Succeeded);
        var b = Node("b", 1, SubtaskStatus.Superseded);
        var graph = new TaskGraph([a, b]);

        Assert.True(graph.IsComplete);
    }
}
