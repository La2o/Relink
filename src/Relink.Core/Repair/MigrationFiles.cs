using System.Security.Cryptography;
using System.Text;

namespace Relink.Core;

internal static class MigrationFiles
{
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public static string HashFile(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    public static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Paths.Full(path) != path || path.StartsWith(@"\\"))
            throw new IOException($"A fully qualified local path is required. {path}");
        for (string? part = path; part != null; part = Path.GetDirectoryName(part))
        {
            if ((File.GetAttributes(part) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException($"Cannot move or edit linked or offline items. {part}");
        }
    }

    public static void RequireVacant(string path)
    {
        CheckPath(Path.GetDirectoryName(path) ?? throw new IOException("Cannot move a drive root."));
        if (Path.Exists(path) || new FileInfo(path).LinkTarget != null)
            throw new IOException($"The path is occupied. {path}");
    }

    public static void Move(string from, string to, bool folder)
    {
        CheckPath(from);
        RequireVacant(to);
        if (!OperatingSystem.IsWindows())
        {
            var mounts = DriveInfo.GetDrives().Select(d => d.Name).OrderByDescending(x => x.Length).ToList();
            string? Volume(string path) => mounts.FirstOrDefault(m => Paths.Inside(path, m));
            if (Volume(from) != Volume(to)) throw new IOException("Use a destination on the same filesystem.");
        }
        if (folder) Directory.Move(from, to);
        else File.Move(from, to, overwrite: false);
    }

    // Include directory names and empty folders. Project bytes may be in either
    // known state during recovery, so substitute their verified original hashes.
    public static string Fingerprint(string root, IEnumerable<ProjectBackup> edits, bool moved,
        CancellationToken token = default)
    {
        var known = edits.ToDictionary(e => moved ? e.AfterPath : e.BeforePath, Paths.Comparer);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Stack<string> pending = new();
        CheckPath(root);
        pending.Push(root);
        while (pending.TryPop(out var path))
        {
            token.ThrowIfCancellationRequested();
            var flags = File.GetAttributes(path);
            if ((flags & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException($"Cannot verify linked or offline item. {path}");
            var relative = Path.GetRelativePath(root, path);
            string hash;
            if (flags.HasFlag(FileAttributes.Directory))
            {
                hash = "directory";
                foreach (var item in Directory.EnumerateFileSystemEntries(path).Order(StringComparer.Ordinal))
                    pending.Push(item);
            }
            else
            {
                hash = token.CanBeCanceled ? ProjectHealth.Digest(path, token) : HashFile(path);
                if (known.TryGetValue(path, out var edit))
                {
                    if (hash != edit.BeforeHash && hash != edit.AfterHash)
                        throw new IOException($"Project changed. {path}");
                    hash = edit.BeforeHash;
                }
            }
            digest.AppendData(Encoding.UTF8.GetBytes($"{relative}\0{hash}\0"));
        }
        return Convert.ToHexString(digest.GetHashAndReset());
    }

    public static void WriteNew(string file, byte[] bytes)
    {
        using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }

    // Atomically swap one file at a time. Keep the displaced bytes until the
    // hash is checked as well, in case another editor won the last write race.
    public static void Replace(string path, string expected, string source, string result)
    {
        CheckPath(path);
        CheckPath(source);
        var temp = path + $".relink-{Guid.NewGuid():N}";
        var previous = temp + ".old";
        var bytes = File.ReadAllBytes(source);
        if (Hash(bytes) != result) throw new IOException($"Damaged repair data. {source}");
        WriteNew(temp, bytes);
        try
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            if (HashFile(path) != expected) throw new IOException($"Project changed. {path}");
            File.Replace(temp, path, previous);
            if (HashFile(previous) != expected || HashFile(path) != result)
            {
                if (HashFile(path) == result) File.Replace(previous, path, null);
                throw new IOException($"Concurrent edit detected. Check {path} and any adjacent .old file.");
            }
            File.Delete(previous);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
