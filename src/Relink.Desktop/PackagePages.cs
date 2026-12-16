using Avalonia.Controls;
using Avalonia.Layout;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    static string FileSize(long bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1e9:N2} GB",
        >= 1_000_000 => $"{bytes / 1e6:N1} MB",
        >= 1_000 => $"{bytes / 1e3:N1} KB",
        _ => $"{bytes:N0} bytes"
    };

    void PackageFolders(string? project = null, string? parent = null, string? folderName = null, bool compact = false)
    {
        job?.Cancel();
        job = null;
        example = false;
        trialRoot = null;
        current = null;
        Subheader("Copy a project", Welcome);
        var name = new TextBox { Text = folderName ?? (project == null ? "Project copy" :
            Path.GetFileNameWithoutExtension(project) + " copy"), FontSize = 15, CornerRadius = new(7),
            VerticalContentAlignment = VerticalAlignment.Center, Height = 42 };
        Avalonia.Automation.AutomationProperties.SetName(name, "New folder name");
        var smaller = new CheckBox { IsChecked = compact,
            Content = Label("Include identical media only once", 14, Ink, true) };
        var preview = ActionButton("Preview copy", () =>
            PreviewPackage(project!, Path.Combine(parent!, name.Text!), false, smaller.IsChecked == true), Arrow, true);
        var hint = Detail("");
        void Validate()
        {
            string value = name.Text ?? "";
            bool valid = value.Length > 0 && value == value.Trim() && !value.EndsWith('.') &&
                !value.Contains('\\') && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
            preview.IsEnabled = valid && project != null && parent != null;
            hint.Text = valid ? "Relink will create a new folder. Existing folders are left alone."
                : "Enter a folder name without slashes, extra spaces at the ends or a final dot.";
            hint.Foreground = Paint(valid ? Muted : Amber);
        }
        Validate();
        name.TextChanged += (_, _) => Validate();
        Control Pick(bool file, string title, string? path, string tip)
        {
            var button = ActionButton(file ? "Choose project" : "Choose folder", async () =>
            {
                try
                {
                    if (await Browse(!file, title) is not { } chosen) return;
                    if (file) PackageFolders(chosen, parent, project == null && name.Text == "Project copy" ? null : name.Text, smaller.IsChecked == true);
                    else PackageFolders(project, chosen, name.Text, smaller.IsChecked == true);
                }
                catch (Exception e) { Message(e.Message); }
            }, file ? Ui.File : Folder);
            var info = Stack(6, Heading(title, 17), path == null ? Detail(tip) : Location(path, Blue));
            info.Margin = new(0, 0, 14, 0);
            return Box(Columns("*,Auto", info, button), pad: new(17), border: Line);
        }
        Body(Stack(15, Heading("Keep a project and its files together"),
            Pick(true, "Which project do you want to copy?", project, "Pick one project, playlist, scene or web page."),
            Pick(false, "Where should the copy go?", parent, "Choose a folder on this computer or another connected drive."),
            Stack(6, Heading("New folder name", 16), name, hint),
            Stack(2, smaller, Detail("Make the new copy smaller. Matching media will share a file, even if the names differ.")),
            Box(Columns("*,Auto", Stack(4, Heading("Want to try it first?", 16),
                Detail("Try the current settings with practice files.")),
                ActionButton("Try a copy", () =>
                {
                    try
                    {
                        var trial = Directory.CreateDirectory(Path.Combine(
                            Directory.GetParent(migrations.HistoryDirectory)!.FullName, "Trials")).FullName;
                        bool small = smaller.IsChecked == true;
                        var sample = small ? Path.Combine(NewDuplicateExample(), "Concert.m3u8")
                            : Path.Combine(exampleRoot, "Projects", "index.html");
                        PreviewPackage(sample,
                            Path.Combine(trial, (small ? "Concert copy " : "Web copy ") + Guid.NewGuid().ToString("N")[..8]), true, small);
                    }
                    catch (Exception e) { Message(e.Message); }
                }, Arrow)), "#EAF0FF", pad: new(17, 12))));
        Footer(Detail("Your originals stay where they are."), preview);
    }

    async void PreviewPackage(string project, string destination, bool practice, bool compact)
    {
        job?.Cancel();
        using var source = new CancellationTokenSource();
        job = source;
        void Return()
        {
            if (practice) PackageFolders(compact: compact);
            else PackageFolders(project, Path.GetDirectoryName(destination), Path.GetFileName(destination), compact);
        }
        Subheader("Finding project files", Return);
        Body(Stack(18, Heading("Checking which files this project uses…"),
            new ProgressBar { IsIndeterminate = true, Height = 5 }));
        Footer(Detail("No files have been copied."), ActionButton("Cancel", Return));
        try
        {
            var plan = await Task.Run(() => ProjectPackage.Preview(project, destination, source.Token, compact));
            if (job != source || source.IsCancellationRequested) return;
            Subheader("Review copy", Return, practice ? Tag("Practice") : null);
            var list = Stack(13, Heading($"Copy {Plural(plan.Files.Length, "file")} into one folder?"),
                Detail($"{FileSize(plan.SourceBytes)} of source files   ·   {Plural(plan.UpdatedLinks, "link")} to update in the copy", Ink),
                Box(Stack(6, Heading("New folder", 16), Location(practice ? Path.Combine("Practice", compact ? "Concert copy" : "Web copy") : plan.Destination, Blue)), pad: new(16), border: Line),
                Detail("Check every file below, especially if you plan to share the folder. Relink includes supported local links. Keep the finished folder here because some links may use its full location."),
                Heading("Files to copy", 17));
            if (compact)
            {
                var shared = Stack(5, Heading(plan.Shared.Length == 0 ? "No matching media found" :
                    $"{FileSize(plan.SavedMediaBytes)} less media to copy", 16));
                foreach (var alias in plan.Shared)
                    shared.Children.Add(Location($"{DisplayPath(alias.Source)}  →  {alias.RelativePath}", Ink));
                list.Children.Insert(list.Children.Count - 1, Box(shared, "#E8F7F1", pad: new(14)));
            }
            var accept = new CheckBox { Content = Label("I’ve checked the file list.", 14, Ink, true) };
            var copy = ActionButton("Copy and verify", () => CopyPackage(plan, practice), Check, true);
            copy.IsEnabled = false;
            accept.IsCheckedChanged += (_, _) => copy.IsEnabled = accept.IsChecked == true;
            foreach (var item in plan.Files)
            {
                var from = practice && compact ? DisplayPath(item.Source) : practice ? Path.Combine("Practice", Path.GetRelativePath(exampleRoot, item.Source)) : item.Source;
                list.Children.Add(Box(Columns("*,Auto", Stack(6, Location(from), Location(item.RelativePath, Blue)),
                    Label(FileSize(item.Bytes), 13, Muted)), pad: new(16, 11), border: Line));
            }
            Body(list);
            Footer(accept, Row(8, ActionButton("Cancel", Return), copy));
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (job != source) return;
            Subheader("Couldn’t prepare the copy", Return);
            Body(Stack(15, Heading("Check the project and destination"), Detail(e.Message, Ink),
                Detail("Use a new folder name. If a file is missing, reconnect its drive or find it before trying again.")));
            Footer(ActionButton("Find missing files", () => RecoveryFolders(), SearchIcon),
                ActionButton("Change choices", Return, Back, true));
        }
        finally { if (job == source) job = null; }
    }

    async void CopyPackage(ProjectPackage plan, bool practice)
    {
        if (busy) return;
        busy = true;
        using var source = new CancellationTokenSource();
        job = source;
        var bar = new ProgressBar { Maximum = plan.Files.Length * 2, Height = 6 };
        var status = Detail("Checking the source files again…");
        var progress = new Progress<CopyProgress>(p =>
        {
            status.Text = $"{(p.Verifying ? "Verifying" : "Copying")} {p.Number} of {p.Count}   ·   {p.File}";
            bar.Value = (p.Verifying ? p.Count : 0) + p.Number - 1 + p.Fraction;
        });
        goBack = null;
        header.Content = Box(Row(10, Brand(33), Label("Relink", 20, Ink, true)), radius: 0, pad: new(32, 15));
        Body(Stack(18, Heading("Creating your copy"), bar, status, Detail("Keep both drives connected until this finishes.")));
        Footer(Detail("Your originals stay in place."), ActionButton("Cancel", source.Cancel));
        try
        {
            var result = await Task.Run(() => plan.Copy(source.Token, progress));
            Body(Stack(16, Row(11, Icon(Check, Green, 27), Heading("Copy verified")),
                Detail($"Relink copied and verified {Plural(result.Files.Length, "file")}. The originals are unchanged.", Ink),
                result.Shared.Length == 0 ? new Border() : Detail($"{FileSize(result.SavedMediaBytes)} less media in this copy.", Green),
                Box(Stack(8, Heading("Open this project", 17),
                    Location(Path.Combine(practice ? Path.Combine("Practice", result.Compact ? "Concert copy" : "Web copy") : result.Destination, result.Files[0].RelativePath), Blue)),
                    pad: new(18), border: Line),
                Detail(practice ? "This copy uses practice files. Your own projects were left alone."
                    : "Open the new copy in your editing app to check it. Keep the originals, especially if you use plugins or online files.")));
            Footer(ActionButton("Show folder", () => OpenFolder(result.Destination), Folder), ActionButton("Done", Welcome, Check, true));
        }
        catch (Exception e)
        {
            Body(Stack(15, Heading(e is OperationCanceledException ? "Copy cancelled" : "Copy stopped"),
                Detail("Your originals are unchanged."), Detail(e is OperationCanceledException ?
                    "No finished copy was created." : e.Message, Amber)));
            Footer(ActionButton("Start over", Welcome, Back), ActionButton("Try again",
                () => PreviewPackage(plan.Project, plan.Destination, practice, plan.Compact), Refresh, true));
        }
        finally { busy = false; job = null; goBack = Welcome; }
    }
}
