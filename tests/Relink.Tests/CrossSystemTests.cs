using Relink.Core;
using System.IO.Compression;
using System.Text;

internal static partial class Program
{
    // Projects from a Mac when testing on Windows. Projects from Windows everywhere else.
    static string Abroad(string path) => OperatingSystem.IsWindows() ? "/Users/ana/Media/" + path : @"D:\Media\" + path.Replace('/', '\\');

    static void TestCrossSystem(string root)
    {
        bool windows = OperatingSystem.IsWindows();
        var home = Directory.CreateDirectory(Path.Combine(root, "Other system")).FullName;
        string Dir(string name) => Directory.CreateDirectory(Path.Combine(home, name)).FullName;
        var service = new Migrations(Path.Combine(home, "History"));
        string canonical = windows ? "/Users/ana/Media" : "D:/Media";

        Check(Paths.Foreign(Abroad("Day 1/../Song.wav")) == canonical + "/Song.wav" &&
            Paths.Foreign(canonical) == canonical && Paths.Foreign(canonical + "/") == canonical, "normalize a path from another system");
        Check(new[] { "Song.wav", "../Song.wav", "", "//server/share/x.wav", @"\\server\share\x.wav", "https://example.org/x.wav",
            Path.Combine(home, "x.wav"), Abroad("bad\nname.wav") }.All(p => Paths.Foreign(p) == null), "leave local, network and web paths alone");

        // Every repairable format, with the file names Windows and Mac can disagree about.
        var projects = Dir("Projects");
        var media = Dir("Media");
        Directory.CreateDirectory(Path.Combine(media, "Day 1"));
        foreach (var name in new[] { "Day 1/Song.wav", "Day 1/Clip.mov", "Day 1/Cover.png", "Day 1/Paint.mtl" })
            File.WriteAllText(Path.Combine(media, name), name);
        string song = Abroad("Day 1/Song.wav"), clip = Abroad("Day 1/Clip.mov"), cover = Abroad("Day 1/Cover.png");
        string uri = "file:///" + cover.TrimStart('/').Replace('\\', '/').Replace(" ", "%20");
        void Write(string name, string text) => File.WriteAllText(Path.Combine(projects, name), text.ReplaceLineEndings("\r\n"), new UTF8Encoding(false));
        Write("List.m3u8", song + "\n");
        Write("List.xspf", $"<playlist version='1' xmlns='http://xspf.org/ns/0/'><trackList><track><location>{uri}</location></track></trackList></playlist>");
        Write("Mix.rpp", $"<REAPER_PROJECT 0.1 \"7.18\" 0\n  <TRACK\n    <ITEM\n      <SOURCE WAVE\n        FILE \"{song}\"\n      >\n    >\n  >\n>\n");
        Write("Mix.sesx", $"<!DOCTYPE sesx>\n<sesx version=\"1.9\"><files><file absolutePath=\"{song}\" id=\"0\"/></files></sesx>");
        Write("Edit.prproj", $"<PremiereData><Media><FilePath>{clip}</FilePath></Media></PremiereData>");
        using (var file = File.Create(Path.Combine(projects, "Set.als")))
        using (var zip = new GZipStream(file, CompressionLevel.Optimal))
            zip.Write(Encoding.UTF8.GetBytes($"<Ableton><FileRef><Path Value=\"{song}\"/></FileRef></Ableton>"));
        Write("Edit.fcpxml", $"<fcpxml version=\"1.10\"><resources><asset id=\"r1\" src=\"{uri}\"/></resources></fcpxml>");
        Write("Edit.mlt", $"<mlt><producer><property name=\"resource\">{clip}</property></producer></mlt>");
        Write("Scenes.json", "{\"sources\":[{\"id\":\"image_source\",\"settings\":{\"file\":" +
            System.Text.Json.JsonSerializer.Serialize(cover, RelinkJson.Default.String) + "}}]}");
        Write("Page.html", $"<img src=\"{uri}\">");
        Write("Art.svg", $"<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"{uri}\"/></svg>");
        Write("Model.gltf", $$"""{"asset":{"version":"2.0"},"images":[{"uri":"{{uri}}"}]}""");
        Write("Piano.sfz", $"<region> sample={song}\n");
        Write("Plan.dxf", $"0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n0\nSECTION\n2\nOBJECTS\n0\nIMAGEDEF\n1\n{cover}\n0\nENDSEC\n0\nEOF\n");
        int count = Directory.GetFiles(projects).Length;
        var original = Directory.GetFiles(projects).ToDictionary(p => p, File.ReadAllBytes);

        var health = ProjectHealth.Check(projects);
        Check(health.Issues.Count == 0 && !health.Ready && health.Links.Length == count &&
            health.Links.All(l => l.Status == LinkHealth.Missing && l.Description == "Path from another system"),
            $"report other system paths in {count} formats" + string.Concat(Directory.GetFiles(projects).Except(health.Links.Select(l => l.Original.Project)).Select(p => " " + Path.GetFileName(p))));
        var scan = new Scanner().Inspect(Path.Combine(media, "Day 1", "Song.wav"), [projects]);
        Check(scan.Projects == 0 && scan.Issues.Count == 0 && scan.OtherSystem == count, "say when a project may use the item");
        Reject<IOException>(() => ProjectPackage.Preview(Path.Combine(projects, "List.m3u8"), Path.Combine(home, "Copy")), "never copy a project without its other system files");

        var plan = new LibraryPlan(LibraryMode.Reconnect, projects, [Abroad("")], media);
        Check(plan.Updates == count && plan.ByLocation == count && plan.Manual == 0 && plan.Sources.Single() == canonical,
            "match an old folder from another system" + string.Concat(plan.Links.Where(l => l.Change.Status != Outcome.Update)
                .Select(l => $" {Path.GetFileName(l.Change.Original.Project)}: {l.Reason}")));
        Reject<InvalidOperationException>(() => service.Relocate(plan), "confirm folder matches from another system");
        Check(original.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)), "preview changes nothing");
        var receipt = service.Relocate(plan, trustPaths: true);
        var fixedLinks = ProjectHealth.Check(projects);
        Check(fixedLinks.Links.Length == count && fixedLinks.Links.All(l => l.Original.Exists) &&
            !File.ReadAllText(Path.Combine(projects, "List.m3u8")).Contains(canonical), "reconnect every format to files here");
        service.Undo(receipt.Id);
        Check(original.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)), "other system undo is byte-exact");

        // The whole old drive, a neighboring folder and a missing file.
        var drive = windows ? "/Users/ana" : @"d:\";
        Check(new LibraryPlan(LibraryMode.Reconnect, projects, [drive], home).Updates == count, "reconnect a whole drive or home folder");
        Check(new LibraryPlan(LibraryMode.Reconnect, projects, [Abroad("")[..^3]], media).Links.Count == 0, "never match part of a folder name");
        var empty = new LibraryPlan(LibraryMode.Reconnect, projects, [Abroad("")], Dir("Empty"));
        Check(empty.Updates == 0 && empty.Manual == count, "leave links alone when the new file is missing");
        Reject<ArgumentException>(() => new LibraryPlan(LibraryMode.Reconnect, projects, ["Media"], media), "require a full old location");

        // Case and accents. Two equally close names are never guessed.
        var names = Dir("Names");
        var disk = Dir("Disk");
        Directory.CreateDirectory(Path.Combine(disk, "CAFE\u0301"));
        File.WriteAllText(Path.Combine(disk, "CAFE\u0301", "intro.WAV"), "x");
        File.WriteAllText(Path.Combine(names, "A.m3u8"), Abroad("Caf\u00e9/Intro.wav") + "\n");
        var close = new LibraryPlan(LibraryMode.Reconnect, names, [Abroad("")], disk);
        Check(close.Updates == 1 && File.Exists(close.Links[0].Change.AssetAfter), "match names that differ in case or accents");
        var search = Recovery.Find(names, disk);
        Check(search.Files.Single() is { Single: true } match && search.Suggest(match.Links[0], match.Matches[0].Path) != null &&
            search.UnavailableDrives.Length == 0, "find a file from another system by name");
        var repaired = service.Repair(search, search.Singles());
        Check(new Scanner().Inspect(search.Files[0].Matches[0].Path, [names]).Findings.Single().Exists, "repair a file from another system");
        service.Undo(repaired.Id);
        File.WriteAllText(Path.Combine(disk, "CAFE\u0301", "Twin.wav"), "1");
        File.WriteAllText(Path.Combine(disk, "CAFE\u0301", "TWIN.wav"), "2");
        if (Directory.GetFiles(Path.Combine(disk, "CAFE\u0301")).Length == 3)
        {
            File.WriteAllText(Path.Combine(names, "A.m3u8"), Abroad("Caf\u00e9/twin.wav") + "\n");
            Check(new LibraryPlan(LibraryMode.Reconnect, names, [Abroad("")], disk).Updates == 0, "skip two names that are equally close");
        }

        // A relative path keeps its automatic repair when the same project also stores one from another system.
        var pair = Dir("Pair");
        File.WriteAllText(Path.Combine(pair, "Mix.sesx"), $"<sesx><files><file absolutePath=\"{Abroad("Song.wav")}\" relativePath=\"Lost/Song.wav\"/></files></sesx>");
        var both = Recovery.Find(pair, media);
        Check(both.Files.Count == 2 && both.Files.Count(f => f.Single) == 1 && Paths.Foreign(both.Files.Single(f => f.Single).Original) == null,
            "review the second copy of a path");
        var rooted = Dir("Rooted");
        File.WriteAllText(Path.Combine(rooted, "Edit.kdenlive"), $"<mlt root=\"{Abroad("")}\"><producer><property name=\"resource\">Day 1/Clip.mov</property></producer></mlt>");
        var based = new LibraryPlan(LibraryMode.Reconnect, rooted, [Abroad("")], media);
        Check(based.Links.Single().Change is { Status: Outcome.Review } change && File.Exists(change.AssetAfter), "never write a path relative to a folder on another system");

        // Windows would open /Users/... on the current drive.
        if (windows)
        {
            var real = Path.Combine(media, "Day 1", "Song.wav");
            File.WriteAllText(Path.Combine(names, "A.m3u8"), real[2..].Replace('\\', '/') + "\n");
            Check(!ProjectHealth.Check(names).Links.Single().Original.Exists, "never look up another system’s path on this drive");
        }
        var cache = new ProjectIndex(Path.Combine(home, "Index"));
        var target = Path.Combine(media, "Day 1", "Song.wav");
        new Scanner().Inspect(target, [projects], index: cache);
        var again = new Scanner().Inspect(target, [projects], index: cache);
        Check(again.Reused == count && again.OtherSystem == count, "saved links keep other system paths");
    }
}
