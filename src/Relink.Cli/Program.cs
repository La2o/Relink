using Relink.Core;
using System.Text.Json;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine("""
        Relink was created by La2o • https://github.com/La2o/Relink
        For a guided walkthrough, open Relink and choose "Try an example".
        To check a file without moving it, replace TARGET with its name and FOLDER
        with the folder where you keep your projects.

        relink-cli TARGET --root FOLDER [--root FOLDER ...] [--json]
                          [--to NEW_PATH [--save NEW_PLAN.json | --apply [--allow-review]]]
        relink-cli --history [--json]
        relink-cli --undo MOVE_ID [--json]

        Scan selected folders for references. NEW_PATH includes the file or folder name.
        No files move unless you include --apply. It moves the item and fixes supported links.
        Close your editing apps first. Use --allow-review to leave flagged links for you to fix.
        --undo restores projects and reverses the move. Use --history to find the ID.
        Exit codes 0 complete, 1 error, 2 incomplete scan, 130 cancelled.
        """);
    return args.Length == 0 ? 1 : 0;
}

try
{
    var migrations = new Migrations();
    static void PrintReceipt(Receipt r)
    {
        Console.WriteLine($"{r.Id}  {r.State}  {r.Created:u}");
        Console.WriteLine($"  {r.Source} -> {r.Destination}");
        Console.WriteLine($"  {r.Updates} paths in {r.Projects.Count} projects, {r.Manual} manual");
    }
    if (args[0] is "--history" or "--undo")
    {
        int required = args[0] == "--history" ? 1 : 2;
        bool outputJson = args.Length == required + 1 && args[^1] == "--json";
        if (!outputJson && args.Length != required) throw new ArgumentException("Invalid arguments. See --help.");
        var entries = required == 1 ? migrations.History().ToArray() : [migrations.Undo(args[1])];
        if (outputJson) Console.WriteLine(JsonSerializer.Serialize(entries, RelinkJson.Default.ReceiptArray));
        else foreach (var entry in entries) PrintReceipt(entry);
        return 0;
    }
    List<string> roots = [];
    string? dest = null, save = null;
    bool json = false, apply = false, allowReview = false;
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
            case "--apply": apply = true; break;
            case "--allow-review": allowReview = true; break;
            default: throw new ArgumentException($"Unknown option {args[i]}");
        }
    }
    if (save != null && dest == null) throw new ArgumentException("--save requires --to.");
    if (apply && (dest == null || save != null)) throw new ArgumentException("--apply requires --to and cannot be combined with --save.");
    if (allowReview && !apply) throw new ArgumentException("--allow-review requires --apply.");
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    var scan = new Scanner().Inspect(args[0], roots, cancel.Token);
    var plan = dest == null ? null : Planner.Preview(scan, dest);
    if (apply)
    {
        var result = migrations.Apply(plan!, allowReview, cancel.Token);
        if (json) Console.WriteLine(JsonSerializer.Serialize(result, RelinkJson.Default.Receipt));
        else
        {
            PrintReceipt(result);
            Console.WriteLine($"Undo with relink-cli --undo {result.Id}");
        }
        return 0;
    }
    if (plan != null && save != null) Reports.Save(save, plan);
    if (json) Console.WriteLine(plan == null
        ? JsonSerializer.Serialize(scan, RelinkJson.Default.Scan)
        : JsonSerializer.Serialize(plan, RelinkJson.Default.MigrationPlan));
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
