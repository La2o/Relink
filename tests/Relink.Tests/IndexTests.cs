using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Relink.Core;

internal static partial class Program
{
    static void TestIndex(string root)
    {
        var work = Directory.CreateDirectory(Path.Combine(root, "indexed")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(work, "Media")).FullName;
        var store = Path.Combine(root, "cache");
        var index = new ProjectIndex(store);
        var service = new Migrations(Path.Combine(root, "index-history"));
        string At(string name) => Path.Combine(work, name);
        var song = Path.Combine(media, "beat.wav");
        File.WriteAllText(song, "original audio");
        var rpp = At("Recording.RPP");
        var list = At("songs.m3u8");
        var text = """
            <REAPER_PROJECT 0.1 "7.0" 0
              <TRACK
                NAME "Media/beat.wav"
                <ITEM
                  <SOURCE WAVE
                    FILE "Media/beat.wav" 1
                  >
                  <SOURCE SECTION
                    <SOURCE WAVE
                      FILE Media/beat.wav
                    >
                  >
                  <SOURCE VIDEO
                    FILE 'Media/beat.wav'
                  >
                >
                <FXCHAIN
                  FILE "Media/no.wav"
                >
              >
            >
            """.ReplaceLineEndings("\r\n");
        File.WriteAllText(rpp, text, Encoding.UTF8);
        File.WriteAllText(list, "#EXTM3U\r\n#EXTINF:5,Media/beat.wav\r\n  Media/beat.wav\r\nhttps://example.org/other.mp3\r\nMedia/beat.wav", Encoding.UTF8);
        var original = new[] { rpp, list }.ToDictionary(p => p, File.ReadAllBytes);
        Scan Search(string target) => new Scanner().Inspect(target, [work], index: new ProjectIndex(store));
        var first = Search(media);
        Check(first.Issues.Count == 0 && first.Projects == 2 && first.Findings.Count == 2 && first.Reused == 0 && index.HasData,
            "index REAPER and playlist without metadata or remote links");
        var next = Search(song);
        Check(next.Reused == 2 && next.Findings.SequenceEqual(first.Findings) && next.ProjectHashes.Count == 2,
            "restart and reuse parsed projects for a different target");
        var moved = At("Music folder");
        var receipt = service.Apply(Planner.Preview(first, moved));
        var output = File.ReadAllText(rpp);
        Check(output.Contains("FILE \"Music folder/beat.wav\" 1\r\n") && output.Contains("FILE 'Music folder/beat.wav'") &&
            output.Split("\"Music folder/beat.wav\"").Length == 3 && output.Contains("NAME \"Media/beat.wav\"") &&
            output.Contains("FILE \"Media/no.wav\"") && File.ReadAllBytes(rpp) is [0xef, 0xbb, 0xbf, ..],
            "REAPER edit retains quoting, suffixes, section, BOM, names and plugin data");
        var playlist = File.ReadAllText(list);
        Check(playlist.Contains("#EXTINF:5,Media/beat.wav\r\n  Music folder/beat.wav\r\n") &&
            playlist.EndsWith("https://example.org/other.mp3\r\nMusic folder/beat.wav"), "playlist metadata and duplicates preserved");
        var after = Search(moved);
        Check(after.Reused == 0 && after.Findings.All(f => f.Exists) && after.Projects == 2, "repair invalidates old entries");
        service.Undo(receipt.Id);
        Check(original.All(p => p.Value.SequenceEqual(File.ReadAllBytes(p.Key))) && Search(media).Reused == 2,
            "undo restores exact bytes and original entries");
        var time = File.GetLastWriteTimeUtc(rpp);
        File.WriteAllText(rpp, text.Replace("beat", "bass"), Encoding.UTF8);
        File.SetLastWriteTimeUtc(rpp, time);
        var changed = Search(song);
        Check(changed.Reused == 1 && changed.Findings.Single().Format == "M3U playlist",
            "detect same-size changes with restored timestamps");
        Reject<IOException>(() => service.Apply(Planner.Preview(first, moved)), "fresh preflight rejects outdated indexed preview");
        File.WriteAllBytes(rpp, original[rpp]);
        Directory.Move(media, moved);
        var missing = Recovery.Find(work, moved, index: index);
        Check(missing.Scan.Reused == 2 && missing.Files.Count == 1 && missing.Files[0].Links.Count == 2,
            "indexed links recheck media availability");
        var fixedLinks = service.Repair(missing, missing.Singles());
        Check(fixedLinks.Updates == 2 && Recovery.Find(work, moved, index: index).Files.Count == 0,
            "REAPER and playlist missing file recovery");
        service.Undo(fixedLinks.Id);
        Directory.Move(moved, media);
        var relocated = Directory.CreateDirectory(At("Elsewhere")).FullName;
        var relocatedFile = Path.Combine(relocated, "moved.RPP");
        File.Move(rpp, relocatedFile);
        Check(Search(song).Findings.Count == 1 && Search(relocated).Findings.Count == 1,
            "re-resolve relative paths from current project location");
        File.Move(relocatedFile, rpp);
        var cache = Directory.GetFiles(store, "*.bin").Single();
        var bad = File.ReadAllBytes(cache);
        bad[^1] ^= 1;
        File.WriteAllBytes(cache, bad);
        Check(Search(song).Reused == 0 && Search(song).Reused == 2, "recover a damaged index");
        var oldIndex = File.ReadAllBytes(cache);
        Reject<OperationCanceledException>(() => new Scanner().Inspect(song, [work], new CancellationToken(true), index: index),
            "cancel indexed scan");
        Check(File.ReadAllBytes(cache).SequenceEqual(oldIndex), "cancel leaves index intact");
        index.SetEnabled(false);
        Check(!index.Enabled && !index.HasData && Search(media).Reused == 0 && !index.HasData, "disabling clears and prevents saved links");
        index.SetEnabled(true);
        File.WriteAllText(At("stream.m3u8"), "#EXTM3U\n#EXT-X-VERSION:3\nMedia/beat.wav\n");
        File.WriteAllText(At("cut.rpp"), text.TrimEnd('>'));
        File.WriteAllBytes(At("legacy.m3u"), [0xfe, 0xff, 0x41]);
        var partial = Search(media);
        Check(partial.Issues.Count == 3 && Search(media).Reused == 2, "HLS, malformed and non-UTF-8 projects are never indexed");
        index.Clear();
        Check(!index.HasData && service.History().Count() == 2, "clear saved links without clearing history");
    }

