using System.Xml;

namespace Relink.Core;

// These paths are evidence for a person to check. They may be stale, or
// accompanied by other path records that only the authoring app can update.
internal abstract class ReviewProject(string format, params string[] extensions) : IProjectReader
{
    public string Format => format;
    public string[] Extensions => extensions;
    public abstract IEnumerable<Reference> Read(Stream input);

    protected static Reference? Candidate(string? value, string field, bool encoded = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) ||
            value.StartsWith("//") || value.StartsWith(@"\\") || value.StartsWith('#')) return null;
        if (value.StartsWith("file:/", StringComparison.OrdinalIgnoreCase))
        {
            // InDesign also writes single-slash URLs like file:/Users/...
            if (!value.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) value = "file://" + value[5..];
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.IsUnc || uri.Host.Length != 0) return null;
            return new(value, field, LinkStyle.FileUri, true);
        }
        if (value.Contains(':') && !(value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':'
            && value[2] is '/' or '\\')) return null;
        if (encoded) value = Uri.UnescapeDataString(value);
        return Paths.Local(value, field, true);
    }

    protected static XmlReader Xml(Stream stream, long limit, bool close = false) => XmlReader.Create(stream, new XmlReaderSettings
    {
        CloseInput = close,
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit,
        IgnoreComments = true, IgnoreWhitespace = true
    });
}
