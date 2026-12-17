using System.Text.RegularExpressions;

namespace Relink.Core;

internal sealed class Godot : TextProject
{
    public override string Format => "Godot";
    public override string[] Extensions => [".tscn", ".tres"];
    static readonly Regex Attribute = new("""\G\s+(?<name>\w+)\s*=\s*(?:"(?<value>[^"\\]*)"|\d+)""",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal override IEnumerable<Location> Locate(string text)
    {
        foreach (var (line, start) in Lines(text))
        {
            if (line.StartsWith(';') || line.StartsWith("[gd_scene ") || line.StartsWith("[gd_resource ")) continue;
            // Resource declarations precede all node and subresource data.
            // Do not parse text inside scripts or serialized properties.
            const string section = "[ext_resource";
            if (!line.StartsWith(section, StringComparison.Ordinal)) yield break;
            int at = section.Length;
            Group? path = null;
            bool uid = false;
            while (Attribute.Match(line, at) is { Success: true } match)
            {
                at += match.Length;
                if (match.Groups["name"].Value == "uid") uid = true;
                if (match.Groups["name"].Value != "path") continue;
                if (path != null) throw new InvalidDataException("Duplicate Godot resource path.");
                path = match.Groups["value"];
            }
            if (path is not { Success: true } || !line.AsSpan(at).TrimStart().StartsWith("]"))
                throw new InvalidDataException("Check this external resource in Godot.");
            if (!path.Value.StartsWith("res://", StringComparison.Ordinal)) continue;
            // Godot may choose the resource ID over the stored fallback path.
            yield return new(new(path.Value, uid ? "Godot UID" : "Godot resource", LinkStyle.Godot, uid),
                start + path.Index, path.Length);
        }
    }
}
