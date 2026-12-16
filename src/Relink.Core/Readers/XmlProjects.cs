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
        string? relative = null, type = null;
        while (block.Read())
        {
            if (block.NodeType != XmlNodeType.Element || block.GetAttribute("Value") is not { Length: > 0 } value)
                continue;
            switch (block.LocalName)
            {
                case "Path": yield return Paths.Local(value, "FileRef/Path"); break;
                case "RelativePath": relative = value; break;
                case "RelativePathType": type = value; break;
            }
        }
        // Library and pack paths are not relative to the set.
        if (relative != null && type is "3" or null)
            yield return Paths.Local(relative, "FileRef/RelativePath", type == null);
    }
}
