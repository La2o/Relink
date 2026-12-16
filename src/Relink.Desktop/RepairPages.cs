using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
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
            var result = new Scanner().Inspect(Path.Combine(copy, "Assets", "Music"), [copy]);
            ShowScan(result);
            Preview();
            Message("You’re working on a separate copy of the example. The original files will stay in place.", true);
        }
        catch (Exception e) { Message(e.Message); }
    }

    static Control Route(string from, string to) => Box(Stack(10,
        Columns("64,*", Label("From", 13, Muted, true), Detail(from, Ink)),
        Divider(), Columns("64,*", Label("To", 13, Muted, true), Detail(to, Blue))),
        border: Line, pad: new(19, 16));

    void ConfirmRepair(MigrationPlan plan)
    {
        void BackToPlan() => Preview(plan.Destination);
        Subheader("Review repair", BackToPlan);
        var contents = Stack(17, Label($"Move and repair {Plural(plan.EditableProjects, "project file")}?", 23, Ink, true),
            Route(plan.Scan.Target, plan.Destination),
            Detail("Close your editing apps first. Relink will verify the move, back up the projects on this device and update their paths. You can undo from History until the files change."));
        var manual = plan.Manual > 0 || plan.Scan.Issues.Count > 0;
        var apply = ActionButton("Move and repair", () => RunChange(
            () => migrations.Apply(plan, manual), false, plan), Arrow, true);
        if (manual)
        {
            var accept = new CheckBox { Content = Label("Continue with these items left for manual review", 13, Ink, true) };
            apply.IsEnabled = false;
            accept.IsCheckedChanged += (_, _) => apply.IsEnabled = accept.IsChecked == true;
            var warning = Stack(5, Label($"{plan.Manual} unresolved paths   ·   {plan.Scan.Issues.Count} scan issues", 14, Amber, true),
                Detail("These references may break. Relink skips missing assets and uncertain matches, including Blender paths.", Amber));
            foreach (var name in plan.Changes.Where(c => c.Status is Outcome.Missing or Outcome.Review)
                         .Select(c => c.Original.Project).Concat(plan.Scan.Issues.Select(i => i.Path))
                         .Distinct(Paths.Comparer).Take(5))
                warning.Children.Add(Detail(name, Amber));
            warning.Children.Add(accept);
            contents.Children.Add(Box(warning, "#FFF5E6", pad: new(18, 13)));
        }
        contents.Children.Add(Label("Projects to update", 16, Ink, true));
        var projects = Stack(0);
        foreach (var group in plan.Changes.Where(c => c.Status == Outcome.Update).GroupBy(c => c.Original.Project))
        {
            if (projects.Children.Count > 0) projects.Children.Add(Divider());
            projects.Children.Add(Box(Columns("49,*,Auto", Badge(group.First().Original.Format),
                Detail(group.Key, Ink), Tag(Plural(group.Count(), "path"))), radius: 0, pad: new(17, 11)));
        }
        var border = Box(projects, border: Line);
        border.ClipToBounds = true;
        contents.Children.Add(border);
        Body(contents);
        Footer(Label(Plural(plan.Updates, "path") + " to update", 13, Muted), Row(10,
            ActionButton("Cancel", BackToPlan), apply));
    }

    void Home()
    {
        if (current != null) Results();
        else StartExample();
    }

    void History()
    {
        job?.Cancel();
        job = null;
        Subheader("History", Home);
        var list = Stack(14, Label("Moves and repairs", 23, Ink, true),
            Detail("Undo restores both the original paths and the backed-up project files. Relink checks for edits and new files before it restores anything."));
        try
        {
            var records = migrations.History().ToList();
            if (records.Count == 0) list.Children.Add(Box(Detail("No moves recorded on this device."), pad: new(22), border: Line));
            foreach (var record in records)
            {
                bool complete = record.State == MoveState.Undone;
                var action = complete ? (Control)Tag("Undone", Muted, Surface) : ActionButton(
                    record.State == MoveState.Applied ? "Undo" : "Recover", () => ConfirmUndo(record), Back);
                action.VerticalAlignment = VerticalAlignment.Center;
                var info = Stack(5, Label($"{Path.GetFileName(record.Source)}  →  {Path.GetFileName(record.Destination)}", 15, Ink, true),
                    Detail(record.Destination), Detail($"{record.Created.ToLocalTime():g}   ·   {Plural(record.Projects.Count, "project file")}"));
                info.Margin = new(0, 0, 16, 0);
                list.Children.Add(Box(Columns("*,Auto", info, action), pad: new(19, 15), border: Line));
            }
        }
        catch (Exception e) { Message(e.Message); }
        list.Children.Add(Detail("Backup folder   " + migrations.HistoryDirectory));
        Body(list);
        Footer(Label("Local history", 13, Muted), ActionButton("Done", Home, Check, true));
    }

    void ConfirmUndo(Receipt receipt)
    {
        Subheader("Undo move", History);
        var list = Stack(16, Label("Restore the original files?", 23, Ink, true),
            Route(receipt.Destination, receipt.Source),
            Detail("Close your editing apps. Undo will stop if an edited project or the contents of the moved selection have changed."),
            Label(Plural(receipt.Projects.Count, "project file") + " to restore", 16, Ink, true));
        foreach (var p in receipt.Projects) list.Children.Add(Detail(p.BeforePath, Ink));
        Body(list);
        Footer(Label(receipt.Created.ToLocalTime().ToString("g"), 13, Muted),
            Row(10, ActionButton("Cancel", History), ActionButton("Restore and undo",
                () => RunChange(() => migrations.Undo(receipt.Id), true, null), Back, true)));
    }

    async void RunChange(Func<Receipt> operation, bool undo, MigrationPlan? plan)
    {
        if (busy) return;
        busy = true;
        Message();
        header.Content = Box(Row(10, Brand(33), Label("Relink", 20, Ink, true)), radius: 0, pad: new(32, 15));
        Body(Stack(18, Label(undo ? "Checking backups and restoring files…" : "Checking files and repairing references…", 21, Ink, true),
            new ProgressBar { IsIndeterminate = true }, Detail("Keep project files closed until this finishes. Verifying large assets may take a few minutes.")));
        Footer(Label("Working locally", 13, Muted), new Border { Height = 42 });
        try
        {
            var receipt = await Task.Run(operation);
            current = null;
            Subheader(undo ? "Undo complete" : "Repair complete", Home);
            var summary = Stack(17,
                Row(11, Icon(Check, Green, 27), Label(undo ? "Original files restored" : "Move complete", 23, Ink, true)),
                Route(undo ? receipt.Destination : receipt.Source, undo ? receipt.Source : receipt.Destination),
                Detail($"{Plural(receipt.Projects.Count, "project file")} {(undo ? "restored" : "updated")}   ·   {Plural(receipt.Updates, "path")}", Ink));
            if (!undo && (receipt.Manual > 0 || plan!.Scan.Issues.Count != 0))
                summary.Children.Add(Detail($"{receipt.Manual} paths and {plan!.Scan.Issues.Count} scan issues still need review.", Amber));
            summary.Children.Add(Detail("Backup folder   " + Path.Combine(migrations.HistoryDirectory, receipt.Id)));
            Body(summary);
            Footer(ActionButton("History", History, flat: true), Row(8,
                undo ? new Border() : ActionButton("Undo", () => ConfirmUndo(receipt), Back),
                ActionButton("Done", Home, Check, true)));
        }
        catch (Exception e)
        {
            History();
            Message(e.Message);
        }
        finally { busy = false; }
    }
}
