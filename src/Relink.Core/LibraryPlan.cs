using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Relink.Core.MigrationFiles;

namespace Relink.Core;

public enum LibraryMode { Reconnect, Move, Copy }
public record MovePart(string From, string To, bool Folder, string Fingerprint);
public record LibraryLink(Change Change, string Reason, bool ByLocation = false);
public record LibraryFile(string Source, string Destination, long Bytes, string? Digest);

public sealed class LibraryPlan
{
    public LibraryMode Mode { get; }
    public string Projects { get; }
    public string[] Sources { get; }
    public string Destination { get; }
    public List<LibraryLink> Links { get; } = [];
    public List<LibraryFile> Files { get; } = [];
    public long Bytes { get; }
    public long? AvailableBytes { get; }
    public bool EnoughSpace => AvailableBytes == null || Bytes <= AvailableBytes;
    public List<ScanIssue> Issues => Plan.Scan.Issues;
    public int Updates => Plan.Updates;
    public int Manual => Plan.Manual;
    public int ByLocation => Links.Count(l => l.ByLocation);
    public int AffectedProjects => Plan.EditableProjects;
    public string Confirmation { get; }
    [JsonIgnore] public MigrationPlan Plan { get; }
    internal List<MovePart> Moves { get; } = [];
    readonly Dictionary<string, string> proofs = new(Paths.Comparer);
    readonly HashSet<string> absent = new(Paths.Comparer);

    static string Local(string path)
    {
        var full = Paths.Full(path);
        if (full.StartsWith(@"\\") || path.StartsWith("//") ||
            OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network)
            throw new IOException("Choose a local disk or an attached drive.");
        return full;
    }

