using System.IO.Compression;
using System.Net;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

// Use parser locations to splice individual values. Never serialize a whole project
// through a DOM or search/replace unrelated strings containing an asset's name.
internal static class ProjectEditor
{
    const int MaxBytes = 64 * 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new(false, true);
    record Edit(int Start, int Length, string Value);

    public static byte[] Rewrite(byte[] original, IReadOnlyList<Change> changes)
    {
        var project = changes[0].Original.Project;
        var reader = Scanner.Available().SingleOrDefault(r => r.Extensions.Contains(Path.GetExtension(project), StringComparer.OrdinalIgnoreCase));
        var formatKey = (reader as FormatReader)?.Key;
        if (reader == null || reader is FormatReader { Repair: false } ||
            changes.Any(c => c.Original.Link.FormatKey != formatKey))
            throw new InvalidDataException("Format settings changed. Scan the project again.");
        Reference Updated(Reference link, string value) => reader is LocalMedia
            ? Paths.Local(value, link.Field, link.Uncertain) with { BaseDirectory = link.BaseDirectory }
            : link with { Value = value };
        var map = changes.ToDictionary(c => c.Original.Link, c => c.ProposedValue);
        foreach (var c in changes)
        {
            var next = Updated(c.Original.Link, c.ProposedValue);
            if (c.Status != Outcome.Update || next.Uncertain || next.Value.Any(char.IsControl) ||
                !Paths.Comparer.Equals(Paths.Resolve(c.ProjectAfter, next), c.AssetAfter))
                throw new InvalidDataException($"Cannot verify the new path in {project}.");
        }
        bool compressed = reader is XmlProject && original is [0x1f, 0x8b, ..];
        byte[] bytes = compressed ? Expand(original) : original;
        var updated = reader is OfficeProject office ? RewriteOffice(bytes, office, map) : RewriteText(bytes, reader, map);
        if (reader is FormatReader && updated.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("Result exceeds the 16 MiB format pack limit.");
        if (updated.Length > MaxBytes) throw new InvalidDataException("Result exceeds the 64 MiB repair limit.");

        // Include duplicates, order and every unrelated reference in this check.
        Reference[] Read(byte[] data) => reader.Read(new MemoryStream(data, writable: false)).ToArray();
        var before = Read(bytes);
        var expected = before.Select(r => map.TryGetValue(r, out var value) ? Updated(r, value) : r);
        if (!map.Keys.All(before.ToHashSet().Contains) || !expected.SequenceEqual(Read(updated)))
            throw new InvalidDataException($"Round-trip validation failed for {project}.");
        if (!compressed) return updated;
        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionLevel.Optimal, true)) zip.Write(updated);
        return buffer.ToArray();
    }

    static byte[] RewriteOffice(byte[] original, OfficeProject office, Dictionary<Reference, string> map)
    {
        // Only open changed relationship parts for writing. ZIP update mode
        // leaves untouched document bodies, embedded media and styles compressed.
        var parts = new Dictionary<string, byte[]>();
        using (var source = new ZipArchive(new MemoryStream(original, false), ZipArchiveMode.Read))
        {
            var (tables, review) = office.Inspect(source, original.Length);
            if (review) throw new InvalidDataException("This Office file needs a manual check.");
            long remaining = MaxBytes;
            foreach (var table in tables)
            {
                using var input = table.Open();
                var bytes = new byte[table.Length];
                input.ReadExactly(bytes);
                var next = RewriteText(bytes, office, map);
                if (bytes.AsSpan().SequenceEqual(next)) continue;
                remaining -= next.Length;
                if (remaining < 0) throw new InvalidDataException("Office link tables exceed the repair limit.");
                parts.Add(table.FullName, next);
            }
        }
        using var buffer = new MemoryStream();
        buffer.Write(original);
        buffer.Position = 0;
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var (name, bytes) in parts)
            {
                using var output = archive.GetEntry(name)!.Open();
                output.SetLength(0);
                output.Write(bytes);
            }
        }
        return buffer.ToArray();
    }

    static byte[] RewriteText(byte[] bytes, IProjectReader reader, Dictionary<Reference, string> map)
    {
        int bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        var text = Utf8.GetString(bytes, bom, bytes.Length - bom);
        if (text.Contains('\0')) throw new InvalidDataException("Only UTF-8 projects can be repaired.");

        var edits = reader switch
        {
            XmlProject or MediaXml or OfficeProject or FormatReader { Xml: true } => XmlEdits(text, reader, map),
            WebFiles web => WebEdits(text, web, map),
            TextProject media => media.Locate(text).Where(x => map.ContainsKey(x.Link))
                .Select(x => new Edit(x.Start, x.Length, media.Encode(x, map[x.Link]))),
            Obs or Gltf or FormatReader => JsonEdits(bytes.AsMemory(bom), map, reader),
            _ => throw new NotSupportedException("This reader is scan-only.")
        };
        var output = new StringBuilder(text.Length);
        int offset = 0;
        foreach (var edit in edits.OrderBy(e => e.Start))
        {
            if (edit.Start < offset || edit.Length <= 0 || edit.Start + edit.Length > text.Length)
                throw new InvalidDataException("Overlapping or invalid reference fields.");
            output.Append(text, offset, edit.Start - offset).Append(edit.Value);
            offset = edit.Start + edit.Length;
        }
        if (offset == 0) return bytes;
        output.Append(text, offset, text.Length - offset);
        return Utf8.GetBytes((bom == 0 ? "" : "\uFEFF") + output);
    }

    static byte[] Expand(byte[] bytes)
    {
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var chunk = new byte[65536];
        int n;
        while ((n = zip.Read(chunk)) > 0)
        {
            if (output.Length + n > MaxBytes) throw new InvalidDataException("XML exceeds the 64 MiB repair limit.");
            output.Write(chunk, 0, n);
        }
        return output.ToArray();
    }

    static IEnumerable<Edit> WebEdits(string text, WebFiles reader, Dictionary<Reference, string> map)
    {
        foreach (var loc in reader.Locate(text))
        {
            if (!map.TryGetValue(loc.Link, out var value)) continue;
            var raw = text.Substring(loc.Start, loc.Length);
            if ((loc.Html ? WebUtility.HtmlDecode(raw) : raw).Trim() != loc.Link.Value)
                throw new InvalidDataException("Cannot locate the original URL precisely.");
            yield return new(loc.Start, loc.Length, loc.Html ? WebUtility.HtmlEncode(value) : value);
        }
    }

    static IEnumerable<Edit> XmlEdits(string text, IProjectReader reader, Dictionary<Reference, string> map)
    {
        using var input = XmlReader.Create(new StringReader(text), new XmlReaderSettings {
            DtdProcessing = reader is MediaXml ? DtdProcessing.Ignore : DtdProcessing.Prohibit, XmlResolver = null });
        var doc = XDocument.Load(input, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        if (doc.Declaration?.Encoding is { } encoding && !encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only UTF-8 XML can be repaired.");
        var lines = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
            if (text[i] == '\n' || text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')) lines.Add(i + 1);
        int Position(IXmlLineInfo node) => lines[node.LineNumber - 1] + node.LinePosition - 1;

        if (reader is MediaXml or OfficeProject or FormatReader)
        {
            var fields = reader is FormatReader pack ? pack.XmlFields(doc) :
                reader is MediaXml media ? media.Fields(doc) : OfficeProject.Fields(doc);
            foreach (var (link, location) in fields)
            {
                if (!map.TryGetValue(link, out var replacement)) continue;
                var escaped = SecurityElement.Escape(replacement)!;
                if (location is XAttribute attribute)
                {
                    int quote = text.IndexOfAny(['"', '\''], Position(attribute));
                    int end = text.IndexOf(text[quote], quote + 1);
                    yield return new(quote + 1, end - quote - 1, escaped);
                }
                else if (location is XText content and not XCData && content.NextNode == null)
                {
                    int start = Position(content);
                    yield return new(start, text.IndexOf('<', start) - start, escaped);
                }
                else throw new InvalidDataException("Complex media fields require manual review.");
            }
            yield break;
        }

        foreach (var node in doc.Descendants())
        {
            var field = node.Name.LocalName;
            if (reader is Premiere && field is "FilePath" or "RelativePath" or "ActualMediaFilePath"
                && node.Ancestors().Any(a => a.Name.LocalName == "Media")
                && map.TryGetValue(Paths.Local(node.Value, field), out var value))
            {
                if (node.FirstNode is not XText content || content is XCData || content.NextNode != null)
                    throw new InvalidDataException("Complex XML path fields require manual review.");
                int start = Position(content);
                yield return new(start, text.IndexOf('<', start) - start, SecurityElement.Escape(value)!);
            }
            else if (reader is Ableton && field is "Path" or "RelativePath"
                     && node.Parent?.Name.LocalName == "FileRef" && node.Attribute("Value") is { } attr)
            {
                if (field == "RelativePath" && node.Parent.Elements().FirstOrDefault(e =>
                        e.Name.LocalName == "RelativePathType")?.Attribute("Value")?.Value != "3") continue;
                if (!map.TryGetValue(Paths.Local(attr.Value, "FileRef/" + field), out var newValue)) continue;
                int quote = text.IndexOfAny(['"', '\''], Position(attr));
                int end = text.IndexOf(text[quote], quote + 1);
                yield return new(quote + 1, end - quote - 1, SecurityElement.Escape(newValue)!);
            }
        }
    }

    static IEnumerable<JsonElement> Strings(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String) yield return element;
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
                foreach (var s in Strings(property.Value)) yield return s;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray())
                foreach (var s in Strings(child)) yield return s;
    }

    static List<Edit> JsonEdits(ReadOnlyMemory<byte> utf8, Dictionary<Reference, string> map, IProjectReader reader)
    {
        using var doc = JsonDocument.Parse(utf8, new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var fields = reader is FormatReader pack ? pack.JsonFields(doc.RootElement).ToDictionary(x => x.Element, x => x.Link)
            : reader is Gltf
            ? Gltf.Fields(doc.RootElement).ToDictionary(x => x.Element, x => x.Link)
            : Obs.Fields(doc.RootElement).ToDictionary(x => x.Element, x => Paths.Local(x.Element.GetString()!, x.Field));
        using var values = Strings(doc.RootElement).GetEnumerator();
        var stream = new Utf8JsonReader(utf8.Span, new JsonReaderOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        List<Edit> edits = [];
        int lastByte = 0, lastChar = 0;
        while (stream.Read())
        {
            if (stream.TokenType != JsonTokenType.String) continue;
            if (!values.MoveNext()) throw new InvalidDataException("Unexpected JSON token.");
            if (!fields.TryGetValue(values.Current, out var link) || !map.TryGetValue(link, out var proposal)) continue;
            int start = (int)stream.TokenStartIndex, end = (int)stream.BytesConsumed;
            int at = lastChar + Utf8.GetCharCount(utf8.Span[lastByte..start]);
            int length = Utf8.GetCharCount(utf8.Span[start..end]);
            edits.Add(new(at, length, JsonSerializer.Serialize(proposal, RelinkJson.Default.String)));
            lastByte = end;
            lastChar = at + length;
        }
        return edits;
    }
}
