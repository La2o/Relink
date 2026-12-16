using Relink.Core;
using System.Text.Json;

internal static partial class Program
{
    static void TestHealth(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Share")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(folder, "Media")).FullName;
        var original = Path.Combine(root, "Outside song.wav");
        var local = Path.Combine(media, Path.GetFileName(original));
        var playlist = Path.Combine(folder, "Trip.m3u8");
        var scene = Path.Combine(folder, "Show.json");
        var page = Path.Combine(folder, "index.html");
        var project = Path.Combine(folder, "Song.rpp");
        var service = new Migrations(Path.Combine(root, "Health history"));
        ProjectHealth Inspect() => ProjectHealth.Check(folder);
        Check(!Inspect().Ready, "no certainty without detected links");
        File.WriteAllText(original, "sound");
        File.Copy(original, local);
        var tracks = "#EXTM3U\r\n" + original + "\r\n" + original + "\r\n";
        File.WriteAllText(playlist, tracks);
        var json = """{"sources":[{"id":"media","settings":{"local_file":""" +
            JsonSerializer.Serialize(original, RelinkJson.Default.String) + "}}]}";
        File.WriteAllText(scene, json);
        File.WriteAllText(page, """<audio src="Media/Outside%20song.wav?v=1"></audio>""");
        File.WriteAllText(project, $"<REAPER_PROJECT\n<TRACK\n<ITEM\n<SOURCE WAVE\nFILE \"{local}\"\n>\n>\n>\n>");
        var report = Inspect();
        Check(!report.Ready && report.Links.Length == 4 && report.Fixes == 3 &&
            report.Links.Count(l => l.Status == LinkHealth.Outside) == 2 &&
            report.Links.Single(l => l.Status == LinkHealth.FixedLocation).PortableAfter,
            "old folder still online, embedded absolute paths and a working relative URL");
        Check(report.Links.Single(l => l.Original.Project == scene).PortableAfter == false, "OBS fixed location warning");
        Check(JsonSerializer.Serialize(report, RelinkJson.Default.ProjectHealth).Contains("FixedLocation"), "health JSON");
        var saved = Path.Combine(root, "Health.txt");
        report.Save(saved);
        Check(File.ReadAllText(saved).Contains(original) && File.ReadAllText(saved).Contains(local), "readable report lists both copies");
        Reject<IOException>(() => report.Save(saved), "never overwrite a report");
        var chosen = Enumerable.Range(0, report.Links.Length).ToHashSet();
        Reject<InvalidOperationException>(() => service.Repair(report, new HashSet<int>()), "no empty repair");
        File.WriteAllText(local, "other");
        Check(Inspect().Fixes == 1, "same length and name with different bytes ignored");
        Reject<IOException>(() => service.Repair(report, chosen), "replacement changed after preview");
        File.WriteAllText(original, "other");
        Reject<IOException>(() => service.Repair(report, chosen), "both copies changed identically after preview");
        File.WriteAllText(original, "sound");
        File.WriteAllText(local, "sound");
        var duplicate = Path.Combine(folder, "second.wav");
        File.Copy(local, duplicate);
        var ambiguous = Inspect();
        Check(ambiguous.Fixes == 1 && ambiguous.Duplicates.Single().Files.Length == 2, "report identical files without guessing");
        File.Delete(duplicate);
        File.AppendAllText(playlist, "#note\n");
        Reject<IOException>(() => service.Repair(report, chosen), "project edited after health check");
        File.WriteAllText(playlist, tracks);
        var receipt = service.Repair(report, chosen);
        var after = Inspect();
        Check(receipt.Updates == 3 && receipt.LinksOnly && !after.Ready && after.Fixes == 0 &&
            after.Links.Single(l => l.Status != LinkHealth.Inside).Status == LinkHealth.FixedLocation &&
            after.Scan.Outgoing.Count == 0, "all links now local, OBS still location dependent");
        Check(File.ReadAllText(playlist).StartsWith("#EXTM3U\r\n") && !File.ReadAllText(playlist).Contains(original)
            && File.ReadAllText(original) == "sound" && File.ReadAllText(local) == "sound", "repairs preserve metadata and media");
        var sent = Directory.CreateDirectory(Path.Combine(root, "Sent")).FullName;
        Directory.CreateDirectory(Path.Combine(sent, "Media"));
        foreach (var path in new[] { playlist, local, page, project })
            File.Copy(path, Path.Combine(sent, Path.GetRelativePath(folder, path)));
        Check(ProjectHealth.Check(sent).Ready, "real second copy works for REAPER, web and M3U");
        var changed = File.ReadAllText(scene);
        File.AppendAllText(scene, " ");
        Reject<IOException>(() => service.Undo(receipt.Id), "protect later edits during health undo");
        File.WriteAllText(scene, changed);
        service.Undo(receipt.Id);
        Check(File.ReadAllText(scene) == json && File.ReadAllText(playlist) == tracks &&
            Inspect().Confirmation == report.Confirmation, "byte-for-byte health undo");
        var one = service.Repair(report, new HashSet<int> { Array.FindIndex(report.Links, l => l.Original.Project == playlist) });
        Check(one.Updates == 1 && File.ReadAllText(scene) == json, "repair only the selected link");
        service.Undo(one.Id);
        var odd = Path.Combine(folder, "# one.wav");
        File.WriteAllText(odd, "different");
        File.WriteAllText(playlist, new Uri(odd).AbsoluteUri + "\n");
        var uri = Inspect();
        var uriReceipt = service.Repair(uri, new HashSet<int> { Array.FindIndex(uri.Links, l => l.Original.Project == playlist) });
        Check(Inspect().Links.Single(l => l.Original.Project == playlist).Status == LinkHealth.Inside &&
            File.ReadAllText(playlist).StartsWith("./#"), "file URI with a leading hash cannot become a playlist comment");
        service.Undo(uriReceipt.Id);
        File.WriteAllText(playlist, tracks);
        File.Delete(original);
        Check(Inspect().Links.Count(l => l.Status == LinkHealth.Missing && l.Proposed == null) == 2, "missing paths need separate review");
        File.WriteAllText(Path.Combine(sent, "bad.json"), "{");
        var partial = ProjectHealth.Check(sent);
        Check(!partial.Ready && partial.Issues.Count > 0, "incomplete check cannot claim all clear");
        Reject<OperationCanceledException>(() => ProjectHealth.Check(folder, new CancellationToken(true)), "cancel folder check");
    }
}
