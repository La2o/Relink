using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Relink.Desktop;

internal static class Ui
{
    internal const string Ink = "#152237", Muted = "#5C6B80", Line = "#DFE5EE",
        Blue = "#265CE3", Surface = "#F6F8FC", Green = "#117757", Amber = "#975216";
    internal const string Arrow = "M4 12 H20 M14 6 L20 12 14 18",
        Back = "M20 12 H4 M10 6 L4 12 10 18",
        Chevron = "M9 6 L15 12 9 18",
        Down = "M6 9 L12 15 18 9",
        Folder = "M2 6 Q2 4 4 4 H9 L12 7 H20 Q22 7 22 9 V18 Q22 20 20 20 H4 Q2 20 2 18 Z M2 10 H22",
        File = "M6 2 H14 L20 8 V20 Q20 22 18 22 H6 Q4 22 4 20 V4 Q4 2 6 2 Z M14 2 V8 H20 M8 13 H16 M8 17 H13",
        Refresh = "M20 10 A8.3 8.3 0 0 0 5 7 L3 10 M3 4 V10 H9 M4 14 A8.3 8.3 0 0 0 19 17 L21 14 M21 20 V14 H15",
        Check = "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M8 12 L11 15 16 9",
        Warning = "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M12 7 V13 M12 16 V16.5",
        Plus = "M12 4 V20 M4 12 H20",
        Save = "M12 3 V15 M7 10 L12 15 17 10 M3 15 V19 Q3 21 5 21 H19 Q21 21 21 19 V15",
        Settings = "M3 7 H6 M11 7 H21 M3 17 H13 M18 17 H21 M6 7 A2.5 2.5 0 1 0 11 7 A2.5 2.5 0 1 0 6 7 M13 17 A2.5 2.5 0 1 0 18 17 A2.5 2.5 0 1 0 13 17";

