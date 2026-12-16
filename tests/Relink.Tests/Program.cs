using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Threading;
using Relink.Core;
using Relink.Desktop;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    static int passed;
    static void Check(bool condition, string test)
    {
        if (!condition) throw new Exception($"FAIL {test}");
        Console.WriteLine($"PASS {test}");
        passed++;
    }
    static void Reject<T>(Action action, string test) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, test); return; }
        Check(false, test);
    }

    [STAThread]
    static void Main(string[] args)
    {
        var root = Directory.CreateTempSubdirectory("Relink-tests-");
        try { Run(root.FullName); }
        finally { root.Delete(true); }
        var examples = Path.Combine(AppContext.BaseDirectory, "Examples");
        var scan = new Scanner().Inspect(Path.Combine(examples, "Assets", "Music"), [examples]);
        Check(scan.Issues.Count == 0 && scan.Projects == 15 && scan.Findings.Count == 36
            && scan.Assets == 9 && scan.Findings.All(f => f.Exists), "sample workspace");
        if (args.Length > 0)
        {
            var ui = Directory.CreateTempSubdirectory("Relink-ui-");
            try { Render(scan, args[0], new Migrations(Path.Combine(ui.FullName, "History"))); }
            finally { ui.Delete(true); }
        }
        Console.WriteLine($"{passed} checks passed.");
    }

    static void Render(Scan scan, string dir, Migrations service)
    {
        Directory.CreateDirectory(dir);
        AppBuilder.Configure<App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        var window = new MainWindow(autoStart: false, service: service);
        window.ShowScan(scan, true);
        window.Show();
        void Frame(string name)
        {
            Dispatcher.UIThread.RunJobs();
            using var bitmap = window.CaptureRenderedFrame()!;
            bitmap.Save(Path.Combine(dir, name + ".png"));
            Check(bitmap.PixelSize.Width >= 740, name);
        }
        Frame("Overview");
        var controls = window.GetVisualDescendants().OfType<TextBlock>();
        var logo = controls.First(t => t.Text == "Relink").FindAncestorOfType<StackPanel>()!.Children[0];
        using (var bmp = new RenderTargetBitmap(new(256, 256), new(96 * 256 / logo.Bounds.Width, 96 * 256 / logo.Bounds.Height)))
        {
            bmp.Render(logo);
            using var png = new MemoryStream();
            bmp.Save(png);
            using var icon = new BinaryWriter(File.Create(Path.Combine(dir, "Relink.ico")));
            icon.Write(new byte[] { 0,0,1,0,1,0,0,0,0,0,1,0,32,0 });
            icon.Write((int)png.Length);
            icon.Write(22);
            icon.Write(png.ToArray());
        }
        void Click(string title)
        {
            var label = controls.First(t => t.Text == title);
            var point = label.TranslatePoint(new Point(3, 6), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Click("Premiere Pro");
        Frame("Projects");
        Check(controls.Any(t => t.Text == "Launch film.prproj"), "expand real project list");
        Click("Preview changes");
        Frame("Move");
        Check(controls.Any(t => t.Text == "Create migration plan"), "open simulation");
        Click("Try on a copy");
        Frame("Trial");
        Click("Review repair");
        Frame("Review");
        Check(!controls.Single(t => t.Text == "Move and repair").IsEffectivelyEnabled, "unresolved paths require consent");
        Click("Continue with these items left for manual review");
        Click("Move and repair");
        void AwaitScreen(string title)
        {
            for (int n = 0; n < 500 && !controls.Any(t => t.Text == title); n++)
            {
                Thread.Sleep(10);
                Dispatcher.UIThread.RunJobs();
            }
            if (!controls.Any(t => t.Text == title))
                throw new Exception("Unexpected screen: " + string.Join(" | ", controls.Select(t => t.Text)));
            Frame(title);
        }
        AwaitScreen("Repair complete");
        var receipt = service.History().Single();
        Check(receipt.State == MoveState.Applied && receipt.Updates == 31 && Directory.Exists(scan.Target), "interactive trial preserves shipped example");
        Click("History");
        Frame("History");
        Click("Undo");
        Frame("Undo");
        Click("Restore and undo");
        AwaitScreen("Undo complete");
        Check(service.History().Single().State == MoveState.Undone, "interactive undo from history");
        window.Width = 740;
        window.Height = 540;
        window.ShowScan(scan, true);
        Frame("Compact");
        Click("Scan folders");
        Frame("Folders");
        Check(controls.Any(t => t.Text == "Add folder"), "open scope editor");
        window.Close();
    }

    static void Run(string root)
    {
        string FileIn(string name) => Path.GetFullPath(Path.Combine(root, name));
        var folder = Directory.CreateDirectory(FileIn("Music")).FullName;
        var asset = FileIn("Music/Blue Note.wav");
        File.WriteAllText(asset, "untouched");
        var scanner = new Scanner();
        void Gzip(string path, string value)
        {
            using var zip = new GZipStream(File.Create(FileIn(path)), CompressionMode.Compress);
            zip.Write(Encoding.UTF8.GetBytes(value));
        }
        Gzip("film.prproj", $"<PremiereData><Media><FilePath>{asset}</FilePath><ActualMediaFilePath>{asset}</ActualMediaFilePath></Media></PremiereData>");
        Gzip("song.als", $"""
            <Ableton><FileRef><Path Value="{asset}"/><RelativePathType Value="3"/>
            <RelativePath Value="Music/Blue Note.wav"/></FileRef>
            <FileRef><RelativePathType Value="1"/><RelativePath Value="Music/Pack.aif"/></FileRef></Ableton>
            """);
        File.WriteAllText(FileIn("scene.json"), JsonSerializer.Serialize(new
        {
            sources = new[] { new { id = "ffmpeg_source", settings = new { local_file = asset } } }
        }));
        File.WriteAllText(FileIn("unrelated.json"), JsonSerializer.Serialize(new { path = asset }));
        File.WriteAllText(FileIn("site.html"), """
            <audio src="Music/Blue%20Note.wav?v=3#clip"></audio>
            <audio src="Music/Blue%20Note.wav?v=3#clip"></audio>
            <a href="https://example.org/Music/foo"></a><a href="//example.org/foo"></a>
            <img src="Music2/pic.jpg"><a href="#anchor"></a>
            """);
        File.WriteAllText(FileIn("site.css"), "/* url(Music/comment.png) */ audio {background:url('Music/Blue Note.wav')}");
        File.WriteAllText(FileIn("Music/local.html"), "<audio src='Blue%20Note.wav'></audio><a href='../site.html'></a>");
        using (var zstd = new ZstdSharp.Compressor())
            File.WriteAllBytes(FileIn("model.blend"), zstd.Wrap("BLENDER-v403\0//Music/Blue Note.wav\0"u8.ToArray()).ToArray());
        var scan = scanner.Inspect(asset, [root, root, folder]);
        Check(scan.Issues.Count == 0 && scan.Projects == 7, "file scan, overlapping roots, gzip, Zstandard, OBS and web");
        Check(scan.Findings.Count == 9 && scan.Findings.All(f => f.Asset == asset), "stored fields and duplicate suppression");
        Check(!Paths.Inside(FileIn("Music2"), folder), "path boundaries");
        var newPath = FileIn("New folder");
        var plan = Planner.Preview(scanner.Inspect(folder, [root]), newPath);
        Check(plan.Scan.Outgoing.Count == 1 && plan.Scan.Findings.Count == 9, "inbound and outbound links counted separately");
        var project = scanner.Inspect(FileIn("film.prproj"), [root]);
        Check(project.Projects == 0 && project.Outgoing.Count == 2, "a project does not depend on itself");
        Check(plan.Preserved == 2 && plan.Updates == 7, "relative links moving together and outgoing links");
        Check(plan.Changes.Single(c => c.Original.Format == "Blender").Status == Outcome.Review, "heuristic match");
        Check(plan.Changes.Any(c => c.ProposedValue == "New%20folder/Blue%20Note.wav?v=3#clip"), "URL encoding and suffix");
        Check(plan.Changes.All(c => Paths.Comparer.Equals(c.AssetAfter, Paths.Resolve(c.ProjectAfter,
            c.Original.Link with { Value = c.ProposedValue }))), "new references resolve to intended assets");
        TestMigration(root, plan);
        Check(Paths.Resolve(FileIn("site.html"), Paths.Local(new Uri(asset).AbsoluteUri, "file")) == asset, "file URI");
        Reject<ArgumentException>(() => Planner.Preview(scan, asset), "identical destination");
        Reject<ArgumentException>(() => Planner.Preview(plan.Scan, FileIn("Music/child")), "nested destination");
        Reject<ArgumentException>(() => Planner.Preview(scan, FileIn("song.als")), "collision");
        var save = FileIn("move.plan.json");
        Reports.Save(save, plan);
        using var json = JsonDocument.Parse(File.ReadAllText(save));
        Check(json.RootElement.GetProperty("simulationOnly").GetBoolean(), "JSON plan");
        Reject<IOException>(() => Reports.Save(asset, plan), "no overwrite");
        Check(File.ReadAllText(asset) == "untouched" && !Path.Exists(newPath), "simulation is read-only");
        File.WriteAllText(FileIn("bad.als"), "<!DOCTYPE x SYSTEM 'dummy'><x/>");
        File.WriteAllText(FileIn("bad.json"), "{");
        File.WriteAllText(FileIn("missing.html"), "<img src='Music/missing.png'>");
        var partial = scanner.Inspect(folder, [root, FileIn("missing-root")]);
        Check(partial.Issues.Count == 3 && partial.Findings.Count == 10, "bad input and missing root isolation");
        Check(Planner.Preview(partial, newPath).Changes.Count(c => c.Status == Outcome.Missing) == 1, "pre-existing missing links");
        Reject<OperationCanceledException>(() => scanner.Inspect(folder, [root], new CancellationToken(true)), "cancellation");
    }
}
