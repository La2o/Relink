using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

// These paths are evidence for a person to check. They may be stale, or
// accompanied by other path records that only the authoring app can update.
internal abstract class AdobeProject(string format, params string[] extensions) : IProjectReader
{
    public string Format => format;
    public string[] Extensions => extensions;
    public abstract IEnumerable<Reference> Read(Stream input);

    protected static Reference? Candidate(string? value, string field, bool encoded = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) ||
            value.StartsWith("//") || value.StartsWith(@"\\") || value.StartsWith('#')) return null;
        if (value.StartsWith("file:/", StringComparison.OrdinalIgnoreCase))
        {
            // InDesign also writes single-slash URLs like file:/Users/...
            if (!value.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) value = "file://" + value[5..];
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.IsUnc || uri.Host.Length != 0) return null;
            return new(value, field, LinkStyle.FileUri, true);
        }
        if (value.Contains(':') && !(value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':'
            && value[2] is '/' or '\\')) return null;
        if (encoded) value = Uri.UnescapeDataString(value);
        return Paths.Local(value, field, true);
    }

    protected static XmlReader Xml(Stream stream, long limit, bool close = false) => XmlReader.Create(stream, new XmlReaderSettings
    {
        CloseInput = close,
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit,
        IgnoreComments = true, IgnoreWhitespace = true
    });
}

internal sealed class InDesign() : AdobeProject("InDesign", ".idml")
{
    const string Package = "http://ns.adobe.com/AdobeInDesign/idml/1.0/packaging";

    public override IEnumerable<Reference> Read(Stream input)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > 20000) throw new InvalidDataException("Too many parts in this IDML file.");
        long remaining = 64L << 20;
        XmlReader Part(string name)
        {
            var entry = archive.GetEntry(name) ?? throw new InvalidDataException("Missing InDesign document part.");
            if (entry.Length > remaining) throw new InvalidDataException("InDesign XML exceeds 64 MiB.");
            remaining -= entry.Length;
            return Xml(entry.Open(), Math.Max(1, entry.Length), close: true);
        }

        // Follow the package's own inventory. Never extract archive paths to disk.
        var parts = new HashSet<string>(StringComparer.Ordinal);
        using (var map = Part("designmap.xml"))
        {
            map.MoveToContent();
            if (map.LocalName != "Document") throw new InvalidDataException("Expected an InDesign document.");
            while (map.Read())
                if (map.NodeType == XmlNodeType.Element && map.NamespaceURI == Package &&
                    map.LocalName is "Spread" or "MasterSpread" or "Story" && map.GetAttribute("src") is { } name)
                    parts.Add(name);
        }
        foreach (var name in parts)
        {
            using var xml = Part(name);
            while (xml.Read())
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Link" &&
                    xml.GetAttribute("StoredState") != "Embedded" &&
                    Candidate(xml.GetAttribute("LinkResourceURI"), "Placed file", encoded: true) is { } link)
                    yield return link;
        }
    }
}

internal sealed class Illustrator() : AdobeProject("Illustrator", ".ai")
{
    public override IEnumerable<Reference> Read(Stream input)
    {
        // Inspect the first plain XMP packet in a PDF-compatible Illustrator
        // file. Never interpret PDF instructions or paths buried in artwork.
        byte[] bytes = new byte[Math.Min(input.Length, 16 << 20)];
        input.ReadExactly(bytes);
        if (!bytes.AsSpan().StartsWith("%PDF-"u8))
            throw new InvalidDataException("Save a PDF-compatible copy in Illustrator to check its links.");
        int start = bytes.AsSpan().IndexOf("<x:xmpmeta"u8);
        int end = start < 0 ? -1 : bytes.AsSpan(start).IndexOf("</x:xmpmeta>"u8);
        if (end < 0) throw new InvalidDataException("No readable link metadata. Check the Links panel in Illustrator.");
        using var packet = new MemoryStream(bytes, start, end + "</x:xmpmeta>"u8.Length, writable: false);
        using var xml = Xml(packet, 16 << 20);
        XNamespace media = "http://ns.adobe.com/xap/1.0/mm/";
        XNamespace reference = "http://ns.adobe.com/xap/1.0/sType/ResourceRef#";
        foreach (var node in XDocument.Load(xml).Descendants(media + "Manifest").Descendants())
        {
            var path = node.Name == reference + "filePath" ? node.Value : (string?)node.Attribute(reference + "filePath");
            if (Candidate(path, "Artwork manifest", encoded: true) is { } link) yield return link;
        }
    }
}
