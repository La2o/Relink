using Relink.Core;

internal static partial class Program
{
    static void TestRecovery(string root)
    {
        var projects = Directory.CreateDirectory(Path.Combine(root, "missing")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(root, "موسيقى & media")).FullName;
        var service = new Migrations(Path.Combine(root, "recovery-history"));
        string Project(string path) => Path.GetFullPath(path, projects);
        string Asset(string path) => Path.GetFullPath(path, media);
        Recovery Find() => Recovery.Find(projects, media);
        File.WriteAllText(Project("first.html"), """
            <img src="old/a.png?v=1#clip"><img src="others/a.png">
            <img src="old/b.png"><img src="old/c.png"><img src="old/lost.png"><img src="good.png">
            """);
        File.WriteAllText(Project("second.css"), "body {background:url('old/c.png')}");
        File.WriteAllText(Project("good.png"), "here");
        Directory.CreateDirectory(Asset("dup"));
        foreach (var file in new[] { "a.png", "b.png", "c.png", "dup/b.png", "good.png" })
            File.WriteAllText(Asset(file), file);
        var originals = Directory.GetFiles(projects).ToDictionary(f => f, File.ReadAllBytes);
        bool Intact() => originals.All(o => File.ReadAllBytes(o.Key).SequenceEqual(o.Value));
        var report = Find();
        var choices = report.Singles();
        Check(report.Files.Count == 5 && report.Files.Sum(f => f.Links.Count) == 6 &&
            report.Files.Single(f => f.Original == Project("old/lost.png")).Matches.Length == 0,
            "group missing locations without offering working links");
        Check(choices.Count == 1 && choices.Single().Value == Asset("c.png") &&
            report.Files.Count(f => f.SharedName) == 2, "no automatic pairing for repeated names on either side");
        Check(report.Preview(choices).Updates == 2 && Intact(), "read-only recovery preview across projects");
        Reject<InvalidOperationException>(() => service.Repair(report, new Dictionary<string, string>()), "empty repair refused");
        Reject<ArgumentException>(() => service.Repair(report,
            new Dictionary<string, string> { [Project("old/c.png")] = Asset("a.png") }), "unlisted match refused");
        File.WriteAllText(Asset("dup/c.png"), "new copy");
        Reject<IOException>(() => service.Repair(report, choices), "new duplicate invalidates earlier preview");
        File.Delete(Asset("dup/c.png"));
        File.AppendAllText(Asset("c.png"), "changed");
        Reject<IOException>(() => service.Repair(report, choices), "new candidate metadata rejected");
        report = Find();
        Directory.CreateDirectory(Project("old"));
        File.WriteAllText(Project("old/c.png"), "back");
        Reject<IOException>(() => service.Repair(report, choices), "returning file blocks recovery");
        File.Delete(Project("old/c.png"));
        File.AppendAllText(Project("second.css"), " /* edit */");
        Reject<IOException>(() => service.Repair(report, choices), "changed project blocks recovery");
        File.WriteAllBytes(Project("second.css"), originals[Project("second.css")]);
        Reject<OperationCanceledException>(() => Recovery.Find(projects, media, new CancellationToken(true)), "cancel recovery");
        choices.Add(Project("old/a.png"), Asset("a.png"));
        choices.Add(Project("old/b.png"), Asset("dup/b.png"));
        if (OperatingSystem.IsWindows())
        {
            using var held = new FileStream(Project("second.css"), FileMode.Open, FileAccess.Read, FileShare.Read);
            Reject<IOException>(() => service.Repair(report, choices), "link-only repair handles locked projects");
            Check(Intact() && service.History().First().State == MoveState.Undone, "roll back earlier link-only repairs");
        }
        var receipt = service.Repair(report, choices);
        var html = File.ReadAllText(Project("first.html"));
        Check(receipt.LinksOnly && receipt.Updates == 4 && receipt.Manual == 2 && receipt.Projects.Count == 2 &&
            html.Contains("dup/b.png") && html.Contains("a.png?v=1#clip") && html.Contains("others/a.png") &&
            html.Contains("good.png") && Find().Files.Count == 2, "fix selected duplicates and preserve unselected paths");
        var bytes = File.ReadAllBytes(Project("second.css"));
        File.AppendAllText(Project("second.css"), " /* later */");
        Reject<IOException>(() => service.Undo(receipt.Id), "link-only undo protects new edits");
        File.WriteAllBytes(Project("second.css"), bytes);
        File.WriteAllText(Asset("c.png"), "later media change");
        var restarted = new Migrations(service.HistoryDirectory);
        Check(restarted.Undo(receipt.Id).State == MoveState.Undone && Intact() &&
            File.ReadAllText(Asset("c.png")) == "later media change", "link-only undo after restart leaves media alone");
    }
}
