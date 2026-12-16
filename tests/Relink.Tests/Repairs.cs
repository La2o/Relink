using Relink.Core;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    static void TestMigration(string root, MigrationPlan initial)
    {
        var folder = initial.Scan.Target;
        var dest = initial.Destination;
        var history = Path.Combine(root, "history");
        var service = new Migrations(history);
        var scanner = new Scanner();
        string At(string name) => Path.Combine(root, name);
        MigrationPlan Plan() => Planner.Preview(scanner.Inspect(folder, [root]), dest);
        var originals = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, File.ReadAllBytes);
        Reject<InvalidOperationException>(() => service.Apply(initial), "manual paths need acknowledgement");
        File.AppendAllText(At("site.html"), "<!--later-->");
        Reject<IOException>(() => service.Apply(initial, true), "stale project blocked before move");
        File.WriteAllBytes(At("site.html"), originals[At("site.html")]);
        var receipt = service.Apply(initial, true);
        Check(receipt.State == MoveState.Applied && receipt.Updates == 7 && receipt.Projects.Count == 5 &&
            !Directory.Exists(folder) && Directory.Exists(dest), "move and repair a folder");
        var rescanned = scanner.Inspect(dest, [root]);
        Check(rescanned.Findings.Count == 8 && rescanned.Findings.All(f => f.Exists), "rescan all supported paths");
        Check(File.ReadAllText(At("site.html")).Split("New%20folder/Blue%20Note.wav?v=3#clip").Length == 3,
            "all duplicate URL occurrences updated");
        Check(File.ReadAllBytes(At("model.blend")).SequenceEqual(originals[At("model.blend")]), "no Blender writes");
        Check(File.ReadAllBytes(At("song.als")) is [0x1f, 0x8b, ..] &&
              File.ReadAllBytes(At("film.prproj")) is [0x1f, 0x8b, ..], "retain gzip containers");

        var after = File.ReadAllBytes(At("site.html"));
        File.AppendAllText(At("site.html"), "edits");
        Reject<IOException>(() => service.Undo(receipt.Id), "undo protects later edits");
        Check(File.ReadAllText(At("site.html")).EndsWith("edits") && Directory.Exists(dest), "no partial undo on conflict");
        File.WriteAllBytes(At("site.html"), after);
        File.WriteAllText(folder, "occupied");
        Reject<IOException>(() => service.Undo(receipt.Id), "undo refuses occupied source path");
        File.Delete(folder);
        var extra = Path.Combine(dest, "new.wav");
        File.WriteAllText(extra, "added");
        Reject<IOException>(() => service.Undo(receipt.Id), "detect extra moved contents");
        File.Delete(extra);
        var backup = Path.Combine(history, receipt.Id, "0.original");
        var backupBytes = File.ReadAllBytes(backup);
        File.AppendAllText(backup, "damaged");
        Reject<IOException>(() => service.Undo(receipt.Id), "damaged backup detected before edits");
        File.WriteAllBytes(backup, backupBytes);
        var restarted = new Migrations(history);
        Check(restarted.History().Single().Id == receipt.Id &&
            restarted.Undo(receipt.Id).State == MoveState.Undone, "undo across restarts");
        Check(originals.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)) &&
            !Path.Exists(dest), "restore exact original bytes and paths");
        Reject<InvalidOperationException>(() => restarted.Undo(receipt.Id), "repeated undo");
        Reject<ArgumentException>(() => restarted.Undo("../other"), "history ID validation");

        if (OperatingSystem.IsWindows())
        {
            // This project is processed last. A read-sharing lock permits the scan
            // but prevents the final atomic replacement after earlier edits.
            using var held = new FileStream(At("site.html"), FileMode.Open, FileAccess.Read, FileShare.Read);
            Reject<IOException>(() => service.Apply(Plan(), true), "mid-repair sharing violation");
            Check(originals.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)) &&
                !Path.Exists(dest) && service.History().First().State == MoveState.Undone,
                "automatic rollback of earlier projects and selection");
        }
        var interrupted = service.Apply(Plan(), true);
        string job = Path.Combine(history, interrupted.Id);
        File.WriteAllBytes(Path.Combine(job, "receipt.json"), JsonSerializer.SerializeToUtf8Bytes(
            interrupted with { State = MoveState.Restoring }, RelinkJson.Default.Receipt));
        File.Copy(Path.Combine(job, "0.original"), interrupted.Projects.First().AfterPath, overwrite: true);
        new Migrations(history).Undo(interrupted.Id);
        Check(originals.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)), "recover partially restored transaction after restart");

        File.WriteAllText(At("test.als"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <Ableton><FileRef><RelativePathType Value="3"/><RelativePath Value="Music/Blue Note.wav"/></FileRef>
            <Name Value="Music/Blue Note.wav"/></Ableton>
            """, Encoding.UTF8);
        File.WriteAllText(At("multi.json"), """
            { /* العربية */ "sources":[{"id":"slideshow", "settings":{
              "files":[{"value":"Music/Blue Note.wav"}], "label":"Music/Blue Note.wav", }}] }
            """);
        File.WriteAllText(At("nested.html"), """
            <div style="background:url('Music/Blue%20Note.wav')"></div>
            <style>audio {background:url('Music/Blue%20Note.wav')}</style>
            <script>let file = "Music/Blue%20Note.wav";</script>
            """);
        var file = Path.Combine(folder, "Blue Note.wav");
        var renamed = At("R&B + solo.wav");
        var single = Planner.Preview(scanner.Inspect(file, [root]), renamed);
        var done = service.Apply(single, true);
        Check(File.Exists(renamed) && !File.Exists(file) && done.Updates == 11, "rename a file and repair XML, web and OBS");
        Check(File.ReadAllText(At("test.als")).Contains("R&amp;B + solo.wav") &&
            File.ReadAllText(At("test.als")).Contains("<Name Value=\"Music/Blue Note.wav\"") &&
            File.ReadAllBytes(At("test.als")) is [0xef, 0xbb, 0xbf, ..], "XML escaping, BOM and unrelated attributes");
        Check(File.ReadAllText(At("multi.json")).Contains("/* العربية */") &&
              File.ReadAllText(At("multi.json")).Contains("\"label\":\"Music/Blue Note.wav\""), "preserve JSON comments and non-path fields");
        Check(File.ReadAllText(At("nested.html")).Contains("let file = \"Music/Blue%20Note.wav\"") &&
              File.ReadAllText(At("nested.html")).Split("R%26B%20%2B%20solo.wav").Length == 3, "embedded styles, no script rewrites");
        File.AppendAllText(renamed, "changed");
        Reject<IOException>(() => service.Undo(done.Id), "undo protects moved file contents");
        File.WriteAllBytes(renamed, originals[file]);
        service.Undo(done.Id);
        Check(File.Exists(file) && !File.Exists(renamed), "undo file rename");

        File.WriteAllText(At("unsafe.prproj"), "<Media><RelativePath><![CDATA[Music/Blue Note.wav]]></RelativePath></Media>");
        Reject<InvalidDataException>(() => service.Apply(Plan(), true), "ambiguous XML stops the entire operation");
        Check(originals.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)), "no partial writes on preflight failure");
        File.Delete(At("unsafe.prproj"));
        var child = Directory.CreateDirectory(Path.Combine(folder, "inner")).FullName;
        File.WriteAllText(Path.Combine(child, "local.html"), "<img src='../../site.html'>");
        var nestedPlan = Planner.Preview(scanner.Inspect(folder, [root]), Path.Combine(Directory.CreateDirectory(At("Elsewhere")).FullName, "Archive"));
        var move = service.Apply(nestedPlan, true);
        Check(File.ReadAllText(Path.Combine(move.Destination, "inner", "local.html")).Contains("../../../site.html"), "repair moved project's outbound links");
        service.Undo(move.Id);
        Check(File.ReadAllText(Path.Combine(child, "local.html")).Contains("'../../site.html'"), "undo outbound repair");

        foreach (var name in new[] { "test.als", "multi.json", "nested.html" }) File.Delete(At(name));
        File.Delete(Path.Combine(child, "local.html"));
    }
}
