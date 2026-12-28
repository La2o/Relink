using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

internal sealed class InDesign() : ReviewProject("InDesign", ".idml")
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

internal sealed class Illustrator() : ReviewProject("Illustrator", ".ai")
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
