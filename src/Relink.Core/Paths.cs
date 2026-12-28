using System.Text.RegularExpressions;

namespace Relink.Core;

public static class Paths
{
    public static string DataFolder
    {
        get
        {
            // A new Linux profile may have no .local/share yet. Never resolve
            // history or settings relative to the current project directory.
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (OperatingSystem.IsMacOS())
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
            if (!Path.IsPathFullyQualified(root)) throw new IOException("Your local app data folder is unavailable.");
            return Path.Combine(root, "Relink");
        }
    }

    public static StringComparer Comparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool Inside(string path, string parent)
    {
        if (Comparer.Equals(path, parent)) return true;
        var prefix = Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// Recognizes a full path from another system, such as D:\Music on a Mac or /Users/ana/Music on Windows.
    /// It cannot exist here. Never look it up on disk, where Windows would read /Users as a folder on this drive.
    /// </summary>
    public static string? Foreign(string path)
    {
        bool drive = path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\';
        bool other = OperatingSystem.IsWindows() ? path.StartsWith('/') && !path.StartsWith("//") : drive;
        if (!other || path.Any(char.IsControl)) return null;
        var parts = new List<string>();
        foreach (var part in (drive ? path[3..].Replace('\\', '/') : path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (part != ".") parts.Add(part);
        }
        return (drive ? path[..2] : "") + "/" + string.Join('/', parts);
    }

    /// <summary>Finds a path from another system below a local folder. Systems differ in how they compare case and accents.</summary>
    internal static string Below(string folder, string relative)
    {
        static string Plain(string name)
        {
            try { return name.Normalize(); }
            catch (ArgumentException) { return name; }
        }
        foreach (var part in relative.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(folder, part);
            try
            {
                if (!Path.Exists(next) && Directory.Exists(folder))
                {
                    var name = Plain(part);
                    var close = Directory.EnumerateFileSystemEntries(folder).Where(entry =>
                        name.Equals(Plain(Path.GetFileName(entry)), StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                    if (close.Length == 1) next = close[0];
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            folder = next;
        }
        return folder;
    }

    public static Reference Local(string value, string field, bool uncertain = false)
    {
        var style = value.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? LinkStyle.FileUri
            : Path.IsPathFullyQualified(value) || Foreign(value) != null ? LinkStyle.Absolute : LinkStyle.Relative;
        return new(value, field, style, uncertain);
    }

    static string WebPath(string raw) => raw.Split(['?', '#'], 2)[0];

    static string? Base(string project, Reference link) => link.BaseDirectory is { } folder
        ? Resolve(project, Local(folder, "Base folder")) : Path.GetDirectoryName(project);

    public static string? Resolve(string project, Reference link)
    {
        if (DocumentPaths.Handles(link)) return DocumentPaths.Resolve(project, link);
        var path = link.Value;
        if (link.Style == LinkStyle.Web)
        {
            path = Uri.UnescapeDataString(WebPath(path));
            // The website root and routing rules cannot be inferred from a scan root.
            if (path.StartsWith('/') || path.StartsWith('\\')) return null;
        }
        if (link.Style == LinkStyle.Blender) path = path[2..];
        if (link.Style == LinkStyle.FileUri)
        {
            if (!Uri.TryCreate(path, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc || uri.Host.Length > 0)
                return null;
            path = uri.LocalPath;
        }
        if (link.Style != LinkStyle.Blender && Foreign(path) is { } other) return other;
        path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(new string(Path.DirectorySeparatorChar, 2))
            || path.Any(char.IsControl)) return null;
        if (Path.IsPathFullyQualified(path)) return Full(path);
        if (Path.IsPathRooted(path) || Regex.IsMatch(path, @"^[a-zA-Z][a-zA-Z0-9+.-]*:")) return null;
        if (Base(project, link) is not { } root) return null;
        return Foreign(root) != null ? Foreign(root + "/" + path) : Full(Path.GetFullPath(path, root));
    }

    internal static string? Suggest(string project, string asset, Reference link)
    {
        if (DocumentPaths.Handles(link)) return DocumentPaths.Suggest(project, asset, link);
        if (link.Style == LinkStyle.FileUri) return new Uri(asset).AbsoluteUri + link.Value[WebPath(link.Value).Length..];
        if (Base(project, link) is not { } root || Foreign(root) != null) return null;
        var path = link.Style == LinkStyle.Absolute ? asset : Path.GetRelativePath(root, asset);
        if (link.FormatKey != null)
        {
            if (Path.IsPathRooted(path) || path.Contains(':') || path.Length > 4096 || path.Trim() != path) return null;
            if (path.StartsWith('#')) path = "./" + path;
            return link.Value.Contains('\\') ? path : path.Replace('\\', '/');
        }
        if (link.Style == LinkStyle.Relative && Path.IsPathRooted(path) &&
            (link.BaseDirectory != null || link.Field == "relativePath")) return null;
        if (link.Field == Sfz.Sample && (!Sfz.SafePath(path) ||
            link.BaseDirectory != null && !Inside(asset, root))) return null;
        if (link.Field == "OBJ mtllib" || link.Field.StartsWith("MTL ", StringComparison.Ordinal))
        {
            if (!Wavefront.SafePath(path) ||
                link.Field == "OBJ mtllib" && (!path.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase)
                || path.Contains(".mtl ", StringComparison.OrdinalIgnoreCase))) return null;
            return link.Value.Contains('\\') ? path : path.Replace('\\', '/');
        }
        if (Dxf.Handles(link) && !Dxf.SafePath(path)) return null;
        if (link.Style == LinkStyle.Web)
        {
            if (Path.IsPathRooted(path)) return null;
            var encoded = string.Join('/', path.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString));
            return encoded + link.Value[WebPath(link.Value).Length..];
        }
        if (link.Style == LinkStyle.Blender && !Path.IsPathRooted(path))
            return "//" + path.Replace('\\', '/');
        return link.Value.Contains('/') ? path.Replace('\\', '/') : path;
    }
}
