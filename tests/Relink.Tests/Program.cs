using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Media;
using Avalonia.Automation;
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
        Check(!JsonSerializer.IsReflectionEnabledByDefault, "run without reflection-based JSON");
        if (args.Contains("--native"))
            Check(!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported, "running the natively compiled tests");
        if (args is ["--live-feed"])
        {
            var offline = new Updates(Directory.CreateTempSubdirectory("Relink-feed-").FullName);
            var result = offline.Check().GetAwaiter().GetResult();
            Console.WriteLine($"Installed {Updates.Current}, newer release {result ?? "none"}");
            return;
        }
        var root = Directory.CreateTempSubdirectory("Relink-tests-");
        FormatStore.Current = new(Path.Combine(root.FullName, "formats"));
        try
        {
            if (args is ["--cross-drive", var other])
            {
                if (Path.GetPathRoot(root.FullName) == Path.GetPathRoot(Path.GetFullPath(other)))
                    throw new IOException("Supply a folder on another drive.");
                var trial = Directory.CreateDirectory(Path.Combine(other, "library-test-" + Guid.NewGuid().ToString("N")));
                try { TestLibrary(root.FullName, trial.FullName); }
                finally { trial.Delete(true); }
                Console.WriteLine($"{passed} cross-drive checks passed.");
                return;
            }
            if (args.Contains("--benchmark")) { BenchmarkIndex(root.FullName); return; }
            Run(root.FullName);
            TestRecovery(root.FullName);
            TestIndex(root.FullName);
            TestPackage(root.FullName);
            TestMilestone(root.FullName);
            TestHealth(root.FullName);
            TestDuplicates(root.FullName);
            TestLibrary(root.FullName);
            TestMediaFormats(root.FullName);
            TestDesign(root.FullName);
            TestRoadmapFormats(root.FullName);
            TestCrossSystem(root.FullName);
            TestWriting(root.FullName);
            TestAdobe(root.FullName);
            TestOffice(root.FullName);
            TestFormats(root.FullName);
            TestBuilder(root.FullName);
            TestPackUpdates(root.FullName);
            TestTrace(root.FullName);
        }
        finally { root.Delete(true); }
        var examples = Path.Combine(AppContext.BaseDirectory, "Examples");
        var scan = new Scanner().Inspect(Path.Combine(examples, "Assets", "Music"), [examples]);
        Check(scan.Issues.Count == 0 && scan.Projects == 20 && scan.Findings.Count == 41
            && scan.Assets == 9 && scan.Findings.All(f => f.Exists), "sample workspace");
        if (args.Length > 0)
        {
            var ui = Directory.CreateTempSubdirectory("Relink-ui-");
            FormatStore.Current = new(Path.Combine(ui.FullName, "formats"));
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
        window.Welcome();
        window.Show();
        void Frame(string name)
        {
            Dispatcher.UIThread.RunJobs();
            using var bitmap = window.CaptureRenderedFrame()!;
            bitmap.Save(Path.Combine(dir, name + ".png"));
            Check(bitmap.PixelSize.Width >= 740, name);
        }
        Frame("Start");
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
        Check(controls.Any(t => t.Text == "Choose a file") && !controls.Any(t => t.Text == "Music"), "start with a choice, not sample results");
        var application = Application.Current!;
        var preference = Path.Combine(Directory.GetParent(service.HistoryDirectory)!.FullName, "appearance.txt");
        Check(window.Title == "Relink " + Updates.Current && application.RequestedThemeVariant == ThemeVariant.Default,
            "title version and default system appearance");
        Click("About");
        Frame("About");
        Check(controls.Any(t => t.Text?.StartsWith(Updates.Current) == true) &&
            controls.Any(t => t.Text == "Commercial licensing"), "about page shows version and licensing");
        Click("Back to start");
        Click("Settings");
        Click("Dark");
        Frame("Dark settings");
        Check(window.ActualThemeVariant == ThemeVariant.Dark && File.ReadAllText(preference) == "Dark" &&
            ((ISolidColorBrush)window.Background!).Color.R < 40, "dark mode applies and saves");
        Click("Done");
        Frame("Dark");
        Click("About");
        Frame("Dark about");
        Click("Back to start");
        application.RequestedThemeVariant = ThemeVariant.Light;
        var repeat = new MainWindow(autoStart: false, service: service);
        Check(application.ActualThemeVariant == ThemeVariant.Dark, "dark preference survives reopening");
        repeat.Close();
        var menu = new MainWindow(autoStart: false, service: service);
        menu.Show();
        bool Says(string text) => menu.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);
        menu.Inspect([scan.Target, dir]);
        Dispatcher.UIThread.RunJobs();
        Check(Says("Choose one file or folder at a time."), "file manager menu takes one item");
        menu.Inspect([dir]);
        Dispatcher.UIThread.RunJobs();
        Check(Says("Search folders"), "file manager menu opens the chosen item");
        menu.Close();
        var shortcut = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Switch to light mode");
        var buttonPoint = shortcut.TranslatePoint(new Point(15, 15), window)!.Value;
        window.MouseMove(buttonPoint);
        window.MouseDown(buttonPoint, MouseButton.Left);
        window.MouseUp(buttonPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Check(application.ActualThemeVariant == ThemeVariant.Light && File.ReadAllText(preference) == "Light" &&
            ((ISolidColorBrush)window.Background!).Color.R > 200, "home toggle recolors current page");
        Click("Settings");
        Click("System");
        Check(application.RequestedThemeVariant == ThemeVariant.Default && File.ReadAllText(preference) == "System",
            "return to following system theme");
        Click("Done");
        Click("Settings");
        Frame("Settings");
        Check(controls.Any(t => t.Text == "Check now") && controls.Any(t => t.Text == "Relink " + Updates.Current), "manual updates and installed version");
        Click("Turn off");
        Check(controls.Any(t => t.Text == "Faster searches are off"), "index opt out");
        Click("Turn on");
        Click("Done");
        Click("Help");
        Frame("Help");
        Click("Back to start");
        Click("Supported files");
        Frame("Supported files");
        Check(controls.Any(t => t.Text?.Contains(".fcpxml") == true), "explain the supported Final Cut export");
        Check(controls.Any(t => t.Text?.Contains(".flp") == true) && controls.Any(t => t.Text?.Contains(".dxf") == true) &&
            controls.Any(t => t.Text?.Contains(".xspf") == true), "list the newer music and drawing formats");
        Click("Try Adobe example");
        AwaitScreen("Preview a practice move");
        Frame("Creative");
        foreach (var format in new[] { "After Effects", "Photoshop", "Illustrator", "InDesign" })
            Check(controls.Any(t => t.Text == format), "practice shows " + format);
        Click("After Effects");
        Frame("Footage");
        Check(controls.Any(t => t.Text == Reports.ReviewTip("After Effects")), "footage check instructions");
        Click("Preview a practice move");
        Frame("Creative preview");
        Check(controls.Any(t => t.Text == "What would need checking?"), "review practice explains that no files move");
        Check(!controls.Single(t => t.Text == "Review move").IsEffectivelyEnabled &&
            controls.Any(t => t.Text == "Save summary"), "manual checklist without move");
        Click("Back");
        Click("Back");
        Click("Supported files");
        Click("Back to start");
        Frame("Home");
        Click("Try an example");
        AwaitScreen("Preview a practice move");
        Frame("Overview");
        foreach (var format in new[] { "Adobe Audition", "Kdenlive", "Shotcut / MLT", "Final Cut XML", "SFZ instrument" })
            Check(controls.Any(t => t.Text == format), $"practice results include {format}");
        Click("Premiere Pro");
        Frame("Projects");
        Check(controls.Any(t => t.Text == "Launch film.prproj"), "expand real project list");
        Click("Preview a practice move");
        Frame("Move");
        Check(controls.Any(t => t.Text == "Save summary"), "offer a readable summary");
        Click("Review move");
        Frame("Review");
        Check(!controls.Single(t => t.Text == "Move practice files").IsEffectivelyEnabled, "unresolved paths require consent");
        Click("I understand that some links might stop working.");
        Click("Move practice files");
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
        AwaitScreen("Move complete");
        var receipt = service.History().Single();
        Check(receipt.State == MoveState.Applied && receipt.Updates == 36 && Directory.Exists(scan.Target), "interactive trial preserves shipped example");
        Click("All changes");
        Frame("History");
        Click("Undo");
        Frame("Undo");
        Click("Put files back");
        AwaitScreen("Files restored");
        Check(service.History().Single().State == MoveState.Undone, "interactive undo from history");
        Click("Done");
        Click("Find missing files");
        Frame("Recovery");
        Click("Try a repair");
        AwaitScreen("Select single matches");
        Frame("Matches");
        Check(!controls.Single(t => t.Text == "Review repairs").IsEffectivelyEnabled, "no automatic file selection");
        Click("Review");
        Frame("Choose match");
        Click("Use this file");
        Frame("Chosen");
        Check(controls.Any(t => t.Text == "1 file selected"), "explicit match choice");
        Click("Clear selection");
        Click("Select single matches");
        Click("Review repairs");
        Frame("Confirm repair");
        Check(controls.Any(t => t.Text == "Fix 36 links in 17 projects?"), "batch recovery preview excludes Blender");
        Click("Fix selected links");
        AwaitScreen("Links fixed");
        var repair = service.History().First();
        Check(repair.LinksOnly && repair.Manual == 5 && repair.Updates == 36 &&
            Recovery.Find(repair.Source, repair.Destination).Files.SelectMany(f => f.Links).All(f => f.Link.Uncertain),
            "practice recovery fixes all supported links");
        Click("Done");
        Click("Undo changes");
        Frame("Mixed history");
        Click("Undo");
        Frame("Undo repair");
        Click("Restore projects");
        AwaitScreen("Projects restored");
        Check(Recovery.Find(repair.Source, repair.Destination).Files.Sum(f => f.Links.Count) == 41,
            "practice repair undo restores all old paths");
        Click("Done");
        Click("Copy a project");
        Frame("Copy a project");
        Check(!controls.Single(t => t.Text == "Preview copy").IsEffectivelyEnabled, "copy needs a project and destination");
        Click("Try a copy");
        AwaitScreen("Copy and verify");
        Check(!controls.Single(t => t.Text == "Copy and verify").IsEffectivelyEnabled, "explicit file list review");
        Click("I’ve checked the file list.");
        Click("Copy and verify");
        AwaitScreen("Copy verified");
        var copy = Directory.GetDirectories(Path.Combine(Directory.GetParent(service.HistoryDirectory)!.FullName, "Trials"), "Web copy *").Single();
        var copied = new Scanner().Inspect(copy, [copy]);
        Check(copied.Findings.Count == 3 && copied.Findings.All(f => f.Exists) && copied.Outgoing.Count == 0 &&
            service.History().Count() == 2, "practice copy is independent and leaves history alone");
        Click("Done");
        Click("Check project health");
        Frame("Health start");
        Click("Try a check");
        AwaitScreen("Use the identical copy");
        Check(!controls.Single(t => t.Text == "Review fixes").IsEffectivelyEnabled, "health requires explicit choices");
        Click("Use the identical copy");
        Click("Review fixes");
        Frame("Health preview");
        Click("Fix selected links");
        AwaitScreen("Check folder again");
        var checkedFolder = service.History().First();
        Check(checkedFolder.LinksOnly && checkedFolder.Updates == 1, "health repair saved in history");
        Click("Check folder again");
        AwaitScreen("All detected links travel with this folder.");
        Click("Done");
        Click("Undo changes");
        Click("Undo");
        Click("Restore projects");
        AwaitScreen("Projects restored");
        Check(ProjectHealth.Check(checkedFolder.Source).Fixes == 1, "health undo restores the outside link");
        Click("Done");
        Click("Check project health");
        Click("Try duplicates");
        AwaitScreen("Review duplicates");
        Click("Review duplicates");
        Frame("Duplicate media");
        Click("Use this copy");
        Frame("Share preview");
        Check(controls.Any(t => t.Text == "Reconnect 2 links in 2 projects?"), "preview counts affected projects");
        Click("Reconnect projects");
        AwaitScreen("Check folder again");
        var shared = service.History().First();
        Check(shared.Updates == 2 && shared.Projects.Count == 2 &&
            ProjectHealth.Check(shared.Source).MediaGroups.Single().Copies[1].Projects.Length == 0, "share chosen media in practice");
        Click("Undo this repair");
        Click("Restore projects");
        AwaitScreen("Projects restored");
        Check(ProjectHealth.Check(shared.Source).MediaGroups.Single().Copies[1].Projects.Length == 2, "undo sharing from practice");
        Click("Done");
        Click("Copy a project");
        Click("Include identical media only once");
        Click("Try a copy");
        AwaitScreen("20 bytes less media to copy");
        Click("I’ve checked the file list.");
        Click("Copy and verify");
        AwaitScreen("20 bytes less media in this copy.");
        var compact = Directory.GetDirectories(Path.Combine(Directory.GetParent(service.HistoryDirectory)!.FullName, "Trials"), "Concert copy *").Single();
        Check(Directory.GetFiles(Path.Combine(compact, "Media")).Length == 1 && ProjectHealth.Check(compact).Ready,
            "practice compact copy uses one media file");
        Click("Done");
        window.ShowScan(scan with { OtherSystem = 2 });
        Frame("Other system");
        Check(controls.Any(t => t.Text?.StartsWith("2 projects have file locations from another system.") == true), "results mention other systems");
        Click("Reconnect a folder");
        Check(controls.Any(t => t.Text == "Old folder or drive"), "reconnect from the results");
        Click("Back");
        Click("Back");
        Click("Move a library");
        Frame("Library start");
        Click("Move together");
        Frame("Library move");
        Click("Back");
        Click("Copy and reconnect");
        Frame("Library copy");
        Click("Back");
        Click("Reconnect a folder");
        Frame("Library reconnect");
        Click("Back");
        Click("Try reconnecting");
        AwaitScreen("Reconnect links");
        Click("I’ve reviewed the changes.");
        Check(!controls.Single(t => t.Text == "Reconnect links").IsEffectivelyEnabled, "offline paths require extra consent");
        Click("I checked the folder matches without the originals.");
        Click("Reconnect links");
        AwaitScreen("Links fixed");
        var library = service.History().First();
        Check(library.Library == LibraryMode.Reconnect && library.Updates == 2 &&
            ProjectHealth.Check(library.Source).Links.All(l => l.Original.Exists), "reconnect both practice playlists");
        Click("Undo this repair");
        Click("Restore projects");
        AwaitScreen("Projects restored");
        Check(ProjectHealth.Check(library.Source).Links.Count(l => !l.Original.Exists) == 2, "undo whole library in one step");
        Click("Done");
        Click("Supported files");
        Click("Manage formats");
        Frame("Formats");
        Click("Create a pack");
        Frame("Builder");
        Click("Use practice projects");
        AwaitScreen("Review pack");
        Check(!controls.Single(t => t.Text == "Review pack").IsEffectivelyEnabled, "builder starts without any selected fields");
        Click("shots → each item → picture");
        Click("shots → each item → sound");
        Frame("Choose fields");
        Check(controls.Any(t => t.Text == "3 paths   ·   2 of 2 projects") &&
            controls.Any(t => t.Text == "1 path   ·   1 of 2 projects"), "show common and optional fields");
        Check(controls.Any(t => t.Text == "2 selected   ·   5 matching paths"), "builder groups repeated fields");
        Click("Review pack");
        Check(controls.Any(t => t.Text == "Save a copy") && FormatStore.Current.List().Length == 0, "review pack before saving");
        Click("Edit choices");
        Check(controls.Any(t => t.Text == "2 selected   ·   5 matching paths"), "return to selected fields");
        Click("Review pack");
        Click("Add for scanning");
        var created = FormatStore.Current.List().Single();
        Check(!created.Repair && created.Pack.Paths.SequenceEqual(["shots/*/picture", "shots/*/sound"]),
            "builder installs selected fields scan only");
        Click("Manage");
        Click("Allow repairs");
        Click("Create a pack");
        Click("Use practice projects");
        AwaitScreen("Review pack");
        Click("cover");
        Click("shots → each item → sound");
        Click("Review pack");
        Click("Review changes");
        Frame("Update pack");
        Check(controls.Any(t => t.Text == "New fields to check") &&
            controls.Any(t => t.Text == "Fields that will stop being checked") &&
            FormatStore.Current.List().Single().Repair, "show update without changing settings");
        Click("Back");
        Click("Review changes");
        Click("Replace for scanning");
        var replaced = FormatStore.Current.List().Single();
        Check(!replaced.Repair && replaced.Pack.Paths.SequenceEqual(["cover", "shots/*/sound"]), "pack updated scan only");
        Click("Manage");
        Click("Remove pack");
        Click("View Tiled JSON");
        Frame("Pack");
        Click("Add for scanning");
        Check(FormatStore.Current.List().Single().Repair == false, "packs start scan only in the app");
        Click("Manage");
        Click("Allow repairs");
        Frame("Maps");
        Click("Try map example");
        AwaitScreen("Preview a practice move");
        Check(controls.Any(t => t.Text == "Tiled JSON"), "practice finds installed pack");
        Click("Preview a practice move");
        Click("Review move");
        Click("Move practice files");
        AwaitScreen("Move complete");
        Check(service.History().First().Updates == 1, "map practice repairs one image");
        Click("Undo this move");
        Click("Put files back");
        AwaitScreen("Files restored");
        Click("Done");
        Click("Supported files");
        Click("Manage formats");
        Click("Manage");
        Click("Switch to scan only");
        Click("Manage");
        Click("Remove pack");
        Check(FormatStore.Current.List().Length == 0, "pack removal");
        Click("Done");
        Click("Supported files");
        Click("Try Office example");
        AwaitScreen("Preview a practice move");
        Frame("Office");
        foreach (var format in new[] { "Word", "Excel", "PowerPoint" })
            Check(controls.Any(t => t.Text == format), "Office practice shows " + format);
        Click("Preview a practice move");
        Frame("Office preview");
        Click("Review move");
        Click("Move practice files");
        AwaitScreen("Move complete");
        Check(service.History().First().Updates == 3, "Office practice updates three documents");
        Click("Undo this move");
        Click("Put files back");
        AwaitScreen("Files restored");
        Click("Done");
        Click("Supported files");
        Click("Try writing example");
        AwaitScreen("Preview a practice move");
        Frame("Writing");
        foreach (var format in new[] { "Godot", "LaTeX", "Markdown / Obsidian" })
            Check(controls.Any(t => t.Text == format), "practice includes " + format);
        Click("Preview a practice move");
        Click("Review move");
        Click("Move practice files");
        AwaitScreen("Move complete");
        Check(service.History().First().Updates == 4, "writing trial fixes all four documents");
        Click("Undo this move");
        Click("Put files back");
        AwaitScreen("Files restored");
        Click("Done");
        Click("Supported files");
        Click("Try design example");
        AwaitScreen("Preview a practice move");
        Frame("Design");
        Click("See connections");
        Frame("Connections");
        Check(controls.Any(t => t.Text == "Indirect connections") &&
            controls.Any(t => t.Text == "Brief.md") && controls.Any(t => t.Text == "Gallery.html") &&
            controls.Any(t => t.Text == "Badge.svg") && controls.Any(t => t.Text == "Tile.png"), "trace design dependencies");
        Click("Show paths");
        Frame("Connection paths");
        Check(controls.Any(t => t.Text?.Contains("Practice") == true), "expand full project paths");
        Click("Show direct");
        Check(controls.Any(t => t.Text == "Direct connections") && !controls.Any(t => t.Text == "Brief.md"), "separate direct and indirect");
        Click("Show indirect");
        Click("Back to results");
        foreach (var format in new[] { "SVG", "glTF", "Wavefront OBJ", "Wavefront MTL" })
            Check(controls.Any(t => t.Text == format), "practice includes " + format);
        application.RequestedThemeVariant = ThemeVariant.Dark;
        Frame("Design dark");
        Click("Preview a practice move");
        Frame("Design preview");
        Check(controls.Any(t => t.Text == "Let’s move the Artwork folder"), "artwork preview identifies folder");
        Click("Review move");
        Click("Move practice files");
        AwaitScreen("Move complete");
        Check(service.History().First().Updates == 5, "design trial repairs five paths");
        Click("Undo this move");
        Click("Put files back");
        AwaitScreen("Files restored");
        Click("Done");
        application.RequestedThemeVariant = ThemeVariant.Default;
        window.Width = 740;
        window.Height = 540;
        using (window.CaptureRenderedFrame()) { }
        Frame("Compact");
        var practice = controls.Single(t => t.Text == "Try an example");
        var practiceBottom = practice.TranslatePoint(new Point(practice.Bounds.Width, practice.Bounds.Height), window)!.Value;
        Check(practiceBottom.Y <= window.Height && practiceBottom.X <= window.Width, "practice visible in small windows");
        var healthAction = controls.Single(t => t.Text == "Check project health");
        Check(healthAction.TranslatePoint(new Point(0, healthAction.Bounds.Height), window)!.Value.Y < window.Height - 65,
            "health check visible above footer in small windows");
        Check(controls.Any(t => t.Text == "Choose a folder"), "return to start after undo");
        window.ShowScan(scan);
        Frame("Real");
        Click("Change search folders");
        Frame("Folders");
        Check(controls.Any(t => t.Text == "Add a folder"), "open scope editor");
        Click("Back");
        Frame("Return");
        Click("Plan a move");
        Frame("Choose");
        var input = window.GetVisualDescendants().OfType<TextBox>().Single();
        var review = controls.Single(t => t.Text == "Review move");
        Check(!review.IsEffectivelyEnabled, "no invented destination");
        input.Text = "Music remixes";
        Frame("Rename");
        Check(review.IsEffectivelyEnabled, "rename without entering a path");
        Click("Review move");
        Frame("Real confirmation");
        Check(controls.Any(t => t.Text == "Rename and fix links"), "explicit confirmation for a rename");
        Click("Back");
        Frame("Back to edit");
        input = window.GetVisualDescendants().OfType<TextBox>().Single();
        Check(input.Text == "Music remixes", "back keeps the new name");
        review = controls.Single(t => t.Text == "Review move");
        input.Text = "../Invalid";
        Frame("Invalid");
        Check(!review.IsEffectivelyEnabled, "prevent invalid name");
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
        var quoted = JsonSerializer.Serialize(asset, RelinkJson.Default.String);
        File.WriteAllText(FileIn("scene.json"), """{"sources":[{"id":"ffmpeg_source","settings":{"local_file":""" + quoted + "}}]}");
        File.WriteAllText(FileIn("unrelated.json"), """{"path":""" + quoted + "}");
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
        var summary = FileIn("move.txt");
        Reports.SaveSummary(summary, plan);
        Check(File.ReadAllText(summary).Contains("Links to fix           7") && File.ReadAllText(summary).Contains("Check this yourself"), "plain-language report");
        Reject<IOException>(() => Reports.SaveSummary(summary, plan), "summary never overwrites a file");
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
