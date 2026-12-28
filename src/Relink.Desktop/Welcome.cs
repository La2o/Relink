using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    string? trialRoot;
    Action? goBack;
    Control? welcomeArt;
    Border? welcomeCard;
    void FitWelcome()
    {
        if (welcomeArt == null || welcomeCard == null) return;
        var compact = Bounds.Height > 0 && Bounds.Height < 705;
        welcomeArt.IsVisible = !compact;
        welcomeCard.Padding = new(24, compact ? 8 : 21);
    }
    const string ClockIcon = "M3 11 A9 9 0 1 1 5 18 M3 5 V11 H9 M12 7 V12 L16 14";
    const string HelpIcon = "M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M9 9 C9 4 17 6 15 10 C14 12 12 11 12 14 M12 17 V17.2";

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || busy || e.Key != Key.Escape || goBack == null) return;
        e.Handled = true;
        goBack();
    }

    static Control Picture()
    {
        var canvas = new Canvas { Width = 274, Height = 104 };
        void Place(Control item, double x, double y, double angle = 0)
        {
            Canvas.SetLeft(item, x);
            Canvas.SetTop(item, y);
            if (angle != 0) item.RenderTransform = new RotateTransform(angle);
            canvas.Children.Add(item);
        }
        void Tile(string icon, string color, string shade, int left, int top, int angle)
        {
            Place(Box(Icon(icon, color, 26, 2), shade, 12, new(10), PanelColor), left, top, angle);
        }
        Place(new Avalonia.Controls.Shapes.Path {
            Data = Geometry.Parse("M42 54 C72 80 76 27 123 54 M158 52 C195 76 205 22 236 48"),
            Stroke = Paint("#91ACF6"), StrokeThickness = 2.5, StrokeDashArray = new() { 1.4, 2.5 },
            StrokeLineCap = PenLineCap.Round }, 0, 0);
        Tile("M9 17 V6 L20 3 V14 M9 17 A3.5 3 0 1 1 2 17 A3.5 3 0 1 1 9 17 M20 14 A3.5 3 0 1 1 13 14 A3.5 3 0 1 1 20 14", "#7340CF", "#EFE9FF", 12, 21, -11);
        Tile("M5 5 H19 Q22 5 22 8 V17 Q22 20 19 20 H5 Q2 20 2 17 V8 Q2 5 5 5 M10 9 L15 12.5 10 16 Z", "#2263D6", "#E2EFFF", 215, 29, 11);
        Place(Box(new Border { Width = 104, Height = 104 }, "#F0F5FF", 52), 85, 0);
        var folder = TargetIcon(true);
        folder.Width = 78;
        folder.Height = 66;
        Place(folder, 98, 17, -5);
        Place(Box(Brand(28), PanelColor, 11, new(3)), 149, 57);
        return Center(canvas);
    }

    public void Welcome()
    {
        job?.Cancel();
        job = null;
        current = null;
        trialRoot = null;
        example = false;
        selected = "";
        goBack = null;
        Message();
        var credit = ActionButton("", () => OpenLink("https://github.com/La2o/Relink"), flat: true);
        credit.Content = Label("by La2o", 13, Muted);
        credit.Padding = new(0);
        var brand = Row(10, Brand(33), Label("Relink", 21, Ink, true), credit);
        settingsButton = ActionButton(available == null ? "Settings" : "Update available", SearchSettings, Settings, flat: true);
        themeButton = ActionButton("", ToggleTheme, Moon, flat: true);
        RefreshThemeButton();
        var tools = Row(5, themeButton, settingsButton, ActionButton("Help", Help, HelpIcon, flat: true),
            ActionButton("Undo changes", History, ClockIcon));
        header.Content = Box(Columns("*,Auto", brand, tools), radius: 0, pad: new(31, 13));

        var chooseFile = ActionButton("Choose a file", () => Choose(false), Ui.File);
        var chooseFolder = ActionButton("Choose a folder", () => Choose(true), Folder, true);
        chooseFile.Height = chooseFolder.Height = 46;
        chooseFile.MinWidth = chooseFolder.MinWidth = 180;
        welcomeArt = Picture();
        var choose = Stack(10, welcomeArt, Stack(6,
            Center(Heading("What do you want to move?", 28)),
            Center(Detail("Drop one item to check its links or several to move them together.", Ink))),
            Center(Row(10, chooseFile, chooseFolder, ActionButton("Move a library", () => LibraryStart(), Arrow))),
            Center(Row(7, Icon(Check, Green, 17), Label("Nothing moves until you confirm.", 14, Muted))));
        var practice = ActionButton("Try an example", CopyExample, "M8 5 L19 12 8 19 Z", flat: true);
        var health = Box(Columns("54,*,Auto",
            Center(Box(Icon(Check, Blue, 22), "#EAF0FF", 22, new(10))),
            Stack(4, Heading("Ready to share?", 17), Detail("Check links and find duplicate media across projects.")),
            ActionButton("Check project health", HealthStart, Arrow)), pad: new(18, 8), border: Line);
        welcomeCard = Box(choose, radius: 18, border: Line);
        FitWelcome();
        var recover = Box(Columns("54,*,Auto",
            Center(Box(Icon(SearchIcon, Green, 22), "#E7F7F0", 22, new(10))),
            Stack(4, Heading("Already moved your files?", 17), Detail("Find missing files and reconnect them to your projects.")),
            ActionButton("Find missing files", () => RecoveryFolders(), Arrow)), pad: new(18, 8), border: Line);
        var collect = Box(Columns("54,*,Auto",
            Center(Box(Icon(Folder, "#7340CF", 22), "#EFE9FF", 22, new(10))),
            Stack(4, Heading("Taking a project with you?", 17), Detail("Copy it with the files it uses, even to another drive.")),
            ActionButton("Copy a project", () => PackageFolders(), Arrow)), pad: new(18, 8), border: Line);
        var main = Stack(10, welcomeCard, recover, collect, health);
        main.MaxWidth = 766;
        Body(main);
        main.VerticalAlignment = VerticalAlignment.Center;
        var support = ActionButton("", () => OpenLink("https://ko-fi.com/ygsnaffy"), flat: true);
        support.Content = Row(7, Icon("M3 5 H17 V13 Q17 19 10 19 Q3 19 3 13 Z M17 7 H19 C24 7 24 14 17 14 M8 10 L10 12 12 10", "#E54C55", 20, 2.1), Label("Support on Ko-fi", 13, Ink, true));
        Footer(Row(3, ActionButton("Supported files", Formats, Ui.File, flat: true),
            ActionButton("About", About, flat: true)), Row(8, practice, support));
    }

    bool checking;
    TextBlock? updateStatus;
    Button? checkNow;
    Button? viewRelease;
    string? lastCheck;

    async void CheckUpdates()
    {
        if (checking) return;
        checking = true;
        ShowUpdateStatus();
        try
        {
            available = await updates.Check(lifetime.Token);
            lastCheck = available == null ? "You have the latest version." : $"Relink {available} is available.";
            if (settingsButton != null && available != null)
                settingsButton.Content = Row(8, Icon(Refresh, Blue), Label("Update available", 14, Blue, true));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { lastCheck = "Couldn’t check GitHub. Try again later."; }
        finally { checking = false; ShowUpdateStatus(); }
    }

    void ShowUpdateStatus()
    {
        if (updateStatus == null || checkNow == null || viewRelease == null) return;
        updateStatus.Text = checking ? "Checking GitHub…" : lastCheck ?? "You choose when to download a new version.";
        checkNow.IsEnabled = !checking;
        viewRelease.IsVisible = available != null;
    }

    Control UpdateControls()
    {
        updateStatus = Detail("");
        checkNow = ActionButton("Check now", CheckUpdates, Refresh);
        viewRelease = ActionButton("View release", () =>
        {
            if (available != null) OpenLink("https://github.com/La2o/Relink/releases/tag/" + available);
        }, Arrow, true);
        ShowUpdateStatus();
        var automatic = new CheckBox { Content = Label("Check for updates when Relink starts", 14, Ink, true),
            IsChecked = updates.Enabled };
        automatic.IsCheckedChanged += (_, _) =>
        {
            try
            {
                var enabled = automatic.IsChecked == true;
                if (enabled == updates.Enabled) return;
                updates.SetEnabled(enabled);
                if (enabled) CheckUpdates();
            }
            catch (Exception) { automatic.IsChecked = updates.Enabled; Message("Couldn’t save your update preference."); }
        };
        return Box(Stack(7, Columns("*,Auto", Stack(5, Heading($"Relink {Updates.Current}", 18), updateStatus),
                Row(8, checkNow, viewRelease)), automatic,
            Detail("Automatic checks contact GitHub up to once a day. Your file names and projects stay on this computer.")),
            pad: new(20, 14), border: Line);
    }

    void SearchSettings()
    {
        Subheader("Settings", Welcome);
        var enabled = index.Enabled;
        var toggle = ActionButton(enabled ? "Turn off" : "Turn on", () =>
        {
            try
            {
                index.SetEnabled(!enabled);
                SearchSettings();
                Message(enabled ? "Faster searches are off. Saved links cleared." : "Faster searches are on.", true);
            }
            catch (Exception e) { Message("Couldn’t change the setting. " + e.Message); }
        });
        var clear = ActionButton("Clear saved links", () =>
        {
            try
            {
                index.Clear();
                SearchSettings();
                Message("Saved links cleared. Your undo history is safe.", true);
            }
            catch (Exception e) { Message("Couldn’t clear saved links. " + e.Message); }
        });
        clear.IsEnabled = index.HasData;
        Body(Stack(14, Appearance(), UpdateControls(), Heading("Faster repeat searches", 20),
            Detail("Relink checks the contents of each project. If nothing changed, it can reuse the file names and paths it found last time."),
            Box(Columns("*,Auto", Stack(6, Heading(enabled ? "Faster searches are on" : "Faster searches are off", 17),
                Detail("Saved links stay on this computer. Turning this off clears them.")), toggle), pad: new(20), border: Line),
            Box(Columns("*,Auto", Stack(6, Heading("Forget saved links", 17),
                Detail("This leaves your projects, folder choices and undo history alone.")), clear), pad: new(20), border: Line),
            Detail("Before a move or repair, Relink always reads your projects again.")));
        Footer(Detail("Practice files are never added to saved links."), ActionButton("Done", Welcome, Check, true));
    }

    void Formats()
    {
        Subheader("Supported files", Welcome, ActionButton("Manage formats", ManageFormats, Arrow, true));
        Body(Stack(15, Heading("Which projects can I check?"),
            Detail("Choose a file you want to move, then pick the folders where you keep your projects. Relink checks these project types automatically."),
            Box(Columns("*,16,Auto", Stack(8, Heading("Word, Excel and PowerPoint", 17),
                Detail("Check local file links, pictures, media and linked workbooks in .docx, .xlsx and .pptx files. Signed and macro-enabled files need a manual check.")),
                new Border(), ActionButton("Try Office example", () => CopyExample(Trial.Office), Arrow, true)), pad: new(20, 16), border: Line),
            Box(Stack(8, Heading("Adobe projects to check by hand", 17),
                Detail("After Effects (.aep, .aepx), Photoshop (.psd, .psb), Illustrator (.ai) and InDesign exports (.idml)."),
                Detail("Relink shows possible links and where to check them. You make any fixes in the original app."),
                ActionButton("Try Adobe example", () => CopyExample(Trial.Creative), Arrow)), pad: new(20, 16), border: Line),
            Box(Stack(8, Heading("Notes, books and games", 17),
                Detail("Markdown and Obsidian notes (.md, .markdown), LaTeX documents (.tex) and Godot scenes and resources (.tscn, .tres)."),
                Detail("Try moving a picture shared by four projects. You can undo it afterwards."),
                ActionButton("Try writing example", () => CopyExample(Trial.Writing), Arrow)), pad: new(20, 16), border: Line),
            Box(Stack(8, Heading("Video and streaming", 17),
                Detail("Premiere Pro (.prproj), Kdenlive (.kdenlive), Shotcut (.mlt) and OBS Studio scene collections (.json)."),
                Detail("For Final Cut Pro, export XML (.fcpxml) first. Relink checks that export. Your Final Cut library stays unchanged.")), pad: new(20, 16), border: Line),
            Box(Stack(8, Heading("Music and audio", 17),
                Detail("Audition (.sesx), Ableton Live (.als), REAPER (.rpp), SFZ instruments (.sfz) and playlists (.m3u, .m3u8 and .xspf)."),
                Detail("Relink can also spot samples used by FL Studio (.flp). Fix these in FL Studio."),
                Detail("If an SFZ instrument uses macros or includes other files, check it in your sampler.")), pad: new(20, 16), border: Line),
            Box(Stack(8, Heading("Design, web and 3D", 17),
                Detail("SVG drawings (.svg), glTF 2.0 models (.gltf), Wavefront models (.obj) and materials (.mtl). Relink checks linked images, textures, materials and external model data."),
                Detail("DXF drawings (.dxf). Relink checks linked images, PDF, DWF and DGN underlays and external drawings."),
                Detail("HTML pages and CSS files. Relink can also spot possible links in Blender (.blend). Fix these in Blender.")), pad: new(20, 16), border: Line),
            Detail("Only supported local links are checked. Review skipped items and open your project after a repair.")));
        Footer(ActionButton("Back to start", Welcome, Back, flat: true), Row(8,
            ActionButton("Try music example", CopyExample), ActionButton("Try design example", () => CopyExample(Trial.Design), Arrow, true)));
    }

    void Help()
    {
        Subheader("How to use Relink", Welcome);
        static Control Step(string number, string title, string text) =>
            Columns("50,*", new Border { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
                Child = Box(Label(number, 15, Blue, true), "#EAF0FF", 18, new(12, 7)) },
                Stack(5, Heading(title, 17), Detail(text)));
        Body(Stack(16, Heading("Moving files without losing track of them"),
            Detail("A video project might save the location of a song. If you move the song, the video editor may no longer find it. Relink can update those saved locations for you."),
            Box(Stack(17,
                Step("1", "Pick the file or folder before you move it", "Choose the song or its folder, or drag it onto the start screen. You can also right-click it in " +
                    (OperatingSystem.IsWindows() ? "File Explorer" : OperatingSystem.IsMacOS() ? "Finder" : "GNOME Files, Dolphin or Nemo if you installed the Ubuntu package") +
                    " and choose “What depends on this?”"),
                Step("2", "Show Relink where to look", "Add the folders where you save projects, such as your video edits. Relink only looks in the folders you choose and their subfolders."),
                Step("3", "Plan the move", "Choose a new folder or type a new name. Relink shows what it can fix and which projects you’ll need to check yourself."),
                Step("4", "Close your editing apps and confirm", "Keep a separate backup. Let Relink move the files and fix the links. Open your projects afterwards to check that everything works.")),
                pad: new(22), border: Line),
            Heading("Moving several items or changing drives?", 18),
            Detail("Choose “Move a library”. You can move files together, make a verified copy or reconnect projects after a move. If the old drive is gone, enter its old location and check each folder match before you confirm."),
            Heading("Already moved your files?", 18),
            Detail("Choose “Find missing files”. Pick your project folder and the folder where the files are now. Check each match before fixing the links. Matching names can belong to different files."),
            Heading("Copying a project to a new drive?", 18),
            Detail("Choose “Copy a project”, select your project file and the folder where you want the copy. Check the file list before copying. Open the new project to check it afterwards. Your originals stay in place."),
            Heading("Sharing a folder?", 18),
            Detail("Choose “Check project health” and pick the folder you’ll send. If a link still uses the old copy, you can switch it to an identical file inside the folder. Check again after repairs. Open the project in its app to test it."),
            Heading("Found several copies of the same file?", 18),
            Detail("Choose “Check project health” and pick the folder containing your projects and media. Open “Review duplicates” to see who uses each copy. Choose a file and review the links before reconnecting. All media stays in place."),
            Heading("Need to put things back?", 18),
            Detail("Choose “Undo changes” on the start screen. Relink restores your projects. If it moved any files, it puts them back too. If you edit those files afterwards, Relink will stop so you don’t lose your work.")));
        Footer(ActionButton("Back to start", Welcome, Back, flat: true), ActionButton("Try an example", CopyExample, Arrow, true));
    }
}
