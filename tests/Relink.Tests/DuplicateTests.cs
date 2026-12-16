using System.Text.Json;
using Relink.Core;

internal static partial class Program
{
    static void TestDuplicates(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Duplicate media")).FullName;
        var service = new Migrations(Path.Combine(root, "Duplicate history"));
        string At(string name) => Path.GetFullPath(name, folder);
        Directory.CreateDirectory(At("other"));
        string chosen = At("# Dawn.wav"), spare = At("other/copy.wav"), different = At("other/# Dawn.wav");
        File.WriteAllText(chosen, "audio");
        File.Copy(chosen, spare);
        File.WriteAllText(different, "other");
        File.Copy(chosen, At("copy.mp3"));
        foreach (var name in new[] { "0.wav", "1.wav" }) File.WriteAllText(At(name), "");
        foreach (var name in new[] { "a.txt", "b.txt" }) File.WriteAllText(At(name), "audio");
        var playlist = At("entry.m3u8");
        var page = At("site.html");
        File.WriteAllText(playlist, "./# Dawn.wav\r\nother/copy.wav\r\nother/copy.wav\r\nother/# Dawn.wav\r\ncopy.mp3\r\na.txt\r\nb.txt\r\n");
        File.WriteAllText(page, "<audio src='other/copy.wav?x=2#t'></audio>");
        File.WriteAllBytes(At("manual.blend"), "BLENDER-v403\0//other/copy.wav\0"u8.ToArray());
        var before = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        var health = ProjectHealth.Check(folder);
        var group = health.MediaGroups.Single();
        Check(group.Copies.Length == 2 && health.ExtraMediaBytes == 5 &&
            group.Copies.Single(c => c.Path == spare).Projects.Length == 3,
            "only nonempty matching media of the same type count toward extra bytes");
        Check(health.Report().Contains("Used by   " + page) && health.Report().Contains("Extra copies of matching media"),
            "health export shows project usage and extra file sizes");
        var plan = new SharedMediaPlan(health, chosen);
        Check(plan.Updates == 2 && plan.Manual == 1 && plan.Plan.EditableProjects == 2 &&
            JsonSerializer.Serialize(plan, RelinkJson.Default.SharedMediaPlan).Contains(plan.Confirmation),
            "share preview counts editable and manual projects separately");
        Check(new SharedMediaPlan(health, spare).Confirmation != plan.Confirmation, "confirmation binds chosen copy");
        Reject<IOException>(() => new SharedMediaPlan(health, different), "same name and length alone cannot match");
        Reject<IOException>(() => new SharedMediaPlan(health, At("copy.mp3")), "do not reconnect across file types");
        Reject<IOException>(() => new SharedMediaPlan(health, At("a.txt")), "no generic file sharing");
        Reject<OperationCanceledException>(() => service.Share(plan, new CancellationToken(true)), "cancel duplicate repair");
        File.WriteAllText(spare, "other");
        Reject<IOException>(() => service.Share(plan), "changed duplicate invalidates the preview");
        File.WriteAllText(spare, "audio");
        File.AppendAllText(page, " ");
        Reject<IOException>(() => service.Share(plan), "edited project invalidates sharing preview");
        File.WriteAllBytes(page, before[page]);
        File.Copy(spare, At("another.wav"));
        Reject<IOException>(() => service.Share(plan), "new identical media requires a fresh sharing preview");
        File.Delete(At("another.wav"));
        var receipt = service.Share(plan);
        Check(receipt.LinksOnly && receipt.Manual == 1 && receipt.Updates == 2 &&
            File.ReadAllText(page).Contains("%23%20Dawn.wav?x=2#t") &&
            File.ReadAllLines(playlist).Take(3).All(l => l == "./# Dawn.wav"),
            "reconnect multiple projects without losing duplicate playlist entries or URL suffixes");
        Check(before.Where(e => e.Key != page && e.Key != playlist).All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)),
            "all original media and Blender files stay intact");
        Reject<IOException>(() => service.Share(plan), "old confirmation cannot repeat a repair");
        var edited = File.ReadAllBytes(page);
        File.AppendAllText(page, "mine");
        Reject<IOException>(() => service.Undo(receipt.Id), "undo protects later edits");
        File.WriteAllBytes(page, edited);
        service.Undo(receipt.Id);
        Check(before.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)), "undo restores every project byte");
        var target = Path.Combine(root, "Small package");
        var normal = ProjectPackage.Preview(playlist, target);
        var small = ProjectPackage.Preview(playlist, target, compact: true);
        Check(!normal.Compact && normal.Shared.Length == 0 && small.Compact && small.Shared.Single().Source == spare &&
            small.SavedMediaBytes == 5 && small.SourceBytes == normal.SourceBytes - 5 && small.Files.Length == 6 &&
            small.Confirmation != normal.Confirmation, "smaller copy is opt-in and includes distinct files with matching names");
        var timestamp = File.GetLastWriteTimeUtc(spare);
        File.WriteAllText(spare, "false");
        File.SetLastWriteTimeUtc(spare, timestamp);
        Reject<IOException>(() => small.Copy(), "same-size change to omitted media invalidates confirmation");
        File.WriteAllBytes(spare, before[spare]);
        Reject<IOException>(() => small.Copy(progress: new CopyObserver(p =>
        {
            if (p.Verifying && p.Number == p.Count) File.WriteAllText(spare, "other");
        })), "late change to omitted media stops publication");
        Check(!Directory.Exists(target), "no partial destination on duplicate verification failure");
        File.WriteAllBytes(spare, before[spare]);
        var result = small.Copy();
        var entries = File.ReadAllLines(Path.Combine(target, "entry.m3u8"));
        Check(result.Verified && entries.Length == 7 && entries.Take(3).Distinct().Count() == 1 &&
            entries[3] != entries[0] && ProjectHealth.Check(target).Ready && Directory.GetFiles(Path.Combine(target, "Media")).Length == 5,
            "verified compact copy keeps all entries, distinct media, text files and other extensions");
        Check(before.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)), "compact copy preserves sources");

        var html = At("main.html");
        File.WriteAllText(html, "<a href='site.html'>other</a><audio src='%23%20Dawn.wav'></audio>");
        var nested = ProjectPackage.Preview(html, Path.Combine(root, "Nested"), compact: true).Copy();
        Check(nested.Shared.Length == 1 && ProjectHealth.Check(nested.Destination).Ready &&
            File.ReadAllText(Path.Combine(nested.Destination, "Media", "site.html")).Contains("?x=2#t"),
            "compact copying follows nested projects with URL suffixes");
    }
}
