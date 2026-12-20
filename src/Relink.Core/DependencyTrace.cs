namespace Relink.Core;

// Each project has one next step toward the selection. Shared tails stay shared,
// including in JSON reports. A trace never becomes an instruction to edit a file.
public sealed record DependencyStep(string Project, string Format, string Via, int Depth, bool Review);

public sealed class DependencyTrace
{
    public DependencyStep[] Routes { get; }
    public int Indirect { get; }
    public int Direct => Routes.Length - Indirect;
    readonly Dictionary<string, DependencyStep> steps;

    public DependencyTrace(DependencyStep[] routes)
    {
        Routes = routes;
        Indirect = routes.Count(s => s.Depth > 1);
        steps = routes.ToDictionary(s => s.Project, Paths.Comparer);
    }

    public IEnumerable<string> Chain(DependencyStep step)
    {
        yield return step.Project;
        while (true)
        {
            yield return step.Via;
            if (step.Depth <= 1 || !steps.TryGetValue(step.Via, out var next) || next.Depth != step.Depth - 1)
                yield break;
            step = next;
        }
    }

    internal void Write(TextWriter output)
    {
        output.WriteLine($"Direct projects   {Direct}    Indirect projects   {Indirect}");
        output.WriteLine("One shortest connection per project. Indirect links are for review only.");
        foreach (var route in Routes)
        {
            string kind = route.Depth == 1 ? "Direct" : "Indirect";
            output.WriteLine();
            output.WriteLine($"{kind}   {route.Format}" + (route.Review ? "   Check by hand" : ""));
            // Bound repeated text for very deep chains. Every remaining step has its own row.
            if (route.Depth > 32) output.WriteLine($"{route.Project}  →  {route.Via}   ({route.Depth - 1} more links)");
            else output.WriteLine(string.Join("  →  ", Chain(route)));
        }
    }
}

// Reverse edges only between supported project types. No additional files are
// opened. A reference can lead further only if the next project was scanned.
internal sealed class DependencyGraph(string target)
{
    readonly Dictionary<string, List<(string Project, string Format, bool Uncertain)>> parents = new(Paths.Comparer);

    public void Add(string project, string format, string asset, bool uncertain)
    {
        if (Paths.Comparer.Equals(project, asset) || Paths.Inside(project, target)) return;
        if (!parents.TryGetValue(asset, out var list)) parents.Add(asset, list = []);
        list.Add((project, format, uncertain));
    }

    public DependencyTrace Build(List<Finding> findings, List<ScanIssue> issues, CancellationToken token)
    {
        var partial = issues.Select(i => i.Path).ToHashSet(Paths.Comparer);
        var best = new Dictionary<string, DependencyStep>(Paths.Comparer);
        Queue<string> queue = new();

        // Breadth-first search finalizes all shorter routes before processing a
        // longer one. Prefer a clear link on ties, then a stable path order.
        void Offer(string project, string format, string via, int depth, bool review)
        {
            review |= partial.Contains(project);
            if (best.TryGetValue(project, out var old))
            {
                if (old.Depth < depth || (!old.Review && review) ||
                    old.Review == review && Paths.Comparer.Compare(old.Via, via) <= 0) return;
            }
            else queue.Enqueue(project);
            best[project] = new(project, format, via, depth, review);
        }

        foreach (var f in findings)
        {
            token.ThrowIfCancellationRequested();
            Offer(f.Project, f.Format, f.Asset, 1, f.Link.Uncertain || !f.Exists);
        }
        while (queue.TryDequeue(out var child))
        {
            token.ThrowIfCancellationRequested();
            if (!parents.TryGetValue(child, out var list)) continue;
            var route = best[child];
            foreach (var parent in list)
            {
                token.ThrowIfCancellationRequested();
                Offer(parent.Project, parent.Format, child, route.Depth + 1, parent.Uncertain || route.Review);
            }
        }
        return new(best.Values.OrderBy(s => s.Depth).ThenBy(s => s.Project, Paths.Comparer).ToArray());
    }
}
