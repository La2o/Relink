namespace Relink.Core;

public static class Planner
{
    public static MigrationPlan Preview(Scan scan, string destination)
    {
        var dest = Paths.Full(destination);
        var name = Path.GetFileName(dest);
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            OperatingSystem.IsWindows() && (name.EndsWith('.') || name.EndsWith(' ')))
            throw new ArgumentException("Choose a valid destination name.");
        if (Paths.Inside(dest, scan.Target))
            throw new ArgumentException("Choose a destination outside the selected path.");
        if (Path.Exists(dest))
            throw new ArgumentException("The destination already exists. Choose an unused path.");
        if (Directory.GetParent(dest) is not { Exists: true })
            throw new ArgumentException("The destination parent folder must exist.");

        string Move(string path) => Paths.Comparer.Equals(path, scan.Target) ? dest
            : scan.Folder && Paths.Inside(path, scan.Target)
                ? Path.Combine(dest, Path.GetRelativePath(scan.Target, path)) : path;

        var changes = new List<Change>();
        var incomplete = scan.Issues.Select(i => i.Path).ToHashSet(Paths.Comparer);
        foreach (var f in scan.Findings.Concat(scan.Outgoing))
        {
            var project = Move(f.Project);
            var asset = Move(f.Asset);
            var decision = incomplete.Contains(f.Project) || f.Link.Uncertain && DocumentPaths.NeedsRoot(f.Link)
                ? Outcome.Review : DocumentPaths.RootMove(f, project, asset, Move);
            if (decision is { } state)
            {
                changes.Add(new(f, project, asset, f.Link.Value, f.Exists ? state : Outcome.Missing));
                continue;
            }
            var stable = Paths.Comparer.Equals(Paths.Resolve(project, f.Link), asset);
            var proposal = stable ? f.Link.Value : Paths.Suggest(project, asset, f.Link);
            var status = !f.Exists ? Outcome.Missing
                : f.Link.Uncertain || proposal is null ? Outcome.Review
                : stable ? Outcome.Preserved : Outcome.Update;
            changes.Add(new(f, project, asset, proposal ?? "", status));
        }
        return new(scan, dest, changes);
    }
}
