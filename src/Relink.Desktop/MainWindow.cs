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
    readonly string exampleRoot = Path.Combine(AppContext.BaseDirectory, "Examples");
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
    bool busy;

    public MainWindow(string? target = null, bool autoStart = true, Migrations? service = null)
    {
        migrations = service ?? new();
        Title = "Relink";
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
            else Message("Drop a single local file or folder.");
        });
        Closed += (_, _) => job?.Cancel();
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        if (autoStart) Opened += (_, _) =>
        {
            try { folders = Scope.Load(); }
            catch (Exception e) { Message(e.Message); }
            if (target != null) Select(target);
            else StartExample();
        };
    }

    void Message(string text = "", bool success = false)
    {
        notice.Text = text;
        notice.Foreground = Paint(success ? Green : Amber);
        notice.IsVisible = text.Length > 0;
    }

    void StartExample()
    {
        example = true;
        selected = Path.Combine(exampleRoot, "Assets", "Music");
        RunScan();
    }

    void Select(string path)
    {
        job?.Cancel();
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
        var roots = example ? [exampleRoot] : folders;
        var target = selected;
        current = null;
        Header();
        var subtitle = Label("Looking for project files…", 14, Muted);
        Body(Stack(24, Target(), Label("Checking dependencies", 22, Ink, true),
            new ProgressBar { IsIndeterminate = true, Height = 5 }, subtitle));
        Footer(Label("Reading project files only", 13, Muted), ActionButton("Cancel", source.Cancel));
        var progress = new Progress<int>(n => subtitle.Text = $"{n:N0} files checked");
        try
        {
            var result = await Task.Run(() => new Scanner().Inspect(target, roots, source.Token, progress));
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
        Footer(Label("No changes made", 13, Muted), ActionButton("Scan again", RunScan, Refresh));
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

    void Header()
    {
        var credit = ActionButton("", () => OpenLink("https://github.com/La2o/Relink"), flat: true);
        credit.Content = Label("by La2o", 12, Muted);
        credit.Padding = new(0);
        var brand = Row(10, Brand(33), Label("Relink", 21, Ink, true), credit);
        var rescan = Hint(ActionButton("", RunScan, Refresh, flat: true), "Scan again");
        var support = ActionButton("", () => OpenLink("https://ko-fi.com/ygsnaffy"), flat: true);
        support.Content = Row(7, Icon("M3 5 H17 V13 Q17 19 10 19 Q3 19 3 13 Z M17 7 H19 C24 7 24 14 17 14 M8 10 L10 12 12 10", "#E54C55", 20, 2.1), Label("Support on Ko-fi", 13, Ink, true));
        var history = ActionButton("History", History,
            "M3 11 A9 9 0 1 1 5 18 M3 5 V11 H9 M12 7 V12 L16 14", flat: true);
        var buttons = Row(7, support, history, ActionButton("Scan folders", EditFolders, Settings), rescan);
        header.Content = Box(Columns("*,Auto", brand, buttons), radius: 0, pad: new(31, 12));
    }

    void Body(Control content)
    {
        content.VerticalAlignment = VerticalAlignment.Top;
        content.Margin = new(32, 24, 32, 26);
        body.Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }
    void Footer(Control info, Control actions)
    {
        footer.Content = new Border { Background = Brushes.White, BorderBrush = Paint(Line),
            BorderThickness = new(0, 1, 0, 0), Padding = new(32, 15),
            Child = Columns("*,Auto", info, actions) };
    }

    async Task<string?> Browse(bool folder)
    {
        if (folder) return (await StorageProvider.OpenFolderPickerAsync(new() { AllowMultiple = false }))
            .FirstOrDefault()?.TryGetLocalPath();
        return (await StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = false }))
            .FirstOrDefault()?.TryGetLocalPath();
    }
    async void Choose(bool folder)
    {
        try { if (await Browse(folder) is { } path) Select(path); }
        catch (Exception e) { Message(e.Message); }
    }

    string DisplayPath(string path) => example && Paths.Inside(path, exampleRoot)
        ? Path.Combine("Examples", Path.GetRelativePath(exampleRoot, path)) : path;

    Control Target()
    {
        var info = Label(Path.GetFileName(selected), 19, Ink, true);
        var name = example ? Columns("Auto,*", info, Row(0, Tag("Example"))) : (Control)info;
        if (example) info.Margin = new(0, 0, 10, 0);
        var path = Hint(Label(DisplayPath(selected), 13, Muted), selected);
        var controls = Row(9, ActionButton("Select file", () => Choose(false), Ui.File),
            ActionButton("Select folder", () => Choose(true), Folder));
        var caption = Stack(5, name, path);
        caption.Margin = new(0, 0, 12, 0);
        return Box(Columns("72,*,Auto", TargetIcon(Directory.Exists(selected)), caption, controls),
            pad: new(21, 19), border: Line);
    }

    static string Plural(int n, string noun) => $"{n:N0} {noun}" + (n == 1 ? "" : "s");

    void Results()
    {
        var scan = current!;
        Header();
        Message();
        var list = Stack(0);
        const string widths = "2.6*,1.7*,1.1*,24";
        var heading = Columns(widths, Label("Application", 12, Muted, true), Label("Project files", 12, Muted, true),
            Label("References", 12, Muted, true));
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
            var title = Row(13, Badge(group.Key), Label(group.Key, 14, Ink, true));
            var refs = Row(8, Label(group.Items.Count.ToString("N0"), 14));
            if (group.Items.Any(i => i.Link.Uncertain || !i.Exists))
                refs.Children.Add(Hint(Icon(Warning, Amber, 16), "Some paths are missing or need review."));
            var row = Columns(widths, title, Row(8, count, track), refs, Icon(open ? Down : Chevron, Muted));
            var button = ActionButton("", () =>
            {
                expanded = open ? null : group.Key;
                page = 0;
                Results();
            }, flat: true);
            button.Content = row;
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Height = 63;
            button.Padding = new(20, 0);
            button.CornerRadius = new(0);
            list.Children.Add(Divider());
            list.Children.Add(button);
            if (!open) continue;
            var detail = Stack(13);
            foreach (var project in group.Items.Skip(page * 40).Take(40).GroupBy(f => f.Project))
            {
                var projectInfo = Stack(6, Label(Path.GetFileName(project.Key), 14, Ink, true),
                    Detail(DisplayPath(project.Key)));
                foreach (var f in project)
                {
                    var field = !f.Exists ? "Missing" : f.Link.Uncertain ? "Review" : f.Link.Field;
                    projectInfo.Children.Add(Columns("155,*", Label(field, 12,
                        !f.Exists || f.Link.Uncertain ? Amber : Muted), Detail(DisplayPath(f.Asset), Ink)));
                }
                detail.Children.Add(projectInfo);
            }
            if (group.Items.Count > 40) detail.Children.Add(Paging(group.Items.Count, Results));
            var block = Box(detail, Surface, 0, new(24, 17));
            list.Children.Add(block);
            block.Loaded += (_, _) => button.BringIntoView();
        }
        var titleText = Plural(scan.Projects, "project file") + (scan.Projects == 1 ? " references" : " reference")
            + (scan.Folder ? " this folder" : " this file");
        var uncertain = scan.Findings.Count(f => f.Link.Uncertain || !f.Exists);
        var note = uncertain > 0 ? $"   ·   {uncertain} to review" : "";
        var summary = Stack(6, Label(titleText, 23, Ink, true),
            Label($"{Plural(scan.Findings.Count, "reference")} to {Plural(scan.Assets, "asset")}{note}", 14, Muted));
        if (scan.Outgoing.Count > 0)
            summary.Children.Add(Detail($"Preview also checks {Plural(scan.Outgoing.Count, "link")} pointing outside the selection.", Blue));
        if (scan.Projects == 0)
        {
            list.Children.Clear();
            list.Children.Add(Stack(12, Label("No matching paths found", 16, Ink, true),
                Detail("Only supported files in the scan folders were checked. Add folders containing your projects to search more locations."),
                ActionButton("Edit scan folders", EditFolders, Settings)));
            list.Margin = new(22);
        }
        var table = Box(list, border: Line);
        table.ClipToBounds = true;
        Body(Stack(22, Target(), summary, table));
        var health = scan.Issues.Count == 0;
        var status = Hint(ActionButton("", ShowDetails, flat: true), "Show scan details");
        status.Content = Row(8, Icon(health ? Check : Warning, health ? Green : Amber, 18),
            Label(health ? "Scan complete" : $"{scan.Issues.Count} scan issues", 13, health ? Green : Amber, true),
            Label($"·   {scan.Inspected:N0} files checked", 13, Muted), Icon(Chevron, Muted, 14));
        status.Padding = new(0);
        Footer(status, ActionButton("Preview changes", () => Preview(), Arrow, true));
    }

    static Border Divider() => new() { Height = 1, Background = Paint(Line) };

    Control Paging(int count, Action refresh)
    {
        var previous = ActionButton("Previous", () => { page--; refresh(); });
        previous.IsEnabled = page > 0;
        var next = ActionButton("Next", () => { page++; refresh(); });
        next.IsEnabled = (page + 1) * 40 < count;
        return Row(12, previous, Label($"Page {page + 1} of {(count + 39) / 40}", 13, Muted), next);
    }
}
