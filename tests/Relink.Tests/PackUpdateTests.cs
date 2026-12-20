using Relink.Core;

internal static partial class Program
{
    static void TestPackUpdates(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "sample set")).FullName;
        var a = Path.Combine(folder, "First.demo");
        var b = Path.Combine(folder, "Second.DEMO");
        File.WriteAllText(a, """{"shots":[{"art":"a.png"},{"art":"a.png"}],"caption":"intro.png","audio":"song.wav"}""");
        File.WriteAllText(b, """{"shots":[{"art":"b.png"}],"caption":"Ordinary text","credits":"credits.svg"}""");
        var group = FormatDiscovery.InspectMany([a, b, a]);
        Check(group.Projects == 2 && group.Fields.Length == 3 && group.Fields[0].Projects == 2 &&
            group.Fields[0].Count == 3 && group.Fields[0].Examples.Length == 2, "group two samples and ignore repeated selections");
        Check(group.Fields.Where(f => f.Projects == 1).Select(f => f.Field).SequenceEqual(["audio", "credits"]),
            "discover optional fields anywhere in the set");
        Check(FormatDiscovery.InspectMany([b, a]).Fields.All(f => f.Field != "caption") &&
            group.Fields.All(f => f.Field != "caption"), "reject mixed strings regardless of sample order");
        Reject<InvalidDataException>(() => FormatDiscovery.InspectMany([]), "empty sample set");
        Reject<InvalidDataException>(() => FormatDiscovery.InspectMany(Enumerable.Range(0, 13).Select(i =>
            Path.Combine(folder, $"{i}.demo"))), "sample count limit");
        Reject<InvalidDataException>(() => FormatDiscovery.InspectMany([a, b + ".other"]), "incompatible extensions");
        var c = Path.Combine(folder, "More.demo");
        File.WriteAllText(c, "<project><art file='C.png'/></project>");
        Reject<InvalidDataException>(() => FormatDiscovery.InspectMany([a, c]), "mixed XML and JSON rejected");
        var d = Path.Combine(folder, "Last.demo");
        File.WriteAllText(d, "<project><art file='D.png'/><sound>start.wav</sound></project>");
        var xml = FormatDiscovery.InspectMany([c, d]);
        Check(xml.Syntax == "xml" && xml.Fields[0].Projects == 2 && xml.Fields[1].Projects == 1,
            "XML samples combine attributes and text");
        File.WriteAllText(d, "<project>");
        Reject<InvalidDataException>(() => FormatDiscovery.InspectMany([c, d]), "no partial results on invalid sample");
        var store = FormatStore.Current;
        var old = group.Create("Demo", "shots/*/art", "audio");
        var next = group.Create("Updated", "shots/*/art", "credits") with { Extensions = [".demo", ".layout2"] };
        Check(store.Compare(next) == null, "uninstalled pack needs installation");
        store.Install(old);
        store.SetRepair(old, true);
        var original = store.List().Single();
        var same = store.Compare(old with { Paths = ["audio", "shots/*/art"] })!;
        Check(!same.Changed, "reordered rules do not require a replacement");
        Reject<InvalidDataException>(() => store.Update(same.Proposed, same.Confirmation), "no-op keeps permission");
        var change = store.Compare(next)!;
        Check(change.Changed && change.Current.Repair && change.AddedFields.Single() == "credits" &&
            change.RemovedFields.Single() == "audio" && change.AddedExtensions.Single() == ".layout2",
            "update preview reports exact field and extension changes");
        Reject<InvalidDataException>(() => store.Compare(next with { Extensions = [".json"] }), "prevent takeover of built-in format");
        Reject<IOException>(() => store.Update(next with { Name = "Swapped" }, change.Confirmation), "changed proposed rules invalidate confirmation");
        store.SetRepair(old, false);
        Reject<IOException>(() => store.Update(next, change.Confirmation), "changed permission invalidates confirmation");
        store.SetRepair(old, true);
        var other = new FormatPack(1, "other", "Other type", [".other"], "json", ["art"]);
        store.Install(other);
        Reject<InvalidDataException>(() => store.Compare(next with { Extensions = [".other"] }), "other packs keep their extension");
        Check(store.List()[0].Repair && store.List()[0].Pack.Name == original.Pack.Name, "failed updates preserve installed rules");
        var updated = store.Update(next, store.Compare(next)!.Confirmation);
        Check(updated.Length == 2 && updated[1].Pack.Id == other.Id && !updated[0].Repair &&
            updated[0].Pack.Paths.Contains("credits"), "atomic replacement resets only the selected pack");
        Reject<IOException>(() => store.Update(next, change.Confirmation), "previous update confirmation cannot replay");
        var reverse = store.Compare(old)!;
        Check(reverse.RemovedExtensions.Single() == ".layout2" && !reverse.Current.Repair, "review previous pack before restoring");
        store.Update(old, reverse.Confirmation);
        Check(!store.List()[0].Repair && store.List()[0].Pack.Name == old.Name, "restoring old rules requires fresh repair permission");
        store.Remove(old);
        store.Remove(other);
    }
}