    internal const string PanelColor = "#FFFFFF";
    const string Primary = "#245ADE";
    // Share mutable brushes so a system theme change also recolors an open
    // form or a scan in progress without replacing controls or losing focus.
    static readonly Dictionary<string, string> Night = new()
    {
        [Ink] = "#F1F5FF", [Muted] = "#B3C0D4", [Line] = "#39485F",
        [Surface] = "#101723", [PanelColor] = "#1A2434", [Primary] = "#3063DA",
        [Blue] = "#93B8FF", [Green] = "#65DCB1", [Amber] = "#FFC989",
        ["#EAF0FF"] = "#20365A", ["#ECF2FF"] = "#20365A", ["#F0F5FF"] = "#243653",
        ["#F9FAFD"] = "#212E41", ["#EBEFF5"] = "#344358",
        ["#E8F7F0"] = "#153D36", ["#E7F7F0"] = "#153D36", ["#E8F7F1"] = "#153D36",
        ["#FFF1DC"] = "#4A3320", ["#FFF5E6"] = "#402C1C",
        ["#EFE9FF"] = "#392D59", ["#7340CF"] = "#CCA8FF", ["#E54C55"] = "#FF808B",
        ["#E2EFFF"] = "#1B385D", ["#2263D6"] = "#8AB4FF", ["#2366CF"] = "#8AB4FF",
        ["#EDF2FC"] = "#263750", ["#52647E"] = "#94A8C8"
    };
    static readonly Dictionary<string, SolidColorBrush> BrushesByColor = new();
    static bool dark;
    static Color ResolveColor(string key) => Color.Parse(dark ? Night.GetValueOrDefault(key, key) : key);
    internal static void ApplyPalette(bool isDark)
    {
        dark = isDark;
        foreach (var (key, brush) in BrushesByColor) brush.Color = ResolveColor(key);
    }
    internal static IBrush Paint(string hex)
    {
        if (!BrushesByColor.TryGetValue(hex, out var brush))
            BrushesByColor[hex] = brush = new SolidColorBrush(ResolveColor(hex));
        return brush;
    }
    internal static TextBlock Label(string text, double size = 14, string color = Ink, bool bold = false) =>
        new() { Text = text, FontSize = size, Foreground = Paint(color),
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center };
    internal static TextBlock Detail(string text, string color = Muted)
    {
        var t = Label(text, 14, color);
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }
    internal static TextBlock Location(string path, string color = Muted)
    {
        // Allow lines to break at folder boundaries and keep the exact location available.
        var display = path.Replace("\\", "\\\u200B").Replace("/", "/\u200B");
        return Hint(Detail(display, color), path);
    }
    internal static Control Icon(string data, string color = Ink, double size = 18, double thickness = 1.8)
        => new Viewbox { Height = size, Width = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = {
                new ShapePath { Data = Geometry.Parse(data), StrokeThickness = thickness, Stroke = Paint(color),
                    StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round } } } };

    internal static Border Box(Control child, string color = PanelColor, double radius = 12,
        Thickness pad = default, string? border = null) => new()
        { Child = child, CornerRadius = new(radius), Background = Paint(color), Padding = pad,
            BorderBrush = border == null ? null : Paint(border), BorderThickness = new(border == null ? 0 : 1) };
    internal static Border Tag(string text, string color = Blue, string bg = "#EAF0FF") =>
        Box(Label(text, 12, color, true), bg, 6, new(8, 4));
    internal static StackPanel Stack(double spacing, params Control[] children)
    {
        var stack = new StackPanel { Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.AddRange(children);
        return stack;
    }
    internal static StackPanel Row(double spacing, params Control[] children)
    {
        var panel = Stack(spacing, children);
        panel.Orientation = Orientation.Horizontal;
        return panel;
    }
    internal static Grid Columns(string widths, params Control[] items)
    {
        var grid = new Grid { ColumnDefinitions = new(widths) };
        for (int i = 0; i < items.Length; i++) { Grid.SetColumn(items[i], i); grid.Children.Add(items[i]); }
        return grid;
    }
    internal static Button ActionButton(string text, Action action, string? icon = null,
        bool primary = false, bool flat = false)
    {
        var color = primary ? "White" : Ink;
        var button = new Button
        {
            Content = icon == null ? Label(text, 14, color, true) : text == "" ? Icon(icon, color)
                : Row(8, Icon(icon, color), Label(text, 14, color, true)),
            BorderBrush = Paint(primary ? Primary : Line), BorderThickness = new(flat ? 0 : 1),
            Background = Paint(primary ? Primary : flat ? "Transparent" : PanelColor), CornerRadius = new(8),
            Padding = new(text == "" ? 10 : 14, 0), Height = primary ? 44 : 40,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Cursor = new(Avalonia.Input.StandardCursorType.Hand)
        };
        if (text != "") AutomationProperties.SetName(button, text);
        if (primary) button.Classes.Add("accent");
        button.Click += (_, _) => action();
        return button;
    }

    internal static T Hint<T>(T control, string text) where T : Control
    {
        ToolTip.SetTip(control, text);
        AutomationProperties.SetName(control, text);
        return control;
    }

    internal static T Center<T>(T item) where T : Control
    {
        item.HorizontalAlignment = HorizontalAlignment.Center;
        if (item is TextBlock text) text.TextAlignment = TextAlignment.Center;
        return item;
    }

    internal static TextBlock Heading(string text, double size = 24)
    {
        var title = Label(text, size, Ink, true);
        title.TextWrapping = TextWrapping.Wrap;
        return title;
    }

    internal static Control Brand(double size) => Box(Icon(
        "M9 14 L15 8 M7.5 10 L4.8 12.7 A4.6 4.6 0 0 0 11.3 19.2 L14 16.5 M10 7.5 L12.7 4.8 A4.6 4.6 0 0 1 19.2 11.3 L16.5 14",
        "White", size * .83, 2.45), Primary, size * .265, new(size * .085));

    internal static Control TargetIcon(bool folder)
    {
        if (!folder) return Box(Icon(File, Blue, 32), "#ECF2FF", 11, new(10));
        return new Viewbox { Width = 55, Height = 48, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 56, Height = 46, Children = {
                new ShapePath { Fill = Paint("#E9A22E"), Data = Geometry.Parse("M1 7 Q1 2 6 2 H21 Q23 2 25 5 L28 9 H50 Q55 9 55 14 V38 Q55 43 50 43 H6 Q1 43 1 38 Z") },
                new ShapePath { Fill = Paint("#FFF3CF"), Data = Geometry.Parse("M5 12 H51 V28 H5 Z") },
                new ShapePath { Fill = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft,
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#FFDC70"),0), new(Color.Parse("#F7B737"),1) } },
                    Data = Geometry.Parse("M0 19 Q0 15 5 15 H51 Q56 15 56 19 L55 39 Q55 44 50 44 H6 Q1 44 1 39 Z") }
            } } };
    }
    internal static string Accent(string format) => format switch
    {
        "Premiere Pro" => "#7963EA", "Ableton Live" => "#52647E", "Blender" => "#F29336",
        "Adobe Audition" => "#5365CB", "Final Cut XML" => "#AE508D", "Kdenlive" => "#297CB6",
        "Shotcut / MLT" => "#087D99", "SFZ instrument" => "#976236",
        "Markdown / Obsidian" => "#8761D5", "Godot" => "#3083B2", "LaTeX" => "#1F8065",
        "After Effects" => "#7554CF", "Illustrator" => "#CB6813", "InDesign" => "#C83D71", "Photoshop" => "#237BD2",
        "Word" => "#3568D9", "Excel" => "#198257", "PowerPoint" => "#CD552E",
        "SVG" => "#BC7713", "glTF" => "#54892F", "Wavefront OBJ" => "#3083B2", "Wavefront MTL" => "#8D58C1",
        "REAPER" => "#1F8065", "M3U playlist" or "XSPF playlist" => "#8157DF", "FL Studio" => "#CB6813", "DXF drawing" => "#C83D71", "Web" => "#3684EB", "OBS Studio" => "#259E86", _ => Blue
    };
    internal static Control Badge(string format)
    {
        var (bg, glyph) = format switch
        {
            "Premiere Pro" => ("#201457", (Control)Label("Pr", 18, "#C6B7FF", true)),
            "Adobe Audition" => ("#212653", Label("Au", 16, "#A6D4FE", true)),
            "Final Cut XML" => ("#F9E6F3", Label("FC", 14, "#973578", true)),
            "Kdenlive" => ("#DBEFFF", Label("K", 17, "#1769A2", true)),
            "Shotcut / MLT" => ("#DDF4F9", Label("Sc", 15, "#096783", true)),
            "SFZ instrument" => ("#FFF1DD", Label("SFZ", 11, "#86501C", true)),
            "Markdown / Obsidian" => ("#F4E6FF", Label("MD", 13, "#682C99", true)),
            "After Effects" => ("#EDE7FF", Label("Ae", 16, "#5731AE", true)),
            "FL Studio" => ("#FFF1DD", Label("FL", 16, "#904402", true)),
            "DXF drawing" => ("#FFE5F0", Label("DXF", 11, "#A01853", true)),
            "Word" => ("#E1EDFF", Label("W", 17, "#1748B0", true)),
            "Excel" => ("#DBF5E9", Label("X", 17, "#126340", true)),
            "PowerPoint" => ("#FFEAE0", Label("P", 17, "#A63717", true)),
            "Illustrator" => ("#FFF1DD", Label("Ai", 16, "#904402", true)),
            "InDesign" => ("#FFE5F0", Label("Id", 16, "#A01853", true)),
            "Photoshop" => ("#D9EFFB", Label("Ps", 16, "#165DA0", true)),
            "Godot" => ("#D9EFFB", Label("Gd", 14, "#176782", true)),
            "LaTeX" => ("#E5F7F2", Label("TeX", 12, "#145C45", true)),
            "SVG" => ("#FFF1DD", Label("SVG", 11, "#86501C", true)),
            "glTF" => ("#ECF6E1", Label("glTF", 12, "#396719", true)),
            "Wavefront OBJ" => ("#D9EFFB", Label("OBJ", 11, "#176782", true)),
            "Wavefront MTL" => ("#F4E6FF", Label("MTL", 11, "#682C99", true)),
            "Ableton Live" => ("#252938", Icon("M3 5 V19 M6 5 V19 M9 5 V19 M12 5 V19 M15 5 H22 M15 9.6 H22 M15 14.3 H22 M15 19 H22", "White", 22, 1.45)),
            "Blender" => ("#FFF1E3", Icon("M12 3 L20 10 M4 8 H14 M2 16 L9 10 M21 14 A7.5 6.2 0 1 1 6 14 A7.5 6.2 0 1 1 21 14 M14 14 H14.5", "#E87520", 26, 3)),
            "REAPER" => ("#E5F7F2", Icon("M3 10 V14 M7 6 V18 M11 3 V21 M15 8 V16 M19 5 V19 M23 10 V14", "#1F8065", 22, 2)),
            "M3U playlist" or "XSPF playlist" => ("#F0EAFF", Icon("M3 5 H16 M3 10 H12 M3 15 H9 M19 17 V9 L22 8 M19 17 A3 3 0 1 1 13 17 A3 3 0 1 1 19 17", "#7444D0", 22)),
            "Web" => ("#E2EFFF", Icon("M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M2 12 H22 M12 2 C6 7 6 17 12 22 C18 17 18 7 12 2", "#2366CF", 22)),
            "OBS Studio" => ("#E1F6F1", Icon("M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M8 3 Q17 4 12 12 Q4 13 6 20 M12 12 Q16 19 22 13", "#187D6B", 22)),
            _ => ("#EDF2FC", Icon(File))
        };
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = Box(glyph, bg, 8);
        badge.Width = badge.Height = 35;
        return badge;
    }
}
