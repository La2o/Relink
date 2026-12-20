using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    void Subheader(string title, Action back, Control? extra = null)
    {
        Message();
        welcomeCard = null;
        welcomeArt = null;
        goBack = back;
        var left = Row(13, Hint(ActionButton("Back", back, Back, flat: true), "Go back"),
            new Border { Width = 1, Height = 22, Background = Paint(Line) }, Label(title, 18, Ink, true));
        header.Content = Box(Columns("*,Auto", left, extra ?? new Border()), radius: 0, pad: new(18, 12, 32, 12));
    }

    void EditFolders()
    {
        job?.Cancel();
        job = null;
        void BackToScan()
        {
            if (current != null) Results();
            else Welcome();
        }
        Subheader("Search folders", BackToScan);
        var draft = folders.ToList();
        if (draft.Count == 0 && Directory.GetParent(selected) is { Parent: not null } parent)
            draft.Add(parent.FullName);
        var list = Stack(10);
        var save = ActionButton("Find projects", () =>
        {
            try
            {
                Scope.Save(draft);
                folders = draft.ToArray();
                RunScan();
            }
            catch (Exception e) { Message(e.Message); }
        }, Arrow, true);
        void RefreshFolders()
        {
            list.Children.Clear();
            foreach (string path in draft)
            {
                var remove = Hint(ActionButton("Remove from list", () => { draft.Remove(path); RefreshFolders(); }, flat: true),
                    "Stop searching this folder. No files are deleted.");
                list.Children.Add(Box(Columns("42,*,Auto", Icon(Folder, Blue, 23),
                    Stack(4, Label(NameOf(path), 15, Ink, true), Location(path)), remove),
                    pad: new(18, 12), border: Line));
            }
            if (draft.Count == 0) list.Children.Add(Detail("Add at least one folder to start the search.", Amber));
            save.IsEnabled = draft.Count > 0;
        }
        RefreshFolders();
        var add = ActionButton("Add a folder", async () =>
        {
            try
            {
                if (await Browse(true, "Choose a folder where you save projects") is not { } path) return;
                if (!draft.Contains(path, Paths.Comparer)) draft.Add(path);
                RefreshFolders();
            }
            catch (Exception e) { Message(e.Message); }
        }, Plus);
        var intro = Stack(9, Heading("Where do you save your projects?"),
            Detail($"Relink will look for projects that use “{NameOf(selected)}”. For example, if you’re moving music used in a video, add the folder where you save your video projects.", Ink));
        Body(Stack(22, intro, Stack(10, Heading("Folders to search", 17), list, add),
            Detail("Relink also checks folders inside these locations. It remembers your choices on this computer for next time.")));
        Footer(Label("Only these folders will be searched.", 14, Muted), save);
    }

    void ShowDetails()
    {
        var scan = current!;
        Subheader("Search details", Results);
        var details = Stack(12, Heading("Where Relink looked", 21));
        if (scan.Reused > 0) details.Children.Add(Detail($"Reused saved links from {Plural(scan.Reused, "unchanged file")}.", Green));
        foreach (var root in scan.Roots) details.Children.Add(Detail(DisplayPath(root), Ink));
        details.Children.Add(Detail("A project can use the same file in several places. Relink counts each saved location once per project and type of link."));
        details.Children.Add(Detail("Relink can miss files on the web, files in other folders and projects it can’t read. Open rows marked “Check” for details."));
        if (scan.Trace is { Direct: > 0 })
            details.Children.Add(ActionButton("See connections", Connections, Arrow));
        if (scan.Issues.Count > 0)
            details.Children.Add(Heading($"Couldn’t fully check {Plural(scan.Issues.Count, "item")}", 18));
        foreach (var issue in scan.Issues)
            details.Children.Add(Box(Stack(6, Detail(issue.Path, Ink), Detail(issue.Reason, Amber)), pad: new(15), border: Line));
        Body(details);
        Footer(Label($"{Plural(scan.Inspected, "file")} checked", 14, Muted), ActionButton("Done", Results, Check, true));
    }

    async void Export(MigrationPlan plan)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new() {
                Title = "Save a summary of this move", SuggestedFileName = "Relink summary.txt",
                FileTypeChoices = [new("Text document") { Patterns = ["*.txt"] },
                    new("Detailed plan (JSON)") { Patterns = ["*.json"] }], DefaultExtension = "txt" });
            if (file?.TryGetLocalPath() is not { } filePath) return;
            await Task.Run(() =>
            {
                if (filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) Reports.Save(filePath, plan);
                else Reports.SaveSummary(filePath, plan);
            });
            Message($"Saved the summary to {filePath}. Nothing was moved.", true);
        }
        catch (IOException) { Message("Couldn’t save the summary. Try a different name or folder."); }
        catch (Exception e) { Message(e.Message); }
    }

    public void Preview(string? destination = null)
    {
        var scan = current!;
        Subheader("Plan a move", Results, example ? Tag("Practice") : null);
        var name = NameOf(selected);
        var sourceParent = Path.GetDirectoryName(selected);
        if (sourceParent == null) { Results(); Message("Choose a file or folder inside the drive."); return; }
        var parent = destination != null ? Path.GetDirectoryName(destination)! :
            example ? Path.Combine(scan.Roots[0], "Archive") : sourceParent;
        var extension = scan.Folder ? "" : Path.GetExtension(name);
        var initialName = destination == null ? name : Path.GetFileName(destination);
        var input = new TextBox { Text = initialName[..^extension.Length],
            FontSize = 15, CornerRadius = new(7), VerticalContentAlignment = VerticalAlignment.Center, Height = 42 };
        Avalonia.Automation.AutomationProperties.SetName(input, "New name");
        var chosen = Stack(3, Label(NameOf(parent), 15, Ink, true), Location(DisplayPath(parent)));
        var changes = Stack(11);
        MigrationPlan? plan = null;
        var save = Hint(ActionButton("Save summary", () => { if (plan != null) Export(plan); }, Save, flat: true),
            "Save a list of the changes without moving your files.");
        var review = ActionButton("Review move", Review, Arrow, true);
        void Review()
        {
            if (plan != null && CanMove(plan)) ConfirmRepair(plan);
        }
        var browse = ActionButton("Choose a folder", async () =>
        {
            try
            {
                if (await Browse(true, "Choose where to put " + name) is not { } path) return;
                parent = Paths.Full(path);
                chosen.Children.Clear();
                chosen.Children.Add(Label(NameOf(parent), 15, Ink, true));
                chosen.Children.Add(Location(parent));
                Calculate();
            }
            catch (Exception e) { Message(e.Message); }
        }, Folder, true);
        var form = Stack(12,
            Label("Move to", 14, Muted, true), Columns("*,16,Auto", chosen, new Border(), browse),
            Divider(), Label("Name", 14, Muted, true),
            Columns("*,Auto", input, Label(extension.Length == 0 ? "" : "  " + extension, 15, Muted)),
            Detail("To rename it here, just change the name above."));
        void ShowPage()
        {
            if (plan == null) return;
            changes.Children.Clear();
            if (!Paths.Comparer.Equals(Path.GetPathRoot(selected), Path.GetPathRoot(plan.Destination)))
                changes.Children.Add(Detail("Relink can only move files on the same drive. Pick a folder on the original drive, or save this summary for later.", Amber));
            else if (plan.Updates == 0)
                changes.Children.Add(Detail(plan.Manual > 0
                    ? "Relink can’t fix these links automatically. Check them in the apps below before moving anything yourself."
                    : "These links should still work. Relink only moves files when it has links to fix. You can make this move yourself.", Ink));
            changes.Children.Add(Heading(plan.EditableProjects > 0 ? $"Relink can fix links in {Plural(plan.EditableProjects, "project")}" : "Projects to check", 18));
            if (scan.Trace is { Indirect: > 0 } links)
                changes.Children.Add(Detail($"Check {Plural(links.Indirect, "other project")} after the move. They use these files through another project. You can find the connections in the saved summary.", Blue));
            if (plan.Manual > 0 || scan.Issues.Count > 0)
                changes.Children.Add(Detail(ManualNote(plan.Manual, scan.Issues.Count), Amber));
            WarnGltf(changes, plan.Changes);
            var grouped = plan.Changes.GroupBy(c => c.Original.Project, Paths.Comparer)
                .OrderByDescending(g => g.Any(c => NeedsHelp(c.Status))).ToList();
            foreach (var project in grouped.Skip(page * 30).Take(30))
            {
                var first = project.First().Original;
                int checks = project.Count(c => NeedsHelp(c.Status));
                int fixes = project.Count(c => c.Status == Outcome.Update);
                var status = checks > 0 ? Tag(first.Format == "Blender" ? "Check in Blender" : "Check by hand", Amber, "#FFF1DC") :
                    fixes > 0 ? Tag($"Fix {Plural(fixes, "link")}") : Tag("Still works", Green, "#E4F7EF");
                status.VerticalAlignment = VerticalAlignment.Center;
                var details = Stack(8);
                var toggle = ActionButton("", () =>
                {
                    if (details.Children.Count > 0) { details.Children.Clear(); return; }
                    details.Children.Add(Divider());
                    if (Reports.ReviewTip(first.Format) is { } tip)
                        details.Children.Add(Detail(tip, Amber));
                    foreach (var c in project)
                    {
                        var reason = c.Status switch
                        {
                            Outcome.Update => "Will use " + DisplayPath(c.AssetAfter),
                            Outcome.Preserved => "This link should still work.",
                            Outcome.Missing => "Relink couldn’t find this file before the move.",
                            _ => "Open the project afterwards and check that the file still works."
                        };
                        details.Children.Add(Hint(Stack(3, Detail(DisplayPath(c.Original.Asset), Ink),
                            Detail(reason, NeedsHelp(c.Status) ? Amber : Muted)), c.Original.Link.Value + " → " + c.ProposedValue));
                    }
                }, flat: true);
                toggle.Content = Columns("48,*,Auto,28", Badge(first.Format), Stack(4,
                    Label(NameOf(first.Project), 15, Ink, true), Hint(Label(DisplayPath(first.Project), 13, Muted), first.Project)),
                    status, Icon(Down, Muted, 15));
                toggle.HorizontalAlignment = toggle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                toggle.Padding = new(0);
                toggle.Height = 50;
                Avalonia.Automation.AutomationProperties.SetName(toggle, "Show links in " + NameOf(first.Project));
                changes.Children.Add(Box(Stack(0, toggle, details), pad: new(16, 8), border: Line));
            }
            if (grouped.Count > 30) changes.Children.Add(Paging(grouped.Count, ShowPage, 30));
        }

        void Calculate()
        {
            Message();
            plan = null;
            page = 0;
            changes.Children.Clear();
            var stem = input.Text ?? "";
            try
            {
                if (string.IsNullOrWhiteSpace(stem) || stem is "." or ".." || stem != stem.Trim() ||
                    stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || stem.Contains('\\') || stem.EndsWith('.'))
                    throw new ArgumentException("Enter a name without slashes, extra spaces at the ends or a final dot.");
                var newName = extension.Length > 0 && stem.Length > extension.Length &&
                    stem.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? stem : stem + extension;
                var proposed = Path.Combine(parent, newName);
                if (Paths.Comparer.Equals(selected, proposed))
                    changes.Children.Add(Detail("Choose a different folder or change the name to see what will happen.", Blue));
                else if (Paths.Inside(proposed, selected))
                    changes.Children.Add(Detail("You can’t put a folder inside itself. Choose another folder.", Amber));
                else if (Path.Exists(proposed))
                    changes.Children.Add(Detail("That name is taken in this folder. Choose another name or folder.", Amber));
                else
                {
                    plan = Planner.Preview(scan, proposed);
                    ShowPage();
                }
            }
            catch (Exception e)
            {
                plan = null;
                changes.Children.Add(Detail(e.Message, Amber));
            }
            save.IsEnabled = plan != null;
            review.IsEnabled = plan != null && CanMove(plan);
        }

        if (!example) input.TextChanging += (_, _) => Calculate();
        Calculate();
        bool checklist = example && plan is { Updates: 0, Manual: > 0 };
        var intro = example
            ? Stack(10, Heading(checklist ? "What would need checking?" : $"Let’s move the {NameOf(scan.Target)} folder"),
                Detail(checklist ? "Choose a project for instructions or save the summary as a checklist. Nothing will move."
                    : "We’ll put it inside Archive. Only the practice files will change. Choose a project to see which files it uses."),
                Route(DisplayPath(selected), DisplayPath(Path.Combine(parent, initialName))))
            : Stack(12, Heading($"Where should “{name}” go?"), Location("Current location   " + selected),
                Box(form, pad: new(20, 16), border: Line));
        Body(Stack(20, intro, changes));
        Footer(Label("Nothing has moved yet.", 14, Muted), Row(10, save, review));
    }

    static void WarnGltf(StackPanel list, IEnumerable<Change> changes)
    {
        if (changes.Any(c => c.Status == Outcome.Update && c.Original.Format == "glTF" && c.ProposedValue.Contains('%')))
            list.Children.Add(Detail("Some 3D apps can’t open glTF links with spaces or special characters. Use simple file and folder names for the widest compatibility.", Amber));
    }

    static bool CanMove(MigrationPlan plan) => plan.Updates > 0 &&
        Paths.Comparer.Equals(Path.GetPathRoot(plan.Scan.Target), Path.GetPathRoot(plan.Destination));
    static bool NeedsHelp(Outcome status) => status is Outcome.Missing or Outcome.Review;

    static string ManualNote(int links, int issues)
    {
        var notes = new List<string>();
        if (links > 0) notes.Add($"You’ll need to check {Plural(links, "link")} yourself.");
        if (issues > 0) notes.Add($"Relink couldn’t fully check {Plural(issues, "item")}.");
        return string.Join(" ", notes);
    }
}
