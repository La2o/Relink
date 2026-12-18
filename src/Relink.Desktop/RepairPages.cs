using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    // Keep shipped fixtures intact. A trial uses a new workspace beside the undo log.
    enum Trial { Music, Recovery, Design, Writing, Creative, Office, Maps }
    void CopyExample() => CopyExample(Trial.Music);

    void CopyExample(Trial trial)
    {
        try
        {
            var parent = Directory.GetParent(migrations.HistoryDirectory)!.FullName;
            var copy = Path.Combine(parent, "Trials", Guid.NewGuid().ToString("N")[..10]);
            bool recovery = trial == Trial.Recovery;
            var (source, projects, assets) = trial switch
            {
                Trial.Creative => (Path.Combine(exampleRoot, "Creative"), ".", "Images"),
                Trial.Maps => (Path.Combine(exampleRoot, "Formats"), ".", "Images"),
                Trial.Office => (Path.Combine(exampleRoot, "Office"), ".", "Images"),
                Trial.Writing => (Path.Combine(exampleRoot, "Writing"), ".", "Pictures"),
                Trial.Design => (exampleRoot, "Studio", Path.Combine("Assets", "Artwork")),
                _ => (exampleRoot, "Projects", Path.Combine("Assets", "Music"))
            };
            foreach (string relative in new[] { projects, assets })
            {
                var output = Directory.CreateDirectory(Path.Combine(copy, recovery && relative != "Projects" ? "Found music" : relative)).FullName;
                foreach (var path in Directory.EnumerateFiles(Path.Combine(source, relative)))
                {
                    if (System.IO.File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                    System.IO.File.Copy(path, Path.Combine(output, Path.GetFileName(path)));
                }
            }
            Directory.CreateDirectory(Path.Combine(copy, "Archive"));
            example = true;
            trialRoot = copy;
            if (recovery)
            {
                FindMissing(Path.Combine(copy, "Projects"), Path.Combine(copy, "Found music"));
                return;
            }
            selected = Path.Combine(copy, assets);
            RunScan();
        }
        catch (Exception e) { Message(e.Message); }
    }

    static Control Route(string from, string to) => Box(Stack(10,
        Columns("64,*", Label("From", 13, Muted, true), Location(from, Ink)),
        Divider(), Columns("64,*", Label("To", 13, Muted, true), Location(to, Blue))),
        border: Line, pad: new(19, 16));

    void ConfirmRepair(MigrationPlan plan)
    {
        void BackToPlan() => Preview(plan.Destination);
        Subheader("One last check", BackToPlan, example ? Tag("Practice") : null);
        bool rename = Paths.Comparer.Equals(Path.GetDirectoryName(plan.Scan.Target), Path.GetDirectoryName(plan.Destination));
        var question = rename ? $"Rename “{NameOf(plan.Scan.Target)}” to “{NameOf(plan.Destination)}”?"
            : $"Ready to move “{NameOf(plan.Scan.Target)}”?";
        var contents = Stack(15, Heading(question),
            Route(DisplayPath(plan.Scan.Target), DisplayPath(plan.Destination)),
            Detail(example ? "This only changes practice files. You can undo the move afterwards."
                : "Save your work and close your editing apps first. Relink will back up the projects below before making any changes.", Ink));
        var manual = plan.Manual > 0 || plan.Scan.Issues.Count > 0;
        var reminder = Label(manual ? "Check the box above to continue." : "You can undo this move.", 14, Muted);
        var apply = ActionButton(example ? "Move practice files" : rename ? "Rename and fix links" : "Move and fix links", () => RunChange(
            () => migrations.Apply(plan, manual), false, plan), Arrow, true);
        if (manual)
        {
            var accept = new CheckBox { Content = Label("I understand that some links might stop working.", 14, Ink, true) };
            apply.IsEnabled = false;
            accept.IsCheckedChanged += (_, _) =>
            {
                apply.IsEnabled = accept.IsChecked == true;
                reminder.Text = apply.IsEnabled ? "You can undo this move." : "Check the box above to continue.";
            };
            var warning = Stack(7, Heading(ManualNote(plan.Manual, plan.Scan.Issues.Count), 16));
            foreach (var group in plan.Changes.Where(c => NeedsHelp(c.Status)).GroupBy(c => c.Original.Format))
            {
                var names = group.Select(c => c.Original.Project).Distinct(Paths.Comparer).ToArray();
                var reason = Reports.ReviewTip(group.Key) is { } tip ? group.Key + " · " + tip
                    : group.Key == "Blender" ? "Relink can’t fix Blender links. Open these projects after the move to check the files."
                    : "Relink will skip missing files and links it can’t identify. Check these projects after the move.";
                warning.Children.Add(Detail(reason, Amber));
                warning.Children.Add(Hint(Detail(string.Join(", ", names.Select(NameOf)), Ink),
                    string.Join(Environment.NewLine, names.Select(DisplayPath))));
            }
            if (plan.Scan.Issues.Count > 0)
                warning.Children.Add(Detail("Go back to the search results and choose Details to see what Relink couldn’t check.", Amber));
            warning.Children.Add(accept);
            contents.Children.Add(Box(warning, "#FFF5E6", pad: new(18, 11)));
        }
        contents.Children.Add(Heading($"Relink will update {Plural(plan.EditableProjects, "project")}", 17));
        var projects = Stack(0);
        foreach (var group in plan.Changes.Where(c => c.Status == Outcome.Update).GroupBy(c => c.Original.Project))
        {
            if (projects.Children.Count > 0) projects.Children.Add(Divider());
            projects.Children.Add(Box(Columns("49,*,Auto", Badge(group.First().Original.Format),
                Stack(4, Label(NameOf(group.Key), 15, Ink, true), Location(DisplayPath(group.Key))),
                Center(Tag(Plural(group.Count(), "link")))), radius: 0, pad: new(17, 11)));
        }
        var border = Box(projects, border: Line);
        border.ClipToBounds = true;
        contents.Children.Add(border);
        Body(contents);
        Footer(reminder,
            Row(10, ActionButton("Cancel", BackToPlan), apply));
    }

    bool IsTrial(Receipt r)
    {
        var trials = Path.Combine(Directory.GetParent(migrations.HistoryDirectory)!.FullName, "Trials");
        return Paths.Inside(r.Source, trials) && Paths.Inside(r.Destination, trials);
    }

    string ItemLocation(Receipt receipt, string path)
    {
        if (!IsTrial(receipt)) return path;
        var root = Path.GetDirectoryName(receipt.LinksOnly ? receipt.Source : Path.GetDirectoryName(receipt.Source)!)!;
        return Path.Combine("Practice", Path.GetRelativePath(root, path));
    }

    Control MoveRoute(Receipt receipt, bool undo)
    {
        if (receipt.Batch is { } batch)
        {
            var items = Stack(6, Heading($"{Plural(batch.Length, "item")} in one move", 16));
            foreach (var m in batch)
                items.Children.Add(Location($"{ItemLocation(receipt, undo ? m.To : m.From)}  →  {ItemLocation(receipt, undo ? m.From : m.To)}", Ink));
            return Box(items, pad: new(16), border: Line);
        }
        if (receipt.Library == LibraryMode.Copy)
            return Box(Stack(6, Heading("Verified library copy", 16), Location(ItemLocation(receipt, receipt.Destination)),
                Detail("Undo restores links in the original projects. The new copy stays in place.", Green)), pad: new(18), border: Line);
        if (receipt.LinksOnly)
            return Box(Stack(6, Heading("Project folder", 16), Location(ItemLocation(receipt, receipt.Source)),
                Detail("Your media files stay where they are.", Green)), pad: new(18), border: Line);
        var from = ItemLocation(receipt, receipt.Source);
        var to = ItemLocation(receipt, receipt.Destination);
        return undo ? Route(to, from) : Route(from, to);
    }

    void History()
    {
        job?.Cancel();
        job = null;
        Subheader("Undo changes", Welcome);
        var list = Stack(14, Heading("Your changes"),
            Detail("Choose Undo to restore your projects and reverse any move. You’ll get to check the details first."));
        try
        {
            var records = migrations.History().ToList();
            if (records.Count == 0) list.Children.Add(Box(Detail("Your moves and link repairs will appear here."), pad: new(22), border: Line));
            foreach (var record in records)
            {
                bool complete = record.State == MoveState.Undone;
                var action = complete ? (Control)Tag("Undone", Muted, Surface) : ActionButton(
                    record.State == MoveState.Applied ? "Undo" : "Finish restoring", () => ConfirmUndo(record), Back);
                action.VerticalAlignment = VerticalAlignment.Center;
                string location = ItemLocation(record, record.Destination);
                var name = (IsTrial(record) ? "Practice   ·   " : "") + (record.Library != null ? $"Library · {record.Library}" : record.LinksOnly ? "Repaired links" : NameOf(record.Source));
                var info = Stack(5, Label(name, 16, Ink, true),
                    Detail(record.LinksOnly ? ItemLocation(record, record.Source) : complete ? "Restored to " + ItemLocation(record, record.Source) : "Moved to " + location),
                    Detail($"{record.Created.ToLocalTime():g}   ·   {Plural(record.Projects.Count, "project")}"));
                info.Margin = new(0, 0, 16, 0);
                list.Children.Add(Box(Columns("*,Auto", info, action), pad: new(19, 15), border: Line));
            }
        }
        catch (Exception e) { Message("Couldn’t load your history. " + e.Message); }
        Body(list);
        Footer(Label("Saved on this computer", 14, Muted), ActionButton("Done", Welcome, Check, true));
    }

    void ConfirmUndo(Receipt receipt)
    {
        Subheader("Undo changes", History);
        var list = Stack(16, Heading(receipt.LinksOnly ? "Restore the original project links?" : $"Put “{NameOf(receipt.Source)}” back?"),
            MoveRoute(receipt, true),
            Detail("Close your editing apps. If any of these files have changed since the repair, Relink will stop to protect your work."),
            Heading($"Relink will restore {Plural(receipt.Projects.Count, "project")}", 17));
        foreach (var p in receipt.Projects) list.Children.Add(Detail(ItemLocation(receipt, p.BeforePath), Ink));
        Body(list);
        Footer(Label(IsTrial(receipt) ? "Practice files only" : "You’re about to undo this change.", 14, Muted),
            Row(10, ActionButton("Cancel", History), ActionButton(receipt.LinksOnly ? "Restore projects" : "Put files back",
                () => RunChange(() => migrations.Undo(receipt.Id), true, null), Back, true)));
    }

    async void OpenFolder(string path)
    {
        try
        {
            var folder = await StorageProvider.TryGetFolderFromPathAsync(new Uri(path));
            if (folder == null || !await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)))
                Message("You can find the files in " + path);
        }
        catch (Exception) { Message("You can find the files in " + path); }
    }

    async void RunChange(Func<Receipt> operation, bool undo, MigrationPlan? plan, Action? recheck = null, CancellationTokenSource? transfer = null, TextBlock? transferDetail = null)
    {
        if (busy) return;
        busy = true;
        Message();
        header.Content = Box(Row(10, Brand(33), Label("Relink", 20, Ink, true)), radius: 0, pad: new(32, 15));
        Body(Stack(18, Heading(undo ? "Restoring your files…" : "Checking files and fixing links…"),
            new ProgressBar { IsIndeterminate = true }, Detail("Keep your editing apps closed until this finishes. Large files may take a few minutes."),
            transferDetail ?? Detail("")));
        Footer(Label("Working on this computer", 14, Muted), transfer == null
            ? new Border { Height = 42 } : ActionButton("Cancel", transfer.Cancel));
        try
        {
            var receipt = await Task.Run(operation);
            current = null;
            goBack = Welcome;
            var title = !undo && receipt.Library == LibraryMode.Copy ? "Library copied" : receipt.LinksOnly ? (undo ? "Projects restored" : "Links fixed") : undo ? "Files restored" : "Move complete";
            var summary = Stack(17,
                Row(11, Icon(Check, Green, 27), Heading(title)),
                MoveRoute(receipt, undo),
                Detail(undo ? $"Relink restored {Plural(receipt.Projects.Count, "project")}."
                    : $"Relink fixed {Plural(receipt.Updates, "link")} in {Plural(plan?.EditableProjects ?? receipt.Projects.Count, "project")}.", Ink));
            if (!undo && receipt.LinksOnly && receipt.Manual > 0 && plan != null)
                summary.Children.Add(UnchangedLinks(plan));
            if (!undo && !receipt.LinksOnly && plan != null && (receipt.Manual > 0 || plan.Scan.Issues.Count != 0))
            {
                var next = Stack(9, Heading(IsTrial(receipt) ? "What would you do next?" : "What to check next", 17),
                    Detail(ManualNote(receipt.Manual, plan.Scan.Issues.Count), Amber));
                foreach (var group in plan.Changes.Where(c => NeedsHelp(c.Status)).GroupBy(c => c.ProjectAfter))
                    next.Children.Add(Hint(Detail($"{NameOf(group.Key)}   ·   {group.First().Original.Format}", Ink), ItemLocation(receipt, group.Key)));
                foreach (var issue in plan.Scan.Issues) next.Children.Add(Detail(issue.Path, Amber));
                if (IsTrial(receipt)) next.Children.Add(Detail("These are practice projects. Try “Undo this move” to see how to put them back.", Ink));
                summary.Children.Add(Box(next, "#FFF5E6", pad: new(18)));
            }
            if (!undo && !IsTrial(receipt))
                summary.Children.Add(Detail("Open your projects to check that the files work. If you want to undo, do it before saving any new changes."));
            if (!IsTrial(receipt))
            {
                var folder = (receipt.Library is LibraryMode.Copy or LibraryMode.Move) && !undo ? receipt.Destination : receipt.LinksOnly ? receipt.Source : Path.GetDirectoryName(undo ? receipt.Source : receipt.Destination);
                if (folder != null) summary.Children.Add(ActionButton("Show folder", () => OpenFolder(folder), Folder));
            }
            if (recheck != null) summary.Children.Add(ActionButton("Check folder again", recheck, Refresh));
            Body(summary);
            Footer(ActionButton("All changes", History, ClockIcon, flat: true), Row(8,
                undo || receipt.Library == LibraryMode.Copy && receipt.Projects.Count == 0 ? new Border() : ActionButton(receipt.LinksOnly ? "Undo this repair" : "Undo this move", () => ConfirmUndo(receipt), Back),
                ActionButton("Done", Welcome, Check, true)));
        }
        catch (OperationCanceledException) when (transfer != null)
        {
            Welcome();
            Message("Transfer cancelled. Your original files are in place.");
        }
        catch (Exception e)
        {
            Subheader(undo ? "Couldn’t put the files back" : "Couldn’t finish the repair", Welcome);
            var advice = e.Message switch
            {
                var text when text.Contains("changed", StringComparison.OrdinalIgnoreCase) =>
                    undo ? "Some files changed. Relink stopped to protect your newer work. Keep your backups."
                         : "A file changed since the search. Run the search again.",
                var text when text.Contains("occupied") || text.Contains("already exists") =>
                    "Something already has that name. Check the folder before trying again.",
                var text when text.Contains("rolled back") => "Relink put the files back. Close any open projects and try again.",
                _ => "Close your editing apps. Check your history for an unfinished restore before you try again."
            };
            Body(Stack(18, Heading("What you can do"), Detail(advice, Ink),
                new Expander { Header = "Show details", Content = Detail(e.Message) }));
            Footer(ActionButton("Start over", Welcome, Back), ActionButton("See history", History, ClockIcon, true));
        }
        finally { transfer?.Dispose(); busy = false; }
    }
}
