using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Relink.Core;

// All lengths are relative to the current record. Refuse out-of-bounds
// offsets before seeking, including in 64-bit Photoshop documents.
internal sealed class ProjectBytes(Stream input, bool little = false)
{
    public long Position => input.Position;
    public long End(long length, long boundary) => length >= 0 && length <= boundary - Position
        ? Position + length : throw new InvalidDataException("Incomplete project record.");
    public void Seek(long position) => input.Position = position;
    public void Skip(long length, long boundary) => Seek(End(length, boundary));
    public byte[] Bytes(int count)
    {
        var data = new byte[count];
        input.ReadExactly(data);
        return data;
    }
    public string Tag() => Encoding.ASCII.GetString(Bytes(4));
    public long Size(bool wide = false)
    {
        if (wide) return BinaryPrimitives.ReadInt64BigEndian(Bytes(8));
        var data = Bytes(4);
        return little ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
    }
}

internal sealed class AfterEffects() : ReviewProject("After Effects", ".aep", ".aepx")
{
    public override IEnumerable<Reference> Read(Stream input)
    {
        var header = new ProjectBytes(input).Tag();
        if (header is not ("RIFX" or "RIFF"))
        {
            input.Position = 0;
            using var xml = Xml(input, 64 << 20);
            xml.MoveToContent();
            if (xml.LocalName != "AfterEffectsProject") throw new InvalidDataException("Expected an After Effects project.");
            int pin = -1, alias = -1;
            while (xml.Read())
            {
                if (xml.Depth <= pin) pin = -1;
                if (xml.Depth <= alias) alias = -1;
                if (xml.NodeType != XmlNodeType.Element) continue;
                if (xml.LocalName == "Pin") pin = xml.Depth;
                if (pin >= 0 && xml.Depth == pin + 1 && xml.LocalName == "Als2") alias = xml.Depth;
                if (alias >= 0 && xml.Depth == alias + 1 && xml.LocalName == "fileReference" &&
                    xml.GetAttribute("target_is_folder") is not ("true" or "1") &&
                    Candidate(xml.GetAttribute("fullpath"), "Footage") is { } link) yield return link;
            }
            yield break;
        }

        var data = new ProjectBytes(input, header == "RIFF");
        long end = data.End(data.Size(), input.Length);
        if (data.Tag() != "Egg!" || end < data.Position) throw new InvalidDataException("Invalid After Effects header.");
        foreach (var link in Walk(data, end, "", "", 0)) yield return link;
    }

    static IEnumerable<Reference> Walk(ProjectBytes data, long end, string parent, string list, int depth)
    {
        if (depth > 64) throw new InvalidDataException("Too many levels in this After Effects project.");
        while (data.Position < end)
        {
            data.End(8, end);
            var type = data.Tag();
            long size = data.Size(), stop = data.End(size, end);
            if (type == "LIST")
            {
                data.End(4, stop);
                foreach (var link in Walk(data, stop, list, data.Tag(), depth + 1)) yield return link;
            }
            // Output destinations also contain aliases. Only import footage
            // inside a Pin list is a possible dependency.
            else if (type == "alas" && parent == "Pin " && list == "Als2" && size != 0)
            {
                if (size > 1 << 20) throw new InvalidDataException("Oversized After Effects footage record.");
                using var json = JsonDocument.Parse(data.Bytes((int)size));
                var obj = json.RootElement;
                if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Unknown footage record.");
                if ((!obj.TryGetProperty("target_is_folder", out var folder) || folder.ValueKind != JsonValueKind.True)
                    && obj.TryGetProperty("fullpath", out var path) && path.ValueKind == JsonValueKind.String &&
                    Candidate(path.GetString(), "Footage") is { } link) yield return link;
            }
            data.Seek(stop);
            data.Skip(size & 1, end);
        }
    }
}
