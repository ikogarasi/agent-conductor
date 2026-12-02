using AgentConductor.Domain.Entities;
using AgentConductor.Domain.Enums;

namespace AgentConductor.Orchestration.Planning;

/// <summary>
/// Deterministic DAG operations over a task's subtasks. The planner (LLM) is called once to produce the graph
/// and once per re-plan; everything about execution order is decided here without further model calls.
/// Superseded nodes stay in the list for traceability but are excluded from every operation.
/// </summary>
public sealed class TaskGraph
{
    private readonly List<Subtask> _all;

    public TaskGraph(List<Subtask> subtasks)
    {
        _all = subtasks;
        var errors = Validate(Active);
        if (errors.Count > 0)
            throw new InvalidTaskGraphException(errors);
    }

    /// <summary>Nodes that take part in execution (everything not superseded).</summary>
    public IReadOnlyList<Subtask> Active => _all.Where(s => s.Status != SubtaskStatus.Superseded).ToList();

    public bool IsComplete => Active.All(s => s.Status == SubtaskStatus.Succeeded);

    public IReadOnlyList<Subtask> Failed => Active.Where(s => s.Status == SubtaskStatus.Failed).ToList();

    /// <summary>Pending nodes whose every dependency has succeeded. Independent nodes surface together = parallel fan-out.</summary>
    public IReadOnlyList<Subtask> GetReady()
    {
        var byId = Active.ToDictionary(s => s.Id);
        return Active
            .Where(s => s.Status is SubtaskStatus.Pending or SubtaskStatus.Ready)
            .Where(s => s.DependsOn.All(d => byId.TryGetValue(d, out var dep) && dep.Status == SubtaskStatus.Succeeded))
            .OrderBy(s => s.Order)
            .ToList();
    }

    /// <summary>Direct predecessors of a node, in plan order.</summary>
    public IReadOnlyList<Subtask> PredecessorsOf(Subtask node)
    {
        var byId = Active.ToDictionary(s => s.Id);
        return node.DependsOn
            .Where(byId.ContainsKey)
            .Select(d => byId[d])
            .OrderBy(s => s.Order)
            .ToList();
    }

    /// <summary>All transitive dependents of a node (nodes whose input would be affected by its failure).</summary>
    public IReadOnlyList<Subtask> GetDescendants(Guid id)
    {
        var active = Active;
        var result = new List<Subtask>();
        var frontier = new Queue<Guid>([id]);
        var seen = new HashSet<Guid>();

        while (frontier.Count > 0)
        {
            Guid current = frontier.Dequeue();
            foreach (var child in active.Where(s => s.DependsOn.Contains(current)))
            {
                if (seen.Add(child.Id))
                {
                    result.Add(child);
                    frontier.Enqueue(child.Id);
                }
            }
        }

        return result.OrderBy(s => s.Order).ToList();
    }

    /// <summary>Active nodes nobody depends on; their outputs form the final deliverable.</summary>
    public IReadOnlyList<Subtask> Sinks()
    {
        var active = Active;
        var referenced = active.SelectMany(s => s.DependsOn).ToHashSet();
        return active.Where(s => !referenced.Contains(s.Id)).OrderBy(s => s.Order).ToList();
    }

    /// <summary>
    /// Local mutation used by re-planning: the failed node and its descendants are superseded, the replacement
    /// nodes are added. Succeeded nodes are never touched, so already completed work is preserved.
    /// </summary>
    public void ReplaceSubgraph(Subtask failed, IReadOnlyList<Subtask> replacement)
    {
        var affected = new List<Subtask> { failed };
        affected.AddRange(GetDescendants(failed.Id));

        var affectedIds = affected.Select(a => a.Id).ToHashSet();
        var survivors = Active.Where(s => !affectedIds.Contains(s.Id)).ToList();
        var allowedDeps = survivors.Select(s => s.Id).Concat(replacement.Select(r => r.Id)).ToHashSet();

        var errors = new List<string>();
        if (replacement.Count == 0)
            errors.Add("Replacement subgraph is empty.");
        foreach (var node in replacement)
        {
            foreach (var dep in node.DependsOn.Where(d => !allowedDeps.Contains(d)))
                errors.Add($"Replacement node '{node.Key}' depends on unknown or superseded node '{dep}'.");
        }
        if (errors.Count == 0)
            AttachOrphanedSurvivors(survivors, affected, replacement);

        errors.AddRange(Validate(survivors.Concat(replacement)));
        if (errors.Count > 0)
            throw new InvalidTaskGraphException(errors);

        foreach (var node in affected)
            node.Status = SubtaskStatus.Superseded;

        int nextOrder = _all.Count == 0 ? 0 : _all.Max(s => s.Order) + 1;
        foreach (var node in replacement)
        {
            node.Order = nextOrder++;
            node.ParentSubtaskId ??= failed.Id;
            _all.Add(node);
        }
    }

