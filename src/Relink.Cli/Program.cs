using Relink.Core;
using System.Text.Json;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine("""
        Relink was created by La2o • https://github.com/La2o/Relink
        For a guided walkthrough, open Relink and choose "Try an example".
        To check a file without moving it, replace TARGET with its name and FOLDER
        with the folder where you keep your projects.

        relink-cli TARGET --root FOLDER [--root FOLDER ...] [--json] [--index]
                          [--to NEW_PATH [--save NEW_PLAN.json | --apply [--allow-review]]]
        relink-cli TARGET --root FOLDER [--root FOLDER ...] --trace [--index] [--json] [--save REPORT.txt]
        relink-cli --recover PROJECTS --search MEDIA [--json] [--index] [--apply --confirm CODE]
        relink-cli --collect PROJECT --to NEW_FOLDER [--compact] [--json] [--apply --confirm CODE]
        relink-cli --health FOLDER [--json] [--save REPORT.txt | --apply --confirm CODE]
        relink-cli --share-media FOLDER --keep FILE [--json] [--apply --confirm CODE]
        relink-cli --library reconnect|move|copy PROJECTS --from PATH [--from PATH ...] --to DEST
                   [--json] [--save REPORT.txt | --apply --confirm CODE [--trust-paths] [--allow-review]]
        relink-cli --formats discover PROJECT [PROJECT ...] [--json]
        relink-cli --formats create PROJECT NAME NEW.relink FIELD [FIELD ...] [--sample PROJECT ...] [--json]
        relink-cli --formats update PACK.relink [--confirm CODE] [--json]
        relink-cli --formats export ID NEW.relink [--json]
        relink-cli --formats list [--json]
        relink-cli --formats check PACK.relink [PROJECT] [--json]
        relink-cli --formats install PACK.relink [--json]
        relink-cli --formats allow-repair|scan-only|remove ID [--json]
        relink-cli --clear-index
        relink-cli --history [--json]
        relink-cli --undo MOVE_ID [--json]

        Scan selected folders for references. NEW_PATH includes the file or folder name.
        No files move unless you include --apply. It moves the item and fixes supported links.
        Close your editing apps first. Use --allow-review to leave flagged links for you to fix.
        --library reconnect uses an old folder or drive and an existing new location.
        The old folder can be written for another system, such as D:\Music or /Users/ana/Music.
        move puts items in an existing folder on the same drive. copy creates a new folder.
        --trust-paths accepts matches by folder structure when originals are unavailable.
        --allow-review leaves skipped links unchanged. Undo keeps verified copies.
        --health checks if links will travel with a folder. Review every suggestion before
        using --apply --confirm CODE to accept all suggested fixes. Undo is available.
        --collect previews a new copy of a project and its local files, even on another drive.
        Review all paths before using --apply --confirm CODE. The originals stay in place.
        --compact includes only one copy of identical supported media in a new project copy.
        --share-media points supported links to a chosen duplicate from --health.
        Review the preview first. Original files stay in place and links can be undone.
        Format packs start in scan-only mode. Check the fields on a sample project first.
        --trace shows projects that use the selection through other files. It makes no repairs.
        --index reuses saved links on this computer. --clear-index forgets those links.
        --recover finds missing files in the MEDIA folder. Review the paths, then repeat
        with --apply --confirm CODE to fix single matches only. Use the app to choose duplicates.
        --undo restores projects and reverses a move if needed. Use --history to find the ID.
        Exit codes 0 complete, 1 error, 2 incomplete scan, 130 cancelled.
        """);
    return args.Length == 0 ? 1 : 0;
}

