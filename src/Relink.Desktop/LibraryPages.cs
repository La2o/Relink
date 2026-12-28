using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    void LibraryStart(List<string>? dropped = null)
    {
        job?.Cancel();
        job = null;
        example = false;
        trialRoot = null;
        current = null;
        Subheader("Move a library", Welcome);
        Control Option(string title, string help, string button, LibraryMode mode) =>
            Box(Columns("*,Auto", Stack(6, Heading(title, 17), Detail(help)),
                ActionButton(button, () => LibrarySetup(mode, mode == LibraryMode.Reconnect ? [] : dropped ?? []), Arrow)),
                pad: new(17), border: Line);
        Body(Stack(14, Heading("Where are your files now?"),
            dropped == null ? Detail("Choose how to bring your projects and files together.") :
                Detail($"{Plural(dropped.Count, "item")} selected. Choose Move or Copy to use this selection."),
            Option("I already moved or copied my files", "Match the old and new folders, even if the old drive is gone or the projects came from another system.",
                "Reconnect a folder", LibraryMode.Reconnect),
            Option("I’m switching drives", "Copy files and folders, verify the copies and update project links. Keep the originals.",
                "Copy and reconnect", LibraryMode.Copy),
            Option("I’m organizing this drive", "Move several files or folders together. You can undo the whole move.",
                "Move together", LibraryMode.Move),
            Box(Columns("*,Auto", Stack(5, Heading("Practice with two playlists", 16),
                Detail("Match two songs with the same name in different folders.")),
                ActionButton("Try reconnecting", LibraryTrial, Arrow)), "#EAF0FF", pad: new(17, 12))));
        Footer(Detail("You’ll review the changes first."), ActionButton("Back to start", Welcome, Back));
    }

    void LibraryTrial()
    {
        try
        {
            trialRoot = Directory.CreateDirectory(Path.Combine(Directory.GetParent(migrations.HistoryDirectory)!.FullName,
                "Trials", Guid.NewGuid().ToString("N")[..10])).FullName;
            var projects = Directory.CreateDirectory(Path.Combine(trialRoot, "Playlists")).FullName;
            var old = Path.Combine(trialRoot, "Old drive");
            var target = Path.Combine(trialRoot, "New drive");
            foreach (var (day, sample) in new[] { ("Friday", "Dawn.wav"), ("Saturday", "Bass.wav") })
            {
                var album = Directory.CreateDirectory(Path.Combine(target, day)).FullName;
                System.IO.File.Copy(Path.Combine(exampleRoot, "Assets", "Music", sample), Path.Combine(album, "Intro.wav"));
                System.IO.File.WriteAllText(Path.Combine(projects, day + ".m3u8"), Path.Combine(old, day, "Intro.wav") + "\n");
            }
            example = true;
            PreviewLibrary(LibraryMode.Reconnect, projects, [old], target, () => LibraryStart());
        }
        catch (Exception e) { LibraryStart(); Message(e.Message); }
    }

    void LibrarySetup(LibraryMode mode, List<string> items, string? projects = null, string? target = null,
        string? oldPath = null, string? copyName = null)
    {
        job?.Cancel();
        job = null;
        bool reconnect = mode == LibraryMode.Reconnect;
        bool copy = mode == LibraryMode.Copy;
        void BackToOptions() => LibraryStart(items.Count > 0 ? items : null);
        var old = new TextBox { Text = oldPath, Watermark = OperatingSystem.IsWindows() ? @"For example, D:\Music" :
            OperatingSystem.IsMacOS() ? "For example, /Volumes/Old drive/Music" : "For example, /mnt/old-drive/Music", FontSize = 15 };
        var name = new TextBox { Text = copyName ?? "Library copy", FontSize = 15 };
        var selection = Stack(6);
        var search = Detail(projects ?? "Choose the folder containing the projects to check.");
        var where = Detail(target ?? (copy ? "Pick a parent folder for the new copy." :
            reconnect ? "Pick the folder that now contains the same subfolders." : "Choose a folder on the same drive."));
        void Render()
        {
            Subheader(reconnect ? "Reconnect a folder" : copy ? "Copy and reconnect" : "Move together", BackToOptions);
            void RefreshItems()
            {
                selection.Children.Clear();
                foreach (var item in items.ToArray())
                    selection.Children.Add(Columns("*,Auto", Location(item, Ink), ActionButton("Remove", () =>
                    { items.Remove(item); RefreshItems(); }, flat: true)));
            }
            RefreshItems();
            async void Add(bool folder)
            {
                try
                {
                    IEnumerable<IStorageItem> chosen = folder
                        ? await StorageProvider.OpenFolderPickerAsync(new() { Title = "Choose folders", AllowMultiple = true })
                        : await StorageProvider.OpenFilePickerAsync(new() { Title = "Choose files", AllowMultiple = true });
                    foreach (var file in chosen)
                        if (file.TryGetLocalPath() is { } path && !items.Contains(path, Paths.Comparer)) items.Add(path);
                    RefreshItems();
                }
                catch (Exception e) { Message(e.Message); }
            }
            Button Pick(string title, Action<string> set) => ActionButton(title, async () =>
            {
                try { if (await Browse(true, title) is { } path) set(path); }
                catch (Exception e) { Message(e.Message); }
            }, Folder);
            var from = reconnect ? Stack(6, Heading("Old folder or drive", 16),
                Detail("If it’s gone, type the full location the projects used. A location from another system works too, such as " +
                    (OperatingSystem.IsWindows() ? "/Users/ana/Music." : @"D:\Music.")), Columns("*,10,Auto", old,
                    new Border(), Pick("Browse", path => old.Text = path)))
                : Stack(6, Heading(copy ? "Items to copy" : "Items to move", 16), selection,
                    Row(8, ActionButton("Add files", () => Add(false), Plus), ActionButton("Add folders", () => Add(true), Plus)));
            var to = Stack(7, Heading(reconnect ? "New location" : "Destination", 16), Columns("*,Auto", where,
                Pick("Choose destination", path => { target = path; where.Text = path; })));
            if (copy) to.Children.Add(Stack(4, Detail("Name for the new folder"), name));
            Body(Stack(13, Box(from, border: Line, pad: new(16)), Box(to, border: Line, pad: new(16)),
                Box(Stack(6, Heading("Where are your projects?", 16), Columns("*,Auto", search,
                    Pick("Choose projects", path => { projects = path; search.Text = path; }))), border: Line, pad: new(16)),
                Detail(reconnect ? "Relink uses the same subfolders and file names. If both copies are available, it also compares their contents."
                    : "All selected items are included, even files that no project uses. Relink also checks projects inside selected folders.")));
            Footer(Detail("Nothing changes during the preview."), ActionButton("Preview library", () =>
            {
                if (projects == null || target == null || (reconnect ? string.IsNullOrWhiteSpace(old.Text) : items.Count == 0))
                { Message("Choose the original items, destination and project folder first."); return; }
                var leaf = name.Text ?? "";
                if (copy && (leaf.Length == 0 || leaf != leaf.Trim() || leaf.EndsWith('.') || leaf.Contains('\\') ||
                    leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                { Message("Enter a new folder name without slashes or a final dot."); return; }
                PreviewLibrary(mode, projects, reconnect ? [old.Text!.Trim()] : items.ToArray(),
                    copy ? Path.Combine(target, leaf) : target, () => LibrarySetup(mode, items, projects, target, old.Text, name.Text));
            }, Arrow, true));
        }
        Render();
    }

    async void PreviewLibrary(LibraryMode mode, string projects, string[] sources, string destination, Action back)
    {
        job?.Cancel();
        using var source = new CancellationTokenSource();
        job = source;
        void Return() { source.Cancel(); back(); }
        Subheader("Checking library", Return);
        Body(Stack(15, Heading("Checking files and project links…"), new ProgressBar { IsIndeterminate = true },
            Detail("Comparing the contents of large files can take a few minutes.")));
        Footer(Detail("No files have changed."), ActionButton("Cancel", Return));
        try
        {
            var plan = await Task.Run(() => new LibraryPlan(mode, projects, sources, destination, source.Token));
            if (job == source && !source.IsCancellationRequested) ReviewLibrary(plan, back);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (job == source) { back(); Message(e.Message); } }
        finally { if (job == source) job = null; }
    }

    async void SaveLibrary(LibraryPlan library)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new() {
                Title = "Save library preview", SuggestedFileName = "Relink library.txt",
                FileTypeChoices = [new("Text document") { Patterns = ["*.txt"] }], DefaultExtension = "txt" });
            if (file?.TryGetLocalPath() is not { } path) return;
            await Task.Run(() => library.Save(path));
            Message("Report saved with full file locations.", true);
        }
        catch (Exception e) { Message("Choose a new file name. " + e.Message); }
    }

    void ReviewLibrary(LibraryPlan library, Action back)
    {
        Subheader("Library preview", back, example ? Tag("Practice") : null);
        bool move = library.Mode == LibraryMode.Move, copy = library.Mode == LibraryMode.Copy;
        var list = Stack(12, Heading($"{Plural(library.Updates, "link")} to update in {Plural(library.AffectedProjects, "project")}"),
            Detail(move ? "Undo puts the whole batch back. Close your editing apps before moving."
                : copy ? "Original files stay in place. Undo restores links in existing projects and leaves the verified copy."
                : "Only project links change. Close your editing apps before reconnecting."));
        var paths = Stack(5, Label(move || copy ? "Selection" : "Old location", 14, Muted, true));
        foreach (var item in library.Sources) paths.Children.Add(Location(DisplayPath(item), Ink));
        paths.Children.Add(Label("Destination", 14, Muted, true));
        paths.Children.Add(Location(DisplayPath(library.Destination), Blue));
        paths.Children.Add(Location("Projects   " + DisplayPath(library.Projects)));
        if (copy)
        {
            var space = library.AvailableBytes is long free ? $"{FileSize(free)} free" : "Free space unknown";
            paths.Children.Add(Detail($"{FileSize(library.Bytes)} to copy   ·   {space}", library.EnoughSpace ? Green : Amber));
            if (!library.EnoughSpace) paths.Children.Add(Detail("Choose a drive with more free space.", Amber));
        }
        list.Children.Add(Box(paths, border: Line, pad: new(15)));
        WarnGltf(list, library.Links.Select(l => l.Change));
        bool manual = library.Manual + library.Issues.Count > 0;
        var trust = new CheckBox { Content = Label("I checked the folder matches without the originals.", 14, Ink, true) };
        var acknowledge = new CheckBox { Content = Label("I’ll check the skipped items myself.", 14, Ink, true) };
        if (library.ByLocation > 0)
            list.Children.Add(Box(Stack(4, Detail($"The original files for {Plural(library.ByLocation, "link")} are unavailable. Relink matched names and subfolders only.", Amber),
                trust), "#FFF5E6", pad: new(13, 7)));
        if (manual)
            list.Children.Add(Box(Stack(4, Detail($"Skipped links   {library.Manual}     Incomplete checks   {library.Issues.Count}", Amber),
                acknowledge), "#FFF5E6", pad: new(13, 7)));
        foreach (var issue in library.Issues) list.Children.Add(Location($"{DisplayPath(issue.Path)}   {issue.Reason}", Amber));
        foreach (var group in library.Links.GroupBy(l => l.Change.Original.Project, Paths.Comparer))
        {
            var row = Stack(5, Location(DisplayPath(group.Key), Ink));
            foreach (var item in group)
            {
                var c = item.Change;
                var status = c.Status == Outcome.Update ? "Update" : c.Status == Outcome.Preserved ? "Keep" : "Skip";
                row.Children.Add(Detail($"{status}   ·   {item.Reason}", c.Status == Outcome.Update && !item.ByLocation ? Green : Amber));
                row.Children.Add(Location($"{DisplayPath(c.Original.Asset)}  →  {DisplayPath(c.AssetAfter)}"));
            }
            list.Children.Add(Box(row, border: Line, pad: new(14)));
        }
        if (library.Updates == 0 && !copy && !move)
            list.Children.Add(Detail("No links can be reconnected. Check the old and new folder locations.", Amber));
        var accept = new CheckBox { Content = Label("I’ve reviewed the changes.", 14, Ink, true) };
        var apply = ActionButton(move ? "Move items" : copy ? "Copy and reconnect" : "Reconnect links", () =>
        {
            var transfer = new CancellationTokenSource();
            bool confirmed = trust.IsChecked == true, reviewed = acknowledge.IsChecked == true;
            var status = Detail("Comparing the library with your preview…", Blue);
            var progress = new Progress<string>(path => status.Text = "Processing   " + DisplayPath(path));
            RunChange(() => migrations.Relocate(library, confirmed, reviewed, transfer.Token, progress),
                false, library.Plan, transfer: transfer, transferDetail: status);
        }, Check, true);
        void Validate() => apply.IsEnabled = library.EnoughSpace && (move || copy || library.Updates > 0) &&
            accept.IsChecked == true && (library.ByLocation == 0 || trust.IsChecked == true) && (!manual || acknowledge.IsChecked == true);
        foreach (var box in new[] { trust, acknowledge, accept }) box.IsCheckedChanged += (_, _) => Validate();
        Validate();
        Body(list);
        Footer(accept, Row(8, ActionButton("Save report", () => SaveLibrary(library), Save), apply));
    }
}
