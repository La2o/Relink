using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using System.Runtime.InteropServices;
using static Relink.Desktop.Ui;

namespace Relink.Desktop;

public sealed partial class MainWindow
{
    const string Moon = "M21 13 A9 9 0 1 1 11 3 A7 7 0 0 0 21 13 Z";
    const string Sun = "M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M5 5 L6.5 6.5 M17.5 17.5 L19 19 M5 19 L6.5 17.5 M17.5 6.5 L19 5 M17 12 A5 5 0 1 1 7 12 A5 5 0 1 1 17 12";
    readonly string themeFile;
    Button? themeButton;
    string appearance = "System";

    void LoadTheme()
    {
        try
        {
            if (System.IO.File.Exists(themeFile) && new FileInfo(themeFile).Length <= 32)
                appearance = System.IO.File.ReadAllText(themeFile).Trim() switch
                {
                    "Light" => "Light", "Dark" => "Dark", _ => "System"
                };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ApplyTheme();
    }

    void ApplyTheme()
    {
        Application.Current!.RequestedThemeVariant = appearance switch
        {
            "Light" => ThemeVariant.Light, "Dark" => ThemeVariant.Dark, _ => ThemeVariant.Default
        };
        RefreshThemeButton();
    }

    void SetTheme(string value, bool settings)
    {
        var temp = themeFile + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(themeFile)!);
            System.IO.File.WriteAllText(temp, value);
            System.IO.File.Move(temp, themeFile, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message("Couldn’t save the theme. Check that Relink can write to your settings folder.");
            return;
        }
        appearance = value;
        ApplyTheme();
        if (settings) SearchSettings();
    }

    void ToggleTheme() => SetTheme(ActualThemeVariant == ThemeVariant.Dark ? "Light" : "Dark", false);

    void RefreshThemeButton()
    {
        if (themeButton == null) return;
        bool night = ActualThemeVariant == ThemeVariant.Dark;
        themeButton.Content = Icon(night ? Sun : Moon);
        Hint(themeButton, night ? "Switch to light mode" : "Switch to dark mode");
    }

    Control Appearance()
    {
        Button Choice(string option)
        {
            bool active = option == appearance;
            var button = ActionButton(option, () => SetTheme(option, true), active ? Check : null, active);
            button.Height = 38;
            button.MinWidth = 84;
            if (active) Hint(button, option + " selected");
            return button;
        }
        return Box(Columns("*,Auto", Stack(5, Heading("Appearance", 18),
                Detail("System follows your computer’s light or dark theme.")),
            Row(6, Choice("System"), Choice("Light"), Choice("Dark"))), pad: new(20, 15), border: Line);
    }

    void About()
    {
        const string repo = "https://github.com/La2o/Relink";
        string platform = OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" : "Linux";
        Subheader("About Relink", Welcome);
        var content = Stack(18,
            Center(Brand(66)), Center(Heading("Relink", 30)),
            Center(Tag($"{Updates.Current}   ·   {platform} {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}")),
            Center(Detail("Find which projects use your files and repair links when you move them.", Ink)),
            Box(Stack(10, Heading("Created by La2o", 18),
                Detail("Your files are checked on this computer. Update checks contact GitHub. Your projects and file names stay here."),
                Row(10, ActionButton("Project on GitHub", () => OpenLink(repo)),
                    ActionButton("Release notes", () => OpenLink(repo + "/releases/tag/" + Updates.Current)),
                    ActionButton("Support on Ko-fi", () => OpenLink("https://ko-fi.com/ygsnaffy")))),
                pad: new(22, 18), border: Line),
            Box(Stack(10, Heading("License", 18),
                Detail("Free for personal and other noncommercial use. Work for a business or paying client requires a commercial license."),
                Row(10, ActionButton("License terms", () => OpenLink(repo + "/blob/" + Updates.Current + "/LICENSE.md")),
                    ActionButton("Commercial licensing", () => OpenLink(repo + "/blob/" + Updates.Current + "/COMMERCIAL.md")))),
                pad: new(22, 18), border: Line));
        content.MaxWidth = 660;
        Body(content);
        Footer(ActionButton("Back to start", Welcome, Back, flat: true),
            ActionButton("Settings", SearchSettings, Settings));
    }
}