    static void BenchmarkIndex(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Projects")).FullName;
        var audio = Path.Combine(folder, "song.wav");
        File.WriteAllText(audio, "sample");
        var block = string.Concat(Enumerable.Repeat("<Marker Value=\"1\"/>", 20000));
        for (int i = 0; i < 120; i++)
        {
            using var file = File.Create(Path.Combine(folder, $"{i}.als"));
            using var zip = new GZipStream(file, CompressionLevel.Fastest);
            using var writer = new StreamWriter(zip);
            writer.Write($"<Ableton n=\"{i}\">{block}<FileRef><Path Value=\"song.wav\"/></FileRef></Ableton>");
        }
        var index = new ProjectIndex(Path.Combine(root, "index"));
        long Measure(ProjectIndex? store, int expected)
        {
            var timer = Stopwatch.StartNew();
            var scan = new Scanner().Inspect(audio, [folder], index: store);
            if (scan.Projects != 120 || scan.Issues.Count != 0 || scan.Reused != expected)
                throw new Exception("Incorrect benchmark results");
            return timer.ElapsedMilliseconds;
        }
        Measure(null, 0);
        Console.WriteLine($"First indexed scan: {Measure(index, 0)} ms");
        for (int i = 0; i < 5; i++)
            Console.WriteLine($"120 compressed synthetic sets: full {Measure(null, 0)} ms, repeat {Measure(index, 120)} ms");
    }
}
