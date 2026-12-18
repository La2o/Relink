using Relink.Core;
using System.Text;
using System.Text.Json;
using System.Xml;

internal static partial class Program
{
    static void TestBuilder(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "builder")).FullName;
        var sample = Path.Combine(folder, "Private name.BOARD");
        var shared = Path.Combine(folder, "Share.relink");
        const string original = """
            {
              "clips": [
                {"src":"素材/ملف 1.png","caption":"Title.png","note":"Open"},
                {"src":"素材/ملف 2.png","caption":"Another line","note":"End"},
                {"src":"素材/ملف 1.png"}
              ],
              "url":"https://example.org/a.png", "drive":"C:\\test.png", "absolute":"/tmp/item.wav",
              "network":"\\\\server\\logo.png", "version":"1.2", "star":{"*":"test.png"},
              "unknown/name":"test.png", "list":["a.wav","b.wav","c.wav","d.wav"]
            }
            """;
        File.WriteAllText(sample, original, Encoding.UTF8);
        var discovery = FormatDiscovery.Inspect(sample);
        Check(discovery.Extension == ".board" && discovery.Syntax == "json" &&
            discovery.Fields.Select(f => f.Field).SequenceEqual(["clips/*/src", "list/*"]),
            "discover nested files and skip mixed fields, unsupported names, remote and absolute paths");
        Check(discovery.Fields[0].Count == 3 && discovery.Fields[0].Examples.Length == 2 &&
            discovery.Fields[1].Count == 4 && discovery.Fields[1].Examples.Length == 3,
            "builder counts repeated values and limits examples");
        Reject<InvalidDataException>(() => discovery.Create("Demo"), "select fields explicitly");
        Reject<InvalidDataException>(() => discovery.Create("Demo", "clips/*/caption"), "only suggested fields");
        Reject<InvalidDataException>(() => discovery.Create("Demo", "list/*", "list/*"), "no duplicate fields");
        Reject<InvalidDataException>(() => discovery.Create(" ", "list/*"), "pack name required");
        var pack = discovery.Create("My board", "clips/*/src");
        FormatStore.Export(pack, shared);
        Check(FormatStore.Current.List().Length == 0 && File.ReadAllText(sample) == original,
            "discovery and export never install or change a sample");
        var content = File.ReadAllText(shared);
        Check(!content.Contains("Private") && !content.Contains("png") && !content.Contains("repair") &&
            !content.Contains("caption") && !content.Contains("list") && !content.Contains("example"),
            "pack contains no sample paths, unchecked fields or repair flag");
        Reject<IOException>(() => FormatStore.Export(pack, shared), "never overwrite an existing pack");
        Reject<InvalidDataException>(() => FormatStore.Export(pack, sample), "export requires .relink");
        var opened = FormatStore.Open(shared);
        Check(opened.Id == "board" && opened.Paths.Single() == "clips/*/src" &&
            FormatStore.Preview(opened, sample).Length == 2, "round trip discovers the same distinct links");
        var store = FormatStore.Current;
        store.Install(opened);
        store.SetRepair(opened, true);
        var copy = Path.Combine(folder, "new.relink");
        FormatStore.Export(store.List().Single().Pack, copy);
        store.Remove(opened);
        Check(File.ReadAllText(copy) == content && !store.Install(FormatStore.Open(copy)).Single().Repair,
            "reimport never inherits repair permission");
        store.Remove(opened);
        var xml = Path.Combine(folder, "demo.layout");
        const string scene = """
            <layout xmlns:s="urn:skip"><row src="Logo.png" caption="Logo.png"><sound>song.wav</sound></row>
            <s:row src="skip.png"/><row src="Logo.png"/><note><![CDATA[skip.png]]></note></layout>
            """;
        File.WriteAllText(xml, scene);
        var layout = FormatDiscovery.Inspect(xml);
        Check(layout.Syntax == "xml" && layout.Fields.Length == 3 && layout.Fields[0].Count == 2 &&
            layout.Fields[2].Field == "layout/row/sound", "discover XML text and attributes only in supported elements");
        var selected = layout.Create("Demo", "layout/row/@src", "layout/row/sound");
        store.Install(selected);
        var logo = Path.Combine(folder, "Logo.png");
        File.WriteAllText(logo, "image");
        var target = Path.Combine(folder, "New & old.png");
        MigrationPlan Plan() => Planner.Preview(new Scanner().Inspect(logo, [folder]), target);
        Check(Plan().Manual == 1 && Plan().Updates == 0, "builder output starts scan only");
        store.SetRepair(selected, true);
        var service = new Migrations(Path.Combine(root, "history-builder"));
        var change = service.Apply(Plan(), false);
        Check(File.ReadAllText(xml) == scene.Replace("src=\"Logo.png\"", "src=\"New &amp; old.png\""),
            "builder only repairs chosen fields and preserves the caption");
        store.Remove(selected);
        service.Undo(change.Id);
        Check(File.ReadAllText(xml) == scene && File.Exists(logo), "undo created pack after removal");
        File.WriteAllText(xml, "<!DOCTYPE layout><layout/>");
        Reject<XmlException>(() => FormatDiscovery.Inspect(xml), "builder blocks DTDs");
        File.WriteAllText(xml, "<layout xml:base='other/'/>");
        Reject<InvalidDataException>(() => FormatDiscovery.Inspect(xml), "builder rejects XML with a custom base folder");
        File.WriteAllText(sample, """{"item":"a.png","item":"b.png"}""");
        Reject<JsonException>(() => FormatDiscovery.Inspect(sample), "builder rejects duplicate keys");
        File.WriteAllText(sample, """{"missing":"No paths"}""");
        Check(FormatDiscovery.Inspect(sample).Fields.Length == 0, "empty suggestions are valid");
        File.WriteAllText(sample, "binary");
        Reject<InvalidDataException>(() => FormatDiscovery.Inspect(sample), "unsupported sample format");
        Reject<InvalidDataException>(() => FormatDiscovery.Inspect(Path.Combine(folder, "scene.json")), "protect built-in projects");
        File.WriteAllText(sample, "{" + string.Join(",", Enumerable.Range(0, 65).Select(i => $"\"p{i}\":\"x.png\"")) + "}");
        Reject<InvalidDataException>(() => FormatDiscovery.Inspect(sample), "builder field limit");
        using (var stream = File.Create(sample)) stream.SetLength(16 * 1024 * 1024 + 1);
        Reject<InvalidDataException>(() => FormatDiscovery.Inspect(sample), "builder sample size limit");
    }
}
