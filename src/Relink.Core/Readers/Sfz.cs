using System.Text.RegularExpressions;

namespace Relink.Core;

internal sealed class Sfz : LocalMedia
{
    internal const string Sample = "SFZ sample";
    public override string Format => "SFZ instrument";
    public override string[] Extensions => [".sfz"];

    // An unquoted value may contain spaces. Only the next opcode, header,
    // comment or line ending terminates it.
    static readonly Regex Tokens = new(@"<(?<header>[a-zA-Z_]+)>|(?<![^\s>])(?<key>[a-zA-Z_][a-zA-Z_0-9]*)[ \t]*=",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    internal static bool SafePath(string value) => value.Length > 0 && value == value.Trim()
        && value.IndexOfAny(['<', '>', '"', '=', '$', '*', '\r', '\n']) < 0
        && !value.Contains("//") && !value.StartsWith('#');

    internal override IEnumerable<Location> Locate(string text)
    {
        string? header = null, folder = null;
        bool controlSeen = false;
        foreach (var (line, start) in Lines(text))
        {
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            var code = comment < 0 ? line : line[..comment];
            if (code.Contains("/*") || code.StartsWith('#') || code.Contains('$'))
                throw new InvalidDataException("Check SFZ includes, macros or block comments in your sampler.");
            for (var token = Tokens.Match(code); token.Success;)
            {
                var next = token.NextMatch();
                if (token.Groups["header"].Success)
                {
                    header = token.Groups["header"].Value.ToLowerInvariant();
                    if (header == "control")
                    {
                        if (controlSeen && folder != null)
                            throw new InvalidDataException("Several SFZ control sections may change the sample folder.");
                        controlSeen = true;
                    }
                }
                else
                {
                    int at = token.Index + token.Length;
                    int end = next.Success ? next.Index : code.Length;
                    while (at < end && char.IsWhiteSpace(code[at])) at++;
                    var value = code[at..end].TrimEnd();
                    string key = token.Groups["key"].Value.ToLowerInvariant();
                    if (key == "default_path")
                    {
                        if (header != "control" || !SafePath(value) || value[^1] is not ('/' or '\\'))
                            throw new InvalidDataException("Check the SFZ default sample folder by hand.");
                        folder = value;
                    }
                    else if (key == "sample" && !value.StartsWith('*'))
                    {
                        if (header is not ("region" or "group" or "global" or "master") ||
                            !SafePath(value) || value.Contains(":/", StringComparison.Ordinal) && !Path.IsPathFullyQualified(value) && Paths.Foreign(value) == null)
                            throw new InvalidDataException("Unsupported SFZ sample path. Check it in your sampler.");
                        var link = Paths.Local(value, Sample);
                        if (folder != null)
                        {
                            if (link.Style != LinkStyle.Relative || value[0] is '/' or '\\')
                                throw new InvalidDataException("Cannot combine the SFZ sample folder with an absolute path.");
                            link = link with { BaseDirectory = folder };
                        }
                        yield return new(link, start + at, value.Length);
                    }
                }
                token = next;
            }
        }
    }
}
