using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Relink.Desktop;

// Read release metadata only. Never run an installer or open a URL supplied by the feed.
public sealed class Updates(string dataFolder)
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    const string Feed = "https://api.github.com/repos/La2o/Relink/releases?per_page=30";
    readonly string setting = Path.Combine(dataFolder, "updates.enabled");
    public static readonly string Current = "v" + typeof(Updates).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public bool Enabled => File.Exists(setting);
    public bool Due => Enabled && File.GetLastWriteTimeUtc(setting) < DateTime.UtcNow.AddDays(-1);
    public void SetEnabled(bool enabled)
    {
        if (!enabled) { if (Enabled) File.Delete(setting); return; }
        Directory.CreateDirectory(dataFolder);
        using (File.Open(setting, FileMode.CreateNew, FileAccess.Write)) { }
    }

    static (Version Version, int Candidate)? Parse(string? tag)
    {
        if (tag == null || tag.Length > 40 || !tag.StartsWith('v')) return null;
        var parts = tag[1..].Split("-rc.");
        if (parts.Length > 2 || !Version.TryParse(parts[0], out var version) ||
            version.Build < 0 || version.Revision >= 0 || version.ToString() != parts[0]) return null;
        if (parts.Length == 1) return (version, int.MaxValue);
        if (!int.TryParse(parts[1], out var number) || number <= 0 || number == int.MaxValue ||
            number.ToString() != parts[1]) return null;
        return (version, number);
    }

    public static string Platform => OperatingSystem.IsMacOS()
        ? RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64"
        : OperatingSystem.IsLinux() ? "linux-x64" : "win-x64";

    public static string? FindNewer(string current, string json, string? platform = null)
    {
        string[] packages = (platform ?? Platform) switch
        {
            "osx-arm64" => ["Relink-macOS-arm64.dmg"],
            "osx-x64" => ["Relink-macOS-x64.dmg"],
            "linux-x64" => ["Relink-Linux-x64.AppImage", "Relink-Linux-x64.deb"],
            "win-x64" => ["Relink-Windows-x64-Setup.exe", "Relink-Windows-x64.zip"],
            _ => throw new PlatformNotSupportedException()
        };
        var latest = Parse(current) ?? throw new InvalidDataException("Unknown installed version.");
        bool stableOnly = latest.Candidate == int.MaxValue;
        using var doc = JsonDocument.Parse(json);
        string? result = null;
        bool valid = false;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object ||
                !release.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                !release.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String ||
                Parse(tag.GetString()) is not { } parsed ||
                !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
            var names = assets.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.Object &&
                a.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String && state.GetString() == "uploaded" &&
                a.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                .Select(a => a.GetProperty("name").GetString()).ToHashSet();
            if (!names.Contains("SHA256SUMS.txt") || !packages.All(names.Contains)) continue;
            valid = true;
            if (stableOnly && (parsed.Candidate != int.MaxValue ||
                !release.TryGetProperty("prerelease", out var preview) || preview.ValueKind != JsonValueKind.False))
                continue;
            if (parsed.CompareTo(latest) <= 0) continue;
            latest = parsed;
            result = tag.GetString();
        }
        if (!valid) throw new InvalidDataException("No complete releases were available.");
        return result;
    }

    public async Task<string?> Check(CancellationToken token = default)
    {
        if (Enabled) File.SetLastWriteTimeUtc(setting, DateTime.UtcNow);
        using var request = new HttpRequestMessage(HttpMethod.Get, Feed);
        request.Headers.UserAgent.ParseAdd("Relink-Desktop");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var result = FindNewer(Current, await response.Content.ReadAsStringAsync(token));
        return result;
    }
}
