using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Relink.Core;

// A DXF file is a list of line pairs, a numeric group code and its value.
// Only image, underlay and external drawing records select another file.
internal sealed partial class Dxf : LocalMedia
{
    const string Prefix = "DXF ";
    const char Escaped = '\\';
    public override string Format => "DXF drawing";
    public override string[] Extensions => [".dxf"];

    [GeneratedRegex(@"\\U\+([0-9A-Fa-f]{4})")]
    private static partial Regex Unicode();
    [GeneratedRegex(@"\\M\+[1-5][0-9A-Fa-f]{4}")]
    private static partial Regex Multibyte();

    internal static bool Handles(Reference link) => link.Field.StartsWith(Prefix, StringComparison.Ordinal);
    // These sequences would be read back as different characters.
    internal static bool SafePath(string value) => value.Trim() == value && !value.Contains('^') &&
        !Unicode().IsMatch(value) && !Multibyte().IsMatch(value);

    public override IEnumerable<Reference> Read(Stream input)
    {
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        var bytes = copy.GetBuffer().AsMemory(0, (int)copy.Length);
        if (bytes.Span.StartsWith("AutoCAD Binary DXF"u8))
            throw new InvalidDataException("Save this drawing as an ASCII DXF to check its links.");
        if (bytes.Span.Contains((byte)0)) throw new InvalidDataException("Expected a DXF drawing.");
        if (bytes.Span.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[3..];
        // Older drawings use a regional code page. Plain ASCII paths are still
        // readable, but the editor never writes to these files.
        bool legacy = !System.Text.Unicode.Utf8.IsValid(bytes.Span);
        var text = (legacy ? Encoding.Latin1 : Encoding.UTF8).GetString(bytes.Span);
        foreach (var entry in Parse(text, legacy)) yield return entry.Link;
    }

    internal override IEnumerable<Location> Locate(string text) => Parse(text, false);

    static bool Line(string text, ref int at, out int start, out int length)
    {
        start = at;
        length = 0;
        if (at >= text.Length) return false;
        int end = text.AsSpan(at).IndexOfAny('\r', '\n');
        length = end < 0 ? text.Length - at : end;
        at = start + length;
        if (at < text.Length && text[at++] == '\r' && at < text.Length && text[at] == '\n') at++;
        return true;
    }

    static IEnumerable<Location> Parse(string text, bool legacy)
    {
        string section = "", type = "";
        bool finished = false, modern = false, version = false, xref = false, nested = false, unreadable = false;
        int at = 0, start = 0, length = 0;
        while (!finished && Line(text, ref at, out int codeStart, out int codeLength))
        {
            if (!int.TryParse(text.AsSpan(codeStart, codeLength), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) ||
                !Line(text, ref at, out int valueStart, out int valueLength))
                throw new InvalidDataException("Incomplete or invalid DXF drawing.");
            if (code == 999) continue; // comment
            if (code == 0)
            {
                if (length > 0 && (type != "BLOCK" || xref))
                {
                    var raw = text.Substring(start, length);
                    var value = Unicode().Replace(raw, m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
                    bool ascii = Ascii.IsValid(raw);
                    if (legacy && !ascii || Multibyte().IsMatch(raw) || value.EnumerateRunes().Contains(Rune.ReplacementChar)) unreadable = true;
                    else
                    {
                        // A program can save UTF-8 under an older version number.
                        bool review = legacy || !ascii && !modern || raw.Contains('^') || raw.Trim() != raw;
                        yield return new(Paths.Local(value, Prefix + (type == "BLOCK" ? "external drawing"
                            : type == "IMAGEDEF" ? "image" : "underlay"), review), start, length, modern ? '\0' : Escaped);
                    }
                }
                type = text.Substring(valueStart, valueLength).Trim();
                if (section.Length == 0 && type is not ("SECTION" or "EOF"))
                    throw new InvalidDataException("Expected a DXF drawing.");
                finished = type == "EOF";
                if (type == "SECTION") section = "?";
                length = 0;
                xref = nested = false;
                continue;
            }
            if (section.Length == 0) throw new InvalidDataException("Expected a DXF drawing.");
            var data = text.AsSpan(valueStart, valueLength);
            if (type == "SECTION")
            {
                if (code == 2 && section == "?") section = data.Trim().ToString();
                else if (code == 9) version = data.Trim() is "$ACADVER";
                else if (code == 1 && version && section == "HEADER")
                    modern = string.CompareOrdinal(data.Trim().ToString(), "AC1021") >= 0;
            }
            else if (section == "BLOCKS" && type == "BLOCK" ||
                section == "OBJECTS" && type is "IMAGEDEF" or "PDFDEFINITION" or "DWFDEFINITION" or "DGNDEFINITION")
            {
                // Applications can keep private groups inside a record.
                if (code == 102) nested = data.Trim().StartsWith("{");
                else if (nested) continue;
                else if (code == 70 && type == "BLOCK" && int.TryParse(data, out int flags)) xref = (flags & 12) != 0;
                else if (code == 1 && length == 0) (start, length) = (valueStart, valueLength);
            }
        }
        if (!finished) throw new InvalidDataException("Incomplete or invalid DXF drawing.");
        if (unreadable) throw new InvalidDataException("Check file names with accents or symbols in your CAD app.");
    }

    // Versions before 2007 store other characters as \U+ codes.
    internal override string Encode(Location location, string value) => location.Quote != Escaped ? value
        : string.Concat(value.Select(c => c < 128 ? c.ToString() : $"\\U+{(int)c:X4}"));
}
