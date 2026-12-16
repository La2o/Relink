using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace Relink.Core;

public sealed class WebFiles(bool stylesheet = false) : IProjectReader
{
    public string Format => "Web";
    public string[] Extensions => stylesheet ? [".css"] : [".html", ".htm"];
    static readonly Regex Css = new(
        """(?s)/\*.*?\*/|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|(?<![\w-])url\(\s*(?:"([^"]*)"|'([^']*)'|([^)'" \t\r\n]+))\s*\)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

    static Reference Url(string raw, string field)
    {
        var value = raw.Trim();
        return value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? Paths.Local(value, field) : new(value, field, LinkStyle.Web);
    }

    internal record Location(Reference Link, int Start, int Length, bool Html);

    static IEnumerable<Location> Styles(string css, int start, bool html = false)
    {
        foreach (Match match in Css.Matches(css))
        {
            for (var i = 1; i <= 3; i++)
            {
                var group = match.Groups[i];
                if (group.Success)
                    yield return new(Url(html ? WebUtility.HtmlDecode(group.Value) : group.Value, "url()"),
                        start + group.Index, group.Length, html);
            }
        }
    }

    public IEnumerable<Reference> Read(Stream input)
    {
        using var reader = new StreamReader(input, leaveOpen: true);
        foreach (var location in Locate(reader.ReadToEnd())) yield return location.Link;
    }

    internal IEnumerable<Location> Locate(string text)
    {
        if (stylesheet)
        {
            foreach (var link in Styles(text, 0)) yield return link;
            yield break;
        }
        var document = new HtmlDocument { OptionMaxNestedChildNodes = 256 };
        document.LoadHtml(text);
        if (document.DocumentNode.SelectSingleNode("//base[@href]") != null)
            throw new InvalidDataException("Skipped HTML with a custom base URL.");
        foreach (var node in document.DocumentNode.Descendants())
        {
            if (node.Name == "style")
                foreach (var link in Styles(node.InnerHtml, node.InnerStartIndex)) yield return link;
            foreach (var attr in node.Attributes)
            {
                if (attr.Name is "src" or "href" or "poster" || node.Name == "object" && attr.Name == "data")
                    yield return new(Url(WebUtility.HtmlDecode(attr.Value), node.Name + "@" + attr.Name),
                        attr.ValueStartIndex, attr.ValueLength, true);
                else if (attr.Name == "style")
                    foreach (var link in Styles(attr.Value, attr.ValueStartIndex, true)) yield return link;
            }
        }
    }
}
