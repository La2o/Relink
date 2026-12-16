using System.Security.Cryptography;
using System.Text.Json;
using static Relink.Core.MigrationFiles;

namespace Relink.Core;

public record PackageFile(string Source, string RelativePath, long Bytes, DateTime ModifiedUtc, string? ProjectHash);
public record CopyProgress(string File, int Number, int Count, bool Verifying, double Fraction = 0);

public sealed class ProjectPackage
{
    public string Project { get; }
    public string Destination { get; }
    public PackageFile[] Files { get; }
    public long SourceBytes => Files.Sum(f => f.Bytes);
    public int UpdatedLinks => edits.Values.Sum(v => v.Count);
    public string Confirmation { get; }
    public bool Verified { get; private set; }
    readonly Dictionary<string, List<Change>> edits;

    ProjectPackage(string project, string destination, PackageFile[] files, Dictionary<string, List<Change>> edits)
    {
        Project = project;
        Destination = destination;
        Files = files;
        this.edits = edits;
        var manifest = JsonSerializer.SerializeToUtf8Bytes(files, RelinkJson.Default.PackageFileArray);
        Confirmation = Hash(JsonSerializer.SerializeToUtf8Bytes(
            new[] { project, destination, Hash(manifest) }, RelinkJson.Default.StringArray))[..16];
    }

    public static ProjectPackage Preview(string project, string destination, CancellationToken token = default)
    {
        project = Paths.Full(project);
        destination = Paths.Full(destination);
        var name = Path.GetFileName(destination);
        if (name.Length == 0 || name.EndsWith('.') || name != name.Trim() ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Choose a new folder name.");
        RequireVacant(destination);

        var paths = new Dictionary<string, string>(Paths.Comparer);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        var files = new List<PackageFile>();
        var edits = new Dictionary<string, List<Change>>(Paths.Comparer);

        // Assign a single destination to each source, including shared files and cycles.
        string Assign(string path)
        {
            if (paths.TryGetValue(path, out var existing)) return existing;
            if (!File.Exists(path)) throw new IOException($"Missing or unavailable file. Check this link before copying. {path}");
            CheckPath(path);
            var leaf = Path.GetFileName(path);
            var relative = leaf;
            if (paths.Count > 0)
            {
                for (int i = 2; !names.Add(leaf); i++)
                    leaf = $"{Path.GetFileNameWithoutExtension(path)} ({i}){Path.GetExtension(path)}";
                relative = Path.Combine("Media", leaf);
            }
            paths.Add(path, relative);
            queue.Enqueue(path);
            return relative;
        }

        Assign(project);
        while (queue.TryDequeue(out var path))
        {
            token.ThrowIfCancellationRequested();
            var info = new FileInfo(path);
            var reader = Scanner.Builtins.FirstOrDefault(r => r.Extensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase));
            if (reader is Blender || (reader == null && path == project))
                throw new InvalidDataException($"Choose a project Relink can repair. Unsupported project: {path}");
            string? hash = null;
            if (reader != null)
            {
                if (info.Length > 64L * 1024 * 1024) throw new IOException($"Project exceeds the 64 MiB repair limit. {path}");
                using var source = File.OpenRead(path);
                hash = Convert.ToHexString(SHA256.HashData(source));
                source.Position = 0;
                using var input = Scanner.Open(source, reader, token);
                var copiedProject = Path.Combine(destination, paths[path]);
                foreach (var link in reader.Read(input).Distinct())
                {
                    token.ThrowIfCancellationRequested();
                    var asset = Paths.Resolve(path, link);
                    if (asset == null) continue; // Remote URLs and unsupported references are left alone.
                    var copiedAsset = Path.Combine(destination, Assign(asset));
                    if (Paths.Comparer.Equals(Paths.Resolve(copiedProject, link), copiedAsset)) continue;
                    var value = Paths.Suggest(copiedProject, copiedAsset, link);
                    if (link.Uncertain || value == null ||
                        !Paths.Comparer.Equals(Paths.Resolve(copiedProject, link with { Value = value }), copiedAsset))
                        throw new InvalidDataException($"Cannot safely reconnect {asset} in {path}.");
                    if (!edits.TryGetValue(path, out var list)) edits[path] = list = [];
                    list.Add(new(new(path, reader.Format, link, asset, true), copiedProject, copiedAsset, value, Outcome.Update));
                }
            }
            files.Add(new(path, paths[path], info.Length, info.LastWriteTimeUtc, hash));
        }
        if (files.Count < 2) throw new InvalidDataException("No supported local files to collect. Check the project in its editing app.");
        return new(project, destination, files.ToArray(), edits);
    }

