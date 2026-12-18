using Avalonia.Controls;
using Avalonia.Layout;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    const string SearchIcon = "M18 10 A8 8 0 1 1 2 10 A8 8 0 1 1 18 10 M16 16 L22 22";

    void RecoveryFolders(string? projects = null, string? media = null)
    {
        job?.Cancel();
        job = null;
        example = false;
        trialRoot = null;
        current = null;
        Subheader("Find missing files", Welcome);
        var search = ActionButton("Search folders", () => FindMissing(projects!, media!), SearchIcon, true);
        search.IsEnabled = projects != null && media != null;
        Control Picker(bool first, string title, string tip, string? path)
        {
            var pick = ActionButton(path == null ? "Choose folder" : "Change", async () =>
            {
                try
                {
                    if (await Browse(true, title) is not { } folder) return;
                    if (Paths.Inside(Paths.Full(folder), exampleRoot))
                    {
                        Message("Use “Try a repair” below to work with a copy of the practice files.");
                        return;
                    }
                    RecoveryFolders(first ? folder : projects, first ? media : folder);
                }
                catch (Exception e) { Message(e.Message); }
            }, Folder);
            return Box(Columns("50,*,Auto", Center(Box(Label(first ? "1" : "2", 16, Blue, true), "#EAF0FF", 18, new(12, 7))),
                Stack(6, Heading(title, 17), path == null ? Detail(tip) : Location(path, Blue)), pick), pad: new(17, 20), border: Line);
        }
        Body(Stack(18, Stack(7, Heading("Where should Relink look?"),
            Detail("If a drive is unplugged, reconnect it first. Your files may still be in the right place.")),
            Picker(true, "Where are your projects?", "Choose the folder with your edits, sets, scenes or web pages.", projects),
            Picker(false, "Where are the missing files now?", "Choose a folder to search for the original file names.", media),
            Detail("Relink checks subfolders too. You’ll see possible matches before anything changes."),
            Box(Columns("*,Auto", Stack(5, Heading("Want to practice first?", 16),
                Detail("Reconnect a missing music folder using sample projects.")),
                ActionButton("Try a repair", () => CopyExample(Trial.Recovery), Arrow)), "#EAF0FF", pad: new(18, 14))));
        Footer(Detail("Your files stay where they are."), search);
    }

    async void FindMissing(string projects, string media)
    {
        job?.Cancel();
        using var source = new CancellationTokenSource();
        job = source;
        void BackToFolders() => RecoveryFolders(example ? null : projects, example ? null : media);
        Subheader("Looking for missing files", BackToFolders);
        var subtitle = Detail("Checking projects and matching file names…");
        Body(Stack(20, Heading("Looking for files your projects can’t find"),
            new ProgressBar { IsIndeterminate = true, Height = 5 }, subtitle));
        Footer(Detail("No files will change during this search."), ActionButton("Cancel", BackToFolders));
        var useIndex = example ? null : index;
        var progress = new Progress<int>(n => subtitle.Text = $"{n:N0} items checked");
        try
        {
            var report = await Task.Run(() => Recovery.Find(projects, media, source.Token, progress, useIndex));
            if (job != source || source.IsCancellationRequested) return;
            page = 0;
            Matches(report, new(Paths.Comparer));
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception e) { if (job == source) { BackToFolders(); Message(e.Message); } }
        finally { if (job == source) job = null; }
    }

    void Matches(Recovery report, Dictionary<string, string> choices)
    {
        void RefreshMatches() => Matches(report, choices);
        void BackToFolders() => RecoveryFolders(example ? null : report.Projects, example ? null : report.SearchFolder);
        Subheader("Review matches", BackToFolders, example ? Tag("Practice") : ActionButton("Search again",
            () => FindMissing(report.Projects, report.SearchFolder), Refresh, flat: true));
        var files = report.Files;
        var singles = report.Singles();
        int absent = files.Count(f => f.Matches.Length == 0);
        var list = Stack(14);
        if (files.Count == 0)
        {
            list.Children.Add(Heading(report.Inspected == 0 ? "No supported projects found" : "No missing links found here"));
            list.Children.Add(Detail($"Checked {Plural(report.Inspected, "file")}. Relink can only check supported links in the folders you choose."));
            list.Children.Add(Location(DisplayPath(report.Projects)));
        }
        else
        {
            int projects = files.SelectMany(f => f.Links).Select(f => f.Project).Distinct(Paths.Comparer).Count();
            list.Children.Add(Heading($"{Plural(files.Count, "missing file")} in {Plural(projects, "project")}"));
            list.Children.Add(Detail($"{singles.Count} with a single match   ·   {files.Count - absent - singles.Count} to check by hand   ·   {absent} not found", Ink));
            list.Children.Add(Detail("Check the paths before you choose. Different files can share a name. Links marked for review need a manual check."));
            if (report.UnavailableDrives.Length > 0)
                list.Children.Add(Detail($"Relink can’t see {string.Join(", ", report.UnavailableDrives)}. If a drive is unplugged, reconnect it and search again.", Amber));
            var select = ActionButton("Select single matches", () =>
            {
                foreach (var pair in singles) choices[pair.Key] = pair.Value;
                RefreshMatches();
            }, Check);
            select.IsEnabled = singles.Count > 0;
            list.Children.Add(Row(10, select, ActionButton("Clear selection", () => { choices.Clear(); RefreshMatches(); }, flat: true)));
            foreach (var item in files.Skip(page * 20).Take(20))
            {
                var selectedPath = choices.GetValueOrDefault(item.Original);
                string status = selectedPath != null ? "Selected" : item.Matches.Length == 0 ? "Not found"
                    : item.Links.All(l => l.Link.Uncertain) ? "Check by hand"
                    : item.SharedName ? "Shared name" : item.Matches.Length == 1 ? "1 match" : $"{item.Matches.Length:N0} matches";
                var label = selectedPath != null ? Tag(status, Green, "#E8F7F0") :
                    singles.ContainsKey(item.Original) ? Tag(status) : Tag(status, Amber, "#FFF1DC");
                var info = Stack(5, Columns("*,Auto", Label(NameOf(item.Original), 16, Ink, true), label),
                    Location(DisplayPath(item.Original)));
                if (selectedPath != null || item.Matches.Length == 1)
                    info.Children.Add(Columns("68,*", Label(selectedPath != null ? "Use" : "Found", 13, Blue, true),
                        Location(DisplayPath(selectedPath ?? item.Matches[0].Path), Blue)));
                info.Margin = new(0, 0, 16, 0);
                var view = ActionButton("Review", () => ChooseMatch(report, item, choices), Chevron);
                list.Children.Add(Box(Columns("*,Auto", info, view), pad: new(18, 13), border: Line));
            }
            if (files.Count > 20) list.Children.Add(Paging(files.Count, RefreshMatches, 20));
        }
        if (report.Scan.Reused > 0) list.Children.Add(Detail($"Reused saved links from {Plural(report.Scan.Reused, "unchanged file")}."));
        if (report.Issues.Count > 0)
        {
            var details = Stack(9);
            foreach (var issue in report.Issues.Take(100))
                details.Children.Add(Stack(4, Location(issue.Path), Detail(issue.Reason, Amber)));
            list.Children.Insert(1, new Expander { Header = $"Couldn’t fully check {Plural(report.Issues.Count, "item")} · Show details", Content = details });
        }
        Body(list);
        var review = ActionButton("Review repairs", () => ConfirmLinks(report, choices), Arrow, true);
        review.IsEnabled = choices.Count > 0;
        Footer(Detail($"{Plural(choices.Count, "file")} selected"), !files.Any(f => f.Matches.Any(c => f.Links.Any(link => report.Suggest(link, c.Path) != null)))
            ? ActionButton("Choose folders", BackToFolders, Folder) : review);
    }

    void ChooseMatch(Recovery report, MissingFile item, Dictionary<string, string> choices)
    {
        void Return() => Matches(report, choices);
        Subheader("Choose a match", Return);
        var list = Stack(14, Heading(NameOf(item.Original)), Location(DisplayPath(item.Original)),
            Detail("Choose the right file for this old location. If you’re unsure, skip it."));
        if (item.Matches.Length == 0) list.Children.Add(Detail("No file with this name was found. Try a different search folder.", Amber));
        if (item.SharedName) list.Children.Add(Detail("Other missing files share this name. Check which copy belongs here.", Amber));
        foreach (var match in item.Matches)
        {
            var use = ActionButton("Use this file", () => { choices[item.Original] = match.Path; Return(); }, Check);
            use.IsEnabled = item.Links.Any(f => report.Suggest(f, match.Path) != null);
            var info = Stack(5, Location(DisplayPath(match.Path), Ink),
                Detail($"{match.Size:N0} bytes   ·   {match.LastWriteUtc.ToLocalTime():g}"));
            list.Children.Add(Box(Columns("*,Auto", info, use), pad: new(17), border: Line));
        }
        list.Children.Add(Heading("Projects that reference this location", 17));
        foreach (var project in item.Links.GroupBy(f => f.Project))
        {
            bool manual = item.Matches.Length > 0 && !project.Any(f => item.Matches.Any(c => report.Suggest(f, c.Path) != null));
            list.Children.Add(Columns("48,*", Badge(project.First().Format), Stack(4,
                Location(DisplayPath(project.Key), Ink), Detail(manual ? "Check by hand" : project.First().Format, manual ? Amber : Muted))));
        }
        Body(list);
        Footer(Detail("You’ll confirm all repairs together."), ActionButton("Skip this file", () => { choices.Remove(item.Original); Return(); }));
    }

    Control UnchangedLinks(MigrationPlan plan)
    {
        var names = plan.Changes.Where(c => NeedsHelp(c.Status))
            .Select(c => c.Original.Project).Distinct(Paths.Comparer).ToList();
        var list = Stack(6, Heading($"{Plural(plan.Manual, "link")} left unchanged", 16),
            Detail("Check these projects by hand.", Amber));
        foreach (var path in names.Take(5)) list.Children.Add(Location(DisplayPath(path), Ink));
        if (names.Count > 5)
        {
            var other = Stack(5);
            foreach (var path in names.Skip(5)) other.Children.Add(Location(DisplayPath(path)));
            list.Children.Add(new Expander { Header = $"Show {Plural(names.Count - 5, "more project")}", Content = other });
        }
        return Box(list, "#FFF5E6", pad: new(16, 12));
    }

    void ConfirmLinks(Recovery report, Dictionary<string, string> choices)
    {
        void BackToMatches() => Matches(report, choices);
        Subheader("One last check", BackToMatches, example ? Tag("Practice") : null);
        var plan = report.Preview(choices);
        var list = Stack(15, Heading($"Fix {Plural(plan.Updates, "link")} in {Plural(plan.EditableProjects, "project")}?"),
            Detail(example ? "Only practice projects will change. You can undo this repair."
                : "Close your editing apps first. Relink backs up each project before fixing its links. No media will move.", Ink));
        if (plan.Manual > 0) list.Children.Add(UnchangedLinks(plan));
        WarnGltf(list, plan.Changes);
        if (report.Issues.Count > 0)
            list.Children.Add(Detail($"Relink couldn’t fully check {Plural(report.Issues.Count, "item")}. Go back to see details.", Amber));
        foreach (var group in plan.Changes.Where(c => c.Status == Outcome.Update).GroupBy(c => c.Original.Asset, Paths.Comparer))
        {
            var row = Stack(7, Route(DisplayPath(group.Key), DisplayPath(group.First().AssetAfter)));
            foreach (var project in group.Select(c => c.ProjectAfter).Distinct(Paths.Comparer))
                row.Children.Add(Location(DisplayPath(project), Ink));
            list.Children.Add(row);
        }
        Body(list);
        Footer(Detail("You can undo this repair."), Row(10, ActionButton("Cancel", BackToMatches),
            ActionButton("Fix selected links", () => RunChange(() => migrations.Repair(report, choices), false, plan), Check, true)));
    }
}
