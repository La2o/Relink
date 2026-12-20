using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Relink.Core;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    void Connections()
    {
        var scan = current!;
        var trace = scan.Trace!;
        const int size = 20;
        int offset = 0;
        bool indirect = trace.Indirect > 0;
        Subheader("How files connect", Results, ActionButton("Save connections", ExportConnections, Save));
        var panel = Stack(14);
        Body(panel);

        void Show()
        {
            panel.Children.Clear();
            int count = indirect ? trace.Indirect : trace.Direct;
            var title = indirect ? "Indirect connections" : "Direct connections";
            var heading = Stack(7, Heading(title),
                Detail($"{NameOf(scan.Target)}   ·   {trace.Direct} direct   ·   {trace.Indirect} indirect"));
            if (trace.Indirect > 0)
                panel.Children.Add(Columns("*,Auto", heading,
                    ActionButton(indirect ? "Show direct" : "Show indirect", () =>
                    {
                        indirect = !indirect;
                        offset = 0;
                        Show();
                    }, Refresh)));
            else panel.Children.Add(heading);
            panel.Children.Add(Detail(indirect
                ? "Read from left to right. Each file uses the next one. Check these projects after the move. Relink only fixes links that need to change."
                : "These projects link straight to your selection. Each project shows one example. Return to the results to see all direct links."));
            if (scan.Issues.Count > 0)
                panel.Children.Add(Detail("Some files could not be checked. See the search details for gaps.", Amber));
            // Routes are sorted by depth. Page through this view independently of the expanded results.
            int start = (indirect ? trace.Direct : 0) + offset;
            foreach (var step in trace.Routes.Skip(start).Take(Math.Min(size, count - offset)))
                panel.Children.Add(Connection(trace, step));

            var actions = Row(8);
            if (count > size)
            {
                var previous = ActionButton("Previous", () => { offset -= size; Show(); });
                var next = ActionButton("Next", () => { offset += size; Show(); });
                previous.IsEnabled = offset > 0;
                next.IsEnabled = offset + size < count;
                actions.Children.Add(previous);
                actions.Children.Add(next);
            }
            actions.Children.Add(ActionButton("Back to results", Results, Back, true));
            Footer(Detail(count > size ? $"Showing {offset + 1}–{Math.Min(count, offset + size)} of {count} projects"
                : "One shortest connection per project.", Muted), actions);
            if (body.Content is ScrollViewer scroll) scroll.Offset = default;
        }
        Show();

        async void ExportConnections()
        {
            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(new() {
                    Title = "Save the project connections", SuggestedFileName = "Relink connections.txt",
                    FileTypeChoices = [new("Text document") { Patterns = ["*.txt"] }], DefaultExtension = "txt" });
                if (file?.TryGetLocalPath() is not { } path) return;
                await Task.Run(() => Reports.SaveTrace(path, scan));
                Message("Saved direct and indirect connections with full paths.", true);
            }
            catch (IOException) { Message("Choose a new filename in a writable folder. Existing files are kept."); }
            catch (Exception e) { Message(e.Message); }
        }
    }

    Control Connection(DependencyTrace trace, DependencyStep step)
    {
        var details = Stack(7);
        var route = new WrapPanel { Orientation = Orientation.Horizontal };
        int i = 0;
        foreach (var path in trace.Chain(step).Take(8))
        {
            var caption = Label(NameOf(path), 14, i == step.Depth ? Blue : Ink, true);
            caption.MaxWidth = 235;
            var part = Row(10, Hint(caption, path));
            if (i++ < step.Depth) part.Children.Add(Icon(Arrow, Muted, 16));
            part.Margin = new Thickness(0, 4, 10, 4);
            route.Children.Add(part);
        }
        if (step.Depth >= 8) route.Children.Add(Tag($"+{step.Depth - 7} more"));
        var headerRow = Row(10, Badge(step.Format), Detail(step.Format, Ink));
        if (step.Review) headerRow.Children.Add(Tag("Check by hand", Amber, "#FFF1DC"));
        var toggle = ActionButton("Show paths", () => { }, Down, flat: true);
        toggle.Click += (_, _) => TogglePaths();
        void TogglePaths()
        {
            bool opening = details.Children.Count == 0;
            var label = opening ? "Hide paths" : "Show paths";
            toggle.Content = Row(8, Icon(opening ? "M6 15 L12 9 18 15" : Down), Label(label, 14, Ink, true));
            Avalonia.Automation.AutomationProperties.SetName(toggle, label);
            if (!opening) { details.Children.Clear(); return; }
            if (step.Review) details.Children.Add(Detail("A link may be missing or uncertain. Check the files in their original apps.", Amber));
            int skip = 0;
            void More()
            {
                foreach (var path in trace.Chain(step).Skip(skip).Take(40))
                {
                    skip++;
                    details.Children.Add(Columns("38,*", Label(skip.ToString(), 14, Muted, true), Location(DisplayPath(path), Ink)));
                }
                if (skip <= step.Depth)
                    details.Children.Add(ActionButton("More paths", () =>
                    {
                        details.Children.RemoveAt(details.Children.Count - 1);
                        More();
                    }));
            }
            More();
        }
        return Box(Stack(6, Columns("*,Auto", headerRow, toggle), route, details), pad: new(18, 12), border: Line);
    }
}
