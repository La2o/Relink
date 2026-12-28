using System.Text;

namespace Relink.Core;

public abstract class TextProject : IProjectReader
{
    public abstract string Format { get; }
    public abstract string[] Extensions { get; }
    internal record Location(Reference Link, int Start, int Length, char Quote = '\0');
    internal abstract IEnumerable<Location> Locate(string text);
    internal virtual string Encode(Location location, string value) => value;

    public virtual IEnumerable<Reference> Read(Stream input)
    {
        using var reader = new StreamReader(input, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var text = reader.ReadToEnd();
        if (text.Contains('\0')) throw new InvalidDataException("Expected a UTF-8 text project.");
        foreach (var entry in Locate(text.TrimStart('\uFEFF'))) yield return entry.Link;
    }

    // Keep exact offsets for the editor, including CRLF and indentation.
    protected static IEnumerable<(string Line, int Start)> Lines(string text)
    {
        int at = 0;
        while (at < text.Length)
        {
            int end = text.IndexOfAny(['\r', '\n'], at);
            if (end < 0) end = text.Length;
            int start = at;
            while (start < end && text[start] is ' ' or '\t') start++;
            if (start < end) yield return (text[start..end].TrimEnd(' ', '\t'), start);
            at = end + 1;
            if (at < text.Length && text[end] == '\r' && text[at] == '\n') at++;
        }
    }
}

// These formats accept both native absolute and relative paths in the same field.
public abstract class LocalMedia : TextProject { }

public sealed class Reaper : LocalMedia
{
    public override string Format => "REAPER";
    public override string[] Extensions => [".rpp"];
    static readonly char[] Quotes = ['"', '\'', '`'];

    internal override IEnumerable<Location> Locate(string text)
    {
        var stack = new Stack<string>();
        bool opened = false;
        foreach (var (line, start) in Lines(text))
        {
            if (line.StartsWith('<'))
            {
                var header = line[1..].Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
                if (header.Length == 0 || stack.Count > 256 ||
                    stack.Count == 0 && (opened || header[0] != "REAPER_PROJECT"))
                    throw new InvalidDataException("Invalid REAPER project header.");
                opened = true;
                stack.Push(header[0] == "SOURCE" && header.Length > 1 ? "SOURCE " + header[1] : header[0]);
            }
            else if (line == ">")
            {
                if (!stack.TryPop(out _)) throw new InvalidDataException("Unexpected end of REAPER block.");
            }
            else if (stack.Count == 0) throw new InvalidDataException("Expected a REAPER project.");
            else if (stack.Peek() is "SOURCE WAVE" or "SOURCE VIDEO" or "SOURCE VORBIS" &&
                     line.StartsWith("FILE", StringComparison.Ordinal) && (line.Length == 4 || line[4] is ' ' or '\t'))
            {
                var parents = stack.Skip(1).SkipWhile(x => x == "SOURCE SECTION");
                if (!parents.SequenceEqual(["ITEM", "TRACK", "REAPER_PROJECT"])) continue;
                int pos = 4;
                while (pos < line.Length && line[pos] is ' ' or '\t') pos++;
                if (pos == line.Length) throw new InvalidDataException("Missing REAPER file path.");
                var quote = Quotes.Contains(line[pos]) ? line[pos] : '\0';
                int end = quote == '\0' ? line.IndexOfAny([' ', '\t'], pos) : line.IndexOf(quote, pos + 1);
                if (end < 0 && quote != '\0') throw new InvalidDataException("Unclosed REAPER file path.");
                if (end < 0) end = line.Length;
                var value = line[(quote == '\0' ? pos : pos + 1)..end];
                if (quote != '\0') end++;
                if (end < line.Length && line[end] is not (' ' or '\t'))
                    throw new InvalidDataException("Cannot identify the REAPER file path.");
                if (value.Length != 0)
                    yield return new(Paths.Local(value, "Source file"), start + pos, end - pos, quote);
            }
        }
        if (!opened || stack.Count != 0) throw new InvalidDataException("Incomplete REAPER project.");
    }

    internal override string Encode(Location location, string value)
    {
        if (location.Quote == '\0' && !value.Contains(' ') && !Quotes.Contains(value[0])) return value;
        var quote = location.Quote;
        if (quote == '\0' || value.Contains(quote)) quote = Quotes.FirstOrDefault(q => !value.Contains(q));
        if (quote == '\0') throw new InvalidDataException("Cannot quote this path in REAPER.");
        return quote + value + quote;
    }
}

public sealed class Playlist : LocalMedia
{
    public override string Format => "M3U playlist";
    public override string[] Extensions => [".m3u", ".m3u8"];

    internal override IEnumerable<Location> Locate(string text)
    {
        if (Lines(text).Any(l => l.Line.StartsWith("#EXT-X-", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Streaming playlists are not supported.");
        foreach (var (line, start) in Lines(text))
        {
            if (line.StartsWith('#') || line.StartsWith("//") ||
                line.Contains("://") && !line.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) continue;
            yield return new(Paths.Local(line, "Playlist entry"), start, line.Length);
        }
    }
}
