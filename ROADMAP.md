# Relink roadmap

What’s planned and what’s already done. The order can change. Finished work appears in the [release notes](https://github.com/La2o/Relink/releases).

## Ready for the next release

| Format | What Relink does |
| --- | --- |
| XSPF playlists (.xspf) | Finds songs and artwork and fixes their links |
| DXF drawings (.dxf) | Finds images, PDF, DWF and DGN underlays and external drawings, and fixes their links |
| FL Studio projects (.flp) | Finds samples to check by hand |

## Planned

- **Finder and Linux file managers.** Add **What depends on this?** to the right-click menu, as in File Explorer on Windows.
- **Moving between Windows, Mac and Linux.** Reconnect projects that still use paths from a different system, such as drive letters.

## Being considered

- **More formats.** DaVinci Resolve, Logic Pro, Unity and Unreal Engine store links in ways that need research first. A [format pack](docs/Formats.md) can already cover many JSON and XML projects.
- **Noticing moved files.** This would only run if you turn it on.

## Waiting on certificates

- **Signed Windows downloads.** The build supports signing. It needs a code signing certificate.
- **Notarized Mac downloads.** This needs an Apple Developer ID.

## Done

| Version | Main addition |
| --- | --- |
| 2.3 | Projects that depend on a file through other files |
| 2.0–2.2 | Format packs you can build, share and update |
| 1.9 | Word, Excel and PowerPoint |
| 1.8 | After Effects, Photoshop, Illustrator and InDesign checks |
| 1.7 | Markdown, Obsidian, Godot and LaTeX |
| 1.6 | SVG, glTF and Wavefront files, dark mode |
| 1.5 | Audition, Kdenlive, Shotcut, Final Cut XML and SFZ |
| 1.4 | Mac and Linux versions |
| 1.3 | Moving a library or switching drives |
| 1.2 | Duplicate media |
| 1.1 | Project health checks |
| 1.0 | First stable release |
