using Relink.Core;
using System.IO.Compression;
using System.Text;

internal static partial class Program
{
    static void TestOffice(string root)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Examples", "Office");
        var folder = Directory.CreateDirectory(Path.Combine(root, "Office")).FullName;
        var images = Directory.CreateDirectory(Path.Combine(folder, "Images")).FullName;
        var cache = new ProjectIndex(Path.Combine(root, "Office index"));
        var service = new Migrations(Path.Combine(root, "Office history"));
        string At(string name) => Path.Combine(folder, name);
        foreach (var example in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(example, At(Path.GetRelativePath(source, example)));
        var file = Path.Combine(images, "Sky & sun.png");
        File.WriteAllText(file, "pixels");
        var uri = new Uri(file).AbsoluteUri.Replace("&", "&amp;");
        const string standard = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        const string package = "http://schemas.openxmlformats.org/package/2006/relationships";
        // Record two distinct uses of one relative target alongside an absolute
        // one. The embedded image, URL and inline string must never be edited.
        var external = $"""
            <Relationships xmlns="{package}">
              <Relationship Id="p" Type="{standard}image" TargetMode="External" Target='Images/Sky%20&amp;%20sun.png#view'/>
              <Relationship Id="q" Type="{standard}image" TargetMode="External" Target='Images/Sky%20&amp;%20sun.png#view'/>
              <Relationship Id="r" Type="{standard}video" TargetMode="External" Target="{uri}"/>
              <Relationship Id="s" Type="{standard}image" Target="Images/Sky%20&amp;%20sun.png"/>
              <Relationship Id="t" Type="{standard}hyperlink" TargetMode="External" Target="https://example.invalid/Images/Logo.png"/>
              <Relationship Id="u" Type="{standard}hyperlink" TargetMode="External" Target="#section"/>
              <Relationship Id="v" Type="{standard}hyperlink" TargetMode="External" Target="file://server/share/test.jpg"/>
              <Relationship Id="w" Type="{standard}hyperlink" TargetMode="External" Target="mailto:someone@example.invalid"/>
            </Relationships>
            """.ReplaceLineEndings("\r\n");

        static void Put(string path, string name, string content)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Update);
            zip.GetEntry(name)?.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(true));
            writer.Write(content);
        }
        static Dictionary<string, byte[]> Parts(string path)
        {
            using var zip = ZipFile.OpenRead(path);
            return zip.Entries.ToDictionary(e => e.FullName, e =>
            {
                using var input = e.Open();
                var data = new byte[e.Length];
                input.ReadExactly(data);
                return data;
            });
        }

        var slides = At("Launch.pptx");
        const string slideLinks = "ppt/slides/_rels/slide1.xml.rels";
        Put(slides, slideLinks, external);
        var book = At("Budget.xlsx");
        Put(book, "xl/externalLinks/externalLink1.xml", "<externalLink/>");
        Put(book, "xl/externalLinks/_rels/externalLink1.xml.rels", $"""
            <Relationships xmlns="{package}">
              <Relationship Id="p" Type="{standard}externalLinkPath" TargetMode="External" Target="Images/Logo.png"/>
              <Relationship Id="a" Type="{standard}externalLinkPath" TargetMode="External" Target="{new Uri(Path.Combine(images, "Logo.png")).AbsoluteUri}"/>
            </Relationships>
            """);
        File.WriteAllText(At("~$Brief.docx"), "Office lock file");
        var original = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        bool Same() => original.All(kv => File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value));
        Scan Inspect() => new Scanner().Inspect(images, [folder], index: cache);
        var scan = Inspect();
        Check(scan.Inspected == 3 && scan.Issues.Count == 0 && scan.Projects == 3 && scan.Findings.Count == 6 &&
            scan.Findings.All(f => f.Exists && !f.Link.Uncertain), "Office excludes lock files, internal parts, anchors, remote links and duplicates");
        Check(Inspect().Reused == 3 && Inspect().Findings.SequenceEqual(scan.Findings), "Office saved links");
        var before = Parts(slides);
        var dest = At("Team & équipe");
        var plan = Planner.Preview(scan, dest);
        Check(plan.Updates == 6 && plan.Manual == 0 && Same(), "Office preview covers relative and full paths");
        var receipt = service.Apply(plan);
        var after = Parts(slides);
        Check(before.Keys.SequenceEqual(after.Keys) && before.All(kv =>
            kv.Key == slideLinks || after[kv.Key].SequenceEqual(kv.Value)), "PowerPoint slide and embedded parts unchanged");
        var text = Encoding.UTF8.GetString(after[slideLinks]);
        Check(text.StartsWith('\uFEFF') && text.Split("Team%20%26%20%C3%A9quipe/Sky%20%26%20sun.png#view").Length == 3 &&
            text.Contains("Target=\"Images/Sky%20&amp;%20sun.png\"") && text.Contains("https://example.invalid/Images/Logo.png") &&
            text.Contains("\r\n"), "Office preserves duplicate uses, bookmarks, BOM, CRLF and unrelated targets");
        var rescan = new Scanner().Inspect(dest, [folder]);
        Check(rescan.Findings.Count == 6 && rescan.Findings.All(f => f.Exists) && rescan.Issues.Count == 0, "Office rescan resolves every new link");
        service.Undo(receipt.Id);
        Check(Same(), "Office undo restores original ZIP bytes");
        var copy = ProjectPackage.Preview(At("Brief.docx"), Path.Combine(root, "Office pack")).Copy();
        Check(copy.Verified && copy.Files.Length == 2 && ProjectHealth.Check(copy.Destination).Ready, "Word collects a local hyperlink target");
        Directory.Move(images, dest);
        var missing = Recovery.Find(folder, dest);
        Check(missing.Singles().Count == 2, "Office recovery finds both missing pictures");
        var repaired = service.Repair(missing, missing.Singles());
        Check(repaired.Updates == 6 && Recovery.Find(folder, dest).Files.Count == 0, "Office repair reconnects links to moved files");
        service.Undo(repaired.Id);
        Directory.Move(dest, images);
        Check(Same(), "undo Office link-only repair");

        string Clone(string name)
        {
            File.Copy(At("Brief.docx"), At(name));
            return At(name);
        }
        Clone("Macro.docm");
        Put(Clone("Signed.docx"), "_xmlsignatures/sig1.xml", "<Signature/>");
        Put(Clone("Code.docx"), "word/vbaProject.bin", "opaque");
        var restricted = Inspect();
        Check(restricted.Findings.Count(f => f.Link.Uncertain) == 3 &&
            Planner.Preview(restricted, dest).Manual == 3, "signed and macro files are review only");
        Check(restricted.ProjectHashes.Count == 3, "no edit hashes for protected Office files");
        var signed = File.ReadAllBytes(At("Signed.docx"));
        receipt = service.Apply(Planner.Preview(restricted, dest), true);
        Check(receipt.Manual == 3 && File.ReadAllBytes(At("Signed.docx")).SequenceEqual(signed), "mixed move leaves signed document untouched");
        service.Undo(receipt.Id);
        Put(Clone("Base.docx"), "docProps/app.xml", "<Properties><HyperlinkBase>D:/Elsewhere</HyperlinkBase></Properties>");
        Put(Clone("Duplicate.docx"), "word/_rels/document.xml.rels", external.Replace("Id=\"q\"", "Id=\"p\""));
        Put(Clone("Entity.docx"), "word/_rels/document.xml.rels", "<!DOCTYPE x [<!ENTITY y 'x'>]><Relationships/>");
        File.WriteAllText(At("Broken.xlsx"), "bad zip");
        Put(Clone("Big.docx"), "word/_rels/document.xml.rels", new string(' ', 8 << 20));
        Check(Inspect().Issues.Count == 5 && Same(), "Office flags damaged, oversized, custom-base and ambiguous documents");
    }
}
