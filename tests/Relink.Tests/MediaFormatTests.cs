using Relink.Core;
using System.Security;
using System.Text;

internal static partial class Program
{
    static void TestMediaFormats(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Media projects")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(folder, "Samples")).FullName;
        var song = Path.Combine(media, "A & B.wav");
        var moved = Path.Combine(media, "صوت & mix #3.wav");
        File.WriteAllText(song, "audio");
        var service = new Migrations(Path.Combine(root, "Format history"));
        var scanner = new Scanner();
        var index = new ProjectIndex(Path.Combine(root, "Format index"));
        string Add(string name, string content)
        {
            var file = Path.Combine(folder, name);
            File.WriteAllText(file, content.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
            return file;
        }
        const string relative = "Samples/A &amp; B.wav";
        var audition = Add("Radio.sesx", $"""
            <!DOCTYPE sesx>
            <sesx><session><file relativePath="{relative}"/></session>
            <files><file id='1' absolutePath='{SecurityElement.Escape(song)}' relativePath="{relative}"/></files></sesx>
            """);
        var kd = Add("Show.kdenlive", $"""
            <mlt root='Samples'>
              <chain><property name="resource">A &amp; B.wav</property>
                <property name="kdenlive:originalurl">A &amp; B.wav</property>
                <property name="kdenlive:proxy">-</property>
                <property name="mlt_service">avformat-novalidate</property></chain>
              <producer><property name="resource">A &amp; B.wav</property><property name="mlt_service">color</property></producer>
              <filter><property name="resource">A &amp; B.wav</property></filter>
            </mlt>
            """);
        var mlt = Add("Video.mlt", $"""
            <mlt><producer resource="{relative}"/><chain><property name="resource">{relative}</property>
            <property name="shotcut:caption">{relative}</property>
            <property name="shotcut:resource">{relative}</property>
            <property name="mlt_service">avformat</property></chain></mlt>
            """);
        var fc = Add("Edit.fcpxml", $"""
            <!DOCTYPE fcpxml>
            <fcpxml><resources>
              <asset src="./Samples/A%20%26%20B.wav"/>
              <asset><media-rep kind="original-media" src="{SecurityElement.Escape(new Uri(song).AbsoluteUri)}"/>
                <media-rep kind="proxy-media" src="./Samples/A%20%26%20B.wav"/></asset>
              <asset src="https://example.org/Samples/A.wav"/>
              <effect src="./Samples/A%20%26%20B.wav"/>
            </resources></fcpxml>
            """);
        var sfz = Add("Kit.sfz", """
            // sample=ignored.wav
            <control> default_path=Samples/
            <group> sample=*sine
            <region> sample=A & B.wav key=42 // sample=A & B.wav
            <region>key=44 sample=A & B.wav
            """);
        var originals = Directory.GetFiles(folder).ToDictionary(p => p, File.ReadAllBytes);
        bool Restored() => originals.All(kv => File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value));
        Scan Find(string file) => scanner.Inspect(file, [folder], index: index);
        var scan = Find(song);
        Check(scan.Issues.Count == 0 && scan.Projects == 5 && scan.Findings.Count == 10, "all five media readers, scoped fields only");
        Check(Find(song).Reused == 5 && Find(song).Findings.SequenceEqual(scan.Findings), "cached references keep sample and MLT base folders");
        var plan = Planner.Preview(scan, moved);
        Check(plan.Updates == 10 && plan.Manual == 0 && Restored(), "preview new formats with no writes");
        var receipt = service.Apply(plan);
        Check(Find(moved).Findings.Count == 10 && !File.Exists(song) && Find(media).Findings.All(f => f.Exists), "rescan every repaired media format");
        Check(File.ReadAllText(audition).Contains("<session><file relativePath=\"" + relative) &&
            File.ReadAllText(audition).Contains("صوت &amp; mix #3.wav"), "Audition absolute and relative paths, unrelated session data");
        Check(File.ReadAllText(kd).Split("A &amp; B.wav").Length == 3 &&
            File.ReadAllText(mlt).Split("صوت &amp; mix #3.wav").Length == 4, "MLT ignores titles and generators, fixes duplicate properties");
        Check(File.ReadAllText(fc).Contains("%233.wav") && File.ReadAllText(fc).Contains("https://example.org/") &&
            File.ReadAllText(fc).Contains("<effect src=\"./Samples/A%20%26%20B.wav\""), "Final Cut URLs, escaping and unrelated resource");
        Check(File.ReadAllText(sfz).Contains("sample=صوت & mix #3.wav key=42 // sample=A & B.wav\r\n") &&
            File.ReadAllBytes(sfz) is [0xef, 0xbb, 0xbf, ..], "SFZ comments, spaces, sample base, opcodes and BOM");
        service.Undo(receipt.Id);
        Check(Restored() && File.Exists(song), "five-format undo is byte-exact");
        var other = Directory.CreateDirectory(Path.Combine(media, "Other")).FullName;
        File.Move(song, Path.Combine(other, Path.GetFileName(song)));
        var lost = Recovery.Find(folder, other);
        var fixedLinks = service.Repair(lost, lost.Singles());
        Check(fixedLinks.Updates == 10 && !Recovery.Find(folder, other).Files.Any(), "recover all media types with a single match");
        service.Undo(fixedLinks.Id);
        Check(Restored(), "restore all five missing-link repairs");
        File.Move(Path.Combine(other, Path.GetFileName(song)), song);
        var escaped = Planner.Preview(Find(song), Path.Combine(folder, "Away.wav"));
        Check(escaped.Changes.Single(c => c.Original.Project == sfz).Status == Outcome.Review,
            "do not rely on a default sample folder outside the new library");
        Check(Planner.Preview(Find(song), Path.Combine(media, "a key=7.wav")).Manual == 1,
            "avoid introducing a new SFZ opcode");
        var extra = Directory.CreateDirectory(Path.Combine(root, "Edges")).FullName;
        string Write(string name, string content)
        {
            var file = Path.Combine(extra, name);
            File.WriteAllText(file, content);
            return file;
        }
        Write("macro.sfz", "#include \"region.sfz\"\n<region> sample=Kick.wav");
        Write("prefix.sfz", "<control> default_path=Prefix_\n<region> sample=Hit.wav");
        Write("malformed.mlt", "<mlt><chain>");
        Write("entities.sesx", "<!DOCTYPE sesx [<!ENTITY remote SYSTEM 'file:///fake.wav'>]><sesx><files><file relativePath='&remote;'/></files></sesx>");
        Write("else.fcpxml", "<fcpxml xml:base='file:///other/'/>");
        Write("changed.fcpxml", "<fcpxml><resources><asset><media-rep src='Hit.wav'><bookmark>opaque</bookmark></media-rep></asset></resources></fcpxml>");
        Write("speed.mlt", "<mlt><producer mlt_service='timewarp' resource='2:Hit.wav'/></mlt>");
        Write("Hit.wav", "hit");
        var unsafeScan = scanner.Inspect(extra, [extra]);
        Check(unsafeScan.Issues.Count == 5 && unsafeScan.Findings.Count == 2 && unsafeScan.Findings.All(f => f.Link.Uncertain),
            "macros, malformed input, XML entities, base URLs, bookmarks and speed effects never auto-repair");
        var simple = Write("Direct.sfz", "<region> sample=Hit.wav key=36");
        var copy = ProjectPackage.Preview(simple, Path.Combine(root, "Sample pack")).Copy();
        Check(copy.Verified && copy.Files.Length == 2 && ProjectHealth.Check(copy.Destination).Ready,
            "collect a portable instrument and verify its sample");
    }
}
