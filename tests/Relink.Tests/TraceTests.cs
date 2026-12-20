using Relink.Core;
using System.Text.Json;

internal static partial class Program
{
    static void TestTrace(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "trace")).FullName;
        string Write(string name, string content)
        {
            var path = Path.GetFullPath(Path.Combine(folder, name));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }
        var image = Write("Media/سماء.png", "image");
        var css = Write("art.css", "body{background:url('Media/سماء.png')}");
        var page = Write("Gallery.html", "<link href='art.css'><a href='Brief.md'>Read</a>");
        var brief = Write("Brief.md", "[Look](Gallery.html) [Again](Gallery.html#top)");
        var cover = Write("Cover.md", "[Brief](Brief.md) [Look](Gallery.html)");
        var direct = Write("Photo.html", "<img src='Media/سماء.png'><a href='Brief.md'>Read</a>");
        Write("Elsewhere.html", "<a href='https://example.com/Gallery.html'>Remote</a>");
        Write("Other/Gallery.html", "<a href='Gallery.html'>Self</a>");
        Write("Other/Read.md", "[Wrong](Gallery.html)");
        var scanner = new Scanner { TraceDependencies = true };
        var index = new ProjectIndex(Path.Combine(root, "trace index"));
        Scan Inspect(string file) => scanner.Inspect(file, [folder, folder], index: index);
        var plain = new Scanner().Inspect(image, [folder]);
        var scan = Inspect(image);
        var trace = scan.Trace!;
        DependencyStep Step(string project) => trace.Routes.Single(s => s.Project == project);
        Check(plain.Trace == null && plain.Findings.SequenceEqual(scan.Findings) &&
            plain.Outgoing.SequenceEqual(scan.Outgoing) && scan.Issues.Count == 0, "tracing leaves direct results intact");
        Check(trace.Direct == 2 && trace.Indirect == 3 && trace.Routes.Length == 5,
            "one route per project despite cycles, repeated links and repeated roots");
        Check(trace.Chain(Step(brief)).SequenceEqual([brief, page, css, image]),
            "Markdown through HTML and CSS reaches image");
        Check(Step(cover).Via == page && Step(cover).Depth == 3 && Step(direct).Depth == 1,
            "shortest route wins and a direct project is never listed twice");
        Check(trace.Routes.All(s => !s.Review && !s.Project.Contains("Other") && !s.Project.EndsWith("Elsewhere.html")),
            "exclude remote and same-name unrelated files");
        var again = Inspect(image);
        Check(again.Reused == scan.Inspected && again.Trace!.Routes.SequenceEqual(trace.Routes), "derive all routes from cached links");
        var media = Path.GetDirectoryName(image)!;
        Check(Inspect(media).Trace!.Routes.SequenceEqual(trace.Routes), "folder routes end at individual assets");
        var isolated = scanner.Inspect(image, [Path.Combine(folder, "Other")]);
        Check(isolated.Trace is { Direct: 0, Indirect: 0 }, "trace does not leave search folders");
        var report = Path.Combine(folder, "Connections.txt");
        Reports.SaveTrace(report, scan);
        Check(File.ReadAllText(report).Contains(string.Join("  →  ", brief, page, css, image)), "trace report with full paths");
        Reject<IOException>(() => Reports.SaveTrace(report, scan), "connection reports never overwrite files");
        var restored = JsonSerializer.Deserialize(JsonSerializer.Serialize(scan, RelinkJson.Default.Scan), RelinkJson.Default.Scan)!;
        Check(restored.Trace!.Chain(Step(brief)).SequenceEqual([brief, page, css, image]), "trace JSON round trip");
        var plan = Planner.Preview(scan, Path.Combine(folder, "New image.png"));
        Check(plan.Changes.Count == 2 && plan.Updates == 2 && plan.Manual == 0, "indirect projects never become edits");
        var summary = Path.Combine(folder, "Move.txt");
        Reports.SaveSummary(summary, plan);
        Check(File.ReadAllText(summary).Contains(brief), "move summary includes indirect projects");
        var originals = new[] { css, page, brief, cover, direct }.ToDictionary(p => p, File.ReadAllBytes);
        var service = new Migrations(Path.Combine(root, "trace history"));
        var receipt = service.Apply(plan);
        Check(receipt.Projects.Count == 2 && new[] { page, brief, cover }.All(p => File.ReadAllBytes(p).SequenceEqual(originals[p])),
            "move leaves indirect projects byte-exact");
        Check(Inspect(plan.Destination).Trace!.Indirect == 3, "connections still resolve after repair");
        service.Undo(receipt.Id);
        Check(originals.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) && File.Exists(image), "undo traced move");
        File.WriteAllText(page, "<p>Removed link</p>");
        Check(Inspect(image).Trace!.Indirect == 0, "changed intermediate invalidates upstream routes");
        File.WriteAllText(page, "<link href='art.css'>");
        File.Delete(image);
        Check(Inspect(media).Trace!.Routes.All(s => s.Review), "missing links flag the entire chain");
        Write("Media/سماء.png", "image");
        var missingRoot = Path.Combine(folder, "Missing");
        var partial = scanner.Inspect(image, [folder, missingRoot]);
        Check(partial.Issues.Count == 1 && partial.Trace!.Indirect == 3, "partial scans keep warnings and valid routes");
        Directory.CreateDirectory(Path.Combine(folder, ".obsidian"));
        var candidate = Write("Candidate.md", "[[Brief]]");
        var parent = Write("Parent.md", "[Open](Candidate.md)");
        var wiki = Inspect(image).Trace!;
        Check(wiki.Routes.Single(s => s.Project == candidate).Review && wiki.Routes.Single(s => s.Project == parent).Review,
            "uncertain wiki links propagate through parent projects");
        var pack = new FormatPack(1, "trace", "Trace test", [".chain"], "json", ["file"]);
        FormatStore.Current.Install(pack);
        try
        {
            var custom = Write("Custom.chain", """{"file":"Gallery.html"}""");
            var parentFile = Write("Readme.md", "[Scene](Custom.chain)");
            var mixed = Inspect(image).Trace!;
            Check(mixed.Routes.Single(s => s.Project == custom).Review && mixed.Routes.Single(s => s.Project == parentFile).Review,
                "scan-only packs flag upstream links for review");
            FormatStore.Current.SetRepair(pack, true);
            Check(!Inspect(image).Trace!.Routes.Single(s => s.Project == parentFile).Review, "refresh traces on permission change");
        }
        finally { FormatStore.Current.Remove(pack); }
        Reject<OperationCanceledException>(() => scanner.Inspect(image, [folder], new CancellationToken(true)), "cancel tracing");
    }
}
