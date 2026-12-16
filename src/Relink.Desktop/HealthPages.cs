using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    // Keep recent locations in memory only. Always recheck files when reopening.
    readonly List<(string Folder, DateTime Time)> recentChecks = [];

    void HealthStart()
    {
        job?.Cancel();
        job = null;
        current = null;
        trialRoot = null;
        example = false;
        Subheader("Project health", Welcome);
        var list = Stack(16, Heading("Will this folder work on another computer?"),
            Detail("Choose a folder containing your projects and media. Relink checks for missing links, files outside the folder and identical copies."),
            Box(Stack(10, Heading("Check before sharing", 18),
                Detail("Include your projects and their media. Relink compares matching files by content, which can take time for large videos."),
                ActionButton("Choose project folder", async () =>
                {
                    try
                    {
                        if (await Browse(true, "Choose the folder you plan to share") is { } path) CheckHealth(path);
                    }
                    catch (Exception e) { Message(e.Message); }
                }, Folder, true)), pad: new(19), border: Line),
            Box(Columns("*,Auto", Stack(5, Heading("Try it with a playlist", 16),
                Detail("Spot a song that still plays from the old folder.")), ActionButton("Try a check", HealthTrial, Arrow)),
                "#EAF0FF", pad: new(18, 13)),
            Box(Columns("*,Auto", Stack(5, Heading("Find duplicate media", 16),
                Detail("See two projects use different copies of the same song.")), ActionButton("Try duplicates", DuplicateTrial, Arrow)),
                "#E8F7F1", pad: new(18, 13)));
        if (recentChecks.Count > 0)
        {
            list.Children.Add(Columns("*,Auto", Heading("Checked this session", 16),
                ActionButton("Clear list", () => { recentChecks.Clear(); HealthStart(); }, flat: true)));
            foreach (var item in recentChecks)
                list.Children.Add(Columns("*,Auto", Stack(5, Detail($"{item.Time:t}   ·   {NameOf(item.Folder)}", Ink),
                    Location(item.Folder)), ActionButton("Check again", () => CheckHealth(item.Folder), Refresh)));
        }
        Body(list);
        Footer(Detail("Checks run on this computer. No files will change."), ActionButton("Back to start", Welcome, Back));
    }

    void HealthTrial()
    {
        try
        {
            trialRoot = Directory.CreateDirectory(Path.Combine(Directory.GetParent(migrations.HistoryDirectory)!.FullName,
                "Trials", Guid.NewGuid().ToString("N")[..10])).FullName;
            var folder = Path.Combine(trialRoot, "Road trip");
            var media = Directory.CreateDirectory(Path.Combine(folder, "Music")).FullName;
            var original = Path.Combine(trialRoot, "Sunrise.wav");
            var sample = Directory.EnumerateFiles(Path.Combine(exampleRoot, "Assets", "Music")).First();
            System.IO.File.Copy(sample, original);
            System.IO.File.Copy(original, Path.Combine(media, NameOf(original)));
            System.IO.File.WriteAllText(Path.Combine(folder, "My playlist.m3u8"), original + Environment.NewLine);
            example = true;
            CheckHealth(folder);
        }
        catch (Exception e) { HealthStart(); Message(e.Message); }
    }

    async void CheckHealth(string folder)
    {
        job?.Cancel();
        using var source = new CancellationTokenSource();
        job = source;
        Subheader("Project health", HealthStart);
        Body(Stack(17, Heading("Checking links and comparing files…"),
            new ProgressBar { IsIndeterminate = true, Height = 5 }, Location(DisplayPath(folder))));
        Footer(Detail("No files have changed."), ActionButton("Cancel", HealthStart));
        try
        {
            var health = await Task.Run(() => ProjectHealth.Check(folder, source.Token));
            if (job != source || source.IsCancellationRequested) return;
            if (!example)
            {
                recentChecks.RemoveAll(r => Paths.Comparer.Equals(r.Folder, folder));
                recentChecks.Insert(0, (folder, DateTime.Now));
                if (recentChecks.Count > 5) recentChecks.RemoveAt(5);
            }
            ShowHealth(health, []);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (job == source) { HealthStart(); Message(e.Message); } }
        finally { if (job == source) job = null; }
    }

    async void SaveHealth(ProjectHealth health)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new() {
                Title = "Save project health report", SuggestedFileName = "Project health.txt",
                FileTypeChoices = [new("Text document") { Patterns = ["*.txt"] }], DefaultExtension = "txt" });
            if (file?.TryGetLocalPath() is not { } path) return;
            await Task.Run(() => health.Save(path));
            Message("Report saved. It includes full file locations.");
        }
        catch (Exception e) { Message("Choose a new file name. " + e.Message); }
    }

    void ShowHealth(ProjectHealth health, HashSet<int> choices)
    {
        Subheader("Project health", HealthStart, example ? Tag("Practice") : null);
        var list = Stack(13, Heading(health.Summary), Location(DisplayPath(health.Folder)),
            Detail("This checks the local links Relink can read. Test the project in its app too."));
        int Count(LinkHealth status) => health.Links.Count(l => l.Status == status);
        Control Total(int n, string label) => Box(Stack(4, Label(n.ToString(), 22, Ink, true), Detail(label)),
            pad: new(13), border: Line);
        list.Children.Add(Columns("*,8,*,8,*,8,*",
            Total(Count(LinkHealth.Inside), "Travel with folder"), new Border(),
            Total(Count(LinkHealth.Outside), "Outside folder"), new Border(),
            Total(Count(LinkHealth.FixedLocation), "Tied to location"), new Border(),
            Total(Count(LinkHealth.Missing), "Missing")));
        if (health.MediaGroups.Length > 0)
            list.Children.Add(Box(Columns("*,Auto", Stack(5,
                Heading($"{FileSize(health.ExtraMediaBytes)} in extra media copies", 17),
                Detail("See which projects use each copy. All files stay in place.")),
                ActionButton("Review duplicates", () => ReviewDuplicates(health, choices, 0), Arrow)),
                "#EAF0FF", pad: new(16, 12)));
        if (health.Issues.Count > 0 || Count(LinkHealth.Review) > 0)
        {
            var warnings = Stack(6, Detail($"Check by hand   ·   {Plural(Count(LinkHealth.Review), "link")}   ·   {health.Issues.Count} incomplete checks", Amber));
            foreach (var issue in health.Issues) warnings.Children.Add(Location($"{DisplayPath(issue.Path)}   {issue.Reason}"));
            list.Children.Add(Box(warnings, "#FFF5E6", pad: new(14)));
        }
        if (Count(LinkHealth.Missing) > 0)
            list.Children.Add(ActionButton("Find missing files", () => RecoveryFolders(health.Folder), SearchIcon));
        var review = ActionButton("Review fixes", () => ConfirmHealth(health, choices), Arrow, true);
        review.IsEnabled = choices.Count > 0;
        if (health.Fixes > 0)
            list.Children.Add(Heading("Choose which links to fix", 17));
        var healthy = Stack(7);
        foreach (var (index, link) in health.Links.Index())
        {
            var f = link.Original;
            if (link.Status == LinkHealth.Inside)
            {
                healthy.Children.Add(Location($"{DisplayPath(f.Project)}  →  {DisplayPath(f.Asset)}"));
                continue;
            }
            var row = Stack(6, Label(link.Description, 15, Amber, true),
                Location(DisplayPath(f.Project), Ink), Location("Uses   " + DisplayPath(f.Asset)));
            if (link.Proposed != null)
            {
                var toggle = new CheckBox { IsChecked = choices.Contains(index),
                    Content = Label(link.Status == LinkHealth.Outside ? "Use the identical copy" : "Make this link travel with the folder", 14, Blue, true) };
                toggle.IsCheckedChanged += (_, _) =>
                {
                    if (toggle.IsChecked == true) choices.Add(index);
                    else choices.Remove(index);
                    review.IsEnabled = choices.Count > 0;
                };
                row.Children.Add(toggle);
                row.Children.Add(Location(DisplayPath(link.Replacement!), Ink));
                row.Children.Add(Detail(link.PortableAfter ? "After this fix, the link will travel with the folder."
                    : "This fix uses the local copy. Moving it again may break the link.", link.PortableAfter ? Green : Amber));
            }
            else if (link.Status == LinkHealth.Outside)
                row.Children.Add(Detail("Include this file and reconnect it in the project’s app."));
            else if (link.Status == LinkHealth.FixedLocation)
                row.Children.Add(Detail("This link uses a specific location. Check it in the app after copying."));
            list.Children.Add(Box(row, pad: new(15, 12), border: Line));
        }
        if (healthy.Children.Count > 0)
            list.Children.Add(new Expander { Header = "Links that travel with this folder", Content = healthy });
        if (health.Duplicates.Length > 0)
        {
            var copies = Stack(6, Detail("Identical files can be used by different projects. Relink leaves them in place."));
            foreach (var group in health.Duplicates)
            {
                copies.Children.Add(Label($"{group.Files.Length} copies   ·   {FileSize(group.BytesPerFile)} each", 14, Ink, true));
                foreach (var file in group.Files) copies.Children.Add(Location(DisplayPath(file)));
            }
            list.Children.Add(new Expander { Header = $"Identical files   ·   {Plural(health.Duplicates.Length, "group")}", Content = copies });
        }
        Body(list);
        Footer(ActionButton("Save report", () => SaveHealth(health), Save),
            Row(9, ActionButton("Check again", () => CheckHealth(health.Folder), Refresh),
                health.Fixes > 0 ? review : ActionButton("Done", Welcome, Check, true)));
    }

    void ConfirmHealth(ProjectHealth health, HashSet<int> choices)
    {
        void BackToHealth() => ShowHealth(health, choices);
        Subheader("Review fixes", BackToHealth, example ? Tag("Practice") : null);
        var plan = health.Preview(choices);
        var list = Stack(12, Heading($"Fix {Plural(plan.Updates, "link")} in {Plural(plan.EditableProjects, "project")}?"),
            Detail("Close your editing apps first. Relink will recheck the files and back up each project. Your media stays where it is."));
        foreach (var index in choices.Order())
        {
            var l = health.Links[index];
            list.Children.Add(Location(DisplayPath(l.Original.Project), Ink));
            list.Children.Add(Route(DisplayPath(l.Original.Asset), Path.IsPathFullyQualified(l.Proposed!)
                ? DisplayPath(l.Proposed!) : l.Proposed!));
            if (!l.PortableAfter) list.Children.Add(Detail("This link will still depend on the folder’s current location.", Amber));
        }
        if (plan.Manual > 0 || health.Issues.Count > 0)
            list.Children.Add(Detail("Other warnings need separate attention. Check the folder again after fixing these links.", Amber));
        Body(list);
        Footer(Detail("You can undo this repair."), Row(9, ActionButton("Cancel", BackToHealth),
            ActionButton("Fix selected links", () => RunChange(() => migrations.Repair(health, choices),
                false, plan, () => CheckHealth(health.Folder)), Check, true)));
    }
}
