using static Relink.Core.MigrationFiles;

namespace Relink.Core;

public sealed partial class Migrations
{
    public Receipt Relocate(LibraryPlan preview, bool trustPaths = false, bool allowReview = false,
        CancellationToken token = default, IProgress<string>? progress = null)
    {
        var mode = preview.Mode;
        foreach (var source in preview.Sources)
        {
            if (Paths.Inside(source, HistoryDirectory) || mode != LibraryMode.Reconnect &&
                (Paths.Inside(HistoryDirectory, source) || Paths.Inside(Paths.Full(AppContext.BaseDirectory), source)))
                throw new IOException("The selection includes Relink or its undo history.");
        }
        if (Paths.Inside(preview.Destination, HistoryDirectory))
            throw new IOException("Choose a destination outside Relink’s undo history.");
        using var writer = Lock();
        var fresh = new LibraryPlan(mode, preview.Projects, preview.Sources, preview.Destination, token);
        if (fresh.Confirmation != preview.Confirmation)
            throw new IOException("Files or projects changed since the preview. Check the library again.");
        if (!fresh.EnoughSpace) throw new IOException("There is not enough free space on the destination drive.");
        if (fresh.ByLocation > 0 && !trustPaths)
            throw new InvalidOperationException("Confirm the folder matches that could not be compared by content.");
        if ((fresh.Manual > 0 || fresh.Issues.Count > 0) && !allowReview)
            throw new InvalidOperationException("Review all skipped links and incomplete checks first.");
        if (mode == LibraryMode.Reconnect && fresh.Updates == 0)
            throw new InvalidOperationException("No supported links can be reconnected.");
        return Commit(fresh.Plan, mode != LibraryMode.Move, token, library: fresh, progress: progress);
    }

    static void CopyLibrary(LibraryPlan library, CancellationToken token, IProgress<string>? progress)
    {
        string root = library.Destination;
        RequireVacant(root);
        var stage = Path.Combine(Path.GetDirectoryName(root)!, ".relink-" + Guid.NewGuid().ToString("N"));
        RequireVacant(stage);
        MakePrivateDirectory(stage);
        var written = new List<(string Path, string? Hash)>();
        var edits = library.Plan.Changes.Where(c => c.Status == Outcome.Update)
            .ToLookup(c => c.Original.Project, Paths.Comparer);
        var buffer = new byte[1024 * 1024];
        try
        {
            foreach (var item in library.Files)
            {
                progress?.Report(item.Source);
                token.ThrowIfCancellationRequested();
                CheckPath(item.Source);
                string path = Path.Combine(stage, Path.GetRelativePath(root, item.Destination));
                RequireVacant(path);
                if (item.Digest == null)
                {
                    Directory.CreateDirectory(path);
                    written.Add((path, null));
                    continue;
                }
                using var input = File.OpenRead(item.Source);
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                string expected = item.Digest;
                written.Add((path, expected));
                if (edits.Contains(item.Source))
                {
                    if (input.Length > 64L * 1024 * 1024) throw new IOException($"Project too large. {item.Source}");
                    var bytes = new byte[input.Length];
                    input.ReadExactly(bytes);
                    if (Hash(bytes) != expected) throw new IOException($"Project changed. {item.Source}");
                    var next = ProjectEditor.Rewrite(bytes, edits[item.Source].ToList());
                    output.Write(next);
                    written[^1] = (path, Hash(next));
                }
                else
                {
                    int n;
                    long count = 0;
                    while ((n = input.Read(buffer)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if ((count += n) > item.Bytes) throw new IOException($"File changed. {item.Source}");
                        output.Write(buffer, 0, n);
                    }
                }
                output.Flush(true);
            }
            foreach (var (index, file) in written.Index())
            {
                token.ThrowIfCancellationRequested();
                var input = library.Files[index];
                CheckPath(input.Source);
                if (input.Digest != null && ProjectHealth.Digest(input.Source, token) != input.Digest)
                    throw new IOException($"Source changed during verification. {input.Source}");
                CheckPath(file.Path);
                if (file.Hash != null && ProjectHealth.Digest(file.Path, token) != file.Hash)
                    throw new IOException($"Verification failed. {file.Path}");
            }
            RequireVacant(root);
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, root);
        }
        catch (Exception failure)
        {
            try
            {
                for (int i = written.Count - 1; i >= 0; i--)
                {
                    var entry = written[i];
                    CheckPath(entry.Path);
                    if (entry.Hash == null) Directory.Delete(entry.Path);
                    else File.Delete(entry.Path);
                }
                Directory.Delete(stage);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { throw new IOException($"Check the unfinished copy at {stage}. {e.Message}", failure); }
            throw;
        }
    }

    // A crash may leave a mix of source and destination paths. Validate the entire
    // batch and every backup before reversing any edit or filesystem rename.
    Receipt RestoreBatch(Receipt receipt)
    {
        if (receipt.Library != LibraryMode.Move || receipt.LinksOnly || receipt.Batch is not { Length: > 0 } batch)
            throw new InvalidDataException("Invalid library history.");
        var moved = new List<MovePart>();
        foreach (var part in batch)
        {
            bool atSource = Path.Exists(part.From);
            if (atSource && receipt.State == MoveState.Applied)
                throw new IOException($"Original location occupied. {part.From}");
            if (!atSource) RequireVacant(part.From);
            var path = atSource ? part.From : part.To;
            if (Fingerprint(path, receipt.Projects, !atSource) != part.Fingerprint)
                throw new IOException($"Library changed since the move. {path}");
            if (!atSource) moved.Add(part);
        }
        string Backup(int i) => Path.Combine(Job(receipt.Id), $"{i}.original");
        var current = new List<string>();
        foreach (var (i, project) in receipt.Projects.Index())
        {
            bool atSource = project.BeforePath != project.AfterPath && !moved.Any(m => Paths.Inside(project.AfterPath, m.To));
            var path = atSource ? project.BeforePath : project.AfterPath;
            CheckPath(path);
            CheckPath(Backup(i));
            var hash = HashFile(path);
            if (HashFile(Backup(i)) != project.BeforeHash || hash != project.AfterHash &&
                (receipt.State == MoveState.Applied || hash != project.BeforeHash))
                throw new IOException($"Undo stopped because a project or backup changed. {path}");
            current.Add(path);
        }
        Record(receipt, MoveState.Restoring);
        for (int i = current.Count - 1; i >= 0; i--)
        {
            var project = receipt.Projects[i];
            if (HashFile(current[i]) != project.BeforeHash)
                Replace(current[i], project.AfterHash, Backup(i), project.BeforeHash);
        }
        foreach (var part in moved.AsEnumerable().Reverse()) Move(part.To, part.From, part.Folder);
        return Record(receipt, MoveState.Undone);
    }
}
