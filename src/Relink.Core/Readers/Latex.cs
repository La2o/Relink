using System.Text.RegularExpressions;

namespace Relink.Core;

internal sealed class Latex : TextProject
{
    public override string Format => "LaTeX";
    public override string[] Extensions => [".tex"];
    // Tokenize rather than expand TeX. Consume escaped backslashes and percent
    // signs, comments and verbatim regions before matching commands.
    static readonly Regex Token = new(
        @"%[^\r\n]*|\\(?:verb\*?(?<delimiter>[^a-zA-Z\s])[^\r\n]*?\k<delimiter>|" +
        @"begin\{(?<literal>verbatim\*?|lstlisting|minted|comment)\}[\s\S]*?\\end\{\k<literal>\}|" +
        @"(?<command>[a-zA-Z@]+)|.)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    static readonly Regex Argument = new(@"\G\*?\s*(?:\[[^\[\]%]*\]\s*){0,2}\{(?<files>[^{}%\\\r\n]+)\}",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal override IEnumerable<Location> Locate(string text)
    {
        for (var token = Token.Match(text); token.Success; token = token.NextMatch())
        {
            var command = token.Groups["command"].Value;
            if (command is "graphicspath" or "input@path" or "DeclareGraphicsExtensions" or "import" or "subimport"
                or "def" or "gdef" or "edef" or "xdef" or "newcommand" or "renewcommand" or "verb")
                throw new InvalidDataException("Check LaTeX macros and custom search folders in your editor.");
            if (command is not ("includegraphics" or "input" or "include" or "bibliography" or "addbibresource")) continue;
            var files = Argument.Match(text, token.Index + token.Length).Groups["files"];
            if (!files.Success) throw new InvalidDataException("Check this LaTeX file command in your editor.");
            int offset = files.Index;
            foreach (var item in files.Value.Split(','))
            {
                var value = item.Trim();
                var link = new Reference(value, command, LinkStyle.Latex);
                if (value.Length == 0 || command != "bibliography" && files.Value.Contains(',') ||
                    command == "includegraphics" && !Path.HasExtension(value) ||
                    !DocumentPaths.Valid(value, link))
                    throw new InvalidDataException("Check this LaTeX path by hand. Use a relative path with a file extension for images.");
                yield return new(link, offset + item.Length - item.TrimStart().Length, value.Length);
                offset += item.Length + 1;
            }
        }
    }
}
