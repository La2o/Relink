using System.Xml;

namespace Relink.Core;

public abstract class XmlProject : IProjectReader
{
    public abstract string Format { get; }
    public abstract string[] Extensions { get; }

    public IEnumerable<Reference> Read(Stream input)
    {
        using var xml = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, IgnoreWhitespace = true
        });
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != Container) continue;
            using var block = xml.ReadSubtree();
            foreach (var link in ReadBlock(block)) yield return link;
        }
    }

    protected abstract string Container { get; }
    protected abstract IEnumerable<Reference> ReadBlock(XmlReader block);
}

public sealed class Premiere : XmlProject
{
    public override string Format => "Premiere Pro";
    public override string[] Extensions => [".prproj"];
    protected override string Container => "Media";

    protected override IEnumerable<Reference> ReadBlock(XmlReader block)
    {
        while (block.Read())
        {
            if (block.NodeType != XmlNodeType.Element ||
                block.LocalName is not ("FilePath" or "ActualMediaFilePath" or "RelativePath")) continue;
            string field = block.LocalName;
            var value = block.ReadString();
            if (!string.IsNullOrWhiteSpace(value)) yield return Paths.Local(value, field);
        }
    }
}

public sealed class Ableton : XmlProject
{
    public override string Format => "Ableton Live";
    public override string[] Extensions => [".als"];
    protected override string Container => "FileRef";

    protected override IEnumerable<Reference> ReadBlock(XmlReader block)
    {
        string? relative = null, type = null, name = null;
        List<string> segments = [];
        bool hasRelative = false;
        while (block.Read())
        {
            if (block.NodeType != XmlNodeType.Element) continue;
            if (block.Depth != 1) continue;
            if (block.LocalName == "RelativePath" && !block.IsEmptyElement)
            {
                using var parts = block.ReadSubtree();
                while (parts.Read())
                    if (parts.NodeType == XmlNodeType.Element && parts.Depth == 1 &&
                        parts.LocalName == "RelativePathElement" && parts.GetAttribute("Dir") is { Length: > 0 } dir)
                        segments.Add(dir);
                continue;
            }
            if (block.GetAttribute("Value") is not { Length: > 0 } value) continue;
            switch (block.LocalName)
            {
                case "HasRelativePath": hasRelative = value == "true"; break;
                case "Name": name = value; break;
                case "Path": yield return Paths.Local(value, "FileRef/Path"); break;
                case "RelativePath": relative = value; break;
                case "RelativePathType": type = value; break;
            }
        }
        // Library and pack paths are not relative to the set.
        if (relative != null && type is "3" or null)
            yield return Paths.Local(relative, "FileRef/RelativePath", type == null);
        // Older Live sets also store an opaque absolute path. Never rewrite only half of that pair.
        else if (type == "3" && hasRelative && name != null && segments.Append(name).All(part =>
            part is not ("." or "..") && part.IndexOfAny(['/', '\\', ':']) < 0))
            yield return Paths.Local(string.Join("/", segments.Append(name)), "Legacy sample", uncertain: true);
    }
}
