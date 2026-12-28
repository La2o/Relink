using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

public record Candidate(string Path, long Size, DateTime LastWriteUtc);
public record MissingFile(string Original, List<Finding> Links, Candidate[] Matches, bool SharedName)
{
    public bool Single => !SharedName && Matches.Length == 1;
}

public sealed class Recovery
{
    [JsonIgnore] public Scan Scan { get; }
    public string Projects => Scan.Target;
    public string SearchFolder { get; }
    public List<MissingFile> Files { get; }
    public List<ScanIssue> Issues => Scan.Issues;
    public int Inspected => Scan.Inspected;
    public string Confirmation { get; }
    public string[] UnavailableDrives { get; }

    Recovery(Scan scan, string searchFolder, List<MissingFile> files)
    {
        Scan = scan;
        SearchFolder = searchFolder;
        Files = files;
        UnavailableDrives = OperatingSystem.IsWindows()
            ? files.Where(f => Paths.Foreign(f.Original) == null).Select(f => Path.GetPathRoot(f.Original)!).Distinct(Paths.Comparer)
                .Where(root => !Directory.Exists(root)).ToArray() : [];
        // Bind confirmation to this search, including duplicates, file metadata and project contents.
        var snapshot = new List<string> { Projects, SearchFolder };
        snapshot.AddRange(UnavailableDrives);
        foreach (var item in files)
        {
            snapshot.Add(item.Original);
            foreach (var f in item.Links)
            {
                snapshot.Add(f.Project);
                if (f.Link.FormatKey != null) snapshot.Add(f.Link.FormatKey);
                snapshot.Add(scan.ProjectHashes.GetValueOrDefault(f.Project, ""));
            }
            foreach (var candidate in item.Matches)
            {
                snapshot.Add(candidate.Path);
                snapshot.Add(FormattableString.Invariant($"{candidate.Size}:{candidate.LastWriteUtc.Ticks}"));
            }
        }
        foreach (var issue in Issues) { snapshot.Add(issue.Path); snapshot.Add(issue.Reason); }
        Confirmation = Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(snapshot.ToArray(), RelinkJson.Default.StringArray)))[..16];
    }

    public static Recovery Find(string projects, string searchFolder, CancellationToken token = default,
        IProgress<int>? progress = null, ProjectIndex? index = null)
    {
        projects = Paths.Full(projects);
        searchFolder = Paths.Full(searchFolder);
        foreach (var root in new[] { projects, searchFolder })
        {
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Choose an available folder. {root}");
            MigrationFiles.CheckPath(root);
        }
        // Selecting the project tree includes both references inside it and links pointing outside.
        var scan = new Scanner().Inspect(projects, [projects], token, progress, index);
        var groups = scan.Findings.Concat(scan.Outgoing).Where(f => !f.Exists)
            .GroupBy(f => f.Asset, Paths.Comparer).OrderBy(g => g.Key, Paths.Comparer).ToList();
        // Names from another system can differ in case. Local names still have to match exactly.
        var anyCase = StringComparer.OrdinalIgnoreCase;
        var names = groups.ToLookup(g => Path.GetFileName(g.Key), anyCase);
        var found = new Dictionary<string, List<Candidate>>(anyCase);
        var pending = new Stack<string>();
        if (groups.Count != 0) pending.Push(searchFolder);
        int count = 0;
        while (pending.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                MigrationFiles.CheckPath(dir);
                foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (++count % 256 == 0) progress?.Report(scan.Inspected + count);
                    if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    {
                        scan.Issues.Add(new(entry.FullName, "Skipped a link or offline item."));
                        continue;
                    }
                    if (entry is DirectoryInfo)
                    {
                        if (entry.Name is not (".git" or ".svn" or "node_modules")) pending.Push(entry.FullName);
                    }
                    else if (entry is FileInfo file && names.Contains(file.Name))
                    {
                        if (!found.TryGetValue(file.Name, out var list)) found[file.Name] = list = [];
                        list.Add(new(file.FullName, file.Length, file.LastWriteTimeUtc));
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                scan.Issues.Add(new(dir, e.Message));
            }
        }
        var matches = found.ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(c => c.Path, Paths.Comparer).ToArray(), anyCase);
        var files = new List<MissingFile>();
        foreach (var group in groups)
        {
            var name = Path.GetFileName(group.Key);
            bool foreign = Paths.Foreign(group.Key) != null;
            bool Same(string other) => foreign || Paths.Comparer.Equals(Path.GetFileName(other), name);
            files.Add(new(group.Key, group.ToList(), matches.GetValueOrDefault(name, []).Where(c => Same(c.Path)).ToArray(),
                names[name].Count(g => foreign || Paths.Foreign(g.Key) == null && Same(g.Key)) > 1));
        }
        return new(scan, searchFolder, files);
    }

    public Change? Suggest(Finding f, string candidate)
    {
        if (f.Link.Uncertain || !Scan.ProjectHashes.ContainsKey(f.Project) ||
            Paths.Comparer.Equals(f.Project, candidate)) return null;
        var value = Paths.Suggest(f.Project, candidate, f.Link);
        if (value == null || f.Link.Style == LinkStyle.Relative && Path.IsPathRooted(value) ||
            !Paths.Comparer.Equals(Paths.Resolve(f.Project, f.Link with { Value = value }), candidate)) return null;
        return new(f, f.Project, candidate, value, Outcome.Update);
    }

    public Dictionary<string, string> Singles() => Files.Where(f => f.Single &&
        f.Links.Any(link => Suggest(link, f.Matches[0].Path) != null))
        .ToDictionary(f => f.Original, f => f.Matches[0].Path, Paths.Comparer);

    public MigrationPlan Preview(IReadOnlyDictionary<string, string> choices)
    {
        List<Change> changes = [];
        int selected = 0;
        foreach (var file in Files)
        {
            if (choices.TryGetValue(file.Original, out var path))
            {
                if (!file.Matches.Any(c => Paths.Comparer.Equals(c.Path, path)))
                    throw new ArgumentException("Choose a file from the search results.");
                selected++;
            }
            foreach (var link in file.Links)
                changes.Add((path == null ? null : Suggest(link, path)) ??
                    new(link, link.Project, link.Asset, link.Link.Value, Outcome.Review));
        }
        if (selected != choices.Count) throw new ArgumentException("A selection is no longer available.");
        return new(Scan, SearchFolder, changes);
    }
}
