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
    void CopyExample()
    {
        try
        {
            var parent = Directory.GetParent(migrations.HistoryDirectory)!.FullName;
            var copy = Path.Combine(parent, "Trials", Guid.NewGuid().ToString("N")[..10]);
            foreach (string relative in new[] { "Projects", Path.Combine("Assets", "Music") })
            {
                var output = Directory.CreateDirectory(Path.Combine(copy, relative)).FullName;
                foreach (var path in Directory.EnumerateFiles(Path.Combine(exampleRoot, relative)))
                {
                    if (System.IO.File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                    System.IO.File.Copy(path, Path.Combine(output, Path.GetFileName(path)));
                }
            }
            Directory.CreateDirectory(Path.Combine(copy, "Archive"));
            example = true;
            trialRoot = copy;
            selected = Path.Combine(copy, "Assets", "Music");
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
                var reason = group.Key == "Blender" ? "Relink can’t fix Blender links. Open these projects after the move to check the files."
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
        var root = Path.GetDirectoryName(Path.GetDirectoryName(receipt.Source)!)!;
        return Path.Combine("Practice", Path.GetRelativePath(root, path));
    }

    Control MoveRoute(Receipt receipt, bool undo)
    {
        var from = ItemLocation(receipt, receipt.Source);
        var to = ItemLocation(receipt, receipt.Destination);
        return undo ? Route(to, from) : Route(from, to);
    }

    void History()
    {
        job?.Cancel();
        job = null;
        Subheader("Undo a move", Welcome);
        var list = Stack(14, Heading("Your moves"),
            Detail("Choose Undo to put a file or folder back and restore the projects Relink changed. You’ll get to check the details first."));
        try
        {
            var records = migrations.History().ToList();
            if (records.Count == 0) list.Children.Add(Box(Detail("You haven’t moved anything with Relink yet. Your moves will appear here."), pad: new(22), border: Line));
            foreach (var record in records)
            {
                bool complete = record.State == MoveState.Undone;
                var action = complete ? (Control)Tag("Undone", Muted, Surface) : ActionButton(
                    record.State == MoveState.Applied ? "Undo" : "Finish restoring", () => ConfirmUndo(record), Back);
                action.VerticalAlignment = VerticalAlignment.Center;
                string location = ItemLocation(record, record.Destination);
                var name = (IsTrial(record) ? "Practice   ·   " : "") + NameOf(record.Source);
                var info = Stack(5, Label(name, 16, Ink, true),
                    Detail((complete ? "Restored to " + ItemLocation(record, record.Source) : "Moved to " + location)),
                    Detail($"{record.Created.ToLocalTime():g}   ·   {Plural(record.Projects.Count, "project")}"));
                info.Margin = new(0, 0, 16, 0);
                list.Children.Add(Box(Columns("*,Auto", info, action), pad: new(19, 15), border: Line));
            }
        }
        catch (Exception e) { Message("Couldn’t load your moves. " + e.Message); }
        Body(list);
        Footer(Label("Saved on this computer", 14, Muted), ActionButton("Done", Welcome, Check, true));
    }

    void ConfirmUndo(Receipt receipt)
    {
        Subheader("Undo a move", History);
        var list = Stack(16, Heading($"Put “{NameOf(receipt.Source)}” back?"),
            MoveRoute(receipt, true),
            Detail("Close your editing apps. If any of these files have changed since the move, Relink will stop to protect your work."),
            Heading($"Relink will restore {Plural(receipt.Projects.Count, "project")}", 17));
        foreach (var p in receipt.Projects) list.Children.Add(Detail(ItemLocation(receipt, p.BeforePath), Ink));
        Body(list);
        Footer(Label(IsTrial(receipt) ? "Practice files only" : "You’re about to undo this move.", 14, Muted),
            Row(10, ActionButton("Cancel", History), ActionButton("Put files back",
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

    async void RunChange(Func<Receipt> operation, bool undo, MigrationPlan? plan)
    {
        if (busy) return;
        busy = true;
        Message();
        header.Content = Box(Row(10, Brand(33), Label("Relink", 20, Ink, true)), radius: 0, pad: new(32, 15));
        Body(Stack(18, Heading(undo ? "Restoring your files…" : "Checking files and fixing links…"),
            new ProgressBar { IsIndeterminate = true }, Detail("Keep your editing apps closed until this finishes. Large files may take a few minutes.")));
        Footer(Label("Working on this computer", 14, Muted), new Border { Height = 42 });
        try
        {
            var receipt = await Task.Run(operation);
            current = null;
            goBack = Welcome;
            var title = undo ? "Files restored" : "Move complete";
            var summary = Stack(17,
                Row(11, Icon(Check, Green, 27), Heading(title)),
                MoveRoute(receipt, undo),
                Detail(undo ? $"Relink put everything back and restored {Plural(receipt.Projects.Count, "project")}."
                    : $"Relink fixed {Plural(receipt.Updates, "link")} in {Plural(receipt.Projects.Count, "project")}.", Ink));
            if (!undo && plan != null && (receipt.Manual > 0 || plan.Scan.Issues.Count != 0))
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
                var folder = Path.GetDirectoryName(undo ? receipt.Source : receipt.Destination);
                if (folder != null) summary.Children.Add(ActionButton("Show folder", () => OpenFolder(folder), Folder));
            }
            Body(summary);
            Footer(ActionButton("All moves", History, ClockIcon, flat: true), Row(8,
                undo ? new Border() : ActionButton("Undo this move", () => ConfirmUndo(receipt), Back),
                ActionButton("Done", Welcome, Check, true)));
        }
        catch (Exception e)
        {
            Subheader(undo ? "Couldn’t put the files back" : "Couldn’t finish the move", Welcome);
            var advice = e.Message switch
            {
                var text when text.Contains("changed", StringComparison.OrdinalIgnoreCase) =>
                    undo ? "Some files changed after the move. Relink stopped to protect your newer work. Keep your backups."
                         : "A file changed since the search. Check for projects again before moving anything.",
                var text when text.Contains("occupied") || text.Contains("already exists") =>
                    "Something already has that name. Check the folder before trying again.",
                var text when text.Contains("rolled back") => "Relink put the files back. Close any open projects and try again.",
                _ => "Close your editing apps. Check your moves for an unfinished restore before you try again."
            };
            Body(Stack(18, Heading("What you can do"), Detail(advice, Ink),
                new Expander { Header = "Show details", Content = Detail(e.Message) }));
            Footer(ActionButton("Start over", Welcome, Back), ActionButton("See my moves", History, ClockIcon, true));
        }
        finally { busy = false; }
    }
}
