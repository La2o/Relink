using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace Relink.Core;

public sealed class WebFiles(bool stylesheet = false) : IProjectReader
{
    public string Format => "Web";
    public string[] Extensions => stylesheet ? [".css"] : [".html", ".htm"];
    static readonly Regex Css = new(
        """(?s)/\*.*?\*/|url\(\s*(?:"([^"]*)"|'([^']*)'|([^)'" \t\r\n]+))\s*\)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

    static Reference Url(string raw, string field)
    {
        var value = raw.Trim();
        return value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? Paths.Local(value, field) : new(value, field, LinkStyle.Web);
    }

    static IEnumerable<Reference> Styles(string css)
    {
        foreach (Match match in Css.Matches(css))
        {
            for (var i = 1; i <= 3; i++)
                if (match.Groups[i].Success) yield return Url(match.Groups[i].Value, "url()");
        }
    }

    public IEnumerable<Reference> Read(Stream input)
    {
        using var reader = new StreamReader(input);
        var text = reader.ReadToEnd();
        if (stylesheet)
        {
            foreach (var link in Styles(text)) yield return link;
            yield break;
        }
        var document = new HtmlDocument { OptionMaxNestedChildNodes = 256 };
        document.LoadHtml(text);
        if (document.DocumentNode.SelectSingleNode("//base[@href]") != null)
            throw new InvalidDataException("Skipped HTML with a custom base URL.");
        foreach (var node in document.DocumentNode.Descendants())
        {
            if (node.Name == "style")
                foreach (var link in Styles(node.InnerHtml)) yield return link;
            foreach (var attr in node.Attributes)
            {
                var value = WebUtility.HtmlDecode(attr.Value);
                if (attr.Name is "src" or "href" or "poster" || node.Name == "object" && attr.Name == "data")
                    yield return Url(value, node.Name + "@" + attr.Name);
                else if (attr.Name == "style")
                    foreach (var link in Styles(value)) yield return link;
            }
        }
    }
}
