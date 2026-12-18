using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

// Read the package's relationship tables. Never launch Office, follow a
// target, evaluate a formula or unpack the document to the file system.
internal sealed class OfficeProject(string format, string extension, string main, string contentType) : IProjectReader
{
    public string Format => format;
    public string[] Extensions => [extension];
    const long Limit = 64L << 20;
    static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    const string Standard = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    const string Strict = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    const string Microsoft = "http://schemas.microsoft.com/office/2007/relationships/";

    internal static OfficeProject[] Readers() =>
    [
        new("Word", ".docx", "word/document.xml", "wordprocessingml.document"),
        new("Excel", ".xlsx", "xl/workbook.xml", "spreadsheetml.sheet"),
        new("PowerPoint", ".pptx", "ppt/presentation.xml", "presentationml.presentation"),
        new("Word", ".docm", "word/document.xml", "word.document"),
        new("Excel", ".xlsm", "xl/workbook.xml", "excel.sheet"),
        new("PowerPoint", ".pptm", "ppt/presentation.xml", "powerpoint.presentation")
    ];

    static XDocument Load(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = Math.Max(1, entry.Length)
        });
        var doc = XDocument.Load(xml);
        if (doc.Declaration?.Encoding is { } encoding && !encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Check this Office file manually. Its link information uses a different text encoding.");
        return doc;
    }

    // Use one inventory for scan and repair. Refuse duplicate part names,
    // unsupported bases and malformed packages before suggesting any edits.
    internal (List<ZipArchiveEntry> Tables, bool Review) Inspect(ZipArchive archive, long size)
    {
        if (archive.Entries.Count > 20000) throw new InvalidDataException("Too many parts in this Office file.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tables = new List<ZipArchiveEntry>();
        var folder = main[..(main.IndexOf('/') + 1)];
        bool review = extension.EndsWith('m') || size > Limit;
        long remaining = Limit;
        foreach (var part in archive.Entries)
        {
            string name = part.FullName;
            if (!names.Add(name) || name.StartsWith('/') || name.Contains('\\') || name.Split('/').Contains(".."))
                throw new InvalidDataException("Ambiguous Office document parts.");
            if (name.StartsWith("_xmlsignatures/", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("/vbaProject.bin", StringComparison.OrdinalIgnoreCase)) review = true;
            if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                if (name.StartsWith(folder, StringComparison.Ordinal) && name.Contains("/_rels/", StringComparison.Ordinal))
                    tables.Add(part);
            }
            else if (name is not ("[Content_Types].xml" or "docProps/app.xml")) continue;
            if (part.Length > (8L << 20) || part.Length > remaining)
                throw new InvalidDataException("Office link tables are too large to check safely.");
            remaining -= part.Length;
        }

        var types = archive.GetEntry("[Content_Types].xml");
        var root = archive.GetEntry("_rels/.rels");
        if (types == null || root == null || archive.GetEntry(main) == null)
            throw new InvalidDataException($"Expected a {Format} file.");
        var manifest = Load(types);
        XNamespace contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
        if (manifest.Root?.Name != contentTypes + "Types") throw new InvalidDataException("Invalid Office content types.");
        var type = manifest.Root.Elements(contentTypes + "Override").FirstOrDefault(e => (string?)e.Attribute("PartName") == "/" + main);
        if ((string?)type?.Attribute("ContentType") != $"application/vnd.openxmlformats-officedocument.{contentType}.main+xml" ||
            manifest.Descendants().Attributes("ContentType").Any(a =>
                a.Value.Contains("digital-signature", StringComparison.OrdinalIgnoreCase) ||
                a.Value.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))) review = true;

        var links = Load(root).Root?.Elements(Package + "Relationship").ToList();
        if (links == null || !links.Any(e => ((string?)e.Attribute("Type") == Standard + "officeDocument" ||
            (string?)e.Attribute("Type") == Strict + "officeDocument")
            && ((string?)e.Attribute("Target"))?.TrimStart('/') == main && (string?)e.Attribute("TargetMode") != "External"))
            throw new InvalidDataException($"Could not locate the main {Format} document.");
        if (links.Any(e => ((string?)e.Attribute("Type"))?.Contains("digital-signature", StringComparison.OrdinalIgnoreCase) == true))
            review = true;
        if (archive.GetEntry("docProps/app.xml") is { } properties &&
            Load(properties).Descendants().Any(e => e.Name.LocalName == "HyperlinkBase" && !string.IsNullOrWhiteSpace(e.Value)))
            throw new InvalidDataException($"Check links in {Format}. This document uses a custom base folder.");
        return (tables, review);
    }

    internal static IEnumerable<(Reference, XObject)> Fields(XDocument doc)
    {
        if (doc.Root?.Name != Package + "Relationships" || doc.Descendants().Attributes(XNamespace.Xml + "base").Any())
            throw new InvalidDataException("Unsupported Office link table.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rel in doc.Root.Elements(Package + "Relationship"))
        {
            if (rel.Attribute("Id") is not { } id || !ids.Add(id.Value))
                throw new InvalidDataException("Ambiguous Office link IDs.");
            if ((string?)rel.Attribute("TargetMode") != "External" || rel.Attribute("Target") is not { } target) continue;
            var type = (string?)rel.Attribute("Type") ?? "";
            string kind = type.StartsWith(Standard, StringComparison.Ordinal) ? type[Standard.Length..]
                : type.StartsWith(Strict, StringComparison.Ordinal) ? type[Strict.Length..]
                : type == Microsoft + "media" ? "media" : "";
            string? field = kind switch
            {
                "hyperlink" => "File link",
                "image" => "Linked picture",
                "video" or "audio" or "media" => "Linked media",
                "externalLinkPath" => "Linked workbook",
                "oleObject" or "package" => "Linked object",
                _ => null
            };
            if (field == null) continue;
            var value = target.Value;
            if (string.IsNullOrWhiteSpace(value) || value[0] is '#' or '?' ||
                value.StartsWith("//") || value.StartsWith(@"\\")) continue;
            Reference? link;
            if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc || uri.Host.Length != 0) continue;
                link = new(value, field, LinkStyle.FileUri);
            }
            else if (Path.IsPathRooted(value) || value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':'
                && value[2] is '/' or '\\')
                link = Paths.Local(Uri.UnescapeDataString(value), field, true);
            else link = ArtUrl.Local(value, field);
            if (link == null) continue;
            if (kind is "oleObject" or "package") link = link with { Uncertain = true };
            yield return (link, target);
        }
    }

    public IEnumerable<Reference> Read(Stream input)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var (tables, review) = Inspect(archive, input.Length);
        foreach (var table in tables)
        {
            foreach (var (link, _) in Fields(Load(table)))
                yield return review ? link with { Uncertain = true } : link;
        }
    }
}
