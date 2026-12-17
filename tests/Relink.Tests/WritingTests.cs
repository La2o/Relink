using Relink.Core;
using System.Text;

internal static partial class Program
{
    static void TestWriting(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "Writing test")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(folder, "Figures")).FullName;
        var pages = Directory.CreateDirectory(Path.Combine(folder, "Pages")).FullName;
        var vault = Directory.CreateDirectory(Path.Combine(folder, ".obsidian")).FullName;
        var service = new Migrations(Path.Combine(root, "Writing history"));
        var cache = new ProjectIndex(Path.Combine(root, "Writing cache"));
        string Add(string name, string text)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
            return path;
        }
        var marker = Add("project.godot", "config_version=5");
        var picture = Add("Figures/Blue sky.png", "pixels");
        var note = Add("Figures/Topics.md", "# Section");
        Add("Figures/text.tex", "content");
        Add("Figures/one.bib", "one");
        Add("Figures/two.bib", "two");
        var guide = Add("Guide.markdown", """
            ---
            title: "[test](Figures/ignored.md)"
            ---
            ![sky](Figures/Blue%20sky.png?size=10#star "Title") ![sky](Figures/Blue%20sky.png?size=10#star "Title")
            [page](<Figures/Topics.md#Section>) [picture][pic]
            [remote](https://example.org) [here](#more) [no](data:image/png;base64,a)
            `[code](Figures/fake.png) [[Figures/Topics]]`
            <!-- [hidden](Figures/fake.png) -->

            [pic]: <Figures/Blue sky.png> 'Original'

            ~~~md
            ![[Figures/Blue sky.png]] [example](Figures/fake.png)
            ~~~
            """);
        var notebook = Add("Pages/Notebook.md", """
            [[Figures/Topics#Section|Read more]] ![[../Figures/Blue sky.png|200]]
            """);
        var game = Add("Pages/Level.tscn", """
            [gd_scene load_steps=2 format=3]
            ; [ext_resource path="res://Figures/fake.png"]
            [ext_resource type="Texture2D" path="res://Figures/Blue sky.png" id="1_sky"]
            [node name="Sky" type="Sprite2D"]
            texture = ExtResource("1_sky")
            """);
        var book = Add("Book.tex", """
            % \includegraphics{Figures/fake.png}
            \includegraphics[width=5cm]{Figures/Blue sky.png}
            \input{Figures/text}
            \bibliography{Figures/one, Figures/two}
            \verb|\input{Figures/ignored}|
            \begin{verbatim}
            \include{Figures/example}
            \end{verbatim}
            """);
        var originals = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        bool Restored() => originals.All(kv => File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value));
        Scan Inspect(string path) => new Scanner().Inspect(path, [folder], index: cache);
        var survey = Inspect(media);
        Check(survey.Issues.Count == 0 && survey.Projects == 4 && survey.Findings.Count == 10 &&
            survey.Findings.All(f => f.Exists), "document links skip remote, code, comments and script properties");
        Check(Inspect(media).Reused == 6 && Inspect(media).Findings.SequenceEqual(survey.Findings), "writing index");
        var dest = Path.Combine(folder, "New 图");
        var plan = Planner.Preview(survey, dest);
        Check(plan.Updates == 10 && plan.Manual == 0 && Restored(), "move writing assets preview");
        var receipt = service.Apply(plan);
        Check(Inspect(dest).Findings.Count == 10 && Inspect(dest).Findings.All(f => f.Exists), "all writing assets reconnected");
        var md = File.ReadAllText(guide);
        Check(md.Split("New%20%E5%9B%BE/Blue%20sky.png?size=10#star \"Title\"").Length == 3 &&
            md.Contains("[pic]: <New%20%E5%9B%BE/Blue%20sky.png> 'Original'") && md.Contains("![[Figures/Blue sky.png]]"),
            "Markdown preserves titles, fragments, reference definitions, duplicates and fences");
        Check(File.ReadAllText(notebook).Contains("[[New 图/Topics#Section|Read more]] ![[../New 图/Blue sky.png|200]]"),
            "Obsidian handles vault and relative links, implicit md, display text and dimensions");
        Check(File.ReadAllText(game).Contains("res://New 图/Blue sky.png\" id=\"1_sky\""), "Godot resource paths keep IDs");
        Check(File.ReadAllText(book).Contains(@"\bibliography{New 图/one, New 图/two}") &&
            File.ReadAllText(book).Contains(@"\input{New 图/text}") && File.ReadAllText(book).Contains(@"\verb|\input{Figures/ignored}|"),
            "LaTeX optional arguments, spacing, omitted extensions and literal commands");
        service.Undo(receipt.Id);
        Check(Restored(), "writing undo restores original bytes");
        Check(ProjectHealth.Check(folder).Ready, "vault and Godot markers travel with project folders");
        Check(Planner.Preview(Inspect(folder), Path.Combine(root, "Entire folder")).Preserved == 10,
            "moving a whole project preserves links anchored by its markers");
        Check(Planner.Preview(Inspect(picture), Path.Combine(root, "outside.png")).Manual == 2, "Godot and Obsidian block cross-project paths");
        Check(Planner.Preview(Inspect(note), Path.Combine(media, "next#note.md")).Manual == 1, "unsafe wiki destination");
        Check(Planner.Preview(Inspect(picture), Path.Combine(media, "50%.png")).Manual == 1, "unsafe TeX destination");
        var pack = ProjectPackage.Preview(guide, Path.Combine(root, "Guide copy")).Copy();
        Check(pack.Verified && pack.Files.Length == 3, "collect referenced Markdown assets once");
        var elsewhere = Directory.CreateDirectory(Path.Combine(folder, "Recovered")).FullName;
        var found = Path.Combine(elsewhere, Path.GetFileName(picture));
        File.Move(picture, found);
        var missing = Recovery.Find(folder, elsewhere);
        var repaired = service.Repair(missing, missing.Singles());
        Check(repaired.Updates == 5 && Recovery.Find(folder, elsewhere).Files.Count == 0, "recover picture across four formats");
        service.Undo(repaired.Id);
        File.Move(found, picture);
        Check(Restored(), "undo writing recovery");
        Directory.Delete(vault);
        File.Delete(marker);
        Check(Inspect(media).Issues.Count == 2, "cached documents recheck root markers");
        Add("project.godot", "config_version=5");
        Directory.CreateDirectory(vault);
        Add("Sprite.tres", """
            [gd_resource type="AtlasTexture" format=3]
            [ext_resource type="Texture2D" uid="uid://abc" path="res://Figures/Blue sky.png" id="1"]
            """);
        Check(Planner.Preview(Inspect(picture), Path.Combine(media, "blue.png")).Manual == 1, "Godot UID needs review");
        Add("Custom.tex", @"\graphicspath{{Figures/}}\includegraphics{Blue sky.png}");
        Add("Dynamic.tex", @"\includegraphics{\name.png}");
        Add("Short.md", "[[Topics]]");
        Add("Outside.tscn", "[ext_resource path=\"res://../outside.png\"]");
        Add("Pages/Topics.md", "duplicate");
        var possible = Inspect(folder);
        Check(possible.Issues.Count == 3, "no silent guesses for macros or escaped resource roots");
        Check(possible.Findings.Count(f => f.Link.Value == "Topics" && f.Link.Uncertain) == 2 &&
            Planner.Preview(Inspect(note), Path.Combine(media, "next.md")).Manual == 1,
            "short Obsidian names show matching files for review only");
    }
}