    public ProjectPackage Copy(CancellationToken token = default, IProgress<CopyProgress>? progress = null)
    {
        var fresh = Preview(Project, Destination, token);
        if (fresh.Confirmation != Confirmation)
            throw new IOException("A project or media file changed. Preview the copy again.");
        fresh.Write(token, progress);
        fresh.Verified = true;
        return fresh;
    }

    static void CheckSource(PackageFile item)
    {
        CheckPath(item.Source);
        var info = new FileInfo(item.Source);
        if (item.Bytes != info.Length || item.ModifiedUtc != info.LastWriteTimeUtc)
            throw new IOException($"File changed during copy. {item.Source}");
    }

    static string Transfer(Stream input, Stream? output, byte[] buffer, CancellationToken token,
        IProgress<CopyProgress>? progress, CopyProgress step)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var length = input.Length;
        long done = 0;
        long lastReport = Environment.TickCount64;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = input.Read(buffer);
            if (count == 0) break;
            done += count;
            if (done > length) throw new IOException($"File grew during transfer. {step.File}");
            if (Environment.TickCount64 - lastReport >= 150)
            {
                lastReport = Environment.TickCount64;
                progress?.Report(step with { Fraction = (double)done / length });
            }
            hash.AppendData(buffer, 0, count);
            output?.Write(buffer, 0, count);
        }
        if (done != length) throw new IOException($"Incomplete file. {step.File}");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    void Write(CancellationToken token, IProgress<CopyProgress>? progress)
    {
        // Stage beside the final folder, so publication is a single rename on the destination volume.
        var parent = Path.GetDirectoryName(Destination)!;
        var stage = Path.Combine(parent, ".relink-" + Guid.NewGuid().ToString("N"));
        var media = Path.Combine(stage, "Media");
        var written = new List<(string Path, string Hash)>();
        var buffer = new byte[1024 * 1024];
        RequireVacant(stage);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(stage);
        else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            Directory.CreateDirectory(media);
            for (int i = 0; i < Files.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var item = Files[i];
                var step = new CopyProgress(item.RelativePath, i + 1, Files.Length, false);
                progress?.Report(step);
                CheckSource(item);
                var target = Path.Combine(stage, item.RelativePath);
                RequireVacant(target);
                using var input = File.OpenRead(item.Source);
                if (input.Length != item.Bytes) throw new IOException($"File changed. {item.Source}");
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                written.Add((target, ""));
                string hash;
                if (edits.TryGetValue(item.Source, out var changes))
                {
                    var original = new byte[item.Bytes];
                    input.ReadExactly(original);
                    if (Hash(original) != item.ProjectHash) throw new IOException($"Project changed. {item.Source}");
                    var next = ProjectEditor.Rewrite(original, changes);
                    hash = Hash(next);
                    output.Write(next);
                }
                else
                {
                    hash = Transfer(input, output, buffer, token, progress, step);
                    if (item.ProjectHash != null && hash != item.ProjectHash)
                        throw new IOException($"Project changed. {item.Source}");
                }
                output.Flush(true);
                written[i] = (target, hash);
            }
            for (int i = 0; i < Files.Length; i++)
            {
                var item = Files[i];
                var step = new CopyProgress(item.RelativePath, i + 1, Files.Length, true);
                progress?.Report(step);
                var (path, hash) = written[i];
                CheckSource(item);
                CheckPath(path);
                using var copy = File.OpenRead(path);
                if (Transfer(copy, null, buffer, token, progress, step) != hash)
                    throw new IOException($"Copy verification failed. {item.RelativePath}");
            }
            token.ThrowIfCancellationRequested();
            RequireVacant(Destination);
            Directory.Move(stage, Destination);
        }
        catch
        {
            // Remove only files we created. Never recursively remove a destination supplied by the user.
            try
            {
                foreach (var file in written)
                {
                    if (!File.Exists(file.Path)) continue;
                    CheckPath(file.Path);
                    File.Delete(file.Path);
                }
                if (Directory.Exists(media)) Directory.Delete(media);
                Directory.Delete(stage);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Copy stopped. Check the unfinished folder at {stage}.", e);
            }
            throw;
        }
    }
}
