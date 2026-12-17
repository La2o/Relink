using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System.Text.RegularExpressions;

namespace Relink.Core;

internal sealed class Notes : TextProject
{
    internal const string Label = "Markdown / Obsidian";
    public override string Format => Label;
    public override string[] Extensions => [".md", ".markdown"];
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter().UsePreciseSourceLocation().EnableTrackTrivia().Build();
    static readonly Regex Wiki = new(@"\G\[\[(?<path>[^\[\]#|\r\n]+)(?:[#|][^\[\]\r\n]*)?\]\](?!\()",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal override IEnumerable<Location> Locate(string text)
    {
        // Read actual link destinations, including reference definitions, once.
        // Markdig also separates prose from code fences, inline code and HTML.
        var document = Markdown.Parse(text, Pipeline);
        foreach (var node in document.Descendants())
        {
            if (node is LiteralInline literal)
            {
                int at = literal.Span.Start;
                if (at < 0 || at >= text.Length) continue;
                if (text[at] == '!') at++;
                if (!text.AsSpan(at).StartsWith("[[") || at > 0 && text[at - 1] == '\\') continue;
                var path = Wiki.Match(text, at).Groups["path"];
                if (!path.Success) continue;
                var style = path.Value.StartsWith("./", StringComparison.Ordinal) || path.Value.StartsWith("../", StringComparison.Ordinal)
                    ? LinkStyle.WikiRelative : LinkStyle.WikiVault;
                bool shortened = style == LinkStyle.WikiVault && !path.Value.Contains('/');
                yield return new(new(path.Value, shortened ? "Possible Obsidian match" : "Obsidian", style, shortened),
                    path.Index, path.Length);
                continue;
            }

            var (url, span) = node switch
            {
                LinkInline { Reference: null, IsAutoLink: false } link => (link.Url, link.UrlSpan),
                LinkReferenceDefinition def => (def.Url, def.UrlSpan),
                _ => (null, default)
            };
            if (url == null || ArtUrl.Local(url, "Markdown") is not { } reference) continue;
            int start = span.Start;
            if (start >= 0 && start < text.Length && text[start] == '<') start++;
            // Reject decoded entities, escapes or multi-line offsets we cannot map exactly.
            if (start < 0 || start > text.Length || span.End >= text.Length ||
                !text.AsSpan(start).StartsWith(url, StringComparison.Ordinal) || url.Contains('\\'))
                throw new InvalidDataException("Check escaped Markdown links in this document by hand.");
            yield return new(reference, start, url.Length);
        }
    }
}
