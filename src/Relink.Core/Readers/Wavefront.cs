using System.Globalization;

namespace Relink.Core;

internal sealed class Wavefront(bool materials) : LocalMedia
{
    public override string Format => materials ? "Wavefront MTL" : "Wavefront OBJ";
    public override string[] Extensions => materials ? [".mtl"] : [".obj"];

    // Windows build trees also contain unrelated binary .obj object files.
    internal bool IsObjectCode(FileStream file)
    {
        if (materials) return false;
        Span<byte> header = stackalloc byte[64];
        int n = file.Read(header);
        file.Position = 0;
        return header[..n].Contains((byte)0) && !header[..n].StartsWith(new byte[] { 0xff, 0xfe })
            && !header[..n].StartsWith(new byte[] { 0xfe, 0xff });
    }

    static readonly HashSet<string> Maps = new(StringComparer.OrdinalIgnoreCase)
    {
        "map_Ka", "map_Kd", "map_Ks", "map_Ke", "map_Ns", "map_d", "map_bump", "bump",
        "disp", "decal", "refl", "norm", "map_Pr", "map_Pm", "map_Ps", "map_Kn", "map_normal"
    };

    static int SkipSpace(string line, int pos)
    {
        while (pos < line.Length && line[pos] is ' ' or '\t') pos++;
        return pos;
    }

    static string Word(string line, ref int pos)
    {
        int start = pos;
        while (pos < line.Length && line[pos] is not (' ' or '\t')) pos++;
        string word = line[start..pos];
        pos = SkipSpace(line, pos);
        return word;
    }

    static int TextureStart(string line, int pos)
    {
        while (pos < line.Length && line[pos] == '-')
        {
            var key = Word(line, ref pos).ToLowerInvariant();
            if (key is "-s" or "-o" or "-t")
            {
                int numbers = 0;
                for (; numbers < 3; numbers++)
                {
                    int after = pos;
                    if (!double.TryParse(Word(line, ref after), NumberStyles.Float, CultureInfo.InvariantCulture, out _)) break;
                    pos = after;
                }
                if (numbers == 0) throw new InvalidDataException("Invalid MTL texture coordinates.");
                continue;
            }
            int count = key switch
            {
                "-mm" => 2,
                "-bm" or "-blendu" or "-blendv" or "-cc" or "-clamp" or "-imfchan" or "-texres"
                    or "-type" or "-boost" or "-colorspace" => 1,
                _ => throw new InvalidDataException("Check the unsupported MTL option " + key + " by hand.")
            };
            for (int i = 0; i < count; i++) Word(line, ref pos);
        }
        return pos;
    }

    internal static bool SafePath(string value) => value.Length > 0 && value.Trim() == value &&
        !value.StartsWith('-') && value.IndexOfAny(['#', '"', '\t', '\r', '\n']) < 0 &&
        !value.Contains("\\ ") && !value.EndsWith('\\');

    internal override IEnumerable<Location> Locate(string text)
    {
        foreach (var (raw, start) in Lines(text))
        {
            if (raw[0] is not ('m' or 'M' or 'b' or 'B' or 'd' or 'D' or 'r' or 'R' or 'n' or 'N')) continue;
            int pos = 0;
            string key = Word(raw, ref pos);
            if (materials ? !Maps.Contains(key) : !key.Equals("mtllib", StringComparison.OrdinalIgnoreCase)) continue;
            int comment = raw.IndexOf('#', pos);
            if (comment > pos && !char.IsWhiteSpace(raw[comment - 1]))
                throw new InvalidDataException("Check the # in the Wavefront file name by hand.");
            var line = comment < 0 ? raw : raw[..comment].TrimEnd();
            if (materials) pos = TextureStart(line, pos);
            if (pos >= line.Length) throw new InvalidDataException("Missing Wavefront file name.");
            while (pos < line.Length)
            {
                int end = line.Length;
                bool quoted = line[pos] == '"';
                if (quoted)
                {
                    end = line.IndexOf('"', ++pos);
                    if (end < 0 || end + 1 < line.Length && !char.IsWhiteSpace(line[end + 1]))
                        throw new InvalidDataException("Check the quoted Wavefront file name.");
                }
                else if (!materials)
                {
                    // Split multiple libraries only at complete .mtl suffixes.
                    for (int at = pos; (at = line.IndexOf(".mtl", at, StringComparison.OrdinalIgnoreCase)) >= 0; at += 4)
                        if (at + 4 == line.Length || char.IsWhiteSpace(line[at + 4])) { end = at + 4; break; }
                }
                var value = line[pos..end];
                if (!SafePath(value) || !materials && !value.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Check the Wavefront file name by hand.");
                var field = materials ? "MTL " + key : "OBJ mtllib";
                yield return new(Paths.Local(value, field), start + pos, end - pos);
                pos = SkipSpace(line, end + (quoted ? 1 : 0));
                if (materials && pos < line.Length) throw new InvalidDataException("Unexpected text following an MTL texture.");
            }
        }
    }
}
