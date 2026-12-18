using System.Text;
using System.Text.Json;
using Relink.Core;

internal static partial class Program
{
    static void TestFormats(string root)
    {
        var store = FormatStore.Current;
        var sample = Path.Combine(AppContext.BaseDirectory, "Examples", "Formats");
        var json = FormatStore.Open(Path.Combine(sample, "Tiled JSON.relink"));
        var xml = FormatStore.Open(Path.Combine(sample, "Tiled XML.relink"));
        Check(FormatStore.Preview(json, Path.Combine(sample, "Island.tmj")).Single().Value == "Images/Logo.png" &&
            FormatStore.Preview(xml, Path.Combine(sample, "Forest.tmx")).Single().Value == "Images/Logo.png", "test starter packs offline");
        Reject<InvalidDataException>(() => FormatStore.Preview(xml, Path.Combine(sample, "Island.tmj")), "pack must match sample");
        var folder = Directory.CreateDirectory(Path.Combine(root, "maps")).FullName;
        var bad = Path.Combine(folder, "bad.relink");
        var original = File.ReadAllText(Path.Combine(sample, "Tiled JSON.relink"));
        foreach (var extra in new[] { "\"script\":\"run\"", "\"version\":1", "\"repair\":true" })
        {
            File.WriteAllText(bad, "{" + extra + "," + original[1..]);
            Reject<JsonException>(() => FormatStore.Open(bad), "refuse ambiguous or unknown keys " + extra);
        }
        File.WriteAllText(bad, new string(' ', 32769));
        Reject<InvalidDataException>(() => FormatStore.Open(bad), "pack size limit");
        foreach (var invalid in new[] { json with { Id = "../test" }, json with { Extensions = [".json"] },
            json with { Extensions = [".relink"] }, json with { Paths = ["a//b"] }, xml with { Paths = ["map/*"] },
            json with { Paths = ["a","a"] }, json with { Syntax = "script" }, json with { Version = 2 } })
            Reject<InvalidDataException>(() => store.Install(invalid), "block unsafe or conflicting rules");
        var asset = Path.Combine(folder, "Logo.png");
        File.WriteAllText(asset, "image");
        var map = Path.Combine(folder, "Map.TMJ");
        var forest = Path.Combine(folder, "Forest.tmx");
        var note = Path.Combine(folder, "Note.scene2");
        var scene = new FormatPack(1, "scene", "Scene", [".scene2"], "xml", ["scene/file"]);
        const string data = """{"note":"Logo.png","layers":[{"image":"Logo.png"},{"image":"Logo.png"},{"image":"https://example.org"},{"image":"//remote/file"}]}""";
        const string markup = "<map><imagelayer><image source='Logo.png' note='Logo.png'/></imagelayer></map>";
        File.WriteAllText(map, data, Encoding.UTF8);
        File.WriteAllText(forest, markup);
        File.WriteAllText(note, "<scene><file>Logo.png</file><other>Logo.png</other></scene>");
        var before = new[] { map, forest, note }.ToDictionary(x => x, File.ReadAllBytes);
        var index = new ProjectIndex(Path.Combine(root, "pack-index"));
        Scan Scan() => new Scanner().Inspect(asset, [folder], index: index);
        var destination = Path.Combine(folder, "ع & b.png");
        var service = new Migrations(Path.Combine(root, "history-maps"));
        Check(Scan().Inspected == 0, "packs in projects never auto-install");
        store.Install(json);
        store.Install(xml);
        store.Install(scene);
        Reject<InvalidDataException>(() => store.Install(json with { Name = "New", Id = "new" }), "pack cannot take over another extension");
        var scan = Scan();
        Check(scan.Findings.Count == 3 && scan.Findings.All(f => f.Link.Uncertain) && scan.ProjectHashes.Count == 0 &&
            Planner.Preview(scan, destination).Manual == 3 && Scan().Reused == 3, "scan-only packs cannot edit");
        Reject<InvalidDataException>(() => ProjectPackage.Preview(map, Path.Combine(root, "blocked")), "scan only blocks collection");
        foreach (var pack in new[] { json, xml, scene }) store.SetRepair(pack, true);
        scan = Scan();
        Check(scan.Reused == 0 && scan.ProjectHashes.Count == 3 && Scan().Reused == 3, "permission invalidates index");
        var plan = Planner.Preview(Scan(), destination);
        Check(plan.Updates == 3 && plan.Manual == 0, "mixed pack preview");
        store.SetRepair(scene, false);
        Reject<IOException>(() => service.Apply(plan, true), "permission revoked after preview");
        store.SetRepair(scene, true);
        var receipt = service.Apply(plan, false);
        Check(File.ReadAllText(forest) == markup.Replace("source='Logo.png'", "source='ع &amp; b.png'") &&
            File.ReadAllText(note) == "<scene><file>ع &amp; b.png</file><other>Logo.png</other></scene>", "XML text and attribute only");
        Check(File.ReadAllBytes(map).AsSpan().StartsWith(Encoding.UTF8.Preamble) &&
            File.ReadAllText(map).StartsWith("{\"note\":\"Logo.png\"") &&
            FormatStore.Preview(json, map).Single().Value == "ع & b.png", "JSON duplicate paths, unrelated strings, BOM and Unicode");
        foreach (var pack in new[] { json, xml, scene }) store.Remove(pack);
        service.Undo(receipt.Id);
        Check(File.Exists(asset) && before.All(pair => pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))), "byte-exact undo after removing packs");
        store.Install(json);
        store.SetRepair(json, true);
        Check(ProjectPackage.Preview(map, Path.Combine(root, "collected-maps")).Copy().Verified, "collect supported map with media");
        var archive = Directory.CreateDirectory(Path.Combine(folder, "Missing pictures")).FullName;
        File.Move(asset, Path.Combine(archive, "Logo.png"));
        var missing = Recovery.Find(folder, archive);
        Check(missing.Singles().Count == 1, "pack recovery identifies a missing image");
        var fix = service.Repair(missing, missing.Singles());
        Check(ProjectHealth.Check(folder).Ready && Recovery.Find(folder, archive).Files.Count == 0,
            "health check after pack recovery");
        service.Undo(fix.Id);
        Check(File.ReadAllBytes(map).SequenceEqual(before[map]), "undo pack recovery");
        File.Move(Path.Combine(archive, "Logo.png"), asset);
        File.WriteAllText(map, """{"image":"Logo.png","image":"another.png"}""");
        Check(Scan().Issues.Count == 1, "reject duplicate project keys");
        store.Remove(json);
        store.Install(xml);
        foreach (var unsafeXml in new[] { "<!DOCTYPE map>" + markup, markup.Replace("<map>", "<map xml:base='elsewhere/'>") })
        {
            File.WriteAllText(forest, unsafeXml);
            Check(Scan().Issues.Count == 1, "reject ambiguous XML or DTD");
        }
        store.Remove(xml);
    }
}
