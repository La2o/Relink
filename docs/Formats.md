# Add a project type to Relink

A **format pack** is a small text file that tells Relink which parts of a project contain file paths. It works offline. You can share the same pack across Windows, macOS and Linux.

## Build a pack from a sample

1. Open **Supported files → Manage formats → Create a pack**.
2. Choose **Use practice projects** or **Choose projects**. Pick 1–12 JSON or XML files with the same file extension, such as `.storyboard`. Keep the samples in the same format. Built-in extensions such as `.json` are already assigned.
3. Look at the examples under each checkbox. In the practice projects, choose **shots → each item → picture** and **shots → each item → sound** to include five paths. Choose **credits → music** to include the closing music too. Leave **cover** unchecked if you want to skip the cover.
4. Enter a pack name and choose **Review pack**. You can **Test on a project** to check the rules against a second file. **Edit choices** takes you back.
5. Choose **Add for scanning** to install locally or **Save a copy** to write a new `.relink` file. Saving alone leaves the pack uninstalled. To share a pack later, open **Manage → Save a copy**.

The builder only reads the samples you choose. It looks for relative filenames with extensions, including missing files. It never checks whether those paths exist. The number beside a field counts occurrences and shows how many projects use the field. An optional field can appear in just one project. Repeated selections of the same path count as one sample. Up to three different examples are shown.

A suggestion is a guess. A caption like `Intro.png` can look like a file. **Choose a field only if every entry should point to a file.** Rules apply to future projects with the same extension, including entries without a file extension. The builder skips fields that mix likely paths with ordinary text across the samples. It may miss unusual filenames, deeply nested fields or paths that are absent from your sample.

A shared pack includes the name, ID, extension, syntax and field names. Check these for private information. The sample values and repair permission stay out of the pack. Use a new filename when saving. Existing files are kept.