    public LibraryPlan(LibraryMode mode, string projects, IEnumerable<string> sources, string destination,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        Mode = mode;
        Projects = Local(projects);
        Destination = Local(destination);
        var input = sources.ToArray();
        // An old location can be written the way another system spells it.
        var foreign = mode == LibraryMode.Reconnect && input.Length == 1 ? Paths.Foreign(input[0]) : null;
        if (!Enum.IsDefined(mode) || input.Length == 0 || mode == LibraryMode.Reconnect &&
            (input.Length != 1 || foreign == null && !Path.IsPathFullyQualified(input[0])))
            throw new ArgumentException("Choose items to transfer or enter one full old folder location.");
        Sources = foreign != null ? [foreign] : input.Select(Local).ToArray();
        if (!Directory.Exists(Projects)) throw new IOException("Choose an available folder to search for projects.");
        CheckPath(Projects);
        if (mode == LibraryMode.Copy)
        {
            RequireVacant(Destination);
            var leaf = Path.GetFileName(Destination);
            if (leaf != leaf.Trim() || leaf.EndsWith('.') || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("Choose a valid new folder name.");
            var volume = DriveInfo.GetDrives().Where(d => Paths.Inside(Destination, d.Name))
                .OrderByDescending(d => d.Name.Length).FirstOrDefault();
            AvailableBytes = volume?.AvailableFreeSpace;
        }
        else
        {
            if (!Directory.Exists(Destination)) throw new IOException("Choose an existing destination folder.");
            CheckPath(Destination);
        }

        var roots = new List<string> { Projects };
        var routes = new Dictionary<string, string>(Paths.Comparer);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in Sources)
        {
            token.ThrowIfCancellationRequested();
            if (foreign != null) break;
            if (Paths.Inside(Destination, source) || routes.Keys.Any(other =>
                    Paths.Inside(source, other) || Paths.Inside(other, source)))
                throw new IOException("Choose separate items. The destination cannot be inside a selected folder.");
            if (mode == LibraryMode.Reconnect)
            {
                if (File.Exists(source) || Paths.Inside(source, Destination))
                    throw new IOException("Choose separate old and new folders.");
                routes.Add(source, Destination);
                continue;
            }
            CheckPath(source);
            var name = Path.GetFileName(source);
            if (name.Length == 0 || !names.Add(name))
                throw new IOException("Choose files or folders with different names. Use Reconnect for an entire drive.");
            var target = Path.Combine(Destination, name);
            routes.Add(source, target);
            roots.Add(source);
            if (mode == LibraryMode.Move)
            {
                if (!Paths.Comparer.Equals(Path.GetPathRoot(source), Path.GetPathRoot(target)))
                    throw new IOException("Choose Copy and reconnect for a different drive.");
                RequireVacant(target);
                Moves.Add(new(source, target, Directory.Exists(source), Fingerprint(source, [], false, token)));
            }
            else Inventory(source, target, token);
        }
        Bytes = Files.Sum(item => item.Bytes);
        var scan = new Scanner { IncludeAll = true }.Inspect(Projects, roots, token);
        var incomplete = scan.Issues.Select(i => i.Path).ToHashSet(Paths.Comparer);
        string Map(string path)
        {
            if (foreign != null)
            {
                var prefix = foreign.EndsWith('/') ? foreign : foreign + "/";
                var match = foreign[0] == '/' ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                return Paths.Foreign(path) != null && (path + "/").StartsWith(prefix, match)
                    ? Paths.Below(Destination, path[Math.Min(prefix.Length, path.Length)..]) : path;
            }
            for (string? parent = path; parent != null; parent = Path.GetDirectoryName(parent))
                if (routes.TryGetValue(parent, out var to))
                    return Paths.Comparer.Equals(parent, path) ? to : Path.Combine(to, Path.GetRelativePath(parent, path));
            return path;
        }

        string Digest(string path)
        {
            if (!proofs.TryGetValue(path, out var hash)) proofs[path] = hash = ProjectHealth.Digest(path, token);
            return hash;
        }

        foreach (var f in scan.Findings.Concat(scan.Outgoing).OrderBy(f => f.Project, Paths.Comparer)
                     .ThenBy(f => f.Asset, Paths.Comparer).ThenBy(f => f.Link.Field, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var asset = Map(f.Asset);
            var project = mode == LibraryMode.Reconnect ? f.Project : Map(f.Project);
            if (asset == f.Asset && project == f.Project) continue;
            LibraryLink Row(Outcome status, string reason, string? value = null, bool location = false) =>
                new(new(f, project, asset, value ?? f.Link.Value, status), reason, location);
            LibraryLink Classify()
            {
                if (f.Link.Uncertain || incomplete.Contains(f.Project) || !scan.ProjectHashes.ContainsKey(f.Project))
                    return Row(Outcome.Review, "Check this project by hand");
                if (mode != LibraryMode.Reconnect && !f.Exists)
                    return Row(Outcome.Missing, "Already missing");
                if (mode != LibraryMode.Reconnect && DocumentPaths.RootMove(f, project, asset, Map) is { } state)
                    return Row(state, state == Outcome.Preserved ? "Still works" : "Check the project folder");
                if (Paths.Comparer.Equals(Paths.Resolve(project, f.Link), asset))
                    return Row(Outcome.Preserved, "Still works");
                var value = Paths.Suggest(project, asset, f.Link);
                if (value?.StartsWith('#') == true && f.Format == "M3U playlist") value = "./" + value;
                bool driveChange = f.Link.Style == LinkStyle.Relative && value != null && Path.IsPathRooted(value);
                if (value == null || value.Any(char.IsControl) ||
                    driveChange && f.Format is not ("REAPER" or "M3U playlist") ||
                    !Paths.Comparer.Equals(Paths.Resolve(project, f.Link with { Value = value }), asset))
                    return Row(Outcome.Review, "Cannot preserve this kind of link");
                if (mode != LibraryMode.Reconnect) return Row(Outcome.Update, "Update link", value);
                if (!File.Exists(asset)) return Row(Outcome.Missing, "Missing at new location");
                try
                {
                    var hash = Digest(asset);
                    if (!f.Exists)
                    {
                        if (!Missing(f.Asset)) return Row(Outcome.Review, "Cannot check old file");
                        absent.Add(f.Asset);
                        return Row(Outcome.Update, "Same folder path only", value, true);
                    }
                    return Digest(f.Asset) == hash ? Row(Outcome.Update, "Identical contents", value)
                        : Row(Outcome.Review, "Different contents");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return Row(Outcome.Review, "Cannot compare files");
                }
            }
            Links.Add(Classify());
        }
        Plan = new(scan, Destination, Links.Select(l => l.Change).ToList());
        var signature = new List<string> { mode.ToString(), Projects, Destination };
        signature.AddRange(Sources);
        foreach (var m in Moves) signature.AddRange([m.From, m.To, m.Fingerprint]);
        foreach (var file in Files) signature.AddRange([file.Source, file.Destination, file.Digest ?? "folder"]);
        foreach (var l in Links)
        {
            var c = l.Change;
            var f = c.Original;
            signature.AddRange([f.Project, scan.ProjectHashes.GetValueOrDefault(f.Project, ""), f.Link.Field, f.Link.FormatKey ?? "",
                f.Link.Value, f.Asset, c.ProjectAfter, c.AssetAfter, c.ProposedValue, l.Reason]);
        }
        foreach (var pair in proofs.OrderBy(p => p.Key, Paths.Comparer)) signature.AddRange([pair.Key, pair.Value]);
        foreach (var issue in Issues) signature.AddRange([issue.Path, issue.Reason]);
        Confirmation = Hash(JsonSerializer.SerializeToUtf8Bytes(signature.ToArray(), RelinkJson.Default.StringArray))[..16];
    }

    static bool Missing(string path)
    {
        if (Paths.Foreign(path) != null) return true;
        try { File.GetAttributes(path); return false; }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException)
        { return true; }
        catch (IOException) when (OperatingSystem.IsWindows() && !Directory.Exists(Path.GetPathRoot(path)))
        { return true; }
    }

