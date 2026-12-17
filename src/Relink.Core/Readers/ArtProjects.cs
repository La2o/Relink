using System.Text.Json;
using System.Xml.Linq;

namespace Relink.Core;

internal static class ArtUrl
{
    // Preserve the original spelling for the editor. Internal SVG fragments
    // and embedded images have no external file to copy or relink.
    public static Reference? Local(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value[0] is '#' or '?' or '/' or '\\' ||
            value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return null;
        if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return new(value, field, LinkStyle.FileUri);
        int colon = value.IndexOf(':');
        int suffix = value.IndexOfAny(['?', '#']);
        if (colon >= 0 && (suffix < 0 || colon < suffix)) return null;
        return new(value, field, LinkStyle.Web);
    }
}

internal sealed class Svg() : MediaXml("SVG", ".svg", "svg")
{
    internal static readonly XNamespace Namespace = "http://www.w3.org/2000/svg";
    static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    protected override IEnumerable<(Reference, XObject)> Select(XElement top)
    {
        foreach (var node in top.Descendants())
        {
            if (node.Name.Namespace != top.Name.Namespace ||
                node.Name.LocalName is not ("image" or "feImage" or "use")) continue;
            var modern = node.Attribute("href");
            var legacy = node.Attribute(Xlink + "href");
            foreach (var attr in node.Attributes())
            {
                if (attr != modern && attr != legacy) continue;
                var link = ArtUrl.Local(attr.Value, node.Name.LocalName + (attr == modern ? ".href" : ".xlink:href"));
                if (link == null) continue;
                if (modern != null && legacy != null && modern.Value != legacy.Value)
                    link = link with { Uncertain = true };
                yield return (link, attr);
            }
        }
    }
}

internal sealed class Gltf : IProjectReader
{
    public string Format => "glTF";
    public string[] Extensions => [".gltf"];

    public IEnumerable<Reference> Read(Stream input)
    {
        using var json = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
        foreach (var (_, link) in Fields(json.RootElement)) yield return link;
    }

    internal static IEnumerable<(JsonElement Element, Reference Link)> Fields(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("asset", out var asset) ||
            asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.String || version.GetString() != "2.0")
            throw new InvalidDataException("Expected a glTF 2.0 project.");
        foreach (var key in new[] { "images", "buffers" })
        {
            if (!root.TryGetProperty(key, out var entries)) continue;
            if (entries.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid glTF resource list.");
            foreach (var item in entries.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid glTF resource.");
                if (!item.TryGetProperty("uri", out var uri)) continue;
                if (uri.ValueKind != JsonValueKind.String) throw new InvalidDataException("Invalid glTF file address.");
                if (ArtUrl.Local(uri.GetString()!, key + ".uri") is { } link)
                    yield return (uri, link);
            }
        }
    }
}
