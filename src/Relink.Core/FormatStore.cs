using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;

namespace Relink.Core;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FormatPack(int Version, string Id, string Name, string[] Extensions, string Syntax, string[] Paths)
{
    internal void Validate()
    {
        static bool Identifier(string text) => text.Length is > 0 and <= 40 && char.IsAsciiLetterLower(text[0])
            && text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
        static bool Unique(string[]? list, int limit) => list is { Length: > 0 } && list.Length <= limit
            && list.All(x => !string.IsNullOrWhiteSpace(x)) && list.Distinct().Count() == list.Length;
        if (Version != 1 || Id == null || !Identifier(Id) || Syntax is not ("json" or "xml"))
            throw new InvalidDataException("Use version 1, a lowercase format ID and either json or xml.");
        if (Name == null || Name.Length is < 1 or > 60 || Name.Trim() != Name ||
            !Name.All(c => char.IsLetterOrDigit(c) || " .-_()+".Contains(c)))
            throw new InvalidDataException("Choose a short, plain format name.");
        if (!Unique(Extensions, 8) || Extensions.Any(x => !x.StartsWith('.') || !Identifier(x[1..]) || x == ".relink"))
            throw new InvalidDataException("List up to eight different lowercase extensions, including the leading dot.");
        if (!Unique(Paths, 32)) throw new InvalidDataException("List 1 to 32 different fields to check.");
        foreach (var path in Paths)
        {
            var parts = path.Split('/');
            if (path.Length > 160 || parts.Length > 12 || parts.Any(p => p.Length == 0))
                throw new InvalidDataException("Use short field names separated by a single slash.");
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (Syntax == "json" && part == "*") continue;
                if (Syntax == "xml" && i > 0 && i == parts.Length - 1 && part.StartsWith('@')) part = part[1..];
                try { XmlConvert.VerifyNCName(part); }
                catch (Exception e) when (e is XmlException or ArgumentException)
                { throw new InvalidDataException("Invalid field name. Check your format pack."); }
            }
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InstalledFormat(FormatPack Pack, bool Repair);

[JsonSerializable(typeof(FormatPack))]
[JsonSerializable(typeof(InstalledFormat[]))]
internal partial class PackJson : JsonSerializerContext;

// Only explicit installs enter this per-user registry. A project folder is never a source of rules.
public sealed class FormatStore(string directory)
{
    public static FormatStore Current { get; set; } = new(Paths.DataFolder);
    readonly string file = Path.Combine(Paths.Full(directory), "formats-v1.json");
    internal static readonly PackJson Json = new(new JsonSerializerOptions {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true, MaxDepth = 8, WriteIndented = true });

    static byte[] Read(string path, int limit)
    {
        MigrationFiles.CheckPath(path);
        using var input = File.OpenRead(path);
        if (input.Length > limit) throw new InvalidDataException("This format file is too large.");
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    public static void Export(FormatPack pack, string path)
    {
        pack.Validate();
        if (!path.EndsWith(".relink", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use a new file ending in .relink.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(pack, Json.FormatPack);
        if (bytes.Length > 32768) throw new InvalidDataException("Choose fewer fields to fit in a format pack.");
        var target = Paths.Full(path);
        MigrationFiles.RequireVacant(target);
        MigrationFiles.WriteNew(target, bytes);
    }

    public static FormatPack Open(string path)
    {
        if (!path.EndsWith(".relink", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a .relink format pack.");
        var bytes = Read(Paths.Full(path), 32768);
        int bom = bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble) ? 3 : 0;
        var pack = JsonSerializer.Deserialize(bytes.AsSpan(bom), Json.FormatPack)
            ?? throw new InvalidDataException("Empty format pack.");
        pack.Validate();
        return pack;
    }

    public static Reference[] Preview(FormatPack pack, string project)
    {
        pack.Validate();
        if (!pack.Extensions.Contains(Path.GetExtension(project), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a project that matches this format.");
        MigrationFiles.CheckPath(Paths.Full(project));
        var reader = new FormatReader(new(pack, false));
        using var file = File.OpenRead(project);
        using var input = Scanner.Open(file, reader, default);
        return reader.Read(input).Distinct().ToArray();
    }

    static InstalledFormat[] Validate(InstalledFormat[]? packs)
    {
        if (packs == null || packs.Length > 64) throw new InvalidDataException("Keep up to 64 installed formats.");
        var extensions = Scanner.Builtins.SelectMany(r => r.Extensions).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = Scanner.Builtins.Select(r => r.Format).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ids = [];
        foreach (var item in packs)
        {
            if (item?.Pack is not { } pack) throw new InvalidDataException("Missing format details.");
            pack.Validate();
            if (!ids.Add(pack.Id) || !names.Add(pack.Name)) throw new InvalidDataException("That format already exists.");
            foreach (var ext in pack.Extensions)
                if (!extensions.Add(ext)) throw new InvalidDataException($"Relink already checks {ext} files.");
        }
        return packs;
    }

    public InstalledFormat[] List()
    {
        try { return Validate(JsonSerializer.Deserialize(Read(file, 4 * 1024 * 1024), Json.InstalledFormatArray)); }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        { throw new InvalidDataException($"Check your saved formats in {file}. {e.Message}", e); }
    }

    public InstalledFormat[] Install(FormatPack pack) => Change(all => [.. all, new(pack, false)]);
    public InstalledFormat[] SetRepair(FormatPack pack, bool enabled) => Edit(pack, enabled);
    public InstalledFormat[] Remove(FormatPack pack) => Edit(pack, null);

    InstalledFormat[] Edit(FormatPack expected, bool? repair) => Change(all =>
    {
        var index = Array.FindIndex(all, x => x.Pack.Id == expected.Id);
        if (index < 0 || JsonSerializer.Serialize(all[index].Pack, Json.FormatPack) != JsonSerializer.Serialize(expected, Json.FormatPack))
            throw new IOException("This format changed. Check it again.");
        if (repair == null) return all.Where((_, i) => i != index).ToArray();
        all[index] = new(expected, repair.Value);
        return all;
    });

    InstalledFormat[] Change(Func<InstalledFormat[], InstalledFormat[]> change)
    {
        var folder = Path.GetDirectoryName(file)!;
        Directory.CreateDirectory(folder);
        MigrationFiles.CheckPath(folder);
        using var guard = File.Open(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var packs = Validate(change(List()));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(packs, Json.InstalledFormatArray);
        if (bytes.Length > 4 * 1024 * 1024) throw new InvalidDataException("Remove a format to make space.");
        var temp = file + "." + Guid.NewGuid().ToString("N");
        MigrationFiles.WriteNew(temp, bytes);
        try { File.Move(temp, file, overwrite: true); }
        finally { File.Delete(temp); }
        return packs;
    }
}
