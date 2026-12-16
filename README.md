# Relink

Created by [La2o](https://github.com/La2o) · [Support Relink on Ko-fi](https://ko-fi.com/ygsnaffy) · [Commercial licensing](COMMERCIAL.md)

Check which projects refer to a file or folder before you move it. Relink searches local project files, shows their stored paths and simulates how those paths would resolve after a move. Version 0.1 is a read-only prototype. It never moves assets or edits projects.

![Sample scan with five groups of projects](docs/Overview.png)

## Try it on Windows

1. Extract the entire portable build to a permanent location. Open **Relink.exe** to scan the bundled example. Its 15 synthetic project files and nine placeholder assets are for testing only.
2. Select a file or folder, or drop a single item onto the window. In **Scan folders**, add the places where your projects live. Include the selected folder if you want to inspect projects inside it. Relink remembers the search locations in `%LOCALAPPDATA%\Relink\folders.json` on Windows.
3. Expand an application row to see each project and linked asset. Select the scan status for coverage and unreadable files. Rescan after editing projects.
4. Choose **Preview changes**. Enter the full new path, including the final name, or choose the new parent directory. The proposed name is editable. Choose **Create migration plan** to save a new JSON file. Existing files are never overwritten. Plans contain local paths, so share them carefully.

### Optional Explorer integration

From PowerShell in the extracted directory, run `.\Explorer.ps1` to register **What depends on this?** for files and directories under your Windows account. On Windows 11, check **Show more options**. Run `.\Explorer.ps1 -Remove` before moving or deleting the portable build. Add `-WhatIf` to either command to preview the registry operation. No administrator rights are needed.

## Reading the results

The overview counts distinct matching project files. Repeated mentions of the same stored value in the same field count once per project. Absolute and relative fields for one asset can both appear. Preview also includes links pointing **out** of a moving project. An application may fall back to another stored path, so a proposed update does not guarantee playback would fail.

| Plan status | Meaning |
| --- | --- |
| Update | The current value would no longer resolve to the intended location. |
| Preserved | The stored value still resolves after the move. |
| Missing | The current target was already missing or inaccessible. |
| Review | A candidate match or a reference that cannot be safely expressed in its current form. |

### Reader coverage

| Reader | What it checks | Limits |
| --- | --- | --- |
| Premiere Pro | Media FilePath, ActualMediaFilePath and RelativePath in plain or gzip XML | No dynamic links or opaque plugin data |
| Ableton Live | FileRef Path and project-relative RelativePath in plain or gzip .als sets | Relative values use the set directory. Nested sets, older encodings and pack paths may be missed. |
| Blender | Candidate null-terminated file paths including // in plain, gzip or Zstandard .blend files | Heuristic only. Packed, stale or unused paths may appear. |
| Web | HTML src, href, poster, object data, CSS url() and inline styles | Counts files individually. Skips custom HTML bases, web-root paths, remote URLs and generated code. |
| OBS Studio | Known local source settings, slideshows and playlists in scene collection JSON | Counts collections, not individual scenes. Relative paths use the collection directory. |

Scans are recursive within the selected roots. Unsupported formats, .git, .svn, node_modules, links, offline items and network path references are excluded. Expanded file limits are 16 MiB for web and JSON, 256 MiB for XML and 1 GiB for Blender. Read errors and partial results appear in scan details. A clean result cannot rule out undetected dependencies. Binary projects and cloud placeholders need extra care. Validate any plan in the original applications before moving important work.

## Command line

The portable build includes `relink-cli.exe`. Repeat `--root` for multiple locations. The following examples use PowerShell in the portable folder.

```powershell
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples --to .\Examples\Assets\Sound --save .\music.plan.json
```

Add `--json` for machine-readable output. Exit codes are 0 for success, 1 for invalid input or failure, 2 for scan issues and 130 for cancellation.

## Build and test

Install the .NET 10 SDK. The core library, CLI and Avalonia desktop project target Windows, Linux and macOS. This prototype has been tested on Windows x64 with synthetic fixtures.

```powershell
dotnet build
dotnet run --project tests/Relink.Tests -- artifacts/screens
dotnet run --project src/Relink.Desktop
dotnet run --project src/Relink.Cli -- Examples/Assets/Music --root Examples
.\Publish-Windows.ps1
```

The test runner works without a desktop session. Omit the screenshots directory to run only core checks. To add a reader, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Licensing and support

The [source-available terms](LICENSE.md) allow free personal and noncommercial use. Business use and paid client work require a [paid commercial agreement](COMMERCIAL.md). Contributors must accept the [contributor agreement](CLA.md) before their changes are merged. Third-party components retain their own licenses.

If Relink saves you time, you can [support development on Ko-fi](https://ko-fi.com/ygsnaffy). Donations are optional and do not grant commercial rights.
