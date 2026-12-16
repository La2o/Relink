using Relink.Core;
using System.Text.Json;

namespace Relink.Desktop;

public static class Scope
{
    static readonly string Settings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relink", "folders.json");

    public static string[] Load() => !File.Exists(Settings) ? []
        : (JsonSerializer.Deserialize(File.ReadAllText(Settings), RelinkJson.Default.StringArray) ?? [])
            .Where(Path.IsPathFullyQualified).Distinct(Paths.Comparer).ToArray();

    public static void Save(IEnumerable<string> folders)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
        var temp = Settings + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(folders.ToArray(), RelinkJson.Default.StringArray));
        File.Move(temp, Settings, true);
    }
}
