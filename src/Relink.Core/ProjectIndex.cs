using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

// The key includes the file format and a digest of the complete on-disk project.
// Store raw references only. Their resolved locations and existence change independently.
public sealed class ProjectIndex
{
    public static ProjectIndex Default => new(Paths.DataFolder);
    readonly string directory;
    readonly string path;
    readonly string off;
    public ProjectIndex(string directory)
    {
        this.directory = Paths.Full(directory);
        path = Path.Combine(this.directory, "links-v1.bin");
        off = Path.Combine(this.directory, "index.off");
    }

    public bool Enabled => !File.Exists(off);
    public bool HasData => File.Exists(path);
    public void Clear() { if (HasData) File.Delete(path); }
    public void SetEnabled(bool enabled)
    {
        if (enabled) { if (!Enabled) File.Delete(off); }
        else
        {
            EnsureDirectory();
            if (Enabled) MigrationFiles.WriteNew(off, []);
            Clear();
        }
    }

    void EnsureDirectory()
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
        else Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        MigrationFiles.CheckPath(directory);
    }

    internal sealed class Session
    {
        const int Limit = 16 * 1024 * 1024;
        // Change this when readers classify the same bytes differently.
        internal const string Version = "2:";
        readonly ProjectIndex owner;
        readonly Dictionary<string, Reference[]> previous = new();
        readonly Dictionary<string, Reference[]> used = new();
        int budget = Limit - 128;
        bool changed;

        public Session(ProjectIndex owner)
        {
            this.owner = owner;
            try
            {
                if (!owner.HasData) return;
                MigrationFiles.CheckPath(owner.path);
                using var input = File.OpenRead(owner.path);
                if (input.Length is <= 32 or > Limit) return;
                var data = new byte[input.Length];
                input.ReadExactly(data);
                var payload = data.AsSpan(32);
                if (!SHA256.HashData(payload).AsSpan().SequenceEqual(data.AsSpan(0, 32))) return;
                var entries = JsonSerializer.Deserialize(payload, IndexJson.Default.Entries);
                if (entries == null || entries.Any(p => p.Value == null ||
                    p.Value.Any(r => r?.Value == null || r.Field == null || !Enum.IsDefined(r.Style)))) return;
                previous = entries.Where(p => p.Key.StartsWith(Version, StringComparison.Ordinal)).ToDictionary();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                // A damaged or locked cache never prevents a live scan.
            }
        }

        public Reference[]? Lookup(string key)
        {
            if (used.TryGetValue(key, out var current)) return current;
            if (!previous.TryGetValue(key, out var existing)) return null;
            Remember(key, existing);
            return existing;
        }

        public void Remember(string key, Reference[] links)
        {
            // Conservative upper bound including JSON escapes. Oversized entries are never truncated.
            long size = 128 + links.Sum(r => 128L + 6L * (r.Value.Length + r.Field.Length + (r.FormatKey?.Length ?? 0) + (r.BaseDirectory?.Length ?? 0)));
            if (size > budget || !used.TryAdd(key, links)) return;
            budget -= (int)size;
            if (!previous.ContainsKey(key)) changed = true;
        }

        public void Save(CancellationToken token)
        {
            if (!changed || !owner.Enabled || token.IsCancellationRequested) return;
            foreach (var pair in previous)
            {
                if (budget < 128) break;
                Remember(pair.Key, pair.Value);
            }
            var temp = owner.path + "." + Guid.NewGuid().ToString("N");
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(used, IndexJson.Default.Entries);
                if (bytes.Length + 32 > Limit) return;
                owner.EnsureDirectory();
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(SHA256.HashData(bytes));
                    output.Write(bytes);
                }
                if (owner.Enabled && !token.IsCancellationRequested) File.Move(temp, owner.path, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}

[JsonSerializable(typeof(Dictionary<string, Reference[]>), TypeInfoPropertyName = "Entries")]
internal partial class IndexJson : JsonSerializerContext;
