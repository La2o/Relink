using System.Xml.Linq;

namespace Relink.Core;

internal sealed class Xspf() : MediaXml("XSPF playlist", ".xspf", "playlist", "http://xspf.org/ns/0/")
{
    protected override IEnumerable<(Reference, XObject)> Select(XElement top)
    {
        var ns = top.Name.Namespace;
        // Identifiers, info pages and attribution never select the file to play.
        var nodes = top.Elements(ns + "image").Concat(top.Elements(ns + "trackList").Elements(ns + "track")
            .Elements().Where(e => e.Name == ns + "location" || e.Name == ns + "image"));
        foreach (var node in nodes)
        {
            var value = node.Value.Trim();
            var field = node.Name.LocalName;
            // Some players write plain paths where the format expects a URL.
            var link = ArtUrl.Local(value, field) ??
                (value.StartsWith('/') || Path.IsPathFullyQualified(value) || Paths.Foreign(value) != null ? Paths.Local(value, field, true) : null);
            if (link == null) continue;
            if (node.FirstNode is not XText text || text is XCData || text.NextNode != null)
                link = link with { Uncertain = true };
            yield return (link, node.FirstNode!);
        }
    }
}
