using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

public enum LinkStyle { Absolute, Relative, FileUri, Web, Blender }
public enum Outcome { Update, Preserved, Missing, Review }

public record Reference(string Value, string Field, LinkStyle Style, bool Uncertain = false);
public interface IProjectReader
{
    string Format { get; }
    string[] Extensions { get; }
    IEnumerable<Reference> Read(Stream input);
}

public record Finding(string Project, string Format, Reference Link, string Asset, bool Exists);
public record ScanIssue(string Path, string Reason);
public record Scan(string Target, bool Folder, string[] Roots, int Inspected,
    List<Finding> Findings, List<Finding> Outgoing, List<ScanIssue> Issues)
{
    public int Projects => Findings.Select(f => f.Project).Distinct(Paths.Comparer).Count();
    public int Assets => Findings.Select(f => f.Asset).Distinct(Paths.Comparer).Count();
}

public record Change(Finding Original, string ProjectAfter, string AssetAfter,
    string ProposedValue, Outcome Status);

public record MigrationPlan(Scan Scan, string Destination, List<Change> Changes)
{
    public int Version => 1;
    public bool SimulationOnly => true;
    public int Updates => Changes.Count(c => c.Status == Outcome.Update);
    public int Preserved => Changes.Count(c => c.Status == Outcome.Preserved);
}

public static class Reports
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() }
    };

    // Never truncate an existing file, even if a picker confirmed replacement.
    public static void Save(string path, MigrationPlan plan)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(plan, Options);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(bytes);
    }
}
