using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

public enum LinkHealth { Inside, Missing, Outside, FixedLocation, Review }
public record HealthLink(Finding Original, LinkHealth Status, string? Replacement = null,
    string? Proposed = null, bool PortableAfter = false)
{
    public string Description => Status switch
    {
        LinkHealth.Missing => Paths.Foreign(Original.Asset) != null ? "Path from another system" : "File missing",
        LinkHealth.Outside => "Outside this folder",
        LinkHealth.FixedLocation => "Tied to this location",
        LinkHealth.Inside => "Travels with the folder",
        _ => "Check by hand"
    };
}
public record DuplicateSet(long BytesPerFile, string[] Files);

public sealed class ProjectHealth
{
    [JsonIgnore] public Scan Scan { get; }
    public string Folder => Scan.Target;
    public int Inspected => Scan.Inspected;
    public List<ScanIssue> Issues => Scan.Issues;
    public HealthLink[] Links { get; }
    public DuplicateSet[] Duplicates { get; }
    public DuplicateMedia[] MediaGroups { get; }
    public long ExtraMediaBytes => MediaGroups.Sum(g => g.ExtraBytes);
    public int Fixes => Links.Count(l => l.Proposed != null);
    public bool Ready => Issues.Count == 0 && Links.Length > 0 && Links.All(l => l.Status == LinkHealth.Inside);
    public string Confirmation { get; }
    internal Dictionary<string, string> Proofs { get; } = new(Paths.Comparer);

    public static ProjectHealth Check(string folder, CancellationToken token = default, IProgress<int>? progress = null)
    {
        var root = Paths.Full(folder);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Choose an available project folder.");
        MigrationFiles.CheckPath(root);
        var files = new Dictionary<string, long>(Paths.Comparer);
        var scanner = new Scanner { ObserveFile = file => files.Add(file.FullName, file.Length) };
        var scan = scanner.Inspect(root, [root], token, progress);
        return new ProjectHealth(scan, files, token);
    }

