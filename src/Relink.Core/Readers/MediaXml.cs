using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

// Scan and edit through the same node selections. Keep the original XML around
// for byte-preserving edits, including the bare DOCTYPE used by SESX and FCPXML.
internal abstract class MediaXml(string format, string extension, string root, string? ns = null) : IProjectReader
{
    public string Format => format;
    public string[] Extensions => [extension];
    public IEnumerable<Reference> Read(Stream input)
    {
        using var xml = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore, XmlResolver = null
        });
        var doc = XDocument.Load(xml, LoadOptions.PreserveWhitespace);
        foreach (var (link, _) in Fields(doc)) yield return link;
    }

    internal IEnumerable<(Reference, XObject)> Fields(XDocument doc)
    {
        if (doc.Root is not { } top || top.Name != root && (ns == null || top.Name != XName.Get(root, ns)))
            throw new InvalidDataException($"Expected a {Format} project.");
        if (top.DescendantsAndSelf().Attributes(XNamespace.Xml + "base").Any())
            throw new InvalidDataException("Projects with custom XML base addresses need manual review.");
        return Select(top);
    }

    protected abstract IEnumerable<(Reference, XObject)> Select(XElement top);
}

internal sealed class Audition() : MediaXml("Adobe Audition", ".sesx", "sesx")
{
    protected override IEnumerable<(Reference, XObject)> Select(XElement top)
    {
        foreach (var file in top.Elements("files").Elements("file"))
        foreach (var attr in file.Attributes())
        {
            if (attr.Name != "absolutePath" && attr.Name != "relativePath" || string.IsNullOrWhiteSpace(attr.Value)) continue;
            var path = Paths.Local(attr.Value, attr.Name.LocalName);
            if (attr.Name == "absolutePath" && path.Style == LinkStyle.Relative) continue;
            yield return (path, attr);
        }
    }
}

internal sealed class FinalCut() : MediaXml("Final Cut XML", ".fcpxml", "fcpxml")
{
    protected override IEnumerable<(Reference, XObject)> Select(XElement top)
    {
        foreach (var asset in top.Elements("resources").Elements("asset"))
        foreach (var node in asset.Elements("media-rep").Prepend(asset))
        {
            if (node.Attribute("src") is not { } src || string.IsNullOrWhiteSpace(src.Value)) continue;
            string kind = (string?)node.Attribute("kind") ?? "original-media";
            if (kind is not ("original-media" or "proxy-media")) continue;
            var url = src.Value;
            Reference link;
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                link = new(url, kind, LinkStyle.FileUri);
            else
            {
                if (url.StartsWith('/') || url.Contains(':') || url.Contains('\\')) continue;
                link = new(url, kind, LinkStyle.Web);
            }
            // A stored security bookmark may still select the previous file.
            if (node.Elements("bookmark").Any()) link = link with { Uncertain = true };
            yield return (link, src);
        }
    }
}

internal sealed class Mlt(bool kdenlive) : MediaXml(kdenlive ? "Kdenlive" : "Shotcut / MLT",
    kdenlive ? ".kdenlive" : ".mlt", "mlt")
{
    protected override IEnumerable<(Reference, XObject)> Select(XElement top)
    {
        var root = (string?)top.Attribute("root");
        if (string.IsNullOrWhiteSpace(root)) root = null;
        foreach (var source in top.Elements().Where(e => e.Name == "chain" || e.Name == "producer"))
        {
            var props = source.Elements("property");
            var service = (string?)source.Attribute("mlt_service") ??
                props.FirstOrDefault(p => (string?)p.Attribute("name") == "mlt_service")?.Value;
            bool warp = service == "timewarp";
            if (service is not (null or "" or "avformat" or "avformat-novalidate" or "qimage" or "pixbuf"
                or "xml" or "xml-nogl" or "timewarp")) continue;
            foreach (var node in props.Cast<XObject>().Concat(source.Attributes("resource")))
            {
                var property = node as XElement;
                var field = property == null ? "resource" : (string?)property.Attribute("name");
                if (field is not ("resource" or "kdenlive:originalurl" or "kdenlive:proxy" or "shotcut:resource" or "warp_resource")) continue;
                var value = property?.Value ?? ((XAttribute)node).Value;
                if (string.IsNullOrWhiteSpace(value) || value is "-" or "0" || value.StartsWith('#') ||
                    value.StartsWith('<') || value.Contains("://") && !value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                if (warp && field == "resource")
                {
                    int colon = value.IndexOf(':');
                    if (colon > 0 && double.TryParse(value.AsSpan(0, colon), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out _)) value = value[(colon + 1)..];
                }
                if (string.IsNullOrWhiteSpace(value) || !Path.HasExtension(value) && !value.Contains('/') && !value.Contains('\\')) continue;
                var location = property?.FirstNode ?? node;
                var complex = property != null && (location is not XText or XCData || property.FirstNode?.NextNode != null);
                var link = Paths.Local(value, field, complex || warp || field == "warp_resource" ||
                    System.Text.RegularExpressions.Regex.IsMatch(value, @"%[0-9]*d") || value.Contains('*'));
                if (link.Style == LinkStyle.Relative && root != null) link = link with { BaseDirectory = root };
                yield return (link, location);
            }
        }
    }
}
