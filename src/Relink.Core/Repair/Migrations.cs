using System.Text.Json;
using static Relink.Core.MigrationFiles;

namespace Relink.Core;

public enum MoveState { Prepared, Applied, Restoring, Undone, Aborted }
public record ProjectBackup(string BeforePath, string AfterPath, string BeforeHash, string AfterHash);
public record Receipt(string Id, DateTimeOffset Created, string Source, string Destination, bool Folder,
    int Updates, int Manual, List<ProjectBackup> Projects, string Fingerprint, MoveState State)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LinksOnly { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MovePart[]? Batch { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LibraryMode? Library { get; init; }
}

public sealed partial class Migrations(string? historyDirectory = null)
{
    public string HistoryDirectory { get; } = Paths.Full(historyDirectory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relink", "History"));

    string Job(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("Invalid history ID.");
        return Path.Combine(HistoryDirectory, id);
    }

    FileStream Lock()
    {
        MakePrivateDirectory(HistoryDirectory);
        CheckPath(HistoryDirectory);
        return new FileStream(Path.Combine(HistoryDirectory, "writer.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    static void MakePrivateDirectory(string dir)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(dir);
        else Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public IEnumerable<Receipt> History()
    {
        if (!Directory.Exists(HistoryDirectory)) return [];
        return Directory.GetDirectories(HistoryDirectory).Select(Path.GetFileName)
            .Where(id => Guid.TryParseExact(id, "N", out _) && File.Exists(Path.Combine(Job(id!), "receipt.json")))
            .Select(id => Read(id!)).Where(r => r.State != MoveState.Aborted &&
                !(r.Library == LibraryMode.Copy && r.Projects.Count == 0 && r.State is MoveState.Applied or MoveState.Undone))
            .OrderByDescending(r => r.Created).ToArray();
    }

    Receipt Read(string id)
    {
        var path = Path.Combine(Job(id), "receipt.json");
        CheckPath(path);
        var receipt = JsonSerializer.Deserialize(File.ReadAllBytes(path), RelinkJson.Default.Receipt);
        if (receipt == null || receipt.Id != id) throw new InvalidDataException("Invalid undo record.");
        return receipt;
    }

    Receipt Record(Receipt receipt, MoveState state)
    {
        receipt = receipt with { State = state };
        var path = Path.Combine(Job(receipt.Id), "receipt.json");
        var temp = path + "." + Guid.NewGuid().ToString("N");
        WriteNew(temp, JsonSerializer.SerializeToUtf8Bytes(receipt, RelinkJson.Default.Receipt));
        File.Move(temp, path, overwrite: true);
        return receipt;
    }

    public Receipt Apply(MigrationPlan preview, bool allowReview = false, CancellationToken token = default)
    {
        var scan = preview.Scan;
        var from = scan.Target;
        var dest = preview.Destination;
        if (Paths.Inside(HistoryDirectory, from) || Paths.Inside(HistoryDirectory, dest) ||
            Paths.Inside(from, HistoryDirectory) || Paths.Inside(dest, HistoryDirectory) ||
            Paths.Inside(Paths.Full(AppContext.BaseDirectory), from))
            throw new IOException("The move would affect Relink or its undo history.");
        if (!Paths.Comparer.Equals(Path.GetPathRoot(from), Path.GetPathRoot(dest)))
            throw new IOException("Choose a destination on the same drive.");
        CheckPath(from);
        RequireVacant(dest);
        using var writer = Lock();
        // Only a live scan is actionable. A saved JSON report is never trusted as write instructions.
        var fresh = new Scanner().Inspect(from, scan.Roots, token);
        var plan = Planner.Preview(fresh, dest);
        if (fresh.Folder != scan.Folder || !plan.Changes.SequenceEqual(preview.Changes) ||
            !fresh.Issues.SequenceEqual(scan.Issues) ||
            fresh.ProjectHashes.Any(p => scan.ProjectHashes.GetValueOrDefault(p.Key) != p.Value))
            throw new IOException("Dependencies changed since preview. Scan again before moving.");
        if (plan.Updates == 0) throw new InvalidOperationException("No supported paths need repair.");
        if (!allowReview && (plan.Manual > 0 || fresh.Issues.Count > 0))
            throw new InvalidOperationException("Some paths require manual review. Review them before proceeding.");

        return Commit(plan, false, token);
    }

    public Receipt Repair(Recovery preview, IReadOnlyDictionary<string, string> choices,
        CancellationToken token = default)
    {
        using var writer = Lock();
        var fresh = Recovery.Find(preview.Projects, preview.SearchFolder, token);
        if (fresh.Confirmation != preview.Confirmation)
            throw new IOException("Projects or matches changed. Search again before fixing links.");
        var plan = fresh.Preview(choices);
        if (plan.Updates == 0) throw new InvalidOperationException("Choose at least one supported link to fix.");
        foreach (var change in plan.Changes.Where(c => c.Status == Outcome.Update))
        {
            CheckPath(change.AssetAfter);
            if (Paths.Inside(change.AssetAfter, HistoryDirectory))
                throw new IOException("Choose a file outside the undo history.");
        }
        return Commit(plan, true, token);
    }

    public Receipt Repair(ProjectHealth preview, IReadOnlySet<int> selected, CancellationToken token = default)
    {
        using var writer = Lock();
        var fresh = ProjectHealth.Check(preview.Folder, token);
        if (fresh.Confirmation != preview.Confirmation)
            throw new IOException("The projects or their files changed. Check the folder again.");
        var plan = fresh.Preview(selected);
        if (plan.Updates == 0) throw new InvalidOperationException("Choose a suggested fix first.");
        return Commit(plan, true, token, fresh.Proofs);
    }

    public Receipt Share(SharedMediaPlan preview, CancellationToken token = default)
    {
        using var writer = Lock();
        var report = ProjectHealth.Check(preview.Folder, token);
        var fresh = new SharedMediaPlan(report, preview.Keep);
        if (preview.Confirmation != fresh.Confirmation)
            throw new IOException("The files or projects changed. Check the folder again.");
        if (fresh.Updates == 0) throw new InvalidOperationException("There are no supported links to reconnect.");
        return Commit(fresh.Plan, true, token, report.Proofs);
    }

    Receipt Commit(MigrationPlan plan, bool linksOnly, CancellationToken token,
        Dictionary<string, string>? proofs = null, LibraryPlan? library = null, IProgress<string>? progress = null)
    {
        string id = Guid.NewGuid().ToString("N");
        string dir = Job(id);
        MakePrivateDirectory(dir);
        try { return Execute(plan, id, dir, linksOnly, token, proofs, library, progress); }
        finally
        {
            // Undo only needs the originals. Never retain copies from failed preflights.
            try
            {
                foreach (var path in Directory.EnumerateFiles(dir, "*.updated")) File.Delete(path);
                if (!File.Exists(Path.Combine(dir, "receipt.json")))
                {
                    foreach (var path in Directory.EnumerateFiles(dir, "*.original")) File.Delete(path);
                    Directory.Delete(dir, recursive: false);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Failure to clean up staging data must not misreport an applied move.
            }
        }
    }

    Receipt Execute(MigrationPlan plan, string id, string dir, bool linksOnly, CancellationToken token,
        Dictionary<string, string>? proofs, LibraryPlan? library, IProgress<string>? progress)
    {
        var scan = plan.Scan;
        var from = scan.Target;
        var dest = plan.Destination;
        var projects = new List<ProjectBackup>();
        foreach (var group in plan.Changes.Where(c => c.Status == Outcome.Update)
                     .GroupBy(c => c.Original.Project, Paths.Comparer))
        {
            token.ThrowIfCancellationRequested();
            string path = group.Key;
            if (library?.Mode == LibraryMode.Copy && group.First().ProjectAfter != path) continue;
            CheckPath(path);
            if (Paths.Inside(path, HistoryDirectory) || scan.Issues.Any(i => Paths.Comparer.Equals(i.Path, path)))
                throw new IOException($"Cannot repair a partial scan or internal file. {path}");
            if (new FileInfo(path) is { IsReadOnly: true } or { Length: > 64 * 1024 * 1024 })
                throw new IOException($"Project is read-only or larger than 64 MiB. {path}");
            var bytes = File.ReadAllBytes(path);
            var hash = Hash(bytes);
            if (hash != scan.ProjectHashes.GetValueOrDefault(path))
                throw new IOException($"Project changed after scanning. {path}");
            var next = ProjectEditor.Rewrite(bytes, group.ToList());
            var index = projects.Count;
            WriteNew(Path.Combine(dir, $"{index}.original"), bytes);
            WriteNew(Path.Combine(dir, $"{index}.updated"), next);
            projects.Add(new(path, group.First().ProjectAfter, hash, Hash(next)));
        }

        var tree = linksOnly || library != null ? "" : Fingerprint(from, projects, false, token);
        for (int i = 0; i < projects.Count; i++)
        {
            var p = projects[i];
            if (HashFile(Path.Combine(dir, $"{i}.original")) != p.BeforeHash)
                throw new IOException($"Backup verification failed. {p.BeforePath}");
            if (HashFile(p.BeforePath) != p.BeforeHash) throw new IOException($"Project changed. {p.BeforePath}");
        }
        token.ThrowIfCancellationRequested();
        var receipt = new Receipt(id, DateTimeOffset.UtcNow, from, dest, scan.Folder,
            plan.Updates, plan.Manual, projects, tree, MoveState.Prepared)
        {
            LinksOnly = linksOnly, Library = library?.Mode,
            Batch = library?.Mode == LibraryMode.Move ? library.Moves.ToArray() : null
        };
        Record(receipt, MoveState.Prepared);
        try { if (!linksOnly && library == null) Move(from, dest, scan.Folder); }
        catch { Record(receipt, MoveState.Aborted); throw; }

        try
        {
            if (library != null)
            {
                if (library.Mode == LibraryMode.Copy) CopyLibrary(library, token, progress);
                foreach (var part in library.Moves)
                {
                    progress?.Report(part.From);
                    token.ThrowIfCancellationRequested();
                    Move(part.From, part.To, part.Folder);
                }
                foreach (var part in library.Moves)
                    if (Fingerprint(part.To, [], true, token) != part.Fingerprint)
                        throw new IOException($"Moved files changed. {part.To}");
                library.VerifyLinks(HistoryDirectory, token);
            }
            var verified = new HashSet<string>(Paths.Comparer);
            foreach (var c in plan.Changes.Where(c => library == null && c.Status == Outcome.Update))
            {
                if (linksOnly)
                {
                    CheckPath(c.AssetAfter);
                    if (proofs != null)
                    {
                        foreach (var path in new[] { c.Original.Asset, c.AssetAfter })
                        {
                            if (!verified.Add(path)) continue;
                            if (Paths.Inside(path, HistoryDirectory) || !proofs.TryGetValue(path, out var expected)
                                || ProjectHealth.Digest(path, token) != expected)
                                throw new IOException($"Cannot verify the file. {path}");
                        }
                    }
                    else if (Path.Exists(c.Original.Asset) || !File.Exists(c.AssetAfter))
                        throw new IOException($"File locations changed. {c.Original.Asset}");
                }
                else if (!Path.Exists(c.AssetAfter)) throw new IOException($"Asset missing after move. {c.AssetAfter}");
            }
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < projects.Count; i++)
            {
                var p = projects[i];
                Replace(p.AfterPath, p.BeforeHash, Path.Combine(dir, $"{i}.updated"), p.AfterHash);
            }
            return Record(receipt, MoveState.Applied);
        }
        catch (Exception failure)
        {
            try { Restore(receipt); }
            catch (Exception recovery)
            {
                throw new IOException($"Repair interrupted. Open History and recover {id}. {failure.Message} {recovery.Message}", failure);
            }
            if (library?.Mode == LibraryMode.Copy && Directory.Exists(dest))
                throw new IOException($"Project edits rolled back. Check the retained copy at {dest}. {failure.Message}", failure);
            if (failure is OperationCanceledException) throw;
            throw new IOException((linksOnly ? "Repair" : "Move") + $" rolled back. {failure.Message}", failure);
        }
    }

    public Receipt Undo(string id)
    {
        using var writer = Lock();
        var receipt = Read(id);
        if (receipt.State is not (MoveState.Applied or MoveState.Prepared or MoveState.Restoring))
            throw new InvalidOperationException("This change is no longer pending.");
        return Restore(receipt);
    }

    Receipt Restore(Receipt r)
    {
        if (r.Batch != null) return RestoreBatch(r);
        var dir = Job(r.Id);
        // A crash may have occurred before the rename, or just after reversing it.
        bool returned = false;
        if (r.LinksOnly)
        {
            if (r.Fingerprint != "" || r.Projects.Any(p => p.BeforePath != p.AfterPath))
                throw new InvalidDataException("Invalid link repair record.");
        }
        else
        {
            returned = r.State != MoveState.Applied && !Path.Exists(r.Destination) && Path.Exists(r.Source);
            string root = returned ? r.Source : r.Destination;
            RequireVacant(returned ? r.Destination : r.Source);
            if (Fingerprint(root, r.Projects, !returned) != r.Fingerprint)
                throw new IOException("Moved contents changed. Undo would move new or edited files.");
        }
        for (int i = 0; i < r.Projects.Count; i++)
        {
            var p = r.Projects[i];
            var path = returned ? p.BeforePath : p.AfterPath;
            var backup = Path.Combine(dir, $"{i}.original");
            CheckPath(backup);
            CheckPath(path);
            if (HashFile(backup) != p.BeforeHash) throw new IOException($"Backup is damaged. {backup}");
            var hash = HashFile(path);
            if (returned ? hash != p.BeforeHash :
                hash != p.AfterHash && (r.State == MoveState.Applied || hash != p.BeforeHash))
                throw new IOException($"Undo stopped because this project changed. {path}");
        }
        if (!returned)
        {
            Record(r, MoveState.Restoring);
            for (int i = r.Projects.Count - 1; i >= 0; i--)
            {
                var p = r.Projects[i];
                if (HashFile(p.AfterPath) != p.BeforeHash)
                    Replace(p.AfterPath, p.AfterHash, Path.Combine(dir, $"{i}.original"), p.BeforeHash);
            }
            if (!r.LinksOnly) Move(r.Destination, r.Source, r.Folder);
        }
        return Record(r, MoveState.Undone);
    }
}
