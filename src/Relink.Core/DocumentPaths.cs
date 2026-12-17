namespace Relink.Core;

// Resolve project-relative names after reading the index. The same bytes can
// occur in two vaults, and a project marker can appear or disappear between scans.
internal static class DocumentPaths
{
    public static bool NeedsRoot(Reference link) => link.Style is LinkStyle.WikiVault or LinkStyle.Godot;
    public static bool Handles(Reference link) => NeedsRoot(link) || link.Style is LinkStyle.WikiRelative or LinkStyle.Latex;
    public static string Warning(Reference link) => link.Style == LinkStyle.Godot
        ? "Check this resource in Godot. Relink needs a path inside a folder with project.godot."
        : "Check short links in Obsidian. Use a folder path inside a vault or start with ./ or ../.";

    // A moved root marker does not exist at the destination during preview.
    // Never rebase its children onto a different, enclosing project.
    public static Outcome? RootMove(Finding f, string project, string asset, Func<string, string> move)
    {
        if (!NeedsRoot(f.Link) || Root(f.Project, f.Link) is not { } root) return null;
        var after = move(root);
        var marker = Path.Combine(root, f.Link.Style == LinkStyle.Godot ? "project.godot" : ".obsidian");
        if (!Paths.Comparer.Equals(move(marker), Path.Combine(after, Path.GetFileName(marker)))) return Outcome.Review;
        if (Paths.Comparer.Equals(root, after))
            return Paths.Comparer.Equals(root, Root(project, f.Link)) ? null : Outcome.Review;
        return Paths.Comparer.Equals(project, Path.Combine(after, Path.GetRelativePath(root, f.Project)))
            && Paths.Comparer.Equals(asset, Path.Combine(after, Path.GetRelativePath(root, f.Asset)))
            ? Outcome.Preserved : Outcome.Review;
    }

    internal static string? Root(string project, Reference link)
    {
        var parent = Path.GetDirectoryName(project);
        if (!NeedsRoot(link)) return parent;
        for (var dir = parent; dir != null; dir = Path.GetDirectoryName(dir))
        {
            if (link.Style == LinkStyle.Godot ? File.Exists(Path.Combine(dir, "project.godot"))
                : Directory.Exists(Path.Combine(dir, ".obsidian"))) return dir;
        }
        return null;
    }

    static string Suffix(Reference link) => Path.HasExtension(link.Value) ? "" : link.Style switch
    {
        LinkStyle.WikiVault or LinkStyle.WikiRelative => ".md",
        LinkStyle.Latex when link.Field is "input" or "include" => ".tex",
        LinkStyle.Latex when link.Field is "bibliography" or "addbibresource" => ".bib",
        _ => ""
    };

    internal static bool Valid(string path, Reference link)
    {
        if (string.IsNullOrWhiteSpace(path) || path != path.Trim() || path.Any(char.IsControl) ||
            path.IndexOfAny([':', '\\']) >= 0 || Path.IsPathRooted(path)) return false;
        return link.Style switch
        {
            LinkStyle.WikiVault or LinkStyle.WikiRelative => path.IndexOfAny(['[', ']', '|', '#', '^']) < 0,
            LinkStyle.Godot => !path.Contains('"') && !path.StartsWith(".godot/", StringComparison.Ordinal),
            LinkStyle.Latex => path.IndexOfAny(['{', '}', '%', '#', '$', '&', '^', '~', ',', '"']) < 0,
            _ => false
        };
    }

    public static string? Resolve(string project, Reference link)
    {
        var value = link.Value;
        if (link.Style == LinkStyle.Godot)
        {
            if (!value.StartsWith("res://", StringComparison.Ordinal)) return null;
            value = value[6..];
        }
        // A bare name can refer to any matching note in a vault.
        if (link.Style == LinkStyle.WikiVault && !value.Contains('/')) return null;
        if (!Valid(value, link) || Root(project, link) is not { } root) return null;
        var asset = Paths.Full(Path.GetFullPath(value + Suffix(link), root));
        if (NeedsRoot(link) && !Paths.Inside(asset, root)) return null;
        if (link.Style == LinkStyle.WikiRelative && Root(project, link with { Style = LinkStyle.WikiVault }) is { } vault
            && !Paths.Inside(asset, vault)) return null;
        return asset;
    }

    public static string? Suggest(string project, string asset, Reference link)
    {
        if (Root(project, link) is not { } root || NeedsRoot(link) && !Paths.Inside(asset, root)) return null;
        var value = Path.GetRelativePath(root, asset).Replace(Path.DirectorySeparatorChar, '/');
        if (!Valid(value, link)) return null;
        var suffix = Suffix(link);
        if (suffix.Length > 0 && value.EndsWith(suffix, StringComparison.Ordinal) && !Path.HasExtension(value[..^suffix.Length]))
            value = value[..^suffix.Length];
        if (link.Style == LinkStyle.Godot) value = "res://" + value;
        if (link.Style == LinkStyle.WikiRelative && !value.StartsWith("../", StringComparison.Ordinal))
            value = "./" + value;
        return Paths.Comparer.Equals(Resolve(project, link with { Value = value }), asset) ? value : null;
    }
}
