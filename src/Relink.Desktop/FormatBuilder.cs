using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    async void ExportFormat(FormatPack pack)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new() {
                Title = "Save a new format pack", SuggestedFileName = pack.Id + ".relink",
                FileTypeChoices = [new("Relink format pack") { Patterns = ["*.relink"] }],
                DefaultExtension = "relink", ShowOverwritePrompt = true });
            if (file?.TryGetLocalPath() is not { } path) return;
            FormatStore.Export(pack, path);
            Message($"Saved {Path.GetFileName(path)}. You can share this file.", true);
        }
        catch (IOException) { Message("Choose a new filename in a writable folder. Existing files are kept."); }
        catch (Exception e) { Message(e.Message); }
    }

    void StartBuilder()
    {
        Subheader("Create a pack", ManageFormats);
        var panel = Stack(16, Heading("Choose a few examples"),
            Detail("Choose up to 12 projects of the same type. More examples help Relink spot links that only appear in some projects. Your files stay unchanged."));
        panel.Children.AddRange([
            Box(Stack(10, Heading("Use your own projects", 17),
                Detail("Pick JSON or XML projects with the same file extension. Relink looks for paths like Pictures/Logo.png. Built-in project types already have rules."),
                ActionButton("Choose projects", () => ReadSample(), Ui.File, true)), pad: new(20, 18), border: Line),
            Box(Stack(10, Heading("Practice with two storyboards", 17),
                Detail("Compare a trailer with its closing credits. Look for the music that only appears in the credits."),
                ActionButton("Use practice projects", () => ReadSample([Path.Combine(exampleRoot, "Builder", "Trailer.storyboard"),
                    Path.Combine(exampleRoot, "Builder", "Credits.storyboard")]), Arrow)),
                pad: new(20, 18), border: Line)]);
        Body(panel);
        Footer(Detail("Your samples stay on this computer."), ActionButton("Cancel", ManageFormats));

        async void ReadSample(string[]? paths = null)
        {
            try
            {
                if (paths == null)
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new() {
                        Title = "Choose up to 12 projects of the same type", AllowMultiple = true });
                    if (files.Count == 0) return;
                    paths = files.Select(f => f.TryGetLocalPath()
                        ?? throw new IOException("Choose projects stored on this computer.")).ToArray();
                }
                Message("Looking for possible links…", true);
                panel.IsEnabled = false;
                var sample = await Task.Run(() => FormatDiscovery.InspectMany(paths));
                if (panel.Parent == null || !panel.IsEffectivelyVisible) return;
                if (sample.Fields.Length == 0)
                    Message("No likely file links found. Try a sample with relative paths and file extensions.");
                else ChooseFields(sample, sample.Projects == 1 ? Path.GetFileName(paths[0]) : $"{sample.Projects} projects");
            }
            catch (Exception e) { if (panel.IsEffectivelyVisible) Message(e.Message); }
            finally { panel.IsEnabled = true; }
        }
    }

    static string DescribeField(string field) => string.Join(" → ", field.Split('/').Select(part =>
        part == "*" ? "each item" : part.StartsWith('@') ? part[1..] + " (attribute)" : part));

    void ChooseFields(FormatDiscovery sample, string file, string? title = null, HashSet<string>? choices = null)
    {
        var ext = sample.Extension[1..];
        var name = new TextBox { Text = title ?? char.ToUpperInvariant(ext[0]) + ext[1..], MaxLength = 60, FontSize = 15 };
        var selection = choices ?? new HashSet<string>();
        var summary = Detail("");
        void Review() => FormatAction(() =>
        {
            var fields = sample.Fields.Where(f => selection.Contains(f.Field)).Select(f => f.Field).ToArray();
            ReviewFormat(sample.Create(name.Text ?? "", fields), edit: () => ChooseFields(sample, file, name.Text, selection));
        });
        var review = ActionButton("Review pack", Review, Arrow, true);
        void RefreshSelection()
        {
            int count = sample.Fields.Where(f => selection.Contains(f.Field)).Sum(f => f.Count);
            review.IsEnabled = selection.Count is > 0 and <= 32 && !string.IsNullOrWhiteSpace(name.Text);
            summary.Text = selection.Count switch {
                0 => "Choose at least one field.",
                > 32 => "Choose up to 32 fields.",
                _ => $"{selection.Count} selected   ·   {count} matching " + (count == 1 ? "path" : "paths")
            };
        }
        var panel = Stack(12, Heading("Which fields contain file links?"),
            Detail($"{file}   ·   {sample.Syntax.ToUpperInvariant()}   ·   {sample.Extension}"),
            Columns("110,*", Stack(0, Label("Pack name", 14, Ink, true)), name),
            Detail("Select only fields that always point to files. Each choice applies to all matching entries in projects of this type."));
        foreach (var field in sample.Fields)
        {
            var label = DescribeField(field.Field);
            var toggle = Hint(new CheckBox { IsChecked = selection.Contains(field.Field), Content = Detail(label, Ink) }, field.Field);
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (toggle.IsChecked == true) selection.Add(field.Field);
                else selection.Remove(field.Field);
                RefreshSelection();
            };
            var count = field.Count == 1 ? "1 path" : $"{field.Count} paths";
            var coverage = sample.Projects == 1 ? count : $"{count}   ·   {field.Projects} of {sample.Projects} projects";
            var examples = Stack(4, Columns("*,Auto", toggle, Tag(coverage)));
            foreach (var value in field.Examples) examples.Children.Add(Location(value));
            if (field.Count > field.Examples.Length) examples.Children.Add(Detail("Showing sample paths only."));
            panel.Children.Add(Box(examples, pad: new(16, 10), border: Line));
        }
        name.TextChanged += (_, _) => RefreshSelection();
        Subheader("Create a pack", StartBuilder);
        Body(panel);
        Footer(summary, review);
        RefreshSelection();
    }
}
