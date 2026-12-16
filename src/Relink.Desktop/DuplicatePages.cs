using Avalonia.Controls;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    string NewDuplicateExample()
    {
        trialRoot = Directory.CreateDirectory(Path.Combine(Directory.GetParent(migrations.HistoryDirectory)!.FullName,
            "Trials", Guid.NewGuid().ToString("N")[..10])).FullName;
        var root = Path.Combine(trialRoot, "Festival");
        var music = Directory.CreateDirectory(Path.Combine(root, "Music")).FullName;
        var backup = Directory.CreateDirectory(Path.Combine(root, "Spare")).FullName;
        var sample = Path.Combine(exampleRoot, "Assets", "Music", "Dawn.wav");
        System.IO.File.Copy(sample, Path.Combine(music, "Dawn.wav"));
        System.IO.File.Copy(sample, Path.Combine(backup, "Old song.wav"));
        System.IO.File.WriteAllText(Path.Combine(root, "Concert.m3u8"), "Music/Dawn.wav\nSpare/Old song.wav\n");
        System.IO.File.WriteAllText(Path.Combine(root, "Trailer.html"), "<audio src='Spare/Old%20song.wav'></audio>");
        example = true;
        return root;
    }

    void DuplicateTrial()
    {
        try { CheckHealth(NewDuplicateExample()); }
        catch (Exception e) { HealthStart(); Message(e.Message); }
    }

    void ReviewDuplicates(ProjectHealth health, HashSet<int> choices, int number)
    {
        void Return() => ShowHealth(health, choices);
        Subheader("Duplicate media", Return, example ? Tag("Practice") : null);
        var group = health.MediaGroups[number];
        var list = Stack(14, Heading("Which copy should your projects use?"),
            Detail("These files have the same contents. Choose one to preview changes. Relink only knows about links it found in the folder you checked."),
            Box(Stack(5, Heading($"{group.Copies.Length} copies   ·   {FileSize(group.BytesPerFile)} each", 17),
                Detail($"{FileSize(group.ExtraBytes)} in extra copies. Reconnecting leaves every copy on disk.", Ink)),
                "#EAF0FF", pad: new(16, 13)));
        foreach (var copy in group.Copies)
        {
            var info = Stack(5, Label(NameOf(copy.Path), 16, Ink, true), Location(DisplayPath(copy.Path)));
            if (copy.Projects.Length == 0) info.Children.Add(Detail("No links detected in this folder."));
            else
            {
                info.Children.Add(Label($"Used by {Plural(copy.Projects.Length, "project")}", 14, Green, true));
                foreach (var project in copy.Projects) info.Children.Add(Location(DisplayPath(project), Ink));
            }
            var use = ActionButton("Use this copy", () =>
            {
                try
                {
                    var plan = new SharedMediaPlan(health, copy.Path);
                    ConfirmSharedMedia(plan, () => ReviewDuplicates(health, choices, number));
                }
                catch (Exception e) { Message(e.Message); }
            }, Arrow);
            Avalonia.Automation.AutomationProperties.SetName(use, "Use " + DisplayPath(copy.Path));
            list.Children.Add(Box(Columns("*,Auto", info, use), pad: new(17, 13), border: Line));
        }
        Body(list);
        var previous = ActionButton("Previous", () => ReviewDuplicates(health, choices, number - 1), Back);
        var next = ActionButton("Next group", () => ReviewDuplicates(health, choices, number + 1), Arrow);
        previous.IsEnabled = number > 0;
        next.IsEnabled = number + 1 < health.MediaGroups.Length;
        Footer(Detail($"Group {number + 1} of {health.MediaGroups.Length}   ·   Largest groups first"),
            health.MediaGroups.Length > 1 ? Row(9, previous, next) : ActionButton("Back to results", Return, Back));
    }

    void ConfirmSharedMedia(SharedMediaPlan share, Action back)
    {
        Subheader("Review links", back, example ? Tag("Practice") : null);
        var plan = share.Plan;
        var list = Stack(14, Heading(share.Updates == 0 ? "No links to reconnect" :
            $"Reconnect {Plural(share.Updates, "link")} in {Plural(plan.EditableProjects, "project")}?"),
            Box(Stack(5, Heading("Use this file", 16), Location(DisplayPath(share.Keep), Blue)), "#EAF0FF", pad: new(16)),
            Detail("Close your editing apps first. Relink backs up the projects it changes. Editing the shared file later will affect every project using it. Keep all copies for undo."));
        if (share.Issues.Count > 0)
            list.Children.Add(Detail("Some files could not be checked. See the full health report for details.", Amber));
        if (share.Manual > 0) list.Children.Add(UnchangedLinks(plan));
        foreach (var group in share.Changes.Where(c => c.Status == Outcome.Update).GroupBy(c => c.Original.Asset, Paths.Comparer))
        {
            var row = Stack(6, Label("Switch from", 14, Muted, true), Location(DisplayPath(group.Key), Ink), Divider());
            foreach (var name in group.Select(c => c.Original.Project).Distinct(Paths.Comparer))
                row.Children.Add(Location(DisplayPath(name), Blue));
            list.Children.Add(Box(row, pad: new(16), border: Line));
        }
        var apply = ActionButton("Reconnect projects", () => RunChange(() => migrations.Share(share), false,
            plan, () => CheckHealth(share.Folder)), Check, true);
        apply.IsEnabled = share.Updates > 0;
        Body(list);
        Footer(Detail("You can undo this repair."), Row(9, ActionButton("Cancel", back), apply));
    }
}