try
{
    if (args[0] == "--formats")
    {
        bool outputJson = args[^1] == "--json";
        var command = outputJson ? args[1..^1] : args[1..];
        var store = FormatStore.Current;
        if (command is ["discover", _, ..])
        {
            var result = FormatDiscovery.InspectMany(command[1..]);
            if (outputJson) Console.WriteLine(JsonSerializer.Serialize(result, RelinkJson.Default.FormatDiscovery));
            else
            {
                Console.WriteLine($"{result.Extension}   {result.Syntax}   {result.Projects} projects   {result.Fields.Length} possible fields. Nothing installed.");
                foreach (var f in result.Fields)
                    Console.WriteLine($"  {f.Field}  ({f.Count} paths in {f.Projects} projects)  {string.Join("   ", f.Examples)}");
            }
            return 0;
        }
        if (command is ["check", var path, var project])
        {
            var links = FormatStore.Preview(FormatStore.Open(path), project);
            if (outputJson) Console.WriteLine(JsonSerializer.Serialize(links, RelinkJson.Default.ReferenceArray));
            else
            {
                Console.WriteLine($"{links.Length} matching paths. Nothing installed.");
                foreach (var link in links) Console.WriteLine($"  {link.Field}  {link.Value}");
            }
            return 0;
        }
        FormatPack Find(string id) => store.List().SingleOrDefault(f => f.Pack.Id == id)?.Pack
            ?? throw new ArgumentException("No installed format has that ID. Use --formats list.");
        if (command is ["update", _] or ["update", _, "--confirm", _])
        {
            var next = FormatStore.Open(command[1]);
            var review = store.Compare(next) ?? throw new InvalidDataException("This pack is not installed. Use --formats install first.");
            if (command.Length == 4)
            {
                var updated = store.Update(next, command[3]);
                if (outputJson) Console.WriteLine(JsonSerializer.Serialize(updated, RelinkJson.Default.InstalledFormatArray));
                else Console.WriteLine($"Updated {next.Name}. Repairs are off. Undo history is unchanged.");
            }
            else if (outputJson) Console.WriteLine(JsonSerializer.Serialize(review, RelinkJson.Default.FormatUpdate));
            else if (!review.Changed) Console.WriteLine("Already up to date. No settings changed.");
            else
            {
                var current = review.Current.Pack;
                Console.WriteLine($"{current.Name} ({current.Syntax}) -> {next.Name} ({next.Syntax})");
                Console.WriteLine($"File types   {string.Join(", ", current.Extensions)} -> {string.Join(", ", next.Extensions)}");
                foreach (var field in review.AddedFields) Console.WriteLine($"  + {field}");
                foreach (var field in review.RemovedFields) Console.WriteLine($"  - {field}");
                Console.WriteLine($"Repairs will be off. Review the changes and repeat with --confirm {review.Confirmation} to update.");
            }
            return 0;
        }
        FormatPack Build()
        {
            int boundary = Array.IndexOf(command, "--sample", 4);
            if (boundary == command.Length - 1) throw new ArgumentException("Choose a project after --sample.");
            IEnumerable<string> samples = boundary < 0 ? [command[1]] : new[] { command[1] }.Concat(command[(boundary + 1)..]);
            return FormatDiscovery.InspectMany(samples).Create(command[2], command[4..(boundary < 0 ? command.Length : boundary)]);
        }
        if (command is ["create", _, _, _, _, ..] or ["export", _, _])
        {
            bool create = command[0] == "create";
            var pack = create ? Build() : Find(command[1]);
            var target = command[create ? 3 : 2];
            FormatStore.Export(pack, target);
            if (outputJson) Console.WriteLine(JsonSerializer.Serialize(pack, RelinkJson.Default.FormatPack));
            else Console.WriteLine($"Saved {target}. No projects or settings changed.");
            return 0;
        }
        InstalledFormat[] formats = command switch
        {
            ["list"] => store.List(),
            ["check", var file] => [new(FormatStore.Open(file), false)],
            ["install", var file] => store.Install(FormatStore.Open(file)),
            ["allow-repair", var id] => store.SetRepair(Find(id), true),
            ["scan-only", var id] => store.SetRepair(Find(id), false),
            ["remove", var id] => store.Remove(Find(id)),
            _ => throw new ArgumentException("Invalid format command. See --help.")
        };
        if (outputJson) Console.WriteLine(JsonSerializer.Serialize(formats, RelinkJson.Default.InstalledFormatArray));
        else
        {
            Console.WriteLine(command[0] == "check" ? "Format checked. Nothing installed." : $"{formats.Length} installed formats");
            foreach (var (pack, repair) in formats)
            {
                Console.WriteLine($"{pack.Id}   {pack.Name}   {string.Join(", ", pack.Extensions)}   {(repair ? "Repair allowed" : "Scan only")}");
                Console.WriteLine($"  {pack.Syntax}   {string.Join(", ", pack.Paths)}");
            }
        }
        return 0;
    }
    if (args is ["--clear-index"])
    {
        ProjectIndex.Default.Clear();
        Console.WriteLine("Saved search links cleared. Undo history is unchanged.");
        return 0;
    }
    ProjectIndex? index = null;
    var migrations = new Migrations();
    static void PrintReceipt(Receipt r)
    {
        Console.WriteLine($"{r.Id}  {r.State}  {r.Created:u}");
        if (r.Library != null) Console.WriteLine($"  Library {r.Library}   {r.Destination}");
        else Console.WriteLine(r.LinksOnly ? $"  Fixed links in {r.Source}" : $"  {r.Source} -> {r.Destination}");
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
    bool json = false, apply = false, allowReview = false, trace = false;
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    if (args[0] == "--library")
    {
        if (args.Length < 7) throw new ArgumentException("Use --library reconnect|move|copy PROJECTS --from PATH --to DEST.");
        var mode = args[1] switch
        {
            "reconnect" => LibraryMode.Reconnect,
            "move" => LibraryMode.Move,
            "copy" => LibraryMode.Copy,
            _ => throw new ArgumentException("Choose reconnect, move or copy.")
        };
        var items = new List<string>();
        bool trust = false;
        string? code = null;
        for (int i = 3; i < args.Length; i++)
        {
            string Next() => ++i < args.Length && !args[i].StartsWith("--") ? args[i]
                : throw new ArgumentException("Missing library option value.");
            switch (args[i])
            {
                case "--from": items.Add(Next()); break;
                case "--to" when dest == null: dest = Next(); break;
                case "--save" when save == null: save = Next(); break;
                case "--json": json = true; break;
                case "--apply": apply = true; break;
                case "--confirm" when code == null: code = Next(); break;
                case "--trust-paths": trust = true; break;
                case "--allow-review": allowReview = true; break;
                default: throw new ArgumentException("Invalid library options. See --help.");
            }
        }
        if (dest == null || items.Count == 0 || (apply && save != null) || (!apply && (trust || allowReview || code != null)))
            throw new ArgumentException("Preview with --from and --to first. Save and apply separately.");
        var library = new LibraryPlan(mode, args[2], items, dest, cancel.Token);
        if (apply)
        {
            if (code != library.Confirmation) throw new ArgumentException("Review the current library preview and use --apply --confirm CODE.");
            var result = migrations.Relocate(library, trust, allowReview, cancel.Token);
            if (json) Console.WriteLine(JsonSerializer.Serialize(result, RelinkJson.Default.Receipt));
            else PrintReceipt(result);
            return 0;
        }
        if (save != null) library.Save(save);
        if (json) Console.WriteLine(JsonSerializer.Serialize(library, RelinkJson.Default.LibraryPlan));
        else
        {
            Console.Write(library.Report());
            if (!library.EnoughSpace) Console.WriteLine("Not enough free space.");
            else if (mode != LibraryMode.Reconnect || library.Updates > 0)
                Console.WriteLine($"After review, repeat with --apply --confirm {library.Confirmation}" +
                    (library.ByLocation > 0 ? " --trust-paths" : "") +
                    (library.Manual + library.Issues.Count > 0 ? " --allow-review" : ""));
        }
        return library.Issues.Count == 0 && library.EnoughSpace ? 0 : 2;
    }
    if (args[0] == "--health")
    {
        if (args.Length < 2) throw new ArgumentException("Use --health FOLDER.");
        string? confirmation = null;
        for (int i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json": json = true; break;
                case "--apply": apply = true; break;
                case "--save" when i + 1 < args.Length && save == null: save = args[++i]; break;
                case "--confirm" when i + 1 < args.Length: confirmation = args[++i]; break;
                default: throw new ArgumentException("Invalid health check options. See --help.");
            }
        }
        var health = ProjectHealth.Check(args[1], cancel.Token);
        if (apply || confirmation != null)
        {
            if (!apply || save != null || confirmation != health.Confirmation)
                throw new ArgumentException("Review the current suggestions and repeat with --apply --confirm CODE.");
            var receipt = migrations.Repair(health, Enumerable.Range(0, health.Links.Length).ToHashSet(), cancel.Token);
            if (json) Console.WriteLine(JsonSerializer.Serialize(receipt, RelinkJson.Default.Receipt));
            else PrintReceipt(receipt);
            return 0;
        }
        if (save != null) health.Save(save);
        if (json) Console.WriteLine(JsonSerializer.Serialize(health, RelinkJson.Default.ProjectHealth));
        else
        {
            Console.Write(health.Report());
            if (health.Fixes > 0) Console.WriteLine($"To accept all suggested fixes, repeat with --apply --confirm {health.Confirmation}");
        }
        return health.Issues.Count == 0 ? 0 : 2;
    }
    if (args[0] == "--share-media")
    {
        if (args.Length < 4 || args[2] != "--keep")
            throw new ArgumentException("Use --share-media FOLDER --keep FILE.");
        string? confirmation = null;
        for (int i = 4; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json": json = true; break;
                case "--apply": apply = true; break;
                case "--confirm" when i + 1 < args.Length: confirmation = args[++i]; break;
                default: throw new ArgumentException("Invalid sharing options. See --help.");
            }
        }
        var share = new SharedMediaPlan(ProjectHealth.Check(args[1], cancel.Token), args[3]);
        if (apply || confirmation != null)
        {
            if (!apply || confirmation != share.Confirmation)
                throw new ArgumentException("Review the latest preview and repeat with --apply --confirm CODE.");
            var receipt = migrations.Share(share, cancel.Token);
            if (json) Console.WriteLine(JsonSerializer.Serialize(receipt, RelinkJson.Default.Receipt));
            else PrintReceipt(receipt);
            return 0;
        }
        if (json) Console.WriteLine(JsonSerializer.Serialize(share, RelinkJson.Default.SharedMediaPlan));
        else
        {
            Console.WriteLine($"Use {share.Keep}. All copies stay on disk.");
            foreach (var c in share.Changes)
                Console.WriteLine($"  {c.Status}  {c.Original.Project}   {c.Original.Asset} -> {c.ProposedValue}");
            foreach (var issue in share.Issues) Console.WriteLine($"Incomplete check   {issue.Path}   {issue.Reason}");
            Console.WriteLine($"{share.Updates} links to reconnect, {share.Manual} to check by hand.");
            if (share.Updates > 0) Console.WriteLine($"After reviewing, repeat with --apply --confirm {share.Confirmation}");
        }
        return share.Issues.Count == 0 ? 0 : 2;
    }
    if (args[0] == "--collect")
    {
        bool compact = false;
        if (args.Length < 4 || args[2] != "--to") throw new ArgumentException("Use --collect PROJECT --to NEW_FOLDER.");
        string? confirmation = null;
        for (int i = 4; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json": json = true; break;
                case "--apply": apply = true; break;
                case "--confirm" when i + 1 < args.Length: confirmation = args[++i]; break;
                case "--compact": compact = true; break;
                default: throw new ArgumentException("Invalid copy options. See --help.");
            }
        }
        var package = ProjectPackage.Preview(args[1], args[3], cancel.Token, compact);
        if (apply || confirmation != null)
        {
            if (!apply || confirmation != package.Confirmation)
                throw new ArgumentException("Review the latest file list and repeat with --apply --confirm and the new code.");
            package = package.Copy(cancel.Token);
        }
        if (json) Console.WriteLine(JsonSerializer.Serialize(package, RelinkJson.Default.ProjectPackage));
        else
        {
            Console.WriteLine($"Copy to {package.Destination}");
            foreach (var item in package.Files) Console.WriteLine($"  {item.Source} -> {item.RelativePath}");
            Console.WriteLine($"{package.Files.Length} files, {package.SourceBytes:N0} source bytes, {package.UpdatedLinks} links to update.");
            foreach (var item in package.Shared) Console.WriteLine($"  Share  {item.Source} -> {item.RelativePath}");
            if (compact) Console.WriteLine($"{package.SavedMediaBytes:N0} fewer media bytes in the copy.");
            if (package.Verified) Console.WriteLine("Copy verified. Your originals are unchanged.");
            else Console.WriteLine($"Check every file before copying. Repeat with --apply --confirm {package.Confirmation}");
        }
        return 0;
    }
    if (args[0] == "--recover")
    {
        if (args.Length < 4 || args[2] != "--search") throw new ArgumentException("Use --recover PROJECTS --search MEDIA.");
        string? confirmation = null;
        for (int i = 4; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--index": index = ProjectIndex.Default; break;
                case "--apply": apply = true; break;
                case "--json": json = true; break;
                case "--confirm" when ++i < args.Length: confirmation = args[i]; break;
                default: throw new ArgumentException("Invalid recovery options. See --help.");
            }
        }
        var recovery = Recovery.Find(args[1], args[3], cancel.Token, index: index);
        var singles = recovery.Singles();
        if (apply || confirmation != null)
        {
            if (!apply || confirmation != recovery.Confirmation)
                throw new ArgumentException("Review the current results and use --apply --confirm with the new code.");
            var receipt = migrations.Repair(recovery, singles, cancel.Token);
            if (json) Console.WriteLine(JsonSerializer.Serialize(receipt, RelinkJson.Default.Receipt));
            else PrintReceipt(receipt);
            return 0;
        }
        if (json) Console.WriteLine(JsonSerializer.Serialize(recovery, RelinkJson.Default.Recovery));
        else
        {
            if (index != null) Console.WriteLine($"Reused links from {recovery.Scan.Reused} unchanged files.");
            foreach (var drive in recovery.UnavailableDrives) Console.Error.WriteLine($"Drive unavailable: {drive} Reconnect it first if possible.");
            foreach (var file in recovery.Files)
            {
                Console.WriteLine($"{file.Original}  [{(singles.ContainsKey(file.Original) ? "single match" : "skipped")}]");
                foreach (var match in file.Matches) Console.WriteLine($"  Found  {match.Path}");
                foreach (var link in file.Links)
                    Console.WriteLine($"  {(singles.TryGetValue(file.Original, out var choice) && recovery.Suggest(link, choice) != null ? "Fix" : "Skip")}  {link.Project}");
            }
            foreach (var issue in recovery.Issues) Console.Error.WriteLine($"Skipped or partial: {issue.Path}  {issue.Reason}");
            Console.WriteLine($"{recovery.Files.Count} missing paths, {recovery.Preview(singles).Updates} links to fix. No changes made.");
            if (singles.Count > 0) Console.WriteLine($"Check the matches, then repeat with --apply --confirm {recovery.Confirmation}");
        }
        return recovery.Issues.Count == 0 ? 0 : 2;
    }
    for (int i = 1; i < args.Length; i++)
    {
        string Value() => ++i < args.Length && !args[i].StartsWith("--")
            ? args[i] : throw new ArgumentException("Missing option value.");
        switch (args[i])
        {
            case "--index": index = ProjectIndex.Default; break;
            case "--root": roots.Add(Value()); break;
            case "--trace": trace = true; break;
            case "--to": dest = Value(); break;
            case "--save": save = Value(); break;
            case "--json": json = true; break;
            case "--apply": apply = true; break;
            case "--allow-review": allowReview = true; break;
            default: throw new ArgumentException($"Unknown option {args[i]}");
        }
    }
    if (trace)
    {
        if (dest != null || apply || allowReview)
            throw new ArgumentException("Use --trace by itself to check connections before planning a move.");
        var result = new Scanner { TraceDependencies = true }.Inspect(args[0], roots, cancel.Token, index: index);
        if (save != null) Reports.SaveTrace(save, result);
        if (json) Console.WriteLine(JsonSerializer.Serialize(result, RelinkJson.Default.Scan));
        else Reports.WriteTrace(Console.Out, result);
        return result.Issues.Count == 0 ? 0 : 2;
    }
    if (save != null && dest == null) throw new ArgumentException("--save requires --to.");
    if (apply && (dest == null || save != null)) throw new ArgumentException("--apply requires --to and cannot be combined with --save.");
    if (allowReview && !apply) throw new ArgumentException("--allow-review requires --apply.");
    var scan = new Scanner().Inspect(args[0], roots, cancel.Token, index: index);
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
        if (index != null) Console.WriteLine($"Reused links from {scan.Reused} unchanged files.");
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
        if (scan.OtherSystem > 0)
            Console.WriteLine($"\n{scan.OtherSystem} more projects have paths from another system. Use --library reconnect to match them to a folder here.");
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