    /// <summary>
    /// Repairs a planner slip before <see cref="ReplaceSubgraph"/>: dependencies of the replacement that name a node
    /// that is superseded (by this or an earlier re-plan) are dropped, because the replacement stands in for that work.
    /// Unknown ids are left in place so that validation still rejects them. Returns the pruned (node key, dropped id) pairs.
    /// </summary>
    public IReadOnlyList<(string Node, Guid Dependency)> PruneDeadDependencies(Subtask failed, IReadOnlyList<Subtask> replacement)
    {
        var dead = _all.Where(s => s.Status == SubtaskStatus.Superseded).Select(s => s.Id)
            .Append(failed.Id).Concat(GetDescendants(failed.Id).Select(s => s.Id)).ToHashSet();
        var pruned = new List<(string, Guid)>();
        foreach (var node in replacement)
            foreach (Guid d in node.DependsOn.Where(dead.Contains).ToList())
            {
                node.DependsOn.Remove(d);
                pruned.Add((node.Key, d));
            }
        return pruned;
    }

    /// <summary>
    /// A surviving node (for example a replacement flight search that is still running) may have been consumed only by
    /// superseded nodes. Its result must not be lost: the replacement's sink nodes take it as an additional dependency.
    /// Survivors never depend on replacement nodes, so this cannot create a cycle.
    /// </summary>
    private static void AttachOrphanedSurvivors(
        IReadOnlyList<Subtask> survivors, IReadOnlyList<Subtask> affected, IReadOnlyList<Subtask> replacement)
    {
        if (replacement.Count == 0)
            return;

        var orphans = survivors
            .Where(s => affected.Any(a => a.DependsOn.Contains(s.Id)))
            .Where(s => !survivors.Any(o => o.DependsOn.Contains(s.Id)))
            .Where(s => !replacement.Any(r => r.DependsOn.Contains(s.Id)))
            .ToList();

        var sinks = replacement.Where(r => !replacement.Any(o => o.DependsOn.Contains(r.Id))).ToList();
        foreach (var sink in sinks)
            foreach (var orphan in orphans.Where(o => !sink.DependsOn.Contains(o.Id)))
                sink.DependsOn.Add(orphan.Id);
    }

    /// <summary>Structural validation: unique ids, known dependencies, no cycles.</summary>
    public static IReadOnlyList<string> Validate(IEnumerable<Subtask> nodes)
    {
        var list = nodes.ToList();
        var errors = new List<string>();

        var duplicateIds = list.GroupBy(s => s.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        errors.AddRange(duplicateIds.Select(id => $"Duplicate subtask id '{id}'."));

        var ids = list.Select(s => s.Id).ToHashSet();
        foreach (var node in list)
        {
            if (node.DependsOn.Contains(node.Id))
                errors.Add($"Subtask '{node.Key}' depends on itself.");
            foreach (var dep in node.DependsOn.Where(d => !ids.Contains(d)))
                errors.Add($"Subtask '{node.Key}' depends on unknown subtask '{dep}'.");
        }

        if (errors.Count == 0 && HasCycle(list))
            errors.Add("Subtask dependencies contain a cycle.");

        return errors;
    }

    private static bool HasCycle(List<Subtask> nodes)
    {
        // Kahn's algorithm: if not every node can be removed, a cycle exists.
        var indegree = nodes.ToDictionary(n => n.Id, n => n.DependsOn.Count);
        var queue = new Queue<Guid>(indegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        int removed = 0;

        while (queue.Count > 0)
        {
            Guid current = queue.Dequeue();
            removed++;
            foreach (var dependent in nodes.Where(n => n.DependsOn.Contains(current)))
            {
                if (--indegree[dependent.Id] == 0)
                    queue.Enqueue(dependent.Id);
            }
        }

        return removed != nodes.Count;
    }
}

public sealed class InvalidTaskGraphException(IReadOnlyList<string> errors)
    : Exception("Invalid task graph: " + string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
