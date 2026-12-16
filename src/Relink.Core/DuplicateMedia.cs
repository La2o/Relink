using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

public record MediaCopy(string Path, string[] Projects);
public record DuplicateMedia(long BytesPerFile, MediaCopy[] Copies)
{
    public long ExtraBytes => checked(BytesPerFile * (Copies.Length - 1));

    // Restrict sharing to ordinary media. Identical projects, scripts and sidecars
    // can have different meanings depending on their folder.
    internal static string? Kind(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".wav" or ".aif" or ".aiff" or ".mp3" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".opus"
            or ".mp4" or ".mov" or ".mkv" or ".avi" or ".m4v" or ".webm" or ".mxf"
            or ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".tif" or ".tiff" or ".exr" => ext,
            _ => null
        };
    }

    internal static DuplicateMedia[] Find(ProjectHealth health)
    {
        var uses = health.Links.ToLookup(l => l.Original.Asset, Paths.Comparer);
        return health.Duplicates.Where(d => d.BytesPerFile > 0)
            .SelectMany(d => d.Files.GroupBy(Kind).Where(g => g.Key != null && g.Count() > 1)
                .Select(g => new DuplicateMedia(d.BytesPerFile, g.Select(path => new MediaCopy(path,
                    uses[path].Select(l => l.Original.Project).Distinct(Paths.Comparer).ToArray())).ToArray())))
            .OrderByDescending(g => g.ExtraBytes).ToArray();
    }
}

public sealed class SharedMediaPlan
{
    [JsonIgnore] public MigrationPlan Plan { get; }
    public string Folder => Plan.Scan.Target;
    public string Keep { get; }
    public string Confirmation { get; }
    public List<Change> Changes => Plan.Changes;
    public int Updates => Plan.Updates;
    public int Manual => Plan.Manual;
    public List<ScanIssue> Issues => Plan.Scan.Issues;

    public SharedMediaPlan(ProjectHealth report, string keep)
    {
        var selected = Paths.Full(keep);
        var group = report.MediaGroups.SingleOrDefault(g => g.Copies.Any(c => Paths.Comparer.Equals(selected, c.Path)))
            ?? throw new IOException("Choose a matching media file from the latest folder check.");
        Keep = group.Copies.Single(c => Paths.Comparer.Equals(selected, c.Path)).Path;
        var members = group.Copies.Select(c => c.Path).ToHashSet(Paths.Comparer);
        members.Remove(Keep);
        var changes = new List<Change>();
        foreach (var link in report.Links.Where(l => members.Contains(l.Original.Asset)))
        {
            var f = link.Original;
            var value = Paths.Suggest(f.Project, Keep, f.Link);
            if (value != null && value.StartsWith('#') && f.Format == "M3U playlist") value = "./" + value;
            var canEdit = link.Status is LinkHealth.Inside or LinkHealth.FixedLocation &&
                report.Scan.ProjectHashes.ContainsKey(f.Project) && value != null && !value.Any(char.IsControl) &&
                Paths.Comparer.Equals(Paths.Resolve(f.Project, f.Link with { Value = value }), Keep);
            changes.Add(new(f, f.Project, Keep, value ?? "", canEdit ? Outcome.Update : Outcome.Review));
        }
        Plan = new(report.Scan, report.Folder, changes);
        // The choice matters even when two candidates have identical bytes.
        var snapshot = new List<string> { "share", report.Confirmation, Keep, report.Proofs[Keep] };
        snapshot.AddRange(group.Copies.Select(c => c.Path));
        Confirmation = MigrationFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(snapshot.ToArray(),
            RelinkJson.Default.StringArray))[..16];
    }
}
