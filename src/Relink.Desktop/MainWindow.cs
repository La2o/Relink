using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow : Window
{
    readonly string exampleRoot = OperatingSystem.IsMacOS() && Path.GetFileName(Paths.Full(AppContext.BaseDirectory)) == "MacOS"
        ? Paths.Full(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "Examples"))
        : Path.Combine(AppContext.BaseDirectory, "Examples");
    readonly ContentControl header = new(), body = new(), footer = new();
    readonly TextBlock notice = Detail("", Amber);
    string[] folders = [];
    bool example;
    string selected = "";
    Scan? current;
    CancellationTokenSource? job;
    string? expanded;
    int page;
    readonly Migrations migrations;
    readonly ProjectIndex index;
    readonly Updates updates;
    string? available;
    Button? settingsButton;
    readonly CancellationTokenSource lifetime = new();
    bool busy, started;
    string? target;

    public MainWindow(string? target = null, bool autoStart = true, Migrations? service = null)
    {
        this.target = target;
        started = !autoStart;
        migrations = service ?? new();
        index = new ProjectIndex(Directory.GetParent(migrations.HistoryDirectory)!.FullName);
        updates = new(Directory.GetParent(migrations.HistoryDirectory)!.FullName);
        Title = $"Relink {Updates.Current}";
        themeFile = Path.Combine(Directory.GetParent(migrations.HistoryDirectory)!.FullName, "appearance.txt");
        if (autoStart || service != null) LoadTheme();
        ActualThemeVariantChanged += (_, _) => RefreshThemeButton();
        SizeChanged += (_, _) => FitWelcome();
        using var icon = AssetLoader.Open(new Uri("avares://Relink/Relink.ico"));
        Icon = new WindowIcon(icon);
        Width = 920; Height = 735; MinWidth = 740; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Paint(Surface);
        FontFamily = new("avares://Avalonia.Fonts.Inter/Assets#Inter");
        var layout = new Grid { RowDefinitions = new("Auto,Auto,*,Auto") };
        notice.IsVisible = false;
        notice.Margin = new(32, 12, 32, 0);
        Control[] sections = [header, notice, body, footer];
        for (int i = 0; i < sections.Length; i++)
        {
            sections[i].HorizontalAlignment = HorizontalAlignment.Stretch;
            if (sections[i] is ContentControl item)
            {
                item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                item.VerticalContentAlignment = VerticalAlignment.Stretch;
            }
            Grid.SetRow(sections[i], i);
            layout.Children.Add(sections[i]);
        }
        Content = layout;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.TryGetFiles() == null ? DragDropEffects.None : DragDropEffects.Copy);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (busy) return;
            var files = e.DataTransfer.TryGetFiles()?.ToList();
            if (files?.Count == 1 && files[0].TryGetLocalPath() is { } path) Select(path);
            else if (files is { Count: > 1 } && files.All(f => f.TryGetLocalPath() != null))
                LibraryStart(files.Select(f => f.TryGetLocalPath()!).ToList());
            else Message("Drop local files or folders.");
        });
        Closed += (_, _) => { lifetime.Cancel(); job?.Cancel(); };
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        if (autoStart) Opened += (_, _) =>
        {
            started = true;
            try { folders = Scope.Load(); }
            catch (Exception) { Welcome(); Message("I couldn’t read your saved folders. Choose them again to start a new search."); return; }
            if (updates.Due) CheckUpdates();
            if (this.target is { } item) Select(item);
            else Welcome();
        };
    }

    /// <summary>Opens an item chosen in a file manager, before or after the first page is ready.</summary>
    public void Inspect(string[] paths)
    {
        if (paths.Length == 1 && !started) target = paths[0];
        else if (paths.Length == 1 && !busy) Select(paths[0]);
        else Message(busy ? "Relink is still working. Try again when it finishes." : "Choose one file or folder at a time.");
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    void Message(string text = "", bool success = false)
    {
        notice.Text = text;
        notice.Foreground = Paint(success ? Green : Amber);
        notice.IsVisible = text.Length > 0;
    }

    void Select(string path)
    {
        job?.Cancel();
        if (Paths.Inside(Paths.Full(path), exampleRoot))
        {
            CopyExample();
            return;
        }
        example = false;
        selected = Paths.Full(path);
        current = null;
        if (folders.Length == 0) EditFolders();
        else RunScan();
    }

    async void RunScan()
    {
        job?.Cancel();
        Message();
        using var source = new CancellationTokenSource();
        job = source;
        var roots = example ? new[] { trialRoot! } : folders;
        var target = selected;
        var useIndex = example ? null : index;
        current = null;
        Subheader("Finding projects", Welcome);
        var subtitle = Label("Looking for project files…", 14, Muted);
        Body(Stack(24, Target(), Label("Looking for projects that use this item…", 22, Ink, true),
            new ProgressBar { IsIndeterminate = true, Height = 5 }, subtitle));
        Footer(Label("Your files won’t change during the search.", 13, Muted), ActionButton("Cancel", source.Cancel));
        var progress = new Progress<int>(n => subtitle.Text = $"{n:N0} files checked");
        try
        {
            var result = await Task.Run(() => new Scanner { TraceDependencies = true }.Inspect(target, roots, source.Token, progress, useIndex));
            if (!source.IsCancellationRequested) ShowScan(result, example);
            else if (job == source) Stopped("Scan cancelled");
        }
        catch (OperationCanceledException) { if (job == source) Stopped("Scan cancelled"); }
        catch (Exception e) { if (job == source) Stopped(e.Message); }
        finally { if (job == source) job = null; }
    }

    void Stopped(string reason)
    {
        Body(Stack(24, Target(), Detail(reason, Amber)));
        Footer(Label("Nothing was moved.", 14, Muted), Row(10, ActionButton("Start over", Welcome), ActionButton("Try again", RunScan, Refresh)));
    }

    public void ShowScan(Scan result, bool sample = false)
    {
        selected = result.Target;
        example = sample;
        current = result;
        expanded = null;
        page = 0;
        Results();
    }

    async void OpenLink(string url)
    {
        try
        {
            if (!await Launcher.LaunchUriAsync(new Uri(url))) Message("Open " + url + " in your browser.");
        }
        catch (Exception e) { Message(e.Message); }
    }

    void Body(Control content)
    {
        content.VerticalAlignment = VerticalAlignment.Top;
        content.Margin = new(32, 24, 32, 26);
        body.Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }
    void Footer(Control info, Control actions)
    {
        footer.Content = new Border { Background = Paint(PanelColor), BorderBrush = Paint(Line),
            BorderThickness = new(0, 1, 0, 0), Padding = new(32, 15),
            Child = Columns("*,Auto", info, actions) };
    }

    async Task<string?> Browse(bool folder, string? title = null)
    {
        if (folder) return (await StorageProvider.OpenFolderPickerAsync(new() { Title = title ?? "Choose a folder to check", AllowMultiple = false }))
            .FirstOrDefault()?.TryGetLocalPath();
        return (await StorageProvider.OpenFilePickerAsync(new() { Title = title ?? "Choose a file to check", AllowMultiple = false }))
            .FirstOrDefault()?.TryGetLocalPath();
    }
    async void Choose(bool folder)
    {
        try { if (await Browse(folder) is { } path) Select(path); }
        catch (Exception e) { Message(e.Message); }
    }

    string DisplayPath(string path)
    {
        var root = example ? current?.Roots.FirstOrDefault() ?? trialRoot : null;
        return root != null && Paths.Inside(path, root)
            ? Path.Combine("Practice", Path.GetRelativePath(root, path)) : path;
    }

    static string NameOf(string path) => Path.GetFileName(path) is { Length: > 0 } name ? name : path;

    Control Target()
    {
        var caption = Stack(4, Label(NameOf(selected), 19, Ink, true), Hint(Label(DisplayPath(selected), 14, Muted), selected));
        caption.Margin = new(0, 0, 12, 0);
        var buttons = Row(9);
        if (example) buttons.Children.Add(Tag("Only practice files will change", Green, "#E8F7F0"));
        else buttons.Children.Add(ActionButton("Change search folders", EditFolders, Settings));
        return Box(Columns("70,*,Auto", TargetIcon(Directory.Exists(selected)), caption, buttons),
            pad: new(19, 13), border: Line);
    }

    static string Plural(int n, string noun) => $"{n:N0} {noun}" + (n == 1 ? "" : "s");

    void Results()
    {
        var scan = current!;
        Subheader("What uses it?", Welcome, example ? Tag("Practice") : ActionButton("Check again", RunScan, Refresh, flat: true));
        var list = Stack(0);
        const string widths = "2.6*,1.7*,1.1*,24";
        var heading = Columns(widths, Label("App", 13, Muted, true), Label("Project files", 13, Muted, true),
            Label("Links", 13, Muted, true));
        list.Children.Add(Box(heading, "#F9FAFD", 0, new(20, 11)));
        var groups = scan.Findings.GroupBy(f => f.Format)
            .Select(g => (g.Key, Items: g.ToList(), Count: g.Select(f => f.Project).Distinct(Paths.Comparer).Count()))
            .OrderByDescending(g => g.Count).ToList();
        foreach (var group in groups)
        {
            bool open = expanded == group.Key;
            var track = Box(new Border { Height = 6, Background = Paint(Accent(group.Key)),
                Width = 84.0 * group.Count / groups[0].Count, CornerRadius = new(3),
                HorizontalAlignment = HorizontalAlignment.Left }, "#EBEFF5", 3);
            track.Width = 84;
            track.Height = 6;
            track.VerticalAlignment = VerticalAlignment.Center;
            var count = Label(group.Count.ToString("N0"), 14, Ink, true);
            count.MinWidth = 22;
            var title = Row(13, Badge(group.Key), Label(group.Key == "Web" ? "Web pages" : group.Key, 15, Ink, true));
            var refs = Row(8, Label(group.Items.Count.ToString("N0"), 14));
            if (group.Items.Any(i => i.Link.Uncertain || !i.Exists))
                refs.Children.Add(Hint(Tag("Check", Amber, "#FFF1DC"), "Open this row to see which links need your help."));
            var row = Columns(widths, title, Row(8, count, track), refs, Icon(open ? Down : Chevron, Muted));
            var button = ActionButton("", () =>
            {
                expanded = open ? null : group.Key;
                page = 0;
                Results();
            }, flat: true);
            button.Content = row;
            Avalonia.Automation.AutomationProperties.SetName(button, $"{group.Key}, {Plural(group.Count, "project")}. {(open ? "Hide" : "Show")} files");
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Height = 59;
            button.Padding = new(20, 0);
            button.CornerRadius = new(0);
            list.Children.Add(Divider());
            list.Children.Add(button);
            if (!open) continue;
            var detail = Stack(13);
            if (Reports.ReviewTip(group.Key) is { } tip)
                detail.Children.Add(Detail(tip, Amber));
            if (group.Key is "Word" or "Excel" or "PowerPoint" && group.Items.Any(f => f.Link.Uncertain))
                detail.Children.Add(Detail($"Open the flagged files in {group.Key} to check their links. Relink skips signed files, macro-enabled documents and links it can’t safely update.", Amber));
            if (group.Key == "Blender")
                detail.Children.Add(Detail("Relink found these file names inside Blender projects. Open the projects in Blender to check whether they still use these files.", Amber));
            foreach (var project in group.Items.Skip(page * 40).Take(40).GroupBy(f => f.Project))
            {
                var projectInfo = Stack(6, Label(Path.GetFileName(project.Key), 14, Ink, true),
                    Location(DisplayPath(project.Key)));
                foreach (var f in project)
                {
                    var field = !f.Exists ? "File missing" : f.Link.Uncertain ? "Might use" : "Uses";
                    projectInfo.Children.Add(Columns("112,*", Label(field, 14,
                        !f.Exists || f.Link.Uncertain ? Amber : Muted), Hint(Detail(DisplayPath(f.Asset), Ink), f.Link.Field)));
                }
                detail.Children.Add(projectInfo);
            }
            if (group.Items.Count > 40) detail.Children.Add(Paging(group.Items.Count, Results));
            var block = Box(detail, Surface, 0, new(24, 17));
            list.Children.Add(block);
            block.Loaded += (_, _) => button.BringIntoView();
        }
        int confirmed = scan.Findings.Where(f => f.Exists && !f.Link.Uncertain)
            .Select(f => f.Project).Distinct(Paths.Comparer).Count();
        int possible = scan.Projects - confirmed;
        string what = scan.Folder ? "files in this folder" : "this file";
        string titleText = confirmed > 0
            ? $"{Plural(confirmed, "project")} {(confirmed == 1 ? "uses" : "use")} {what}"
            : possible > 0 ? $"{Plural(possible, "project")} might use {what}" : "No projects found here";
        var summary = Stack(5, Heading(titleText, 23));
        if (possible > 0 && confirmed > 0)
            summary.Children.Add(Detail($"{Plural(possible, "other project")} might use {(scan.Folder ? "them" : "it")} too. Open the rows marked “Check” to see why.", Amber));
        else if (possible > 0) summary.Children.Add(Detail("Open an app below to see which files to check. Relink leaves these projects unchanged.", Amber));
        else if (scan.Projects > 0) summary.Children.Add(Detail("Choose an app below to see the project files and what they use."));
        if (scan.Outgoing.Count > 0)
            summary.Children.Add(Detail($"This item also has {Plural(scan.Outgoing.Count, "link")} to files elsewhere. We’ll check those before moving.", Blue));
        if (scan.OtherSystem > 0)
        {
            var reconnect = ActionButton("Reconnect a folder", () => LibrarySetup(LibraryMode.Reconnect, [], folders.FirstOrDefault()), Arrow);
            reconnect.HorizontalAlignment = HorizontalAlignment.Left;
            summary.Children.Add(Detail($"{Plural(scan.OtherSystem, "project")} {(scan.OtherSystem == 1 ? "has" : "have")} file locations from another system. Relink can’t tell if this item is used there until you reconnect them.", Amber));
            summary.Children.Add(reconnect);
        }
        if (scan.Projects == 0)
        {
            list.Children.Clear();
            list.Children.Add(Stack(10, Heading("Could your projects be somewhere else?", 17),
                Detail("Relink only checked the folders you chose. Add any other folders where you keep your projects before you move anything."),
                ActionButton("Add a project folder", EditFolders, Plus)));
            list.Margin = new(22);
        }
        var table = Box(list, border: Line);
        table.ClipToBounds = true;
        if (scan.Trace is { Indirect: > 0 } links)
        {
            summary.Children.Add(Detail($"{Plural(links.Indirect, "more project")} may depend on it through other files.", Blue));
            Body(Stack(18, Target(), Columns("*,12,Auto", summary, new Border(),
                ActionButton("See connections", Connections, Arrow)), table));
        }
        else Body(Stack(18, Target(), summary, table));
        var health = scan.Issues.Count == 0;
        var status = Hint(ActionButton("", ShowDetails, flat: true), "See where Relink looked");
        status.Content = Row(8, Icon(health ? Check : Warning, health ? Green : Amber, 18),
            Label(health ? $"Checked {Plural(scan.Inspected, "file")}" : $"Couldn’t fully check {Plural(scan.Issues.Count, "item")}", 14, health ? Green : Amber, true),
            Label("Details", 14, Muted), Icon(Chevron, Muted, 14));
        status.Padding = new(0);
        Footer(status, scan.Projects + scan.Outgoing.Count == 0 ? ActionButton("Done", Welcome, Check, true)
            : ActionButton(example ? "Preview a practice move" : "Plan a move", () => Preview(), Arrow, true));
    }

    static Border Divider() => new() { Height = 1, Background = Paint(Line) };

    Control Paging(int count, Action refresh, int size = 40)
    {
        var previous = ActionButton("Previous", () => { page--; refresh(); });
        previous.IsEnabled = page > 0;
        var next = ActionButton("Next", () => { page++; refresh(); });
        next.IsEnabled = (page + 1) * size < count;
        return Row(12, previous, Label($"Page {page + 1} of {(count + size - 1) / size}", 13, Muted), next);
    }
}
