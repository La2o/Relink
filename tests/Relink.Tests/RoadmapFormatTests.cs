using Relink.Core;
using System.Text;

internal static partial class Program
{
    static void TestRoadmapFormats(string root)
    {
        TestXspf(Directory.CreateDirectory(Path.Combine(root, "Playlists")).FullName);
        TestDxf(Directory.CreateDirectory(Path.Combine(root, "Drawings")).FullName);
        TestFlStudio(Directory.CreateDirectory(Path.Combine(root, "Beats")).FullName);
    }

    static void TestXspf(string folder)
    {
        var service = new Migrations(Path.Combine(folder, "..", "Playlist history"));
        var music = Directory.CreateDirectory(Path.Combine(folder, "Music")).FullName;
        var song = Path.Combine(music, "A & B.wav");
        File.WriteAllText(song, "audio");
        File.WriteAllText(Path.Combine(music, "Cover.png"), "cover");
        var list = Path.Combine(folder, "Party.xspf");
        File.WriteAllText(list, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <playlist version="1" xmlns="http://xspf.org/ns/0/">
              <title>Music/A%20&amp;%20B.wav</title><image>Music/Cover.png</image>
              <info>Music/A%20&amp;%20B.wav</info>
              <trackList>
                <track><location>{new Uri(song).AbsoluteUri.Replace("&", "&amp;")}</location><title>A &amp; B</title></track>
                <track>
                  <location>
                    Music/A%20%26%20B.wav
                  </location>
                  <location>https://example.org/Music/A.wav</location>
                  <identifier>Music/A%20%26%20B.wav</identifier>
                </track>
              </trackList>
            </playlist>
            """.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        var original = File.ReadAllBytes(list);
        var scan = new Scanner().Inspect(song, [folder]);
        Check(scan.Issues.Count == 0 && scan.Findings.Count == 2 && scan.Findings.All(f => f.Exists && !f.Link.Uncertain),
            "XSPF tracks only, not titles, info pages or identifiers");
        var moved = Path.Combine(music, "صوت & #3.wav");
        var plan = Planner.Preview(scan, moved);
        Check(plan.Updates == 2 && plan.Manual == 0, "preview both XSPF address styles");
        var receipt = service.Apply(plan);
        var text = File.ReadAllText(list);
        Check(new Scanner().Inspect(moved, [folder]).Findings.Count == 2 && text.Contains("https://example.org/Music/A.wav") &&
            text.Contains("<info>Music/A%20&amp;%20B.wav</info>") && text.Contains("%233.wav</location>"),
            "repair XSPF addresses and leave the rest of the playlist");
        service.Undo(receipt.Id);
        Check(File.ReadAllBytes(list).SequenceEqual(original) && File.Exists(song), "XSPF undo is byte-exact");
        var copy = ProjectPackage.Preview(list, Path.Combine(folder, "..", "Playlist copy")).Copy();
        Check(copy.Verified && copy.Files.Length == 3, "collect XSPF songs and artwork");

        var odd = Directory.CreateDirectory(Path.Combine(folder, "Odd")).FullName;
        File.WriteAllText(Path.Combine(odd, "Hit.wav"), "hit");
        void Write(string name, string content) => File.WriteAllText(Path.Combine(odd, name), content);
        Write("base.xspf", "<playlist xmlns='http://xspf.org/ns/0/' xml:base='file:///other/'/>");
        Write("else.xspf", "<playlist xmlns='http://example.org/'/>");
        Write("cut.xspf", "<playlist xmlns='http://xspf.org/ns/0/'><trackList>");
        Write("cdata.xspf", "<playlist xmlns='http://xspf.org/ns/0/'><trackList><track><location><![CDATA[Hit.wav]]></location></track></trackList></playlist>");
        Write("plain.xspf", $"<playlist xmlns='http://xspf.org/ns/0/'><trackList><track><location>{Path.Combine(odd, "Hit.wav")}</location></track></trackList></playlist>");
        var result = new Scanner().Inspect(odd, [odd]);
        Check(result.Issues.Count == 3 && result.Findings.Count == 2 && result.Findings.All(f => f.Link.Uncertain && f.Exists),
            "review unusual XSPF paths and refuse custom bases or damaged playlists");
    }

    // Keep the pairs readable. Real files put the code and value on separate lines.
    static string Drawing(string version, params string[] records) => string.Join("\r\n",
        new[] { "999|Relink fixture", "  0|SECTION", "  2|HEADER", "  9|$ACADVER", "  1|" + version, "  0|ENDSEC" }
            .Concat(records).Append("  0|EOF").SelectMany(r => r.Split('|', 2))) + "\r\n";

    static void TestDxf(string folder)
    {
        var service = new Migrations(Path.Combine(folder, "..", "Drawing history"));
        var art = Directory.CreateDirectory(Path.Combine(folder, "Art")).FullName;
        var photo = Path.Combine(art, "Site.png");
        File.WriteAllText(photo, "site");
        File.WriteAllText(Path.Combine(art, "Site.dwg"), "drawing");
        string relative = Path.Combine("Art", "Site");
        string[] records =
        [
            "  0|SECTION", "  2|BLOCKS",
            "  0|BLOCK", "  2|Site", " 70|     4", "  3|Site", "  1|" + relative + ".dwg", "  0|ENDBLK",
            // An ordinary block can carry the same text without being a link.
            "  0|BLOCK", "  2|Door", " 70|0", "  1|" + relative + ".png", "  0|ENDBLK", "  0|ENDSEC",
            "  0|SECTION", "  2|ENTITIES", "  0|TEXT", "  1|" + relative + ".png", "  0|ENDSEC",
            "  0|SECTION", "  2|OBJECTS",
            "  0|IMAGEDEF", "102|{APP", "  1|" + relative + ".png", "102|}", "100|AcDbRasterImageDef", " 90|0", "  1|" + photo, " 10|1.0", "",
            "  0|PDFDEFINITION", "100|AcDbUnderlayDefinition", "  1|" + relative + ".png", "  2|1", "  0|ENDSEC"
        ];
        records = [.. records.Where(r => r.Length > 0)];
        string Add(string name, string version)
        {
            var file = Path.Combine(folder, name);
            File.WriteAllText(file, Drawing(version, records));
            return file;
        }
        var recent = Add("Plan.dxf", "AC1027");
        var older = Add("Old plan.dxf", "AC1015");
        var before = new[] { recent, older }.ToDictionary(p => p, File.ReadAllBytes);
        bool Restored() => before.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value));

        var scan = new Scanner().Inspect(photo, [folder]);
        Check(scan.Issues.Count == 0 && scan.Findings.Count == 4 && scan.Findings.All(f => f.Exists && !f.Link.Uncertain),
            "DXF images and underlays, not text, ordinary blocks or app data");
        Check(new Scanner().Inspect(Path.Combine(art, "Site.dwg"), [folder]).Findings.Count == 2, "external drawings in DXF blocks");
        var renamed = Path.Combine(art, "Café 平面.png");
        var receipt = service.Apply(Planner.Preview(scan, renamed));
        var next = File.ReadAllText(recent);
        var escaped = File.ReadAllText(older);
        Check(next.Contains(renamed) && !next.Contains("\\U+"), "write names directly in drawings from 2007 or later");
        Check(Ascii.IsValid(File.ReadAllBytes(older)) && escaped.Contains("Caf\\U+00E9 \\U+5E73\\U+9762.png"),
            "write names as codes in older drawings");
        Check(new Scanner().Inspect(renamed, [folder]).Findings.Count == 4, "rescan repaired drawings");
        string[] Lines(byte[] data) => Encoding.UTF8.GetString(data).Split("\r\n");
        Check(before.All(p => Lines(p.Value).Zip(Lines(File.ReadAllBytes(p.Key))).Count(x => x.First != x.Second) == 2 &&
            Lines(p.Value).Length == Lines(File.ReadAllBytes(p.Key)).Length), "change only the two path lines in each drawing");
        service.Undo(receipt.Id);
        Check(Restored(), "DXF undo is byte-exact");
        Check(Planner.Preview(scan, Path.Combine(art, "Site^2.png")).Updates == 0, "leave names DXF would read differently");

        receipt = service.Apply(Planner.Preview(new Scanner().Inspect(art, [folder]), Path.Combine(folder, "Pictures")));
        Check(receipt.Updates == 6 && new Scanner().Inspect(Path.Combine(folder, "Pictures"), [folder]).Findings.All(f => f.Exists),
            "move the folder behind a drawing");
        service.Undo(receipt.Id);
        Check(Restored() && File.Exists(photo), "restore a moved drawing folder");

        var odd = Directory.CreateDirectory(Path.Combine(folder, "Odd")).FullName;
        File.WriteAllText(Path.Combine(odd, "Map.png"), "map");
        string[] Image(string path) => ["  0|SECTION", "  2|OBJECTS", "  0|IMAGEDEF", "  1|" + path, "  0|ENDSEC"];
        void Write(string name, byte[] content) => File.WriteAllBytes(Path.Combine(odd, name), content);
        Write("regional.dxf", Encoding.Latin1.GetBytes(Drawing("AC1015", ["  0|SECTION", "  2|ENTITIES", "  0|TEXT", "  1|Café", "  0|ENDSEC", .. Image("Map.png")])));
        Write("accent.dxf", Encoding.Latin1.GetBytes(Drawing("AC1015", Image("Café.png"))));
        Write("broken code.dxf", Encoding.UTF8.GetBytes(Drawing("AC1015", Image("\\U+D83DMap.png"))));
        Write("asian.dxf", Encoding.UTF8.GetBytes(Drawing("AC1015", Image("\\M+18140.png"))));
        Write("binary.dxf", "AutoCAD Binary DXF\r\n\u001a\0"u8.ToArray());
        Write("cut.dxf", Encoding.UTF8.GetBytes(Drawing("AC1027", Image("Map.png")).Replace("  0\r\nEOF\r\n", "")));
        Write("words.dxf", "hello\r\nworld\r\n"u8.ToArray());
        Write("empty.dxf", []);
        var result = new Scanner().Inspect(odd, [odd]);
        Check(result.Issues.Count == 7 && result.Findings.Count == 2 && result.Findings.All(f => f.Exists) &&
            result.Findings.Single(f => f.Project.EndsWith("regional.dxf", StringComparison.Ordinal)).Link.Uncertain,
            "report coded, binary, cut and damaged drawings");
        Check(Planner.Preview(new Scanner().Inspect(Path.Combine(odd, "Map.png"), [odd]), Path.Combine(odd, "New.png")) is { Updates: 0, Manual: 2 },
            "never edit a regional or incomplete drawing");
    }

    static byte[] Beat(string version, Encoding encoding, string[] samples, byte[]? extra = null, int trim = 0)
    {
        using var events = new MemoryStream();
        void Text(byte id, byte[] value)
        {
            events.WriteByte(id);
            int n = value.Length;
            for (; n > 127; n >>= 7) events.WriteByte((byte)(n & 127 | 128));
            events.WriteByte((byte)n);
            events.Write(value);
        }
        Text(199, Encoding.ASCII.GetBytes(version + "\0"));
        // One event of each size, with values that look like other event numbers.
        events.Write([9, 196, 64, 196, 196, 159, 196, 196, 196, 196]);
        if (extra != null) events.Write(extra);
        foreach (var sample in samples)
        {
            Text(213, Enumerable.Repeat((byte)196, 300).ToArray());
            Text(196, encoding.GetBytes(sample + "\0"));
        }
        using var file = new MemoryStream();
        using var output = new BinaryWriter(file);
        output.Write("FLhd"u8);
        output.Write(6);
        output.Write([0, 0, 1, 0, 96, 0]);
        output.Write("FLdt"u8);
        output.Write((int)events.Length);
        output.Write(events.ToArray());
        return file.ToArray()[..^trim];
    }

    static void TestFlStudio(string folder)
    {
        var kit = Directory.CreateDirectory(Path.Combine(folder, "Kit")).FullName;
        var kick = Path.Combine(kit, "Kick é.wav");
        var snare = Path.Combine(kit, "Snare.wav");
        File.WriteAllText(kick, "kick");
        File.WriteAllText(snare, "snare");
        const string Stock = "%FLStudioFactoryData%\\Data\\Patches\\Packs\\Kick.wav";
        // Extended events of all four sizes. Each value would derail a fixed-size reader.
        byte[] extended = [172, 1, 1, 0, 0xC0, 3, 196, 196, 196, 172, 1, 0, 0, 0x80, 196, 196, 196, 196,
            172, 1, 0, 0, 0x40, 196, 196, 172, 1, 0, 0, 0, 196];
        void Write(string name, byte[] data) => File.WriteAllBytes(Path.Combine(folder, name), data);
        Write("New.flp", Beat("25.2.5.5055", Encoding.Unicode, [kick, Stock, snare], extended));
        Write("Middle.flp", Beat("20.8.4", Encoding.Unicode, [kick]));
        Write("Old.flp", Beat("10.0.9", Encoding.ASCII, ["Kit/Snare.wav"]));
        var scan = new Scanner().Inspect(kit, [folder]);
        Check(scan.Issues.Count == 0 && scan.Projects == 3 && scan.Findings.Count == 4 && scan.Findings.All(f => f.Exists && f.Link.Uncertain),
            "FL Studio samples in old, current and extended projects");
        var plan = Planner.Preview(scan, Path.Combine(folder, "Drums"));
        Check(plan.Updates == 0 && plan.Manual == 4 && Reports.ReviewTip("FL Studio") != null, "FL Studio projects are check only");
        Reject<InvalidDataException>(() => ProjectPackage.Preview(Path.Combine(folder, "New.flp"), Path.Combine(folder, "..", "Beat copy")),
            "refuse to collect an FL Studio project");

        Write("Cut.flp", Beat("25.2.5", Encoding.Unicode, [kick], trim: 5));
        Write("User folder.flp", Beat("21.0.3", Encoding.Unicode, ["%FLStudioUserData%\\Mine.wav", snare]));
        Write("Regional.flp", Beat("10.0.9", Encoding.Latin1, [kick]));
        Write("No version.flp", Beat("?", Encoding.Unicode, [kick]));
        Write("Other.flp", "RIFF, not a project at all"u8.ToArray());
        var issues = new Scanner().Inspect(kit, [folder]);
        Check(issues.Issues.Select(i => Path.GetFileNameWithoutExtension(i.Path)).Order(StringComparer.Ordinal)
            .SequenceEqual(["Cut", "No version", "Other", "Regional", "User folder"]) && issues.Findings.Count == 5,
            "report damaged projects and samples Relink cannot place");
    }
}
