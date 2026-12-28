using System.Text;

namespace Relink.Core;

// FL Studio saves a flat list of events. The number sets the size of each one,
// so a reader can step over plugin and pattern data without decoding it.
internal sealed class FlStudio() : ReviewProject("FL Studio", ".flp")
{
    const int ExtendedEvent = 172, SampleEvent = 196, VersionEvent = 199;

    public override IEnumerable<Reference> Read(Stream input)
    {
        var data = new ProjectBytes(input, little: true);
        data.End(22, input.Length);
        if (data.Tag() != "FLhd" || data.Size() != 6) throw new InvalidDataException("Expected an FL Studio project.");
        data.Skip(6, input.Length);
        if (data.Tag() != "FLdt") throw new InvalidDataException("Expected an FL Studio project.");
        long end = data.End(data.Size(), input.Length);
        bool? wide = null;
        bool unread = false;
        while (data.Position < end)
        {
            int id = Byte(data, end);
            if (id == ExtendedEvent)
            {
                // Recent versions add longer event numbers. The top digit gives the size.
                data.End(4, end);
                long size = (data.Size() >> 28) switch { 0xC => Length(data, end), 8 => 4, 4 => 2, _ => 1 };
                data.Skip(size, end);
                continue;
            }
            long length = id switch { < 64 => 1, < 128 => 2, < 192 => 4, _ => Length(data, end) };
            long next = data.End(length, end);
            if (id is SampleEvent or VersionEvent)
            {
                if (length > 1 << 16) throw new InvalidDataException("Oversized FL Studio text.");
                var bytes = data.Bytes((int)length);
                if (id == VersionEvent)
                    // Text changed to UTF-16 in 11.5. The version itself stays plain.
                    wide = Version.TryParse(Encoding.ASCII.GetString(bytes).TrimEnd('\0'), out var version)
                        ? version >= new Version(11, 5) : throw new InvalidDataException("Unknown FL Studio version.");
                else
                {
                    var path = (wide ?? throw new InvalidDataException("Unknown FL Studio version."))
                        ? Encoding.Unicode.GetString(bytes) : Encoding.ASCII.GetString(bytes);
                    path = path.TrimEnd('\0');
                    // Sounds that come with FL Studio stay in its own folder.
                    if (path.Length == 0 || path.StartsWith("%FLStudioFactoryData%", StringComparison.OrdinalIgnoreCase)) { }
                    else if (path[0] == '%' || path.Contains('\uFFFD') || !wide.Value && !Ascii.IsValid(bytes)) unread = true;
                    else if (Candidate(path, "Sample") is { } link) yield return link;
                }
            }
            data.Seek(next);
        }
        if (unread) throw new InvalidDataException("Some sample locations can only be checked in FL Studio.");
    }

    static int Byte(ProjectBytes data, long end)
    {
        data.End(1, end);
        return data.Bytes(1)[0];
    }

    static long Length(ProjectBytes data, long end)
    {
        long value = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            int part = Byte(data, end);
            value |= (long)(part & 127) << shift;
            if (part < 128) return value;
        }
        throw new InvalidDataException("Invalid FL Studio event.");
    }
}
