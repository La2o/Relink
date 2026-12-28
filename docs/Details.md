# Relink details

[Back to the quick start](../README.md)

## What Relink can check

You can also [install a format pack](Formats.md) from **Supported files → Manage formats**. The included Tiled examples cover selected image and tileset paths. Packs start with repairs off.

| Reader | Paths checked | Repair limits |
| --- | --- | --- |
| [Word](https://learn.microsoft.com/en-us/office/open-xml/word/structure-of-a-wordprocessingml-document) | Local hyperlinks and linked pictures in .docx files | Check field codes such as INCLUDEPICTURE separately. |
| [Excel](https://support.microsoft.com/en-gb/excel/work-with-links-in-excel) | Hyperlinks and external workbook paths in .xlsx files | One source may have both a relative and a full path. Relink updates supported paths together. Check formulas, queries and data connections separately. |
| [PowerPoint](https://learn.microsoft.com/en-us/office/open-xml/presentation/structure-of-a-presentationml-document) | Local hyperlinks, linked pictures, audio and video in .pptx files | Embedded files stay inside the presentation. Check linked objects and online media separately. |
| [After Effects](https://helpx.adobe.com/after-effects/desktop/work-with-footage-items/manage-footage-items/footage-items.html) | Imported footage paths in .aep and .aepx | Check only. Reads modern file references inside footage records. Render destinations, expressions and older aliases are outside this check. Verify image sequences in the Project panel. |
| [Photoshop](https://helpx.adobe.com/photoshop/desktop/create-manage-layers/smart-objects/package-linked-smart-objects.html) | External Smart Objects in .psd and .psb | Check only. Reads saved full and relative paths in supported external link records. Both may appear if they point to different locations. Skips embedded objects and cached previews. |
| [Illustrator](https://helpx.adobe.com/illustrator/desktop/add-and-import-files/manage-linked-and-embedded-files/relink-replace-or-update-linked-files.html) | File paths in the first plain XMP manifest in PDF-compatible .ai files | Check only. Looks for the metadata packet within the first 16 MiB. A manifest can omit links or retain old paths. Confirm each match in the Links panel. |
| [InDesign](https://helpx.adobe.com/ca/indesign/desktop/add-graphics-and-media/manage-links/embed-unembed-images.html) | Placed files in .idml exports | Check only. Reads links in spreads, master spreads and stories listed in the package. Export a fresh copy after editing. Native .indd files are outside this check. |
| [Markdown](https://spec.commonmark.org/) | Local links, images and link definitions in `.md` and `.markdown` | Relink keeps titles, queries and headings. It skips code samples, embedded data, HTML markup, remote sites and root URLs. Check escaped paths by hand. |
| [Obsidian](https://help.obsidian.md/links) | Links and embeds like `[[Guides/Start#Intro]]` and `![[./Art/Tile.png]]` | Use a path from the vault root (the folder containing `.obsidian`) or begin with `./` or `../` for a path from the note. Short names show possible matches in the scanned files for review only. Scan the whole vault to see all candidates. |
| [Godot](https://docs.godotengine.org/en/4.6/engine_details/file_formats/tscn.html) | External `res://` resources in `.tscn` and `.tres` | Keep `project.godot` in place. Relink leaves paths with a resource UID for review in Godot. It skips scripts, binary projects and imported caches. Keep assets inside their project. |
| [LaTeX](https://latexref.xyz/) | Literal relative paths in `.tex` for `\includegraphics`, `\input`, `\include`, `\bibliography` and `\addbibresource` | Relink resolves paths from the file containing the command. Use explicit image extensions. It can infer .tex and .bib. Check nested documents built from another folder, macros, search paths and special characters by hand. |
| [SVG](https://www.w3.org/TR/SVG2/linking.html) | External images, filter images and symbols in `.svg` | Reads href and xlink:href on image, feImage and use. Local fragments and embedded data stay untouched. Check conflicting links and custom XML base folders by hand. |
| [glTF 2.0](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html) | External images and binary buffers in `.gltf` | Leaves embedded data and remote addresses alone. Binary .glb files and extension-specific links are outside this check. Relink encodes special characters in URLs. Some importers, including Assimp 5.3, read those codes literally. Use simple file and folder names and check the model in your app. |
| [Wavefront OBJ and MTL](https://www.loc.gov/preservation/digital/formats/fdd/fdd000508.shtml) | Material libraries in `.obj` and texture maps in `.mtl` | Reads mtllib entries ending in .mtl and common texture options. Texture locations are relative to the material file. Verify how your importer handles spaces, quotes and nested folders. Check custom options and continued lines by hand. |
| [Adobe Audition](https://helpx.adobe.com/audition/desktop/importing-recording-and-playing/creating-opening-files.html) | Media in `.sesx` sessions | Checks absolutePath and relativePath on file entries. They can appear as two links for one recording. Check conflicting or stale fallback locations in Audition. |
| [Kdenlive](https://docs.kdenlive.org/en/project_and_asset_management/file_management/project_files.html) and [Shotcut](https://www.shotcut.org/stockmedia/Shotcut%20User%20Guide.pdf) | Local clips in `.kdenlive` and `.mlt`, including original and proxy paths | Reads common producer and chain resources with [MLT base folders](https://mltframework.org/plugins/ConsumerXml/). Check speed changes and image sequences yourself. Skips generators, effects and embedded projects. |
| [Final Cut XML](https://developer.apple.com/documentation/professional-video-applications/media-rep) | Local original and proxy URLs in `.fcpxml` exports | Checks asset and media-rep sources. Bookmark-backed entries need review. Import your repaired export to check it. Relink never edits the Final Cut library database. |
| [SFZ instruments](https://sfzformat.com/opcodes/sample/) | Local sample paths in `.sfz`, including names with spaces | Supports plain samples and simple [default sample folders](https://sfzformat.com/opcodes/default_path/). Keep samples under that folder. Check macros, includes, block comments and custom prefixes in your sampler. Skips generated tones. |
| Premiere Pro | Media FilePath, ActualMediaFilePath and RelativePath in plain or gzip XML | Simple UTF-8 text fields only. No dynamic links or opaque plugin data. |
| Ableton Live | FileRef Path and project-relative RelativePath in plain or gzip .als sets | Relative paths use the set directory. Older sets with separate folder elements and sample names are for manual review. Nested sets, older encodings and pack paths may be missed. |
| REAPER | Local FILE references in WAVE, VIDEO and VORBIS sources under track items in UTF-8 .rpp files, including nested SECTION sources | Leaves recording paths, plugin data and other source types alone. [Source blocks](https://github.com/ReaTeam/Doc/blob/master/State%20Chunk%20Definitions) and [quoting conventions](https://fileformats.org/audio/music-project/rpp/syntax/). |
| M3U playlists | Local paths and file URIs in UTF-8 .m3u and .m3u8 files | Preserves comments, titles and remote URLs. Excludes [HLS playlists](https://datatracker.ietf.org/doc/html/rfc8216) with EXT-X tags. |
| [XSPF playlists](https://www.xspf.org/spec) | Track locations and local artwork in `.xspf` | Titles, info pages and identifiers stay unchanged. Plain file paths and custom XML base folders need a manual check. |
| [FL Studio](https://pyflp.readthedocs.io/en/latest/architecture/flp-format.html) | Channel samples in `.flp` | Check only. Skips the sounds that come with FL Studio. Samples loaded inside plugins, such as Fruity Slicer, are outside this check. Relink reports projects with samples in other FL Studio folders or, before version 11.5, file names with accents. |
| [DXF drawings](https://ezdxf.readthedocs.io/en/stable/dxfinternals/index.html) | Images, PDF, DWF and DGN underlays and external drawings in ASCII `.dxf` | Relative paths start at the drawing’s folder. Relink does not use support file search paths. Drawings saved with a regional code page are for review only. Save binary DXF files as ASCII first. Fonts, materials, point clouds and .dwg files are outside this check. |
| Blender | Candidate embedded paths in plain, gzip or Zstandard .blend files | Check only. Packed, stale or unused paths may appear. |
| Web | HTML src, href, poster, object data, CSS url() and inline styles | Counts files individually. Skips custom HTML bases, root URLs, remote URLs and generated code. |
| OBS Studio | Local source settings, slideshows and playlists in scene collection JSON | Counts collections. Relative paths use the collection directory. |

Repeated mentions of a stored value in the same field count once per project. Repair covers all matching occurrences. Absolute and relative fields for one asset may both appear. Preview also checks references pointing out of a moving project. Applications can have fallback paths.

**Office limits.** Relink reads external links saved in the document’s relationship tables. It skips internal parts, remote URLs, lock files starting with `~$` and links stored only in text or formulas. It does not run macros or refresh data. Signed files, macro-enabled .docm, .xlsm and .pptm files, linked objects and files over 64 MiB are for review only. Older binary formats (.doc, .xls, .ppt) and encrypted files are unsupported. Check custom hyperlink bases and non-UTF-8 link tables in Office. Link metadata is limited to 8 MiB per part, 64 MiB in total and 20,000 package entries. After a repair, open the documents and check their links.

Scans recurse through the selected folders. Unsupported formats, .git, .svn, node_modules, .godot, .obsidian, links, offline items and network references are excluded. Scan limits after decompression are 16 MiB for Markdown, Godot, LaTeX, web, playlists, SFZ and JSON, 64 MiB for REAPER, Audition, MLT, Final Cut XML, XSPF, SVG, glTF, Wavefront and DXF, 256 MiB for Premiere and Ableton and 1 GiB for Blender. Repair requires UTF-8 and limits project files and expanded XML to 64 MiB. FL Studio and the four Adobe readers above can read up to 64 MiB of metadata per file. IDML also has a 64 MiB expanded XML limit. A clean scan cannot rule out undetected dependencies.

## Indirect connections

A direct project points to your selection. An indirect project points to another project that uses it, possibly through several files. For a folder, the connection ends at a particular file inside it.

Choose **See connections** in the results when Relink finds indirect projects. If there are only direct matches, open **Details → See connections**. Switch between direct and indirect projects, expand **Show paths** to distinguish files with similar names or choose **Save connections** to save both lists. The report contains full local paths. Check it for private names before sharing.

- Relink follows supported links inside the folders you chose. Include every project folder along the way. An unsupported, unavailable or unscanned intermediate file can hide a connection.
- Each project appears once, with one shortest route. A direct link takes priority. If two routes are equally short, Relink prefers one without warnings. A cycle cannot cause an endless search. Short names, scan-only matches, missing files and incomplete reads may need a manual check.
- A reference shows a possible dependency. For example, a page may link to another page without displaying its pictures. Check the projects in their own apps after moving files.
- Indirect matches never add edits to a move. The desktop text summary includes the connections if indirect matches were found. **Undo** restores the files Relink changed as usual.

## Project health

Relink reads supported projects in the chosen folder and resolves their links again as if the folder were in a different location. A link can point inside the folder today and still fail that test. An empty or incomplete scan never gets an all-clear. This simulation cannot run the editing app or check its plugins.

For duplicate detection Relink compares files of matching sizes by SHA-256. It can read files referenced outside the folder to verify copies. An outside file needs a single identical copy inside the folder with the same name before Relink suggests reconnecting it. Missing originals go through **Find missing files** instead. No duplicates are deleted.

REAPER, M3U, SFZ, Wavefront and DXF file paths can be made relative to the project. Other formats keep their path style, so some repaired links still need the folder to stay in place. Relink rechecks the project and file contents before committing a repair and keeps the original projects for undo. Recent checks show the last five folders during the current session and disappear on exit. Reopening a folder runs a fresh check.

## Duplicate media

**Review duplicates** groups nonempty media with the same extension, byte length and SHA-256 digest across the checked folder and its subfolders. The report lists detected projects per path. File names may differ. Extra bytes count all but one file per group by logical size. Hard links, compression and other storage features can change actual disk usage.

You choose one file per group and review the links to redirect. Relink verifies the group and project contents again before editing supported paths. It leaves uncertain links alone. The originals stay on disk, including for undo. Project files, mixed extensions and empty files are excluded from sharing.

**Include identical media only once** is optional when copying a project. The first matching file encountered supplies the content. Relink redirects the other supported links in the new copy and checks the omitted media against the verified output. The size estimate covers the media omitted. Project text can change size when links are updated. Leave this option off if separate files need to be edited independently.

Supported extensions for both features include WAV, AIF, AIFF, MP3, FLAC, OGG, M4A, AAC, OPUS, MP4, MOV, MKV, AVI, M4V, WEBM, MXF, PNG, JPG, JPEG, GIF, WEBP, BMP, TIF, TIFF and EXR.

## Project copies

**Copy a project** collects one supported project and the local files found by its readers. It follows nested supported files, including linked style sheets and playlists. It handles cycles, copies a shared path once and numbers different files with the same name. The project goes at the top of a new folder with dependencies under `Media`. Read the source list carefully. A project can refer to files outside its own folder.

Missing local files, linked or offline sources, unsupported Blender projects, unreadable projects and an occupied destination stop collection. FL Studio, After Effects, Photoshop, Illustrator and InDesign files cannot be the starting project for a copy. When another project uses one as an asset, Relink copies that file as it is. Check its own links separately. Only detected local links are covered. Relink leaves remote URLs alone. It cannot collect plugins, opaque data or links its readers cannot resolve. No source files are deleted or edited, so copies do not add undo records.

The preview shows source sizes. Rewritten project sizes may differ. Relink rescans before copying, stages a new folder on the chosen volume, rewrites supported links for the final location and checks the copied file contents using SHA-256. It verifies rewritten projects against the intended bytes. The final folder appears after verification. Cancellation removes the partial copy where possible. A power loss can leave an unfinished folder named `.relink-` followed by random characters. Check the destination before retrying.

## Faster repeat searches

The desktop app enables a local index for regular searches. **Settings** lets you clear saved links or turn off indexing. The command line opts in with `--index` for a scan or recovery search and respects the app’s off switch. Run `relink-cli --clear-index` to remove the index without touching settings or undo history.

Relink walks the chosen folders on every scan, checks SHA-256 hashes for eligible projects and resolves the saved links from each project's current location. It checks whether each file exists now. Before writing, it repeats the search without using the index. A corrupt or unavailable index falls back to normal scanning.

On Windows the index is stored in `%LOCALAPPDATA%\Relink\links-v1.bin`. It can contain private file names and paths. It stays local and may remain after uninstall. It is limited to 16 MiB and skips projects over 64 MiB on disk, incomplete reads and unusually large lists of links. Speed depends on how much time is spent reading files versus parsing them.

## Recovering missing links

Choose a project folder and a folder to search for replacement files. Both searches include subfolders. Relink groups missing links by their full original location and searches by file name and extension. A single match means one missing location and one candidate share that name in the selected folders. Names alone cannot prove that two files are the same. Review matches before fixing links. Different missing paths with the same name and multiple replacement candidates always require individual choices.

Unavailable drives, moved folders and stale alternative paths in project files can all appear as missing files. Reconnect drives first. The app skips unsupported links, including relative references it cannot preserve across drives and uncertain Blender references. Search results only cover readable folders and supported fields.

Before editing, Relink repeats the search and compares missing locations, project hashes, candidate locations, sizes and modification times. It checks the proposed links, backs up each affected project and tries to restore the batch if any write fails. Repair and undo both leave media files in place. Use **Undo changes → Undo → Restore projects** to restore the original project bytes. Later edits to those projects stop undo.

## Moving a library

**Reconnect a folder** maps the part of each detected path below one old folder or drive to the new location. A missing target or a SHA-256 mismatch is skipped. When the old file is unavailable, a separate confirmation is required for matches based only on folder structure. If your folder layout changed, use **Find missing files** to choose replacements individually.

The old folder can also come from another system. On Mac and Linux, Relink recognizes drive letters such as `D:\Music`. On Windows, it recognizes paths that start with a slash, such as `/Users/ana/Music`. It never looks these up on your disk, so they always count as missing and need the separate confirmation. Names may differ in upper and lower case or in how accents are stored. If two files are equally close, Relink skips the link. Network paths such as `\\server\music` and paths relative to a project folder on the other system need a manual check.

**Move together** places the selected files and folders directly inside an existing destination on the same drive. Nested selections, duplicate destination names, linked or offline items and occupied paths are refused. A batch can include projects as well as their media. Relink previews all locations together, checks each moved item and records the batch in one undo entry. Changed or newly added files block undo. An interrupted batch can be restored from **Undo changes**.

**Copy and reconnect** creates a new folder on a local or attached drive. All selected contents are included, even unreferenced files. Free space is compared with source sizes. Rewritten project sizes, allocation and backups can require more space. Relink stages and verifies the copy before updating projects outside the selection. It rewrites included projects in the copy and preserves the source versions. Undo restores changes to existing projects. The verified copy stays on disk. When only copied projects change there is no original edit to undo. A power loss can leave a temporary folder starting with `.relink-` at the destination.

Relative REAPER and M3U links can become full paths when the target is on another drive. Check skipped links, unsupported formats, plugins and projects outside the search folder separately. A saved report contains private paths and cannot be executed.

## What happens during a move

Relink rescans, checks project hashes, prepares and reparses each edit, and backs up the original projects before moving. It verifies the displaced file during each replacement. If an update fails, it attempts to roll back the batch. A single-item move requires at least one supported update. Use a local destination on the same volume. Linked and offline items in the moved tree are refused. Scans may read large files and repair hashes the entire moved selection.

Choose **Undo changes → Undo → Put files back** to put the files back and restore the original project bytes. Relink remembers moves after you close the app. Undo stops if the old location is occupied, a backup is damaged, or project or asset contents changed. For interrupted operations, close your editing applications and use **Finish restoring** under **Undo a move**. Do not discard backups if recovery stops. Undo restores the file contents. File dates, permissions and hard links may differ.

Folder settings, trial copies and **History** are kept under `%LOCALAPPDATA%\Relink` on Windows, `~/Library/Application Support/Relink` on macOS and `$XDG_DATA_HOME/Relink` (normally `~/.local/share/Relink`) on Linux. The history folder contains private project backups and path records. It stays on disk after uninstall. Deleting it removes your ability to undo.

## Linux installation

For Ubuntu 24.04 x64, open a terminal in the download folder and run `sudo apt install ./Relink-Linux-x64.deb`. Launch **Relink** from the app menu or run `relink`. The command line is `relink-cli`. To uninstall, run `sudo apt remove relink`.

The package adds **What depends on this?** to the right-click menu in GNOME Files, Dolphin and Nemo. It works on one local file or folder at a time. GNOME Files needs the `python3-nautilus` package, which `apt` normally installs with Relink. If the entry is missing there, run `nautilus -q` and open Files again. The AppImage does not add a menu.

For the portable AppImage, run `chmod +x Relink-Linux-x64.AppImage` and open it. If FUSE is unavailable, run `./Relink-Linux-x64.AppImage --appimage-extract-and-run`. To run the command line, use `./Relink-Linux-x64.AppImage --cli --help`. The desktop requires X11 or XWayland.

## macOS installation

Use the DMG for your processor on macOS 15 or later. Drag Relink into Applications and eject the disk image. Launch it from Applications. The CLI is `/Applications/Relink.app/Contents/MacOS/relink-cli`. Local signatures check bundle integrity. There is no Developer ID signature or notarization. See [Apple’s app security guidance](https://support.apple.com/en-us/102445).

After you open Relink once, right-click a file or folder in Finder and choose **What depends on this?** macOS may place it under **Services** or **Quick Actions**. If it is missing, look for it in **System Settings → Keyboard → Keyboard Shortcuts → Services**. Finder also shows the entry when several items are selected, but Relink checks one at a time.

On Mac and Linux, you can also use the buttons or drag files onto the window. Use local paths in the examples below. To use projects from Windows, see [Moving a library](#moving-a-library).

## Explorer menu for portable copies

In PowerShell in the extracted folder, run `.\Explorer.ps1` to add **What depends on this?** for your Windows account. Run `.\Explorer.ps1 -Remove` before moving or deleting that portable copy. Add `-WhatIf` to preview the change. The Windows installer has a checkbox for this option.

## Command line

Use `--root` once for each folder where you want to look for projects. By default the CLI only scans and simulates. These PowerShell examples use the portable folder.

```powershell
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples --to .\Examples\Assets\Sound --save .\music.plan.json
```

To list direct and indirect connections, add `--trace`. The report uses a new filename. This check cannot be combined with a move. Add `--index` to reuse cached links.

```powershell
.\relink-cli.exe .\Examples\Assets\Artwork --root .\Examples --trace --save .\Connections.txt
.\relink-cli.exe .\Examples\Assets\Artwork --root .\Examples --trace --json
```

JSON includes the ordinary scan and a `trace` object with `direct`, `indirect` and `routes`. Each route gives the project, format, next file (`via`), distance in links (`depth`) and a `review` flag. Follow `via` to the next project's row until depth 1 points to the selected asset. Text reports show the first step of chains longer than 32 links and list the remaining projects in their own rows.

To perform an actual move on your own workspace, review the preview first. Replace the example locations and ID below. Add `--allow-review` only if you accept leaving flagged paths unresolved. Saved plans cannot be executed.

```powershell
.\relink-cli.exe .\Music --root .\Projects --to .\Sound
.\relink-cli.exe .\Music --root .\Projects --to .\Sound --apply
.\relink-cli.exe --history
.\relink-cli.exe --undo MOVE_ID
```

To check a folder before sharing, use the first command. The optional report needs a new file name. Review the suggestions before using the second command with the printed code. It applies all suggested fixes. Use the app to select individual fixes.

```powershell
.\relink-cli.exe --health "E:\Trailer copy" --save ".\Project health.txt"
.\relink-cli.exe --health "E:\Trailer copy" --apply --confirm CODE
```

With `--json`, inspect `ready` to see if all detected links travel with the folder. A successful check can still find problems.

To preview a library operation, choose one of these commands. For **reconnect**, enter one full old location even when the drive is disconnected. For **move**, use an existing destination folder. For **copy**, use a new folder name. Repeat `--from` for additional files or folders in move or copy mode.

```powershell
.\relink-cli.exe --library reconnect .\Projects --from D:\Media --to E:\Media --save .\preview.txt
.\relink-cli.exe --library move .\Projects --from D:\Music --from D:\Clips --to D:\Archive
.\relink-cli.exe --library copy .\Projects --from D:\Music --from D:\Clips --to "E:\New library"
```

Review the preview first. Remove `--save` and repeat the same command with `--apply --confirm CODE` using the printed code. Add `--trust-paths` only after verifying location-only matches. Add `--allow-review` to accept skipped items. Run `--history` and `--undo ID` to restore a batch. JSON previews include reason codes, changes and space estimates.

To collect one project on another drive, choose a new folder path and review the complete file list. Substitute the code printed by the preview. Any changed selection requires a new confirmation.

```powershell
.\relink-cli.exe --collect .\Projects\Trailer.prproj --to "E:\Trailer copy"
.\relink-cli.exe --collect .\Projects\Trailer.prproj --to "E:\Trailer copy" --apply --confirm CODE
```

To compare media, check the folder first. Choose a file from a matching media group and preview the affected projects. Use the code printed by that preview. Only links in the selected folder tree change. You can undo the repair with the returned ID.

```powershell
.\relink-cli.exe --health .\Festival
.\relink-cli.exe --share-media .\Festival --keep .\Festival\Music\Dawn.wav
.\relink-cli.exe --share-media .\Festival --keep .\Festival\Music\Dawn.wav --apply --confirm CODE
.\relink-cli.exe --undo REPAIR_ID
```

For a smaller copy, add `--compact` to both the preview and confirmation commands for `--collect`. The JSON response lists omitted source paths in `shared` and the media bytes saved in `savedMediaBytes`.

To find files moved outside Relink, preview the matches first. Replace CODE with the confirmation code printed by that search. The second command updates supported single matches only. Use the desktop app to choose among duplicate names or repair a subset. If anything changes, review a new preview.

```powershell
.\relink-cli.exe --recover .\Projects --search .\Media
.\relink-cli.exe --recover .\Projects --search .\Media --apply --confirm CODE
.\relink-cli.exe --history
.\relink-cli.exe --undo REPAIR_ID
```

Use `--json` for machine-readable results. Exit codes are 0 for success, 1 for errors, 2 for a partial scan and 130 for cancellation.

## Updates

The desktop app checks the [published releases](https://github.com/La2o/Relink/releases) when you choose **Settings → Check now**. Automatic checking is optional. Enabling it creates a local preference file and checks at startup at most once a day. Checks send a standard request to GitHub with no project data. Stable builds check for newer stable releases with packages for the running platform and a checksum file. Preview builds can also find release candidates. It opens the official release page only when you choose **View release**.

## Build and test

Install the .NET 10 SDK. The engine and Avalonia desktop app target Windows, Linux and macOS. Run the tests without a display. Omit the screenshots directory to run core checks only.

```powershell
dotnet build
dotnet run --project tests/Relink.Tests -- artifacts/screens
dotnet run --project src/Relink.Desktop
dotnet run --project src/Relink.Cli -- Examples/Assets/Music --root Examples
```

Run `bash packaging/unix/publish.sh linux-x64` on Ubuntu 24.04 with clang, zlib development headers, desktop-file-utils and squashfs-tools. Use `osx-arm64` or `osx-x64` on the corresponding Mac with Xcode tools. The workflow verifies the native builds and tests each package.

Windows releases use Native AOT for both the desktop app and the command line. To build them, install Visual Studio 2022 or newer with **Desktop development with C++**, including the x64 tools and Windows SDK. In PowerShell 7, run the native checks with the following commands.

```powershell
dotnet publish tests/Relink.Tests -c Release -r win-x64 -o artifacts/native-tests -p:PublishAot=true -p:DebugType=None -p:ILLinkTreatWarningsAsErrors=true -warnaserror
.\artifacts\native-tests\Relink.Tests.exe artifacts/screens-native --native
```

For a repeatable timing comparison on 120 synthetic compressed sets, run `.\artifacts\native-tests\Relink.Tests.exe --benchmark --native`. It uses a temporary workspace and checks that both scans find the same projects.

On Windows x64, run `.\Publish-Windows.ps1` with PowerShell 7 to generate the installer, ZIP and SHA-256 checksums. The script can use a local NSIS compiler or fetch a checksum-verified portable copy.

### Windows signatures

The default build is unsigned. To sign a build, install a trusted code signing certificate with its private key in the current user’s certificate store. Put the Windows SDK’s SignTool on PATH. Supply both `-SigningThumbprint` and `-TimestampUrl` to `Publish-Windows.ps1`. Use the HTTPS timestamp address from your signing provider. The build signs the app and command-line executable before archiving them, then signs the installer before generating checksums. Signing failures stop the build.
