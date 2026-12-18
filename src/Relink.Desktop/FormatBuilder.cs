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
        var panel = Stack(16, Heading("Start with one project"),
            Detail("Relink can learn where a project keeps its file links. Pick a small example with links you recognize. Your project stays unchanged."));
        panel.Children.AddRange([
            Box(Stack(10, Heading("Use your own project", 17),
                Detail("Choose a JSON or XML project with its own file extension. Relink looks for paths like Pictures/Logo.png. Built-in project types already have rules."),
                ActionButton("Choose a project", () => ReadSample(), Ui.File, true)), pad: new(20, 18), border: Line),
            Box(Stack(10, Heading("Practice with a storyboard", 17),
                Detail("Try a short film with two scenes. Select the pictures and sound files, then review the pack before saving it."),
                ActionButton("Use practice project", () => ReadSample(Path.Combine(exampleRoot, "Builder", "Trailer.storyboard")), Arrow)),
                pad: new(20, 18), border: Line)]);
        Body(panel);
        Footer(Detail("Your sample stays on this computer."), ActionButton("Cancel", ManageFormats));

        async void ReadSample(string? path = null)
        {
            try
            {
                path ??= await Browse(false, "Choose a sample JSON or XML project");
                if (path == null) return;
                Message("Looking for possible links…", true);
                panel.IsEnabled = false;
                var sample = await Task.Run(() => FormatDiscovery.Inspect(path));
                if (panel.Parent == null || !panel.IsEffectivelyVisible) return;
                if (sample.Fields.Length == 0)
                    Message("No likely file links found. Try a sample with relative paths and file extensions.");
                else ChooseFields(sample, Path.GetFileName(path));
            }
            catch (Exception e) { if (panel.IsEffectivelyVisible) Message(e.Message); }
            finally { panel.IsEnabled = true; }
        }
    }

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
            var label = string.Join(" → ", field.Field.Split('/').Select(part => part == "*" ? "each item" : part.TrimStart('@')));
            var toggle = Hint(new CheckBox { IsChecked = selection.Contains(field.Field), Content = Detail(label, Ink) }, field.Field);
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (toggle.IsChecked == true) selection.Add(field.Field);
                else selection.Remove(field.Field);
                RefreshSelection();
            };
            var examples = Stack(4, Columns("*,Auto", toggle, Tag(field.Count == 1 ? "1 path" : $"{field.Count} paths")));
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
