using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

public sealed record SuggestedField(string Field, int Count, string[] Examples);

// Sample values are local previews. Only the selected field names enter a pack.
public sealed record FormatDiscovery(string Extension, string Syntax, SuggestedField[] Fields)
{
    public FormatPack Create(string name, params string[] fields)
    {
        if (fields.Any(field => !Fields.Any(f => f.Field == field)))
            throw new InvalidDataException("Choose fields from this project's suggestions.");
        var pack = new FormatPack(1, Extension[1..], name.Trim(), [Extension], Syntax, fields);
        pack.Validate();
        return pack;
    }

    public static FormatDiscovery Inspect(string project)
    {
        var path = Paths.Full(project);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (Scanner.Builtins.Any(r => r.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Relink already checks {ext} files. Choose a different project type.");
        if (ext.Length < 2) throw new InvalidDataException("Choose a project with its own file extension.");
        new FormatPack(1, ext[1..], "Sample", [ext], "json", ["file"]).Validate();
        MigrationFiles.CheckPath(path);
        using var input = File.OpenRead(path);
        if (input.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("Choose a project no larger than 16 MiB.");
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        while (offset < bytes.Length && bytes[offset] is 9 or 10 or 13 or 32) offset++;
        var fields = new Dictionary<string, Group>(StringComparer.Ordinal);
        int total = 0;
        void Add(string field, string value)
        {
            if (!FormatReader.Local(value)) return;
            if (++total > 20000 || (!fields.ContainsKey(field) && fields.Count >= 512))
                throw new InvalidDataException("Too many fields to review. Try a smaller sample of this type.");
            if (!fields.TryGetValue(field, out var group)) fields.Add(field, group = new());
            group.Count++;
            // A field must look like a filename every time the pack would read it.
            // Never probe the filesystem or follow a path supplied by the sample.
            var suffix = Path.GetExtension(value);
            if (suffix.Length is < 2 or > 17 || !suffix[1..].All(char.IsAsciiLetterOrDigit) ||
                !suffix.Any(char.IsAsciiLetter) || value.IndexOfAny(['?', '*', '|', '<', '>', '"', '#']) >= 0)
                group.Mixed = true;
            else if (group.Examples.Count < 3 && !group.Examples.Contains(value))
                group.Examples.Add(value);
        }

        string syntax;
        if (offset < bytes.Length && bytes[offset] == '<')
        {
            syntax = "xml";
            using var stream = new MemoryStream(bytes, writable: false);
            using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var doc = XDocument.Load(xml, LoadOptions.PreserveWhitespace);
            FormatReader.CheckBase(doc);
            VisitXml(doc.Root!, "", 1, Add);
        }
        else if (offset < bytes.Length && bytes[offset] is (byte)'{' or (byte)'[')
        {
            syntax = "json";
            using var doc = JsonDocument.Parse(bytes.AsMemory(offset), new JsonDocumentOptions { AllowDuplicateProperties = false });
            VisitJson(doc.RootElement, "", 0, Add);
        }
        else throw new InvalidDataException("Choose a UTF-8 JSON or XML project with relative file paths.");
        var suggestions = fields.Where(p => !p.Value.Mixed)
            .Select(p => new SuggestedField(p.Key, p.Value.Count, p.Value.Examples.ToArray())).ToArray();
        if (suggestions.Length > 64)
            throw new InvalidDataException("More than 64 possible fields. Choose a smaller sample.");
        return new(ext, syntax, suggestions);
    }

    sealed class Group
    {
        public int Count;
        public bool Mixed;
        public List<string> Examples { get; } = [];
    }

    static void VisitJson(JsonElement node, string prefix, int depth, Action<string, string> add)
    {
        if (prefix.Length > 160 || depth > 12) return;
        var start = prefix.Length == 0 ? "" : prefix + "/";
        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in node.EnumerateObject())
                {
                    var name = prop.Name;
                    if (name.Length is 0 or > 160) continue;
                    // Reject literal wildcards, slashes and other unsupported pack names.
                    try { XmlConvert.VerifyNCName(name); }
                    catch (XmlException) { continue; }
                    VisitJson(prop.Value, start + name, depth + 1, add);
                }
                break;
            case JsonValueKind.Array:
                foreach (var child in node.EnumerateArray())
                    VisitJson(child, start + "*", depth + 1, add);
                break;
            case JsonValueKind.String:
                add(prefix, node.GetString()!);
                break;
        }
    }

    static void VisitXml(XElement node, string start, int depth, Action<string, string> add)
    {
        if (node.Name.Namespace != XNamespace.None || start.Length + node.Name.LocalName.Length > 160) return;
        var field = start + node.Name.LocalName;
        if (node.FirstNode is XText text and not XCData && text.NextNode == null) add(field, text.Value);
        if (depth == 12) return;
        foreach (var attr in node.Attributes())
            if (!attr.IsNamespaceDeclaration && attr.Name.Namespace == XNamespace.None &&
                field.Length + 2 + attr.Name.LocalName.Length <= 160)
                add(field + "/@" + attr.Name.LocalName, attr.Value);
        foreach (var child in node.Elements()) VisitXml(child, field + "/", depth + 1, add);
    }
}