Use up to 16 MiB and 20,000 candidate strings per project, with 64 MiB total. Choose fewer samples if there are more than 64 suggestions or 512 different candidate fields. Pick up to 32 fields per pack. For additional extensions or custom rules, [make a pack by hand](#make-a-pack).

## Try one first

1. Open **Supported files → Manage formats**. Pick **View Tiled JSON** or **View Tiled XML**. If someone shared a pack, choose **Open a .relink file**.
2. Choose **Test on a project** to see the paths it recognizes. This leaves your project unchanged. Check for missing links and unrelated text.
3. Choose **Add for scanning**. Relink will look for these links the next time you scan. For the included packs, **Try map example** works on a fresh copy of the sample files.
4. If you trust the pack and the paths look right, choose **Manage → Allow repairs**. Close the project in its editor, keep a backup and review the move preview. After moving, open the project in its editor to check it.

**Manage → Switch to scan only** turns repairs off. **Remove pack** stops future scans with that pack. You can still undo previous repairs. Packs and permissions are saved per user on this computer.

## Update an installed pack

1. Open **Manage formats → Open a .relink file**, or build a new version from samples. Relink recognizes a replacement by its pack ID. The builder uses the extension without its dot.
2. Choose **Review changes**. Check the name, project types, new fields and fields that will stop being checked. Use **Save current copy** to keep the old rules for later.
3. Choose **Keep current pack** to cancel or **Replace for scanning** to update. Replacing a pack turns off repairs for that pack. Test it on a project before using **Manage → Allow repairs** again.

Updating does not edit projects or remove undo history. To switch back, open your saved copy and review the replacement. Opening the same rules again keeps existing permissions. A pack cannot take over another pack’s extension or a built-in type.

## What the included packs cover

- [Tiled JSON](../Examples/Formats/Tiled%20JSON.relink) checks selected image layers, tileset sources, tileset images and tile images in `.tmj` maps and `.tsj` tilesets. See the [Tiled JSON reference](https://doc.mapeditor.org/en/stable/reference/json-map-format/).
- [Tiled XML](../Examples/Formats/Tiled%20XML.relink) checks selected image layers, tileset sources and embedded tileset image paths in `.tmx` maps. See the [Tiled TMX reference](https://doc.mapeditor.org/en/stable/reference/tmx-map-format/).

These examples handle image layers at the top level and within one group. Check deeper groups, object templates, custom properties and the contents of external `.tsx` files separately. A copy can only collect links that Relink recognizes.

## Make a pack

Suppose your project ends in `.storyboard` and contains the following JSON.

```json
{
  "shots": [
    { "image": "Pictures/Intro.png", "caption": "Pictures/Intro.png" }
  ]
}
```

Save this as **Storyboard.relink** in UTF-8. The rule picks the image from every shot and leaves the caption alone.

```json
{
  "version": 1,
  "id": "storyboard",
  "name": "Storyboard",
  "extensions": [".storyboard"],
  "syntax": "json",
  "paths": ["shots/*/image"]
}
```

Use `/` to go one level deeper. Names match exactly, including capitals. In JSON, `*` selects each array entry. Only string values match.

For XML such as `<scene><clip file="Audio/Intro.wav"/></scene>`, use `"syntax": "xml"` and `"paths": ["scene/clip/@file"]`. Start with the root element. Use `scene/clip` for a simple text value inside the clip instead. XML rules support unqualified names. Mixed content, CDATA and namespaces are outside this format. Relink rejects DTDs and custom XML base folders.

### Limits and good practice

- Each selected value should be a complete plain path relative to the project file. Use forward slashes. Avoid URLs, encoded paths, absolute locations, variables and expressions. A value that looks like a relative filename may be interpreted as one.
- Use a unique name, ID and extensions. IDs and extension names start with a lowercase English letter and allow lowercase letters, digits and hyphens, up to 40 characters. Include the dot for extensions. Packs cannot replace built-in or installed formats.
- Use 1–8 extensions and 1–32 paths with at most 12 steps and 160 characters per path. Use simple XML-compatible names for field names in both syntaxes.
- Pack files are limited to 32 KiB. Up to 64 packs can be installed. Each project is limited to 16 MiB and 20,000 matching paths. Repairs require UTF-8. Keep a path within 4,096 characters.
- A pack has no scripts, download URLs or repair permission. Relink ignores pack files it finds while scanning. Only add packs you trust. Start with a disposable project and make sure a move and undo work before sharing.

## Command line

Run these examples from the folder containing your pack and test project. Add `--json` at the end for structured output. The first two commands below work without installing the pack.

```text
relink-cli --formats check Storyboard.relink
relink-cli --formats check Storyboard.relink Demo.storyboard
relink-cli --formats install Storyboard.relink
relink-cli --formats list
relink-cli --formats allow-repair storyboard
relink-cli --formats scan-only storyboard
relink-cli --formats remove storyboard
```

To build from the included practice project, run these commands from the folder containing `Examples`. Use quotes around field names so the shell passes the asterisks through unchanged.

```text
relink-cli --formats discover Examples/Builder/Trailer.storyboard
relink-cli --formats create Examples/Builder/Trailer.storyboard "My storyboard" New.relink "shots/*/picture" "shots/*/sound"
relink-cli --formats check New.relink Examples/Builder/Trailer.storyboard
relink-cli --formats install New.relink
relink-cli --formats export storyboard Shared.relink
```

To discover links across both practice projects and update the pack installed above, run the following commands. The update command previews the differences. Replace `CODE` with the confirmation shown in your own preview only after reviewing the changes.

```text
relink-cli --formats discover Examples/Builder/Trailer.storyboard Examples/Builder/Credits.storyboard
relink-cli --formats create Examples/Builder/Trailer.storyboard "My storyboard" Updated.relink "shots/*/picture" "shots/*/sound" "credits/music" --sample Examples/Builder/Credits.storyboard
relink-cli --formats update Updated.relink
relink-cli --formats update Updated.relink --confirm CODE
```

For more examples, list all additional projects after one `--sample` option. If the installed pack, repair permission or proposed rules change, preview again.

The builder uses the lowercase extension without the dot as the ID. Discovery includes sample values in its output. Keep that output private if your project contains sensitive paths.

The app and command line share installed packs. To contribute an example, see [Contributing](../CONTRIBUTING.md).