    internal static string Digest(string path, CancellationToken token)
    {
        MigrationFiles.CheckPath(path);
        using var stream = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    ProjectHealth(Scan scan, Dictionary<string, long> files, CancellationToken token)
    {
        Scan = scan;
        var simulated = Path.Combine(Folder, ".relink-" + Guid.NewGuid().ToString("N"));
        string There(string path) => Path.Combine(simulated, Path.GetRelativePath(Folder, path));
        bool Travels(Finding f, Reference link, string asset) => DocumentPaths.NeedsRoot(link)
            ? DocumentPaths.Root(f.Project, link) is { } root && Paths.Inside(root, Folder)
            : Paths.Comparer.Equals(Paths.Resolve(There(f.Project), link), There(asset));

        // Only compare files of matching size. Reuse a digest for repeated references.
        string? Hash(string path)
        {
            token.ThrowIfCancellationRequested();
            if (Proofs.TryGetValue(path, out var known)) return known;
            try { return Proofs[path] = Digest(path, token); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Issues.Add(new(path, e.Message));
                return null;
            }
        }
        var outside = new Dictionary<string, long>(Paths.Comparer);
        foreach (var path in scan.Outgoing.Where(f => f.Exists && !f.Link.Uncertain)
                     .Select(f => f.Asset).Distinct(Paths.Comparer))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                MigrationFiles.CheckPath(path);
                if (File.Exists(path)) outside[path] = new FileInfo(path).Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Issues.Add(new(path, e.Message));
            }
        }
        var sizes = outside.Values.ToHashSet();
        var matches = new Dictionary<string, List<string>>();
        foreach (var group in files.GroupBy(p => p.Value))
        {
            token.ThrowIfCancellationRequested();
            if (!sizes.Contains(group.Key) && group.Count() == 1) continue;
            foreach (var file in group)
            {
                if (Hash(file.Key) is not { } hash) continue;
                if (!matches.TryGetValue(hash, out var list)) matches[hash] = list = [];
                list.Add(file.Key);
            }
        }
        Duplicates = matches.Values.Where(g => g.Count > 1)
            .Select(g => new DuplicateSet(files[g[0]], g.Order(Paths.Comparer).ToArray()))
            .OrderByDescending(g => g.BytesPerFile).ThenBy(g => g.Files[0], Paths.Comparer).ToArray();
        var localSizes = files.Values.ToHashSet();
        var partial = Issues.Select(i => i.Path).ToHashSet(Paths.Comparer);
        HealthLink Classify(Finding f)
        {
            token.ThrowIfCancellationRequested();
            if (!f.Exists) return new(f, LinkHealth.Missing);
            if (f.Link.Uncertain || partial.Contains(f.Project)) return new(f, LinkHealth.Review);
            var local = Paths.Inside(f.Asset, Folder);
            if (local && !files.ContainsKey(f.Asset)) return new(f, LinkHealth.Review);
            if (local && Travels(f, f.Link, f.Asset)) return new(f, LinkHealth.Inside);
            var status = local ? LinkHealth.FixedLocation : LinkHealth.Outside;
            var skip = new HealthLink(f, status);
            if (!scan.ProjectHashes.ContainsKey(f.Project)) return skip;
            var target = f.Asset;
            if (!local)
            {
                if (!outside.TryGetValue(f.Asset, out long size) || !localSizes.Contains(size) ||
                    Hash(f.Asset) is not { } hash || !matches.TryGetValue(hash, out var copies) ||
                    copies.Count != 1 || !Paths.Comparer.Equals(Path.GetFileName(copies[0]), Path.GetFileName(f.Asset)))
                    return skip;
                target = copies[0];
            }
            if (scan.ProjectHashes.ContainsKey(target)) return skip;
            var media = Scanner.Builtins.OfType<LocalMedia>().Any(r => r.Format == f.Format);
            var style = media ? f.Link with { Style = LinkStyle.Relative } : f.Link;
            var value = Paths.Suggest(f.Project, target, style);
            if (value == null || value == f.Link.Value || value.Any(char.IsControl)) return skip;
            if (media && value.StartsWith('#')) value = "./" + value;
            var next = media ? Paths.Local(value, f.Link.Field) with { BaseDirectory = f.Link.BaseDirectory }
                : f.Link with { Value = value };
            if (!Paths.Comparer.Equals(Paths.Resolve(f.Project, next), target)) return skip;
            bool portable = Travels(f, next, target);
            if ((local && !portable) || Hash(target) == null) return skip;
            return new(f, status, target, value, portable);
        }
        Links = scan.Findings.Concat(scan.Outgoing).Select(Classify)
            .OrderBy(l => l.Original.Project, Paths.Comparer).ThenBy(l => l.Original.Asset, Paths.Comparer).ToArray();
        MediaGroups = DuplicateMedia.Find(this);
        var snapshot = new List<string> { Folder };
        foreach (var l in Links)
        {
            var f = l.Original;
            snapshot.AddRange([f.Project, scan.ProjectHashes.GetValueOrDefault(f.Project, ""), f.Link.Field, f.Link.FormatKey ?? "",
                f.Link.Value, f.Asset, l.Status.ToString(), l.Replacement ?? "", l.Proposed ?? "",
                Proofs.GetValueOrDefault(f.Asset, ""), Proofs.GetValueOrDefault(l.Replacement ?? "", "")]);
        }
        foreach (var i in Issues) snapshot.AddRange([i.Path, i.Reason]);
        Confirmation = MigrationFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(snapshot.ToArray(),
            RelinkJson.Default.StringArray))[..16];
        token.ThrowIfCancellationRequested();
    }

    public MigrationPlan Preview(IReadOnlySet<int> selected)
    {
        return new(Scan, Folder, Links.Select((l, i) =>
        {
            var f = l.Original;
            if (selected.Contains(i) && l.Proposed != null)
                return new Change(f, f.Project, l.Replacement!, l.Proposed, Outcome.Update);
            return new Change(f, f.Project, f.Asset, f.Link.Value, l.Status == LinkHealth.Inside
                ? Outcome.Preserved : l.Status == LinkHealth.Missing ? Outcome.Missing : Outcome.Review);
        }).ToList());
    }

    public string Summary => Ready ? "All detected links travel with this folder."
        : Links.Length == 0 ? "No supported links found. Check the project in its app."
        : "Review before sharing this folder.";

    public string Report()
    {
        var text = new StringBuilder().AppendLine("Relink project health check").AppendLine(Folder)
            .AppendLine(Summary).AppendLine("Only detected local links are checked. Test in the original app before sharing.")
            .AppendLine($"{Inspected} files checked for links, {Links.Length} links, {Fixes} suggested fixes.");
        foreach (var g in Links.GroupBy(l => l.Description)) text.AppendLine($"{g.Count()}   {g.First().Description}");
        foreach (var issue in Issues) text.AppendLine($"Incomplete check   {issue.Path}   {issue.Reason}");
        foreach (var project in Links.GroupBy(l => l.Original.Project, Paths.Comparer))
        {
            text.AppendLine().AppendLine(project.Key);
            foreach (var l in project)
            {
                text.AppendLine($"  {l.Description}   {l.Original.Asset}");
                if (l.Proposed != null)
                    text.AppendLine($"    Suggested link   {l.Proposed}   ({(l.PortableAfter ? "travels with folder" : "still tied to this location")})");
            }
        }
        text.AppendLine().AppendLine($"{Duplicates.Length} groups of identical files inside this folder. Nothing deleted.");
        foreach (var group in Duplicates)
        {
            text.AppendLine($"  {group.BytesPerFile:N0} bytes each");
            foreach (var file in group.Files) text.AppendLine($"    {file}");
        }
        text.AppendLine().AppendLine($"Extra copies of matching media   {ExtraMediaBytes:N0} bytes (estimated file sizes)");
        text.AppendLine("Reconnecting projects does not free space. Files may also be used outside this folder.");
        foreach (var group in MediaGroups)
        {
            text.AppendLine($"  {group.ExtraBytes:N0} extra bytes");
            foreach (var copy in group.Copies)
            {
                text.AppendLine($"    {copy.Path}");
                if (copy.Projects.Length == 0) text.AppendLine("      No links detected here");
                foreach (var project in copy.Projects) text.AppendLine($"      Used by   {project}");
            }
        }
        return text.ToString();
    }

    public void Save(string path)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(file);
        writer.Write(Report());
    }
}
