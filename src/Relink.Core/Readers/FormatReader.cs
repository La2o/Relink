using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Relink.Core;

// Rules only select complete string fields containing project-relative filesystem paths.
internal sealed class FormatReader(InstalledFormat item) : IProjectReader
{
    readonly (string Field, string[] Steps)[] rules = item.Pack.Paths.Select(p => (p, p.Split('/'))).ToArray();
    public string Format => item.Pack.Name;
    public string[] Extensions => item.Pack.Extensions;
    public bool Xml => item.Pack.Syntax == "xml";
    public bool Repair => item.Repair;
    public string Key { get; } = MigrationFiles.Hash(JsonSerializer.SerializeToUtf8Bytes([item], FormatStore.Json.InstalledFormatArray));

    internal static bool Local(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 4096 && value.Trim() == value &&
        value[0] is not ('/' or '\\' or '#') && !value.Contains(':') && !value.Any(char.IsControl);

    Reference? Link(string value, string field) => Local(value)
        ? new(value, field, LinkStyle.Relative, !Repair) { FormatKey = Key } : null;

    public IEnumerable<Reference> Read(Stream input)
    {
        int count = 0;
        foreach (var link in ReadFields(input))
        {
            if (++count > 20000) throw new InvalidDataException("Too many file links for a format pack.");
            yield return link;
        }
    }

    IEnumerable<Reference> ReadFields(Stream input)
    {
        if (Xml)
        {
            using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            foreach (var field in XmlFields(doc)) yield return field.Link;
        }
        else
        {
            using var doc = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            foreach (var field in JsonFields(doc.RootElement)) yield return field.Link;
        }
    }

    static IEnumerable<JsonElement> Select(JsonElement node, string[] steps, int depth)
    {
        if (depth == steps.Length)
        {
            if (node.ValueKind == JsonValueKind.String) yield return node;
        }
        else if (steps[depth] == "*")
        {
            if (node.ValueKind != JsonValueKind.Array) yield break;
            foreach (var child in node.EnumerateArray())
                foreach (var result in Select(child, steps, depth + 1)) yield return result;
        }
        else if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(steps[depth], out var child))
            foreach (var result in Select(child, steps, depth + 1)) yield return result;
    }

    internal IEnumerable<(JsonElement Element, Reference Link)> JsonFields(JsonElement root)
    {
        foreach (var (field, steps) in rules)
            foreach (var node in Select(root, steps, 0))
                if (Link(node.GetString()!, field) is { } link) yield return (node, link);
    }

    internal static void CheckBase(XDocument doc)
    {
        if (doc.Descendants().Any(x => x.Attribute(XNamespace.Xml + "base") != null))
            throw new InvalidDataException("This XML file uses a custom base folder. Check its links by hand.");
    }

    internal IEnumerable<(Reference Link, XObject Location)> XmlFields(XDocument doc)
    {
        CheckBase(doc);
        foreach (var (field, steps) in rules)
        {
            bool attribute = steps[^1].StartsWith('@');
            IEnumerable<XElement> nodes = doc.Elements(steps[0]);
            for (int i = 1; i < steps.Length - (attribute ? 1 : 0); i++) nodes = nodes.Elements(steps[i]);
            foreach (var node in nodes)
            {
                if (attribute)
                {
                    if (node.Attribute(steps[^1][1..]) is { IsNamespaceDeclaration: false } attr &&
                        Link(attr.Value, field) is { } link) yield return (link, attr);
                }
                else if (node.FirstNode is XText text and not XCData && text.NextNode == null &&
                    Link(text.Value, field) is { } link) yield return (link, text);
            }
        }
    }
}
