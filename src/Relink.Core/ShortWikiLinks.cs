namespace Relink.Core;

// Short Obsidian names can match multiple files. Report candidates only from
// the existing scan, without searching extra folders or choosing a winner.
internal sealed class ShortWikiLinks(string target, bool folder, bool includeAll, DependencyGraph? graph)
{
    readonly List<string> files = folder || includeAll ? [] : [target];
    readonly List<(string Project, Reference Link, string Vault, string Name)> pending = [];

    public void Observe(string file, bool project)
    {
        if (includeAll || project || folder && Paths.Inside(file, target)) files.Add(file);
    }

    public bool Defer(string project, Reference link)
    {
        if (link.Style != LinkStyle.WikiVault || !link.Uncertain ||
            DocumentPaths.Root(project, link) is not { } vault) return false;
        var name = Path.HasExtension(link.Value) ? link.Value : link.Value + ".md";
        pending.Add((project, link, vault, name));
        return true;
    }

    public void Match(List<Finding> found, List<Finding> outgoing, List<ScanIssue> issues, CancellationToken token)
    {
        if (pending.Count == 0) return;
        var names = pending.Select(item => item.Name).ToHashSet(Paths.Comparer);
        var matches = new Dictionary<string, HashSet<string>>(Paths.Comparer);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(file);
            if (!names.Contains(name)) continue;
            if (!matches.TryGetValue(name, out var paths)) matches[name] = paths = new(Paths.Comparer);
            paths.Add(file);
        }
        var warned = new HashSet<string>(Paths.Comparer);
        foreach (var (project, link, vault, name) in pending)
        {
            token.ThrowIfCancellationRequested();
            bool any = false;
            if (matches.TryGetValue(name, out var paths))
                foreach (var asset in paths)
                {
                    if (!Paths.Inside(asset, vault)) continue;
                    if (!includeAll && !Paths.Inside(asset, target))
                    {
                        graph?.Add(project, Notes.Label, asset, true);
                        continue;
                    }
                    any = true;
                    (Paths.Inside(asset, target) ? found : outgoing).Add(
                        new(project, Notes.Label, link, asset, true));
                }
            if (!any && Paths.Inside(project, target) && warned.Add(project))
                issues.Add(new(project, DocumentPaths.Warning(link)));
        }
    }
}
