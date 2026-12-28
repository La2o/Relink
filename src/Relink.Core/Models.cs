using System.Text.Json;
using System.Text.Json.Serialization;

namespace Relink.Core;

public enum LinkStyle { Absolute, Relative, FileUri, Web, Blender, WikiRelative, WikiVault, Godot, Latex }
public enum Outcome { Update, Preserved, Missing, Review }

public record Reference(string Value, string Field, LinkStyle Style, bool Uncertain = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FormatKey { get; init; }

    // MLT roots and SFZ sample directories can be relative to the project itself.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BaseDirectory { get; init; }
}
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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DependencyTrace? Trace { get; init; }
    [JsonIgnore] public int Reused { get; init; }
    // Projects with paths from another system that may or may not lead to the selected item.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OtherSystem { get; init; }
    [JsonIgnore] public Dictionary<string, string> ProjectHashes { get; init; } = new(Paths.Comparer);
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
    public int Manual => Changes.Count - Updates - Preserved;
    public int EditableProjects => Changes.Where(c => c.Status == Outcome.Update)
        .Select(c => c.Original.Project).Distinct(Paths.Comparer).Count();
}

// Compile all JSON contracts up front, including the on-disk format used by v0.3.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(FormatUpdate))]
[JsonSerializable(typeof(FormatDiscovery))]
[JsonSerializable(typeof(FormatPack))]
[JsonSerializable(typeof(Reference[]))]
[JsonSerializable(typeof(InstalledFormat[]))]
[JsonSerializable(typeof(LibraryPlan))]
[JsonSerializable(typeof(SharedMediaPlan))]
[JsonSerializable(typeof(SharedFile[]))]
[JsonSerializable(typeof(ProjectHealth))]
[JsonSerializable(typeof(ProjectPackage))]
[JsonSerializable(typeof(PackageFile[]))]
[JsonSerializable(typeof(Recovery))]
[JsonSerializable(typeof(Scan))]
[JsonSerializable(typeof(MigrationPlan))]
[JsonSerializable(typeof(Receipt))]
[JsonSerializable(typeof(Receipt[]))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
public partial class RelinkJson : JsonSerializerContext;

public static class Reports
{
    public static JsonSerializerOptions Options => RelinkJson.Default.Options;

    public static string? ReviewTip(string format) => format switch
    {
        "After Effects" => "Check the footage in the Project panel. If it’s missing, double-click it and choose the file in its new folder.",
        "FL Studio" => "Open the project in FL Studio and play it. If a sample is missing, load it again from its new folder and save the project.",
        "Photoshop" => "Check the linked Smart Object in the Layers panel. If the file is missing, use Relink to File to choose its new location.",
        "Illustrator" => "Saved details can include old paths. Open Window → Links in Illustrator and use Relink for any missing artwork.",
        "InDesign" => "Open Window → Links in InDesign. Select a missing file and choose Relink. Save a fresh IDML export after making changes.",
        _ => null
    };

    // Never truncate an existing file, even if a picker confirmed replacement.
    public static void Save(string path, MigrationPlan plan)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(plan, RelinkJson.Default.MigrationPlan);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(bytes);
    }

    public static void WriteTrace(TextWriter output, Scan scan)
    {
        var trace = scan.Trace ?? throw new ArgumentException("Run a scan with dependency tracing enabled.");
        output.WriteLine($"Relink connections for {scan.Target}");
        foreach (var root in scan.Roots) output.WriteLine($"Searched   {root}");
        foreach (var issue in scan.Issues) output.WriteLine($"Could not fully check   {issue.Path}   {issue.Reason}");
        trace.Write(output);
    }

    public static void SaveTrace(string path, Scan scan)
    {
        if (scan.Trace == null) throw new ArgumentException("No connections to export.");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(file);
        WriteTrace(writer, scan);
    }

    public static void SaveSummary(string path, MigrationPlan plan)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var summary = new StreamWriter(file);
        summary.WriteLine("Relink move preview");
        summary.WriteLine("This report does not move or change any files.");
        summary.WriteLine($"From   {plan.Scan.Target}");
        summary.WriteLine($"To     {plan.Destination}");
        summary.WriteLine($"Projects to update     {plan.EditableProjects}");
        summary.WriteLine($"Links to fix           {plan.Updates}");
        summary.WriteLine($"Links to check by hand {plan.Manual}");
        foreach (var root in plan.Scan.Roots) summary.WriteLine($"Searched   {root}");
        foreach (var issue in plan.Scan.Issues) summary.WriteLine($"Could not fully check   {issue.Path}   {issue.Reason}");
        foreach (var project in plan.Changes.GroupBy(c => c.Original.Project, Paths.Comparer))
        {
            summary.WriteLine();
            summary.WriteLine(project.Key);
            if (ReviewTip(project.First().Original.Format) is { } tip)
                summary.WriteLine($"  {project.First().Original.Format} · {tip}");
            foreach (var c in project)
                summary.WriteLine(c.Status switch
                {
                    Outcome.Update => $"  Fix link   {c.Original.Asset}  →  {c.AssetAfter}",
                    Outcome.Preserved => $"  Should still work   {c.AssetAfter}",
                    Outcome.Missing => $"  Already missing   {c.Original.Asset}",
                    _ => $"  Check this yourself   {c.Original.Asset}  →  {c.AssetAfter}"
                });
        }
        if (plan.Scan.Trace is { Indirect: > 0 } trace)
        {
            summary.WriteLine();
            trace.Write(summary);
        }
    }
}