    internal void VerifyLinks(string history, CancellationToken token)
    {
        var checkedPaths = new HashSet<string>(Paths.Comparer);
        foreach (var c in Plan.Changes.Where(c => c.Status == Outcome.Update))
        {
            token.ThrowIfCancellationRequested();
            if (Paths.Inside(c.AssetAfter, history) || !Path.Exists(c.AssetAfter))
                throw new IOException($"File unavailable. {c.AssetAfter}");
            if (Mode != LibraryMode.Reconnect) continue;
            foreach (var path in new[] { c.Original.Asset, c.AssetAfter })
            {
                if (!checkedPaths.Add(path)) continue;
                if (absent.Contains(path) ? !Missing(path) : ProjectHealth.Digest(path, token) != proofs[path])
                    throw new IOException($"File changed. {path}");
            }
        }
    }

    void Inventory(string source, string target, CancellationToken token)
    {
        Stack<(string From, string To)> pending = new();
        pending.Push((source, target));
        while (pending.TryPop(out var item))
        {
            token.ThrowIfCancellationRequested();
            CheckPath(item.From);
            if (Directory.Exists(item.From))
            {
                Files.Add(new(item.From, item.To, 0, null));
                foreach (var child in Directory.EnumerateFileSystemEntries(item.From).Order(StringComparer.Ordinal))
                    pending.Push((child, Path.Combine(item.To, Path.GetFileName(child))));
            }
            else Files.Add(new(item.From, item.To, new FileInfo(item.From).Length, ProjectHealth.Digest(item.From, token)));
        }
    }

    public string Report()
    {
        var text = new StringBuilder().AppendLine($"Relink library preview   {Mode}").AppendLine($"Projects   {Projects}");
        foreach (var path in Sources) text.AppendLine($"From   {path}");
        text.AppendLine($"To   {Destination}");
        if (Mode == LibraryMode.Copy)
            text.AppendLine($"Source bytes   {Bytes:N0}   Available bytes   {AvailableBytes:N0}   Originals stay in place.");
        text.AppendLine($"{Updates} links to update in {AffectedProjects} projects. {ByLocation} matched by path only. {Manual} skipped.");
        foreach (var issue in Issues) text.AppendLine($"Incomplete check   {issue.Path}   {issue.Reason}");
        foreach (var row in Links)
        {
            var c = row.Change;
            text.AppendLine($"{c.Status}   {row.Reason}   {c.Original.Project}")
                .AppendLine($"    {c.Original.Asset}  →  {c.AssetAfter}");
        }
        foreach (var move in Moves) text.AppendLine($"Move   {move.From}  →  {move.To}");
        foreach (var file in Files) text.AppendLine($"Copy   {file.Source}  →  {file.Destination}");
        return text.ToString();
    }

    public void Save(string path)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var output = new StreamWriter(file);
        output.Write(Report());
    }
}
