using System.Buffers.Binary;
using System.Text;

namespace Relink.Core;

internal sealed class Photoshop() : ReviewProject("Photoshop", ".psd", ".psb")
{
    // PSB uses eight-byte lengths for selected additional layer information.
    static bool Wide(string tag) => tag is "LMsk" or "Lr16" or "Lr32" or "Layr" or "Mtrn" or "Mt16" or "Mt32"
        or "Alph" or "FMsk" or "lnk2" or "lnk3" or "lnkE" or "FXid" or "FEid" or "FELS" or "PxSD"
        or "pths" or "extd" or "extn" or "cinf";

    public override IEnumerable<Reference> Read(Stream input)
    {
        var data = new ProjectBytes(input);
        if (data.Tag() != "8BPS") throw new InvalidDataException("Expected a Photoshop document.");
        int version = BinaryPrimitives.ReadUInt16BigEndian(data.Bytes(2));
        if (version is not (1 or 2)) throw new InvalidDataException("Unknown Photoshop version.");
        bool large = version == 2;
        data.Skip(20, input.Length);
        data.Skip(data.Size(), input.Length); // color mode
        data.Skip(data.Size(), input.Length); // image resources
        long end = data.End(data.Size(large), input.Length);
        if (data.Position == end) yield break;
        data.Skip(data.Size(large), end); // layers and their image data
        if (data.Position == end) yield break;
        data.Skip(data.Size(), end); // global mask
        while (data.Position + 8 <= end)
        {
            var signature = data.Tag();
            if (signature is not ("8BIM" or "8B64")) throw new InvalidDataException("Unknown Photoshop layer block.");
            var tag = data.Tag();
            long size = data.Size(large && Wide(tag)), stop = data.End(size, end);
            if (tag == "lnkE")
            {
                while (data.Position + 8 <= stop)
                {
                    var length = data.Size(true);
                    var next = data.End(length, stop);
                    data.End(8, next);
                    if (data.Tag() == "liFE")
                        foreach (var link in External(data, next)) yield return link;
                    data.Seek(next);
                    if (next < stop) data.Skip((-length) & 3, stop);
                }
            }
            data.Seek(stop);
            if (stop < end) data.Skip((-size) & 3, end);
        }
    }

    static IEnumerable<Reference> External(ProjectBytes data, long end)
    {
        if (data.Size() is < 1 or > 8) throw new InvalidDataException("Unknown linked Smart Object version.");
        data.Skip(data.Bytes(1)[0], end); // unique ID
        data.Skip(data.Size() * 2, end); // display name
        data.Skip(16, end); // file type, creator, cached data length
        if (data.Bytes(1)[0] != 0) Descriptor(data, end, null, 0);
        var paths = new Dictionary<string, string>();
        Descriptor(data, end, paths, 0);
        // originalPath can be an earlier location. Ignore it and the preview.
        foreach (var key in new[] { "fullPath", "relPath" })
            if (Candidate(paths.GetValueOrDefault(key), "Linked Smart Object") is { } link) yield return link;
    }

    static void Descriptor(ProjectBytes data, long end, Dictionary<string, string>? fields, int depth)
    {
        if (depth > 16 || depth == 0 && data.Size() != 16)
            throw new InvalidDataException("Unsupported Photoshop link descriptor.");
        string Key()
        {
            long length = data.Size();
            if (length == 0) length = 4;
            if (length > 1024) throw new InvalidDataException("Invalid Photoshop descriptor key.");
            data.End(length, end);
            return Encoding.ASCII.GetString(data.Bytes((int)length));
        }

        data.Skip(data.Size() * 2, end);
        Key();
        long count = data.Size();
        if (count > 4096) throw new InvalidDataException("Too many Photoshop descriptor fields.");
        for (int i = 0; i < count; i++)
        {
            var name = Key();
            var type = data.Tag();
            switch (type)
            {
                case "TEXT":
                    var bytes = data.Size() * 2;
                    if (fields != null && name is "fullPath" or "relPath")
                    {
                        if (bytes > 131072) throw new InvalidDataException("Oversized Photoshop path.");
                        data.End(bytes, end);
                        fields[name] = Encoding.BigEndianUnicode.GetString(data.Bytes((int)bytes)).TrimEnd('\0');
                    }
                    else data.Skip(bytes, end);
                    break;
                case "long": data.Skip(4, end); break;
                case "bool": data.Skip(1, end); break;
                case "doub" or "comp": data.Skip(8, end); break;
                case "UntF": data.Skip(12, end); break;
                case "enum": Key(); Key(); break;
                case "alis" or "tdta" or "Pth ": data.Skip(data.Size(), end); break;
                case "Objc" or "GlbO": Descriptor(data, end, null, depth + 1); break;
                default: throw new InvalidDataException("Check this Smart Object in Photoshop.");
            }
        }
        data.End(0, end);
    }
}
