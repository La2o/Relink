using System.Text.Json;

namespace Relink.Core;

public sealed class Obs : IProjectReader
{
    public string Format => "OBS Studio";
    public string[] Extensions => [".json"];

    public IEnumerable<Reference> Read(Stream input)
    {
        using var json = JsonDocument.Parse(input, new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("sources", out var sources)
            || sources.ValueKind != JsonValueKind.Array) yield break;
        foreach (var source in sources.EnumerateArray())
        {
            if (source.ValueKind != JsonValueKind.Object || !source.TryGetProperty("settings", out var settings)
                || settings.ValueKind != JsonValueKind.Object || !source.TryGetProperty("id", out _)) continue;
            foreach (var property in settings.EnumerateObject())
            {
                if (property.Name is "local_file" or "file" or "image_path" or "text_file" or "path")
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                        yield return Paths.Local(property.Value.GetString()!, "settings." + property.Name);
                }
                else if (property.Name is "files" or "playlist" && property.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in property.Value.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("value", out var file)
                            && file.ValueKind == JsonValueKind.String)
                            yield return Paths.Local(file.GetString()!, "settings." + property.Name);
                }
            }
        }
    }
}
