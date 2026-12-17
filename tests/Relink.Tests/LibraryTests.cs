using System.Text.Json;
using Relink.Core;

internal static partial class Program
{
    sealed class LibraryObserver(Action<string> report) : IProgress<string>
    {
        public void Report(string path) => report(path);
    }

    static void TestLibrary(string root, string? otherDrive = null)
    {
        string At(string item) => Path.GetFullPath(item, root);
        string Dir(string folder) => Directory.CreateDirectory(At(folder)).FullName;
        var service = new Migrations(At("library history"));
        var projects = Dir("Library projects");
        var old = Dir("Old disk");
        var target = Dir("New disk");
        var play = At("Library projects/Show.m3u8");
        var links = new List<string>();
        for (int day = 1; day <= 5; day++)
        {
            Dir($"Old disk/Day {day}");
            Dir($"New disk/Day {day}");
            for (int take = 1; take <= 12; take++)
            {
                var name = $"Day {day}/Take {take}.wav";
                var path = At("Old disk/" + name);
                File.WriteAllText(path, $"{day}-{take}");
                File.Copy(path, At("New disk/" + name));
                links.Add(path);
            }
        }
        File.WriteAllLines(play, links);
        byte[] original = File.ReadAllBytes(play);
        LibraryPlan Preview() => new(LibraryMode.Reconnect, projects, [old], target);
        var library = Preview();
        Check(library.Updates == 60 && library.ByLocation == 0 && library.Manual == 0 &&
            !library.Links.Any(l => !l.Change.AssetAfter.StartsWith(target)), "60 content matches despite 5 repeated names per take");
        Check(JsonSerializer.Serialize(library, RelinkJson.Default.LibraryPlan).Contains(library.Confirmation), "library JSON without reflection");
        var report = At("Migration report.txt");
        library.Save(report);
        Check(File.ReadAllText(report).Contains(links[0]) && File.ReadAllText(report).Contains(target), "migration report includes both locations");
        Reject<IOException>(() => library.Save(report), "existing library report protected");
        var changed = At("New disk/Day 1/Take 1.wav");
        File.WriteAllText(changed, "x-x");
        Reject<IOException>(() => service.Relocate(library), "same size mismatch blocks stale library plan");
        var mismatch = Preview();
        Check(mismatch.Updates == 59 && mismatch.Manual == 1 && mismatch.Links.Any(l => l.Reason == "Different contents"),
            "hash mismatch skipped when the source is online");
        Reject<InvalidOperationException>(() => service.Relocate(mismatch), "skipped items require acknowledgement");
        var receipt = service.Relocate(mismatch, allowReview: true);
        Check(File.ReadAllLines(play)[0] == links[0] && File.ReadAllLines(play).Skip(1).All(p => p.StartsWith(target)),
            "mismatched file stays linked to the old location");
        service.Undo(receipt.Id);
        File.Copy(links[0], changed, true);
        Directory.Move(old, At("Detached disk"));
        library = Preview();
        Check(library.Updates == 60 && library.ByLocation == 60, "offline root maps exact subfolders");
        Reject<InvalidOperationException>(() => service.Relocate(library), "offline root requires explicit path trust");
        File.Move(changed, At("New disk/Take 1.wav"));
        Check(Preview().Manual == 1, "never fall back to the same name in the wrong folder");
        File.Move(At("New disk/Take 1.wav"), changed);
        receipt = service.Relocate(library, trustPaths: true);
        Check(receipt.LinksOnly && receipt.Updates == 60 && File.ReadAllLines(play).All(File.Exists),
            "restore 60 offline links as a batch");
        service.Undo(receipt.Id);
        Check(File.ReadAllBytes(play).SequenceEqual(original), "offline library undo restores all original paths");
        Directory.Move(At("Detached disk"), old);
        Reject<IOException>(() => service.Relocate(library, trustPaths: true), "returning source invalidates offline preview");

        var first = Dir("Kit");
        var loose = At("Spare.wav");
        var track = At("Kit/Sound.wav");
        var inside = At("Kit/Inside.m3u8");
        var destination = Dir("Organized");
        Dir("Kit/Empty");
        File.WriteAllText(loose, "one");
        File.WriteAllText(track, "two");
        File.WriteAllText(inside, track + "\nSound.wav\n../Spare.wav\n");
        File.WriteAllText(play, track + "\n" + loose + "\n");
        original = File.ReadAllBytes(play);
        var internalBytes = File.ReadAllBytes(inside);
        LibraryPlan Batch() => new(LibraryMode.Move, projects, [first, loose], destination);
        var batch = Batch();
        Check(batch.Updates == 3 && batch.Plan.Preserved == 2 && batch.AffectedProjects == 2,
            "combined mapping accounts for projects travelling with the batch");
        Reject<IOException>(() => new LibraryPlan(LibraryMode.Move, projects, [first, track], destination), "reject nested inputs");
        Reject<IOException>(() => new LibraryPlan(LibraryMode.Move, projects, [first], At("Kit/Empty")), "reject recursive destinations");
        Reject<IOException>(() => new LibraryPlan(LibraryMode.Copy, projects, [links[0], links[12]], At("Collision")), "reject duplicate destination names");
        File.WriteAllText(At("Organized/Spare.wav"), "unrelated");
        Reject<IOException>(() => service.Relocate(batch), "destination race blocks all moves");
        File.Delete(At("Organized/Spare.wav"));
        using var cancel = new CancellationTokenSource();
        Reject<OperationCanceledException>(() => service.Relocate(batch, token: cancel.Token, progress: new LibraryObserver(path =>
        {
            if (path == loose) cancel.Cancel();
        })), "cancel batch after first rename");
        Check(File.Exists(track) && File.Exists(loose) && !Directory.EnumerateFileSystemEntries(destination).Any() &&
            File.ReadAllBytes(play).SequenceEqual(original), "interrupted batch restored before returning");
        receipt = service.Relocate(batch);
        Check(receipt.Batch?.Length == 2 && File.ReadAllLines(play).All(File.Exists) &&
            Directory.Exists(At("Organized/Kit/Empty")) && !Directory.Exists(first) &&
            File.ReadAllLines(At("Organized/Kit/Inside.m3u8"))[0] == At("Organized/Kit/Sound.wav"),
            "file and folder moved together, included projects rewritten");
        File.WriteAllText(At("Organized/Kit/new.txt"), "never move me");
        Reject<IOException>(() => service.Undo(receipt.Id), "changed folder stops whole batch undo");
        Check(!File.Exists(loose) && File.ReadAllLines(play).All(File.Exists), "no half undo on conflict");
        File.Delete(At("Organized/Kit/new.txt"));
        new Migrations(service.HistoryDirectory).Undo(receipt.Id);
        Check(File.ReadAllBytes(play).SequenceEqual(original) && File.ReadAllBytes(inside).SequenceEqual(internalBytes)
            && File.Exists(loose), "undo entire library move from a new session");

        var copy = Path.Combine(otherDrive ?? root, "Verified library");
        LibraryPlan CopyPreview() => new(LibraryMode.Copy, projects, [first, loose], copy);
        var plan = CopyPreview();
        Check(plan.EnoughSpace && plan.AvailableBytes > 0 && plan.Bytes == internalBytes.Length + 6, "copy source size and free space");
        using var stop = new CancellationTokenSource();
        Reject<OperationCanceledException>(() => service.Relocate(plan, token: stop.Token, progress: new LibraryObserver(path =>
        {
            if (path == loose) stop.Cancel();
        })), "cancel staged copy");
        Check(!Directory.Exists(copy) && File.ReadAllBytes(play).SequenceEqual(original), "cancel leaves all source links alone");
        Reject<IOException>(() => service.Relocate(plan, progress: new LibraryObserver(path =>
        {
            if (path == track) File.WriteAllText(track, "bad");
        })), "modified media fails read-back verification");
        File.WriteAllText(track, "two");
        Check(!Directory.Exists(copy) && Directory.GetDirectories(otherDrive ?? root, ".relink-*").Length == 0, "copy failure leaves no partial folder");
        Reject<IOException>(() => service.Relocate(plan, progress: new LibraryObserver(path =>
        {
            if (path == loose) File.WriteAllText(track, "new");
        })), "changed source after transfer stops publication");
        File.WriteAllText(track, "two");
        Check(!Path.Exists(copy) && File.ReadAllBytes(play).SequenceEqual(original), "late changes leave no destination or project edits");
        receipt = service.Relocate(plan);
        Check(receipt.LinksOnly && receipt.Projects.Count == 1 && File.ReadAllLines(play).All(p => Paths.Inside(p, copy) && File.Exists(p))
            && ProjectHealth.Check(copy).Links.All(l => l.Original.Exists && l.Status != LinkHealth.Outside) && File.ReadAllLines(Path.Combine(copy,"Kit","Inside.m3u8"))[0] == Path.Combine(copy,"Kit","Sound.wav"),
            "verified library copy repairs links in copied and external projects");
        service.Undo(receipt.Id);
        Check(File.ReadAllBytes(play).SequenceEqual(original) && File.ReadAllBytes(inside).SequenceEqual(internalBytes) &&
            File.Exists(Path.Combine(copy, "Spare.wav")) && Directory.Exists(Path.Combine(copy, "Kit", "Empty")),
            "copy undo retains verified media, original projects and empty folders");
        if (otherDrive != null)
        {
            File.WriteAllText(play, "../Spare.wav");
            var to = Path.Combine(otherDrive, "New music");
            Reject<IOException>(() => new LibraryPlan(LibraryMode.Move, projects, [loose], otherDrive),
                "direct move across drives refused");
            var across = new LibraryPlan(LibraryMode.Copy, projects, [loose], to);
            var switched = service.Relocate(across);
            Check(Path.IsPathFullyQualified(File.ReadAllText(play)) && File.Exists(File.ReadAllText(play)),
                "cross-drive playlist uses an absolute path when needed");
            service.Undo(switched.Id);
            Check(File.ReadAllText(play) == "../Spare.wav", "undo restores the original relative link");
        }
    }
}
