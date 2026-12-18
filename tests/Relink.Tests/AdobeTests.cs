using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Relink.Core;

internal static partial class Program
{
    static void TestAdobe(string root)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Examples", "Creative");
        var folder = Directory.CreateDirectory(Path.Combine(root, "Creative")).FullName;
        var images = Directory.CreateDirectory(Path.Combine(folder, "Images")).FullName;
        string At(string name) => Path.Combine(folder, name);
        foreach (var example in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(example, At(Path.GetRelativePath(source, example)));
        var original = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        bool Same() => original.All(kv => File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value));
        var cache = new ProjectIndex(Path.Combine(root, "Adobe cache"));
        Scan Inspect() => new Scanner().Inspect(images, [folder], index: cache);
        var scan = Inspect();
        Check(scan.Issues.Count == 0 && scan.Projects == 4 && scan.Findings.Count == 4 &&
            scan.Findings.All(f => f.Link.Uncertain && f.Exists) && scan.ProjectHashes.Count == 0, "four read-only Adobe projects");
        var cached = Inspect();
        Check(cached.Reused == 4 && cached.Findings.SequenceEqual(scan.Findings), "Adobe index retains review flags");
        var dest = At("New images");
        var plan = Planner.Preview(cached, dest);
        Check(plan.Updates == 0 && plan.Manual == 4 && plan.Changes.All(c => c.Status == Outcome.Review),
            "Adobe preview flags all links");
        var summary = At("Review.txt");
        Reports.SaveSummary(summary, plan);
        Check(scan.Findings.All(f => File.ReadAllText(summary).Contains(Reports.ReviewTip(f.Format)!)),
            "saved review explains each app");
        var service = new Migrations(Path.Combine(root, "Adobe history"));
        Reject<InvalidOperationException>(() => service.Apply(plan, true), "no automated move with only manual links");
        Check(ProjectHealth.Check(folder).Links.All(l => l.Status == LinkHealth.Review), "Adobe links need manual health check");
        Reject<InvalidDataException>(() => ProjectPackage.Preview(At("Poster.psd"), At("Copy")), "no PSD repackaging");
        Directory.Move(images, dest);
        var missing = Recovery.Find(folder, dest);
        Check(missing.Files.Count == 1 && missing.Files[0].Links.Count == 4 && missing.Singles().Count == 0,
            "recovery finds missing Adobe links without selecting repairs");
        Directory.Move(dest, images);
        var guide = At("Guide.md");
        File.WriteAllText(guide, "![Cover](Images/Logo.png)");
        var mixed = Planner.Preview(Inspect(), dest);
        Reject<InvalidOperationException>(() => service.Apply(mixed), "manual links require confirmation");
        var receipt = service.Apply(mixed, true);
        Check(receipt.Updates == 1 && receipt.Manual == 4 && original.Where(k => !Paths.Inside(k.Key, images))
            .All(k => k.Value.SequenceEqual(File.ReadAllBytes(k.Key))), "mixed move edits only supported projects");
        service.Undo(receipt.Id);
        Check(Same() && File.ReadAllText(guide) == "![Cover](Images/Logo.png)", "mixed move undo is byte exact");

        var file = Path.Combine(images, "抽象 & sky.jpg");
        File.WriteAllText(file, "sample");
        byte[] Number(int n)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, n);
            return bytes;
        }
        byte[] Chunk(string tag, byte[] bytes) =>
            [.. Encoding.ASCII.GetBytes(tag), .. Number(bytes.Length), .. bytes, .. new byte[bytes.Length % 2]];
        byte[] Alias(string path) => Chunk("LIST", [.. "Als2"u8, .. Chunk("alas",
            Encoding.UTF8.GetBytes("{\"fullpath\":" + JsonSerializer.Serialize(path, RelinkJson.Default.String) + "}"))]);
        File.WriteAllBytes(At("Film.aep"), Chunk("RIFX", [.. "Egg!"u8,
            .. Chunk("LIST", [.. "Pin "u8, .. Chunk("name", [1]), .. Alias(file)]),
            .. Chunk("LIST", [.. "Roou"u8, .. Alias("Images/render.mov")])]));
        File.WriteAllText(At("Output.aepx"), """
            <AfterEffectsProject><Pin><Als2><fileReference target_is_folder="true" fullpath="Images"/></Als2></Pin>
            <Roou><Als2><fileReference fullpath="Images/output.mov"/></Als2></Roou></AfterEffectsProject>
            """);
        var uri = new Uri(file).AbsoluteUri.Replace("file:///", "file:/").Replace("&", "&amp;");
        using (var zip = ZipFile.Open(At("Book.idml"), ZipArchiveMode.Create))
        {
            void Part(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }
            Part("designmap.xml", """<Document xmlns:p="http://ns.adobe.com/AdobeInDesign/idml/1.0/packaging"><p:MasterSpread src="master.xml"/></Document>""");
            Part("master.xml", $"""
                <MasterSpread><Link LinkResourceURI="{uri}"/><Link LinkResourceURI="Images/old.jpg" StoredState="Embedded"/>
                <Link LinkResourceURI="https://example.invalid/remote.jpg"/></MasterSpread>
                """);
            Part("unused.xml", """<Link LinkResourceURI="Images/unused.jpg"/>""");
        }
        File.WriteAllText(At("Path.ai"), File.ReadAllText(At("Label.ai")).Replace(
            "<rdf:li stRef:filePath=\"Images/Logo.png\"/>",
            $"<rdf:li><stRef:filePath>{uri}</stRef:filePath></rdf:li>")
            .Replace("</rdf:Description>", "<stRef:filePath>Images/unrelated.jpg</stRef:filePath></rdf:Description>"));
        var extended = Inspect();
        Check(extended.Issues.Count == 0 && extended.Findings.Count == 8 &&
            extended.Findings.Count(f => f.Asset == file) == 3, "AEP footage, IDML master and XMP Unicode paths exclude outputs and stale links");
        var embedded = File.ReadAllBytes(At("Poster.psd"));
        "liFD"u8.CopyTo(embedded.AsSpan(embedded.AsSpan().IndexOf("liFE"u8)));
        File.WriteAllBytes(At("Embedded.psd"), embedded);
        Check(Inspect().Findings.Count == 8, "embedded Smart Object ignored");
        File.WriteAllBytes(At("Bad.psb"), "8BPS\0\u0002"u8.ToArray());
        File.WriteAllBytes(At("Bad.aep"), "RIFX\x7f\x7f\x7f\x7f"u8.ToArray());
        File.WriteAllText(At("Bad.ai"), "%PDF-1.7\n<x:xmpmeta>");
        File.WriteAllText(At("Bad.idml"), "bad zip");
        File.WriteAllText(At("Bad.aepx"), "<!DOCTYPE x [<!ENTITY test 'images'>]><AfterEffectsProject/>");
        var bad = Inspect();
        Check(bad.Issues.Count == 5 && bad.Findings.Count == 8, "malformed Adobe projects reported separately");
    }
}
