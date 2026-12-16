using Relink.Core;
using System.Text.Json;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine("""
        Relink was created by La2o • https://github.com/La2o/Relink
        relink-cli TARGET --root FOLDER [--root FOLDER ...] [--json]
                          [--to NEW_PATH [--save NEW_PLAN.json]]

        Scan selected folders for references. NEW_PATH includes the file or folder name.
        Only --save writes a file. No projects or assets are modified.
        Exit codes 0 complete, 1 error, 2 incomplete scan, 130 cancelled.
        """);
    return args.Length == 0 ? 1 : 0;
}

try
{
    List<string> roots = [];
    string? dest = null, save = null;
    bool json = false;
    for (int i = 1; i < args.Length; i++)
    {
        string Value() => ++i < args.Length && !args[i].StartsWith("--")
            ? args[i] : throw new ArgumentException("Missing option value.");
        switch (args[i])
        {
            case "--root": roots.Add(Value()); break;
            case "--to": dest = Value(); break;
            case "--save": save = Value(); break;
            case "--json": json = true; break;
            default: throw new ArgumentException($"Unknown option {args[i]}");
        }
    }
    if (save != null && dest == null) throw new ArgumentException("--save requires --to.");
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    var scan = new Scanner().Inspect(args[0], roots, cancel.Token);
    var plan = dest == null ? null : Planner.Preview(scan, dest);
    if (plan != null && save != null) Reports.Save(save, plan);
    if (json) Console.WriteLine(JsonSerializer.Serialize<object>((object?)plan ?? scan, Reports.Options));
    else
    {
        Console.WriteLine($"{scan.Target}\n{scan.Projects} project files • {scan.Findings.Count} paths • {scan.Inspected} files checked");
        foreach (var group in scan.Findings.GroupBy(f => f.Format))
        {
            Console.WriteLine($"\n{group.Key} ({group.Select(f => f.Project).Distinct().Count()})");
            foreach (var link in group)
            {
                string label = !link.Exists ? "Missing" : link.Link.Uncertain ? "Review" : link.Link.Field;
                Console.WriteLine($"  {link.Project}  [{label}]  {link.Asset}");
            }
        }
        if (scan.Outgoing.Count > 0)
            Console.WriteLine($"\n{scan.Outgoing.Count} additional links point outside the selection. Use --to to simulate them.");
        if (plan != null)
        {
            Console.WriteLine($"\nSimulated move to {plan.Destination}");
            foreach (var change in plan.Changes)
                Console.WriteLine($"  {change.Status}  {change.Original.Project}  {change.Original.Link.Value} -> {change.ProposedValue}");
        }
        if (save != null) Console.WriteLine($"Plan saved to {save}");
        foreach (var issue in scan.Issues) Console.Error.WriteLine($"Skipped or partial: {issue.Path}  {issue.Reason}");
    }
    return scan.Issues.Count == 0 ? 0 : 2;
}
catch (OperationCanceledException) { return 130; }
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
