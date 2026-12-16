using System.Text.Json;
using Relink.Core;

internal static partial class Program
{
    sealed class CopyObserver(Action<CopyProgress> report) : IProgress<CopyProgress>
    {
        public void Report(CopyProgress value) => report(value);
    }

    static void TestPackage(string root)
    {
        var source = Directory.CreateDirectory(Path.Combine(root, "package source")).FullName;
        var parent = Directory.CreateDirectory(Path.Combine(root, "destination")).FullName;
        string At(string path) => Path.GetFullPath(path, source);
        string Target(string path) => Path.GetFullPath(path, parent);
        Directory.CreateDirectory(At("audio"));
        Directory.CreateDirectory(At("still"));
        File.WriteAllText(At("audio/intro.wav"), "first");
        File.WriteAllText(At("still/intro.wav"), "second");
        File.WriteAllText(At("audio/عنوان.png"), "picture");
        File.WriteAllText(At("unrelated.txt"), "ignore");
        File.WriteAllText(At("layout.css"), "p{background:url('audio/عنوان.png?style=1#main')}");
        File.WriteAllText(At("other.html"), "<a href='index.html'>back</a><audio src='audio/intro.wav'></audio>");
        var project = At("index.html");
        File.WriteAllText(project, """
            <link href="layout.css"><a href="other.html">second</a>
            <audio src="audio/intro.wav"></audio><audio src="still/intro.wav"></audio>
            <a href="https://example.org/path">web site</a>
            """);
        var original = Directory.GetFiles(source, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        var destination = Target("Web copy");
        var preview = ProjectPackage.Preview(project, destination);
        Check(preview.Files.Length == 6 && !preview.Verified && !Path.Exists(destination) &&
            preview.Files.All(f => !f.Source.EndsWith("unrelated.txt")), "read-only packaging follows nested links, cycles and shared files");
        Check(preview.Confirmation == ProjectPackage.Preview(project, destination).Confirmation &&
            preview.Confirmation != ProjectPackage.Preview(project, Target("another")).Confirmation,
            "confirmation bound to file list and destination");
        var result = preview.Copy();
        var scan = new Scanner().Inspect(destination, [destination]);
        Check(result.Verified && result.Files.Length == 6 && scan.Outgoing.Count == 0 &&
            scan.Findings.Count == 7 && scan.Findings.All(f => f.Exists), "verify all copied project links stay in the package");
        Check(File.ReadAllText(Target("Web copy/Media/intro.wav")) == "first" &&
            File.ReadAllText(Target("Web copy/Media/intro (2).wav")) == "second" &&
            File.ReadAllText(Target("Web copy/Media/layout.css")).Contains("?style=1#main") &&
            File.ReadAllText(Target("Web copy/index.html")).Contains("https://example.org/path"),
            "duplicate names, URL suffixes, non-ASCII names and remote links");
        Check(original.All(e => File.ReadAllBytes(e.Key).SequenceEqual(e.Value)), "collection leaves all original bytes intact");
        Reject<IOException>(() => preview.Copy(), "never overwrite a completed copy");
        Reject<IOException>(() => ProjectPackage.Preview(project, source), "refuse existing directory");
        File.WriteAllText(At("bad.html"), "<img src='not-here.jpg'>");
        Reject<IOException>(() => ProjectPackage.Preview(At("bad.html"), Target("missing")), "block missing file before staging");
        Reject<InvalidDataException>(() => ProjectPackage.Preview(At("unrelated.txt"), Target("other")), "unsupported project refused");
        var obs = At("scene.json");
        var quoted = JsonSerializer.Serialize(At("audio/intro.wav"), RelinkJson.Default.String);
        File.WriteAllText(obs, """{"sources":[{"id":"movie","settings":{"local_file":""" + quoted + "}}]}");
        var obsCopy = ProjectPackage.Preview(obs, Target("scene copy")).Copy();
        Check(new Scanner().Inspect(obsCopy.Destination, [obsCopy.Destination]).Findings.Single().Exists,
            "absolute links point to final destination instead of staging directory");
        var pending = ProjectPackage.Preview(project, Target("stopped"));
        File.AppendAllText(At("audio/intro.wav"), "extra");
        Reject<IOException>(() => pending.Copy(), "changed media blocks stale copy");
        pending = ProjectPackage.Preview(project, Target("stopped"));
        var oldTime = File.GetLastWriteTimeUtc(project);
        File.WriteAllText(project, File.ReadAllText(project).Replace("second", "edited"));
        File.SetLastWriteTimeUtc(project, oldTime);
        Reject<IOException>(() => pending.Copy(), "changed project with same timestamp and size blocks stale copy");
        pending = ProjectPackage.Preview(project, Target("stopped"));
        using var cancel = new CancellationTokenSource();
        Reject<OperationCanceledException>(() => pending.Copy(cancel.Token, new CopyObserver(p =>
        {
            if (p.Number == 2) cancel.Cancel();
        })), "cancel partially written package");
        Reject<IOException>(() => pending.Copy(progress: new CopyObserver(p =>
        {
            if (p.Verifying && p.Number == 1)
                File.AppendAllText(Path.Combine(Directory.GetDirectories(parent, ".relink-*").Single(), p.File), "damaged");
        })), "read-back verification catches altered output");
        Check(!Path.Exists(pending.Destination) && Directory.GetDirectories(parent, ".relink-*").Length == 0,
            "clean partial files on failure and cancellation");
        Reject<IOException>(() => pending.Copy(progress: new CopyObserver(p =>
        {
            if (p.Verifying && p.Number == p.Count)
            {
                Directory.CreateDirectory(pending.Destination);
                File.WriteAllText(Path.Combine(pending.Destination, "keep"), "mine");
            }
        })), "protect folder created during transfer");
        Check(File.ReadAllText(Target("stopped/keep")) == "mine" && Directory.GetDirectories(parent, ".relink-*").Length == 0,
            "late conflict preserves unrelated files and cleans staging");
    }
}
