using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    void Subheader(string title, Action back)
    {
        Message();
        header.Content = Box(Row(14, Hint(ActionButton("", back, Back, flat: true), "Back"), Label(title, 19, Ink, true)),
            radius: 0, pad: new(26, 12));
    }

    void EditFolders()
    {
        job?.Cancel();
        job = null;
        void BackToScan()
        {
            if (current != null) Results();
            else StartExample();
        }
        Subheader("Scan folders", BackToScan);
        var draft = folders.ToList();
        if (draft.Count == 0 && !example && Directory.GetParent(selected) is { Parent: not null } parent)
            draft.Add(parent.FullName);
        var list = Stack(10);
        var save = ActionButton(example ? "Save folders" : "Save and scan", () =>
        {
            try
            {
                Scope.Save(draft);
                folders = draft.ToArray();
                if (example)
                {
                    BackToScan();
                    Message("Folders saved. Select a file or folder to check your own projects.", true);
                }
                else RunScan();
            }
            catch (Exception e) { Message(e.Message); }
        }, Check, true);
        void RefreshFolders()
        {
            list.Children.Clear();
            foreach (string path in draft)
            {
                var remove = ActionButton("Remove", () => { draft.Remove(path); RefreshFolders(); }, flat: true);
                list.Children.Add(Box(Columns("35,*,Auto", Icon(Folder, Blue, 22), Detail(path, Ink), remove),
                    pad: new(16, 10), border: Line));
            }
            save.IsEnabled = draft.Count > 0 || example;
        }
        RefreshFolders();
        var add = ActionButton("Add folder", async () =>
        {
            try
            {
                if (await Browse(true) is { } path && !draft.Contains(path, Paths.Comparer)) draft.Add(path);
                RefreshFolders();
            }
            catch (Exception e) { Message(e.Message); }
        }, Plus);
        var intro = Stack(9, Label("Where are your projects?", 23, Ink, true),
            Detail("Choose the folders that contain project files. Relink searches their subfolders every time you scan. These locations are saved on this device."));
        if (!example) intro.Children.Add(Detail("Checking references to " + selected, Ink));
        Body(Stack(20, intro, list, add, Detail("Supported files include .prproj, .als, .blend, .html, .htm, .css and OBS scene collections in .json files.")));
        Footer(Label("Only selected locations are searched", 13, Muted), Row(8,
            ActionButton("Cancel", BackToScan), save));
    }

    void ShowDetails()
    {
        var scan = current!;
        Subheader("Scan details", Results);
        var details = Stack(12, Label("Folders searched", 20, Ink, true));
        foreach (var root in scan.Roots) details.Children.Add(Detail(root, Ink));
        details.Children.Add(Detail("Counts include distinct stored paths per field and project. A project can also be inside the selected folder and reference files outside it. Web counts are source files. Blender paths are candidates and need review."));
        details.Children.Add(Detail("Unknown formats, remote URLs, website root paths, .git, .svn and node_modules are excluded. A scan cannot rule out other dependencies."));
        details.Children.Add(Label(Plural(scan.Issues.Count, "scan issue"), 18, Ink, true));
        foreach (var issue in scan.Issues.Take(100))
            details.Children.Add(Box(Stack(6, Detail(issue.Path, Ink), Detail(issue.Reason, Amber)), pad: new(15), border: Line));
        if (scan.Issues.Count > 100) details.Children.Add(Detail("Showing the first 100. The JSON plan includes all issues."));
        Body(details);
        Footer(Label($"{scan.Inspected} files checked", 13, Muted), ActionButton("Done", Results, Check, true));
    }

    public void Preview(string? destination = null)
    {
        var scan = current!;
        Subheader("Preview changes", Results);
        var name = Path.GetFileName(selected);
        var proposed = scan.Folder ? name + " - moved" : Path.GetFileNameWithoutExtension(name) + " - moved" + Path.GetExtension(name);
        var input = new TextBox { Text = destination ?? Path.Combine(Path.GetDirectoryName(selected) ?? selected, proposed),
            FontSize = 13, CornerRadius = new(7), VerticalContentAlignment = VerticalAlignment.Center, Height = 39 };
        var browse = ActionButton("Choose parent", async () =>
        {
            try { if (await Browse(true) is { } folder) input.Text = Path.Combine(folder, name); }
            catch (Exception e) { Message(e.Message); }
        }, Folder);
        var top = Stack(9, Label("Move from", 13, Muted, true), Detail(DisplayPath(selected), Ink),
            Label("New path including the name", 13, Muted, true), Columns("*,10,Auto", input, new Border(), browse));
        var changes = Stack(12);
        MigrationPlan? plan = null;
        var save = ActionButton("Create migration plan", async () =>
        {
            if (plan == null) return;
            var snapshot = plan;
            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(new() {
                    Title = "Save a new migration plan", SuggestedFileName = "Relink.plan.json",
                    FileTypeChoices = [new("JSON plan") { Patterns = ["*.json"] }], DefaultExtension = "json" });
                if (file?.TryGetLocalPath() is not { } filePath) return;
                await Task.Run(() => Reports.Save(filePath, snapshot));
                Message($"Saved {filePath}", true);
            }
            catch (Exception e) { Message(e.Message); }
        }, Save);
        var repair = ActionButton(example ? "Try on a copy" : "Review repair", () =>
        {
            if (example) { CopyExample(); return; }
            if (plan != null && input.Text != null && Paths.Full(input.Text) == plan.Destination)
                ConfirmRepair(plan);
        }, Arrow, true);
        void ShowPage()
        {
            if (plan == null) return;
            changes.Children.Clear();
            int review = plan.Changes.Count - plan.Updates - plan.Preserved;
            changes.Children.Add(Label($"{plan.Updates} to update   ·   {plan.Preserved} unchanged   ·   {review} to review", 17, Ink, true));
            if (scan.Issues.Count > 0) changes.Children.Add(Detail("Partial scan. Check scan details before moving files.", Amber));
            foreach (var c in plan.Changes.Skip(page * 40).Take(40))
            {
                var f = c.Original;
                var status = c.Status switch
                {
                    Outcome.Update => Tag("Update"),
                    Outcome.Preserved => Tag("Unchanged", Green, "#E4F7EF"),
                    _ => Tag(c.Status.ToString(), Amber, "#FFF1DC")
                };
                var lines = Stack(5, Label(Path.GetFileName(f.Project), 14, Ink, true),
                    Detail(DisplayPath(f.Project) + "   ·   " + f.Link.Field), Detail(f.Link.Value));
                if (c.Status != Outcome.Preserved) lines.Children.Add(Detail(
                    c.ProposedValue == "" ? "No relative path available" : "→  " + c.ProposedValue, Blue));
                status.VerticalAlignment = VerticalAlignment.Top;
                changes.Children.Add(Box(Columns("49,*,Auto", Badge(f.Format), lines, status),
                    pad: new(17, 14), border: Line));
            }
            if (plan.Changes.Count > 40) changes.Children.Add(Paging(plan.Changes.Count, ShowPage));
        }
        void Calculate()
        {
            Message();
            page = 0;
            try
            {
                if (!Path.IsPathFullyQualified(input.Text ?? "")) throw new ArgumentException("Enter a full path.");
                plan = Planner.Preview(scan, input.Text!);
                ShowPage();
            }
            catch (Exception e)
            {
                plan = null;
                changes.Children.Clear();
                changes.Children.Add(Detail(e.Message, Amber));
            }
            save.IsEnabled = plan != null;
            repair.IsEnabled = example || plan is { Updates: > 0 };
        }
        input.TextChanged += (_, _) => Calculate();
        Calculate();
        Body(Stack(22, Box(top, pad: new(20), border: Line), changes));
        Footer(Label(example ? "Example   ·   Originals stay untouched" : "Preview   ·   No changes yet", 13, Muted), Row(10, save, repair));
    }
}
