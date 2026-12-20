using Avalonia.Controls;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    void FormatAction(Action action)
    {
        try { action(); }
        catch (Exception e) { Message(e.Message); }
    }

    async void ChooseFormat()
    {
        try
        {
            if (await Browse(false, "Choose a .relink format pack") is { } file)
                ReviewFormat(FormatStore.Open(file));
        }
        catch (Exception e) { Message(e.Message); }
    }

    void ManageFormats() => FormatAction(() =>
    {
        var installed = FormatStore.Current.List();
        Subheader("Manage formats", Formats, Row(8, ActionButton("Open a .relink file", ChooseFormat),
            ActionButton("Create a pack", StartBuilder, Plus, true)));
        var panel = Stack(14, Heading("Check more kinds of projects"),
            Detail("A format pack tells Relink where to look for file links. New packs start in scan-only mode. You decide whether Relink can fix those links."));
        foreach (var (pack, repair) in installed)
        {
            panel.Children.Add(Box(Columns("*,Auto", Stack(6, Heading(pack.Name, 17),
                Detail(string.Join(", ", pack.Extensions) + (repair ? "   ·   Repairs allowed" : "   ·   Scan only"))),
                ActionButton("Manage", () => ReviewFormat(pack, repair), Arrow)), pad: new(18, 14), border: Line));
        }
        var starters = Stack(10, Heading("Try a Tiled map", 17),
            Detail("Choose a pack to check image and tileset links in game maps. You can practice on a copy of the included maps."));
        foreach (var kind in new[] { "JSON", "XML" })
        {
            string title = "Tiled " + kind;
            if (installed.Any(f => f.Pack.Id == "tiled-" + kind.ToLowerInvariant())) continue;
            starters.Children.Add(Columns("*,Auto", Detail(kind == "JSON" ? "Maps and tilesets (.tmj, .tsj)" : "Maps (.tmx)"),
                ActionButton("View " + title, () => FormatAction(() =>
                    ReviewFormat(FormatStore.Open(Path.Combine(exampleRoot, "Formats", title + ".relink")))), Arrow)));
        }
        if (installed.Any(f => f.Pack.Extensions.Any(e => e is ".tmj" or ".tmx")))
            starters.Children.Add(ActionButton("Try map example", () => CopyExample(Trial.Maps), Arrow, true));
        panel.Children.Add(Box(starters, pad: new(18, 16), border: Line));
        Body(panel);
        Footer(ActionButton("How to make a pack", () => OpenLink("https://github.com/La2o/Relink/blob/main/docs/Formats.md"), flat: true),
            ActionButton("Done", Welcome, Check));
    });

    void ReviewFormat(FormatPack pack, bool? repair = null, Action? edit = null)
    {
        var store = FormatStore.Current;
        var update = repair == null ? store.Compare(pack) : null;
        void Save(Action save) => FormatAction(() => { save(); ManageFormats(); });
        Subheader("Format details", edit ?? ManageFormats,
            ActionButton("Save a copy", () => ExportFormat(pack), Ui.Save));
        var preview = Stack(6);
        async void Test()
        {
            try
            {
                if (await Browse(false, "Choose a project to check without changing it") is not { } file) return;
                preview.Children.Clear();
                var links = await Task.Run(() => FormatStore.Preview(pack, file));
                preview.Children.Add(Detail($"{Path.GetFileName(file)}   ·   {links.Length} matching paths. Nothing changed."));
                foreach (var link in links.Take(12)) preview.Children.Add(Detail(link.Value, Ink));
                if (links.Length > 12) preview.Children.Add(Detail("Showing the first 12 paths."));
            }
            catch (Exception e) { Message(e.Message); }
        }
        Body(Stack(14, Heading(pack.Name), Detail(string.Join(", ", pack.Extensions) + "   ·   " + pack.Syntax.ToUpperInvariant()),
            Detail("A saved copy includes the pack name, file types and field rules. Sample values and repair permission stay on this computer."),
            Detail("Only use packs you trust. Test one of your projects to see which paths this pack recognizes. A pack may miss links or pick up unrelated text."),
            Box(Stack(10, Heading("Fields this pack checks", 17), Detail(string.Join("    ·    ", pack.Paths)),
                ActionButton("Test on a project", Test, Arrow), preview), pad: new(18, 16), border: Line),
            Detail(update != null
                ? update.Changed ? "A pack with this ID is installed. Review the changes before replacing it."
                    : "This pack is already installed. Your settings will stay the same."
                : repair switch {
                true => "Repairs are on. Switch to scan only to keep seeing links without editing them. Removing a pack keeps your undo history.",
                false => "Scan only. If you allow repairs, Relink can update these fields when you approve a change. Review every path first.",
                null => "Adding this pack lets Relink find links. You can allow repairs later."
            })));
        Footer(repair == null ? ActionButton(edit == null ? "Cancel" : "Edit choices", edit ?? ManageFormats, Back, flat: true)
            : ActionButton("Remove pack", () => Save(() => store.Remove(pack)), flat: true),
            update != null ? update.Changed
                ? ActionButton("Review changes", () => ReviewUpdate(update, () => ReviewFormat(pack, edit: edit)), Arrow, true)
                : ActionButton("Done", ManageFormats, Check, true)
            : repair == null ? ActionButton("Add for scanning", () => Save(() => store.Install(pack)), Check, true)
            : ActionButton(repair.Value ? "Switch to scan only" : "Allow repairs",
                () => Save(() => store.SetRepair(pack, !repair.Value)), Check, true));
    }

    void ReviewUpdate(FormatUpdate update, Action back)
    {
        var old = update.Current.Pack;
        var next = update.Proposed;
        Subheader("Update a pack", () => FormatAction(back),
            ActionButton("Save current copy", () => ExportFormat(old), Ui.Save));
        var panel = Stack(14, Heading($"Replace {old.Name}?"),
            Detail("Check what will change before you replace the installed pack. Your projects and undo history stay unchanged."),
            Columns("*,14,*", Summary("Installed", old), new Border(), Summary("New version", next)));
        void Changes(string title, string[] fields, string color)
        {
            if (fields.Length == 0) return;
            var list = Stack(6, Heading(title, 17));
            foreach (var field in fields) list.Children.Add(Hint(Detail(DescribeField(field), color), field));
            panel.Children.Add(Box(list, pad: new(18, 14), border: Line));
        }
        Changes("New fields to check", update.AddedFields, Green);
        Changes("Fields that will stop being checked", update.RemovedFields, Amber);
        panel.Children.Add(Detail(update.Current.Repair
            ? "Repairs are currently allowed. Replacing this pack turns repairs off. Test the new pack before allowing repairs again."
            : "This pack will stay in scan-only mode.", Amber));
        Body(panel);
        Footer(ActionButton("Keep current pack", ManageFormats, Back, flat: true),
            ActionButton("Replace for scanning", () => FormatAction(() =>
            {
                FormatStore.Current.Update(next, update.Confirmation);
                ManageFormats();
                Message($"Updated {next.Name}. Repairs are off.", true);
            }), Check, true));

        static Control Summary(string label, FormatPack pack) =>
            Box(Stack(6, Detail(label), Heading(pack.Name, 17),
                Detail($"{pack.Syntax.ToUpperInvariant()}   ·   {string.Join(", ", pack.Extensions)}", Ink)),
                pad: new(18, 14), border: Line);
    }
}
