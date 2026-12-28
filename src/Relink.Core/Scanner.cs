using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace Relink.Core;

public class Scanner(params IProjectReader[] readers)
{
    public static readonly IProjectReader[] Builtins =
        [new Premiere(), new Ableton(), new Blender(), new WebFiles(), new WebFiles(true), new Obs(),
         new Reaper(), new Playlist(), new Xspf(), new FlStudio(), new Audition(), new Mlt(true), new Mlt(false), new FinalCut(), new Sfz(),
         new Svg(), new Gltf(), new Wavefront(false), new Wavefront(true), new Dxf(),
         new Notes(), new Godot(), new Latex(), new AfterEffects(), new InDesign(), new Illustrator(), new Photoshop(),
         .. OfficeProject.Readers()];
    internal static IProjectReader[] Available() =>
        [.. Builtins, .. FormatStore.Current.List().Select(f => new FormatReader(f))];

    public bool TraceDependencies { get; init; }
    internal bool IncludeAll { get; init; }
    internal Action<FileInfo>? ObserveFile { get; init; }

    public Scan Inspect(string selected, IEnumerable<string> searchFolders, CancellationToken token = default,
        IProgress<int>? progress = null, ProjectIndex? index = null)
    {
        // Refresh packs and permissions between scans, keeping one snapshot during each scan.
        var formats = (readers.Length == 0 ? Available() : readers)
            .SelectMany(r => r.Extensions.Select(ext => (ext, r)))
            .ToDictionary(p => p.ext, p => p.r, StringComparer.OrdinalIgnoreCase);
        string target = Paths.Full(selected);
        var folder = Directory.Exists(target);
        if (!folder && !File.Exists(target)) throw new FileNotFoundException("Select an existing file or folder.", target);
        var roots = searchFolders.Select(Paths.Full).Distinct(Paths.Comparer).ToArray();
        if (roots.Length == 0) throw new ArgumentException("Choose at least one folder to scan.");
        var pending = new Stack<string>(roots.Reverse());
        var seen = new HashSet<string>(Paths.Comparer);
        var issues = new List<ScanIssue>();
        var found = new List<Finding>();
        var outgoing = new List<Finding>();
        var graph = TraceDependencies ? new DependencyGraph(target) : null;
        var shortNames = new ShortWikiLinks(target, folder, IncludeAll, graph);
        var hashes = new Dictionary<string, string>(Paths.Comparer);
        var elsewhere = new HashSet<string>(Paths.Comparer);
        var inspected = 0;
        int reused = 0;
        var cache = index is { Enabled: true } && readers.Length == 0 ? new ProjectIndex.Session(index) : null;
        while (pending.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(dir)) continue;
            try
            {
                if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))
                {
                    issues.Add(new(dir, "Skipped a linked folder."));
                    continue;
                }
                IEnumerable<FileSystemInfo> items = IncludeAll && File.Exists(dir)
                    ? [new FileInfo(dir)] : new DirectoryInfo(dir).EnumerateFileSystemInfos();
                foreach (var item in items)
                {
                    token.ThrowIfCancellationRequested();
                    if ((item.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    {
                        issues.Add(new(item.FullName, "Skipped a link or offline item."));
                        continue;
                    }
                    if (item is DirectoryInfo)
                    {
                        if (item.Name is not (".git" or "node_modules" or ".svn" or ".godot" or ".obsidian")) pending.Push(item.FullName);
                        continue;
                    }
                    if (IncludeAll && !seen.Add(item.FullName) && !Paths.Comparer.Equals(dir, item.FullName)) continue;
                    ObserveFile?.Invoke((FileInfo)item);
                    shortNames.Observe(item.FullName, graph != null && formats.ContainsKey(item.Extension));
                    if (!formats.TryGetValue(item.Extension, out var reader)) continue;
                    if (reader is OfficeProject && item.Name.StartsWith("~$", StringComparison.Ordinal)) continue;
                    inspected++;
                    if (inspected % 32 == 0) progress?.Report(inspected);
                    try
                    {
                        using var file = File.OpenRead(item.FullName);
                        if (reader is Wavefront model && model.IsObjectCode(file)) { inspected--; continue; }
                        string? key = null, digest = null;
                        Reference[]? cached = null;
                        if (cache != null && file.Length <= 64L * 1024 * 1024)
                        {
                            digest = Convert.ToHexString(SHA256.HashData(file));
                            file.Position = 0;
                            key = ProjectIndex.Session.Version + (reader switch
                            {
                                FormatReader pack => "pack:" + pack.Key,
                                Ableton => ".als-v2",
                                Reaper => ".rpp-v2",
                                _ => item.Extension.ToLowerInvariant()
                            }) + ":" + digest;
                            cached = cache.Lookup(key);
                            if (cached != null) reused++;
                        }
                        using var input = cached == null ? Open(file, reader, token) : null;
                        var affected = false;
                        var unique = new HashSet<Reference>();
                        ScanIssue AnotherComputer() => new(item.FullName, $"Check this path in {reader.Format}. It may belong to another computer.");
                        foreach (var link in cached ?? reader.Read(input!))
                        {
                            token.ThrowIfCancellationRequested();
                            if (!unique.Add(link)) continue;
                            if (shortNames.Defer(item.FullName, link)) continue;
                            var asset = Paths.Resolve(item.FullName, link);
                            if (asset is null)
                            {
                                if (issues.Count == 0 || issues[^1].Path != item.FullName)
                                {
                                    if (DocumentPaths.Handles(link)) issues.Add(new(item.FullName, DocumentPaths.Warning(link)));
                                    else if (reader is ReviewProject or OfficeProject)
                                        issues.Add(AnotherComputer());
                                }
                                continue;
                            }
                            bool foreign = Paths.Foreign(asset) != null;
                            if (foreign)
                            {
                                if (!link.Uncertain) elsewhere.Add(item.FullName);
                                if ((reader is ReviewProject || reader is OfficeProject && link.Uncertain) &&
                                    (issues.Count == 0 || issues[^1].Path != item.FullName)) issues.Add(AnotherComputer());
                            }
                            var incoming = !foreign && Paths.Inside(asset, target);
                            if (!IncludeAll && !incoming && !Paths.Inside(item.FullName, target))
                            {
                                if (graph != null && !foreign && formats.ContainsKey(Path.GetExtension(asset)))
                                    graph.Add(item.FullName, reader.Format, asset, link.Uncertain);
                                continue;
                            }
                            (incoming ? found : outgoing).Add(new(item.FullName, reader.Format, link, asset, !foreign && Path.Exists(asset)));
                            affected = true;
                        }
                        if (key != null && cached == null && unique.Count <= 20000)
                            cache!.Remember(key, unique.ToArray());
                        if (affected && reader is not (Blender or ReviewProject or FormatReader { Repair: false }) &&
                            (reader is not OfficeProject || unique.Any(link => !link.Uncertain)))
                        {
                            file.Position = 0;
                            hashes[item.FullName] = digest ?? Convert.ToHexString(SHA256.HashData(file));
                        }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                       or NotSupportedException or InvalidDataException or XmlException or JsonException
                       or RegexMatchTimeoutException or ZstdSharp.ZstdException or FormatException)
                    {
                        issues.Add(new(item.FullName, e.Message));
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                issues.Add(new(dir, e.Message));
            }
        }
        token.ThrowIfCancellationRequested();
        shortNames.Match(found, outgoing, issues, token);
        cache?.Save(token);
        return new(target, folder, roots, inspected,
            found.OrderBy(f => f.Format).ThenBy(f => f.Project).ThenBy(f => f.Asset).ToList(),
            outgoing.OrderBy(f => f.Project).ThenBy(f => f.Asset).ToList(), issues) { Reused = reused, ProjectHashes = hashes,
                OtherSystem = elsewhere.Except(found.Select(f => f.Project), Paths.Comparer).Count(),
                Trace = graph?.Build(found, issues, token) };
    }

    internal static Stream Open(FileStream file, IProjectReader reader, CancellationToken token)
    {
        Span<byte> header = stackalloc byte[4];
        var n = file.Read(header);
        file.Position = 0;
        // Read only metadata in large creative projects. Skipped image and video
        // blocks do not count towards the budget. Every actual read still does.
        if (reader is ReviewProject or OfficeProject) return new LimitedStream(file, 64L * 1024 * 1024, token, seekable: true);
        Stream data = file;
        if (reader is Premiere or Ableton or Blender)
        {
            if (n >= 2 && header[0] == 0x1f && header[1] == 0x8b)
                data = new GZipStream(file, CompressionMode.Decompress);
            else if (n == 4 && header.SequenceEqual(new byte[] { 0x28, 0xB5, 0x2F, 0xFD }))
                data = new ZstdSharp.DecompressionStream(file);
        }
        long limit = reader switch { Blender => 1024L, Premiere or Ableton => 256L,
            Reaper or MediaXml or Gltf or Wavefront or Dxf => 64L, _ => 16L };
        return new LimitedStream(data, limit * 1024 * 1024, token);
    }

    // Bound expanded data as well as plain input. Only raw metadata readers can seek.
    sealed class LimitedStream(Stream inner, long limit, CancellationToken token, bool seekable = false) : Stream
    {
        long total;
        public override int Read(byte[] buffer, int offset, int count)
        {
            token.ThrowIfCancellationRequested();
            var length = inner.Read(buffer, offset, count);
            total += length;
            if (total > limit) throw new InvalidDataException($"File exceeds the {limit >> 20} MiB scan limit.");
            return length;
        }
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        public override bool CanRead => true;
        public override bool CanSeek => seekable;
        public override bool CanWrite => false;
        public override long Length => seekable ? inner.Length : throw new NotSupportedException();
        public override long Position { get => seekable ? inner.Position : total; set => Seek(value, SeekOrigin.Begin); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) =>
            seekable ? inner.Seek(offset, origin) : throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
