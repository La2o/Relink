using Relink.Core;
using System.Text;

internal static partial class Program
{
    static void TestDesign(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Studio test")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(folder, "Art")).FullName;
        var service = new Migrations(Path.Combine(root, "Design history"));
        var scanner = new Scanner();
        var cache = new ProjectIndex(Path.Combine(root, "Design cache"));
        string Add(string name, string text)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
            return path;
        }
        var texture = Add("Art/Blue sky.png", "pixels");
        Add("Art/mesh.bin", "geometry");
        var svg = Add("Card.svg", """
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://example.invalid/test">
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink">
              <image xlink:href='Art/Blue%20sky.png' href="Art/Blue%20sky.png"/>
              <feImage href="Art/Blue%20sky.png?x=1&amp;y=2"/>
              <use href="Art/icons.svg#star"/><use href="#inside"/>
              <image href="data:image/png;base64,AA=="/><image href="https://example.org/a.png"/>
              <a href="Art/Blue%20sky.png"/><!-- Art/Blue%20sky.png -->
            </svg>
            """);
        Add("Art/icons.svg", "<svg><g id='star'/></svg>");
        var model = Add("Scene.gltf", """
            {"asset":{"version":"2.0"},"extras":{"uri":"Art/mesh.bin"},
             "buffers":[{"byteLength":8,"uri":"Art/mesh.bin"},{"uri":"data:application/octet-stream;base64,AA=="}],
             "images":[{"uri":"Art/Blue%20sky.png"},{"uri":"Art/Blue%20sky.png"},{"bufferView":1},
                       {"uri":"https://example.org/icon.png"}]}
            """);
        var obj = Add("Hat.obj", """
            # mtllib skip.mtl
            mtllib Art/Red.mtl "Art/Soft hat.mtl" # original
            usemtl Art/Red.mtl
            v 1 0 0
            """);
        Add("Art/Red.mtl", "newmtl Red\nmap_Kd Blue sky.png\n");
        Add("Art/Soft hat.mtl", "newmtl Soft\nmap_Kd Blue sky.png\n");
        var paint = Add("Paint.mtl", """
            # map_Bump skip.png
            newmtl Fabric
            map_Kd -s 1 1 1 -o -1 0 0 -clamp on Art/Blue sky.png # tile
            bump -bm .75 "Art/Blue sky.png"
            """);
        File.WriteAllBytes(Path.Combine(folder, "build.obj"), [0x64, 0x86, 0, 0, 0, 0]);
        var originals = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        bool Restored() => originals.All(kv => File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value));
        Scan Inspect(string path) => scanner.Inspect(path, [folder], index: cache);
        var survey = Inspect(media);
        Check(survey.Issues.Count == 0 && survey.Projects == 6 && survey.Findings.Count == 12 &&
            survey.Findings.All(f => f.Exists), "design references only, skip binary OBJ, data and remote URLs");
        Check(Inspect(media).Findings.SequenceEqual(survey.Findings) && Inspect(media).Reused == 7, "design cache preserves links");
        var dest = Path.Combine(folder, "New & 艺术");
        var plan = Planner.Preview(survey, dest);
        Check(plan.Updates == 10 && plan.Preserved == 2 && plan.Manual == 0 && Restored(), "design move preserves local textures");
        var change = service.Apply(plan);
        Check(Inspect(dest).Findings.Count == 12 && ProjectHealth.Check(folder).Ready, "moved links still travel together");
        Check(File.ReadAllText(svg).Contains("icons.svg#star") && File.ReadAllText(svg).Contains("?x=1&amp;y=2") &&
            File.ReadAllText(svg).Split("Art/Blue%20sky.png").Length == 3 && File.ReadAllText(svg).Contains("New%20%26%20"),
            "SVG href, xlink, escaped query and fragments, untouched anchor and comment");
        Check(File.ReadAllText(model).Contains("\"extras\":{\"uri\":\"Art/mesh.bin\"}") &&
            File.ReadAllText(model).Split("New%20%26%20").Length == 4, "glTF touches only external images and buffers including duplicate uses");
        Check(File.ReadAllText(obj).Contains("mtllib New & 艺术/Red.mtl \"New & 艺术/Soft hat.mtl\" # original") &&
            File.ReadAllText(obj).Contains("usemtl Art/Red.mtl"), "OBJ multiple materials, quotes and names");
        Check(File.ReadAllText(paint).Contains("-s 1 1 1 -o -1 0 0 -clamp on New & 艺术/Blue sky.png # tile\r\n") &&
            File.ReadAllBytes(paint) is [0xef, 0xbb, 0xbf, ..], "MTL options, spaces, BOM, comments and CRLF");
        service.Undo(change.Id);
        Check(Restored(), "design undo restores every original byte");
        var pack = ProjectPackage.Preview(obj, Path.Combine(root, "Wavefront pack")).Copy();
        Check(pack.Verified && pack.Files.Length == 4 && ProjectHealth.Check(pack.Destination).Ready,
            "OBJ collects both libraries and one shared texture");
        var portable = ProjectPackage.Preview(model, Path.Combine(root, "glTF pack")).Copy();
        Check(portable.Verified && portable.Files.Length == 3 && ProjectHealth.Check(portable.Destination).Ready,
            "glTF collects image and geometry only");
        var found = Directory.CreateDirectory(Path.Combine(root, "Found art")).FullName;
        File.Move(texture, Path.Combine(found, Path.GetFileName(texture)));
        var missing = Recovery.Find(folder, found);
        var receipt = service.Repair(missing, missing.Singles());
        Check(receipt.Updates == 8 && Recovery.Find(folder, found).Files.Count == 0, "find missing textures across projects");
        service.Undo(receipt.Id);
        File.Move(Path.Combine(found, Path.GetFileName(texture)), texture);
        Check(Restored(), "undo texture recovery");
        Check(Planner.Preview(Inspect(texture), Path.Combine(media, "a#b.png")).Manual == 4,
            "MTL comment markers require review");
        Add("Conflict.svg", "<svg xmlns:xlink='http://www.w3.org/1999/xlink'><image href='Art/Blue%20sky.png' xlink:href='old.png'/></svg>");
        Add("Base.svg", "<svg xml:base='elsewhere/'><image href='Art/Blue%20sky.png'/></svg>");
        Add("option.mtl", "map_Kd -mystery 6 Art/Blue sky.png");
        Add("bad.gltf", """{"asset":{"version":"2.0"},"images":[{"uri":"a","uri":"b"}]}""");
        Add("old.gltf", """{"asset":{"version":"1.0"}}""");
        Add("broken.obj", "mtllib \"Art/Red.mtl");
        var risky = Inspect(texture);
        Check(risky.Issues.Count == 5 && risky.Findings.Count(f => f.Link.Uncertain) == 1,
            "unsupported graphics cases cannot pass as safe edits");
    }
}
