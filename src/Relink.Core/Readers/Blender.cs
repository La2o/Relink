using System.Text;

namespace Relink.Core;

// A conservative candidate search, not a decoder for Blender's versioned DNA.
public sealed class Blender : IProjectReader
{
    public string Format => "Blender";
    public string[] Extensions => [".blend"];

    public IEnumerable<Reference> Read(Stream input)
    {
        var header = new byte[7];
        input.ReadExactly(header);
        if (!header.AsSpan().SequenceEqual("BLENDER"u8)) throw new InvalidDataException("Invalid Blender header.");
        var buffer = new byte[65536];
        var candidate = new byte[4096];
        int used = -1, read;
        while ((read = input.Read(buffer)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                var b = buffer[i];
                if (b == 0)
                {
                    if (used >= 3 && (candidate[0] == '/' ||
                        char.IsAsciiLetter((char)candidate[0]) && candidate[1] == ':' && candidate[2] is 47 or 92))
                    {
                        var path = Encoding.UTF8.GetString(candidate, 0, used);
                        if (!path.Contains('\uFFFD') && Path.HasExtension(path))
                            yield return path.StartsWith("//")
                                ? new(path, "Embedded path", LinkStyle.Blender, true)
                                : Paths.Local(path, "Embedded path", true);
                    }
                    used = 0;
                }
                else if (used >= 0 && used < candidate.Length && b >= 32) candidate[used++] = b;
                else used = -1;
            }
        }
    }
}
