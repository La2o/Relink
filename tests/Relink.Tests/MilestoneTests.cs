using Relink.Core;
using Relink.Desktop;

internal static partial class Program
{
    static void TestMilestone(string root)
    {
        var updates = new Updates(Path.Combine(root, "preferences"));
        Check(Updates.Current == "v2.2.0" && !updates.Enabled && !updates.Due, "version and opt-in defaults");
        updates.SetEnabled(true);
        Check(updates.Enabled && !updates.Due, "no repeated daily update requests");
        File.SetLastWriteTimeUtc(Path.Combine(root, "preferences", "updates.enabled"), DateTime.UtcNow.AddDays(-2));
        Check(updates.Due, "automatic check due after a day");
        updates.SetEnabled(false);
        Check(!updates.Due && !updates.Enabled, "opt out persists");
        const string release = """
            {"tag_name":"v1.0.0-rc.2","draft":false,"prerelease":false,"assets":[
              {"name":"Relink-Windows-x64-Setup.exe","state":"uploaded"},
              {"name":"Relink-Windows-x64.zip","state":"uploaded"},
              {"name":"Relink-macOS-arm64.dmg","state":"uploaded"},
              {"name":"Relink-macOS-x64.dmg","state":"uploaded"},
              {"name":"Relink-Linux-x64.deb","state":"uploaded"},
              {"name":"Relink-Linux-x64.AppImage","state":"uploaded"},
              {"name":"SHA256SUMS.txt","state":"uploaded"}]}
            """;
        string Tag(string version) => release.Replace("v1.0.0-rc.2", version);
        string feed = "[" + string.Join(",", release, Tag("v1.0.0-rc.10"), Tag("v9.0.0").Replace("false", "true"),
            Tag("v8.0.0").Replace("uploaded", "pending"), Tag("v7.0.0").Replace("SHA256SUMS.txt", "notes"),
            Tag("v2.2.0/../fake"), Tag("v1.0.0-rc.1")) + "]";
        Check(Updates.FindNewer("v1.0.0-rc.1", feed) == "v1.0.0-rc.10", "release metadata, numeric version order and valid assets");
        Check(Updates.FindNewer("v1.0.0-rc.1", "[" + release + "," + Tag("v1.0.0") + "]") == "v1.0.0",
            "stable version supersedes release candidate");
        Check(Updates.FindNewer("v1.0.0", feed) == null, "skip old releases");
        var previews = Tag("v2.3.0-rc.2") + "," + Tag("v1.2.0").Replace("\"prerelease\":false", "\"prerelease\":true");
        Check(Updates.FindNewer(Updates.Current, "[" + previews + "]") == null, "stable builds ignore previews");
        Check(Updates.FindNewer(Updates.Current, "[" + previews + "," + Tag("v2.2.1") + "]") == "v2.2.1",
            "select latest complete stable download");
        Reject<InvalidDataException>(() => Updates.FindNewer(Updates.Current, "[]"), "empty feed is inconclusive");
        foreach (var (platform, missing) in new[] {
            ("win-x64", "Relink-Windows-x64-Setup.exe"), ("osx-arm64", "Relink-macOS-arm64.dmg"),
            ("osx-x64", "Relink-macOS-x64.dmg"), ("linux-x64", "Relink-Linux-x64.deb"),
            ("linux-x64", "Relink-Linux-x64.AppImage") })
        {
            var partial = "[" + Tag("v2.2.1") + "," + Tag("v2.2.2").Replace(missing, "other") + "]";
            Check(Updates.FindNewer(Updates.Current, partial, platform) == "v2.2.1", $"skip update missing {missing}");
        }
        Check(Path.IsPathFullyQualified(Paths.DataFolder) && new Migrations().HistoryDirectory ==
            Path.Combine(Paths.DataFolder, "History"), "persistent user history for this platform");
        var audioProject = Path.Combine(root, "recording.rpp");
        File.WriteAllText(Path.Combine(root, "track.ogg"), "audio");
        File.WriteAllText(audioProject, """
            <REAPER_PROJECT 0.1 "7.18" 0
              <TRACK
                <ITEM
                  <SOURCE VORBIS
                    FILE "track.ogg"
                  >
                >
              >
            >
            """);
        var copy = ProjectPackage.Preview(audioProject, Path.Combine(root, "track copy")).Copy();
        Check(copy.Files.Length == 2 && copy.UpdatedLinks == 1 &&
            new Scanner().Inspect(copy.Destination, [copy.Destination]).Findings.Single().Exists,
            "REAPER Vorbis file included and linked in verified copy");
        var sets = Directory.CreateDirectory(Path.Combine(root, "Live 9")).FullName;
        var audio = Path.Combine(Directory.CreateDirectory(Path.Combine(sets, "Samples", "Imported")).FullName, "Crash.wav");
        File.WriteAllText(audio, "sample");
        File.WriteAllText(Path.Combine(sets, "archive.als"), """
            <Ableton><FileRef><HasRelativePath Value="true"/><RelativePathType Value="3"/>
            <RelativePath><RelativePathElement Dir="Samples"/><RelativePathElement Dir="Imported"/></RelativePath>
            <Name Value="Crash.wav"/><Data>0000</Data>
            <SearchHint><PathHint><RelativePathElement Dir="Elsewhere"/></PathHint></SearchHint>
            </FileRef></Ableton>
            """);
        var scan = new Scanner().Inspect(audio, [sets]);
        Check(scan.Findings.Single().Link.Uncertain && scan.Findings.Single().Exists &&
            Planner.Preview(scan, Path.Combine(sets, "Drum.wav")).Updates == 0, "legacy Ableton paths ignore search hints and require manual review");
    }
}
