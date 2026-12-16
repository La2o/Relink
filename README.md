<h1 align="center">
  <img src="docs/Relink.png" width="68" alt=""><br>
  Relink
</h1>

<p align="center">
  <strong>Find out what will break before moving a file or folder.</strong><br>
  Preview the changes, repair project references and undo the move if you need to.<br>
  Created by <a href="https://github.com/La2o">La2o</a> · <a href="https://ko-fi.com/ygsnaffy">Support on Ko-fi</a> · <a href="COMMERCIAL.md">Commercial licensing</a>
</p>

<p align="center">
  <a href="https://github.com/La2o/Relink/releases"><img src="https://img.shields.io/github/v/release/La2o/Relink?include_prereleases&amp;style=flat&amp;labelColor=172744&amp;color=2069eb&amp;label=preview" alt="Latest preview"></a>
  <a href="https://github.com/La2o/Relink/actions/workflows/ci.yml"><img src="https://github.com/La2o/Relink/actions/workflows/ci.yml/badge.svg?branch=main" alt="Desktop and CLI tests"></a>
  <a href="https://github.com/La2o/Relink/releases"><img src="https://img.shields.io/github/downloads/La2o/Relink/total?style=flat&amp;labelColor=172744&amp;color=007f78&amp;label=all%20downloads&amp;displayAssetName=false" alt="All release asset downloads"></a>
  <a href="https://github.com/La2o/Relink/releases/tag/v0.2.0"><img src="https://img.shields.io/github/downloads/La2o/Relink/v0.2.0/total?style=flat&amp;labelColor=172744&amp;color=6446ce&amp;label=latest%20preview%20downloads&amp;displayAssetName=false" alt="Latest preview downloads"></a>
</p>

<p align="center">
  <a href="#downloads"><strong>Download</strong></a> · <a href="#try-it">Quick start</a> · <a href="#repair-and-undo">Repair and undo</a> · <a href="#formats">Formats</a> · <a href="#command-line">CLI</a> · <a href="CONTRIBUTING.md">Contribute</a>
</p>

## Downloads

| Platform | Windows preview v0.2.0 | All releases | Getting started |
| --- | --- | --- | --- |
| Windows x64 | [**Installer**](https://github.com/La2o/Relink/releases/download/v0.2.0/Relink-Windows-x64-Setup.exe) | ![Setup downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64-Setup.exe?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Install for your account and optionally add the Explorer action. |
| Windows x64 | [Portable ZIP](https://github.com/La2o/Relink/releases/download/v0.2.0/Relink-Windows-x64.zip) | ![ZIP downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64.zip?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Extract the whole ZIP, then open `Relink.exe`. |

[SHA-256 checksums](https://github.com/La2o/Relink/releases/download/v0.2.0/SHA256SUMS.txt) · [All releases](https://github.com/La2o/Relink/releases)

Both packages include the desktop app, CLI, .NET runtime and sample workspace. The binaries are unsigned. This preview has been tested with synthetic projects. Keep independent backups and try it on copies before using it on important work.

<sub>GitHub counts each asset download, including repeat downloads. Totals include checksum files. The application has no download or usage telemetry.</sub>

![Relink showing 15 sample projects that reference a Music folder](docs/Overview.png)

## Try it

1. Open Relink. Select **Preview changes → Try on a copy** to test repair and undo with the 15 bundled example files. The example media are placeholders.
2. For your own files, right-click a file or folder in Explorer and choose **What depends on this?** On Windows 11, check **Show more options**. You can also drop a single file or folder onto Relink.
3. In **Scan folders**, choose the locations where your projects live. Include the selected folder if you want to find projects inside it. Relink remembers these folders on this device.
4. Expand an application row to see project files and assets. Select the scan status for coverage and unreadable files.
5. Select **Preview changes**. Enter a full, unused destination including the final name, or choose a new parent folder. **Create migration plan** exports a simulation to a new JSON file without moving anything. Plans contain local paths.

Setup installs to `%LOCALAPPDATA%\Programs\Relink` and adds a Start menu shortcut. Remove it through Installed apps. For a portable copy, run `.\Explorer.ps1` in PowerShell from the extracted directory to add the optional Explorer action. Run `.\Explorer.ps1 -Remove` before relocating a portable copy.

## Repair and undo

Close your editing apps. Choose **Review repair**, check the projects and destination, then **Move and repair**. Relink performs the move itself. Do not move the files first.

- **Update** means the existing path would stop resolving. Relink rewrites supported path fields, preserving unrelated content and gzip compression.
- **Unchanged** means the path still resolves, such as a relative link moving with its project.
- **Missing** means the asset was already absent or inaccessible. **Review** covers uncertain matches or values Relink cannot rewrite safely. These paths are skipped. Continuing with unresolved items or scan issues requires acknowledgment.

Relink rescans, checks project hashes, prepares and reparses each edit, and backs up the original projects before moving. It verifies the displaced file during each replacement. If an update fails, it attempts to roll back the batch. There must be at least one supported update. Use a local destination on the same volume. Linked and offline items in the moved tree are refused. Scans may read large files and repair hashes the entire moved selection.

Choose **History → Undo → Restore and undo** to put the files back and restore the original project bytes. History persists across restarts. Undo stops if the old location is occupied, a backup is damaged, or project or asset contents changed. For interrupted operations, close your editing applications and use **Recover** in History. Do not discard backups if recovery stops. File metadata and hard-link relationships are outside the undo guarantee.

On Windows, `%LOCALAPPDATA%\Relink` holds folder settings, trial copies and **History**. The history folder contains private project backups and path records. It stays on disk after uninstall. Deleting it removes your ability to undo.

## Formats

| Reader | Paths checked | Repair limits |
| --- | --- | --- |
| Premiere Pro | Media FilePath, ActualMediaFilePath and RelativePath in plain or gzip XML | Simple UTF-8 text fields only. No dynamic links or opaque plugin data. |
| Ableton Live | FileRef Path and project-relative RelativePath in plain or gzip .als sets | Relative paths use the set directory. Nested sets, older encodings and pack paths may be missed. |
| Blender | Candidate embedded paths in plain, gzip or Zstandard .blend files | Scan only. Packed, stale or unused paths may appear. |
| Web | HTML src, href, poster, object data, CSS url() and inline styles | Counts files individually. Skips custom HTML bases, root URLs, remote URLs and generated code. |
| OBS Studio | Local source settings, slideshows and playlists in scene collection JSON | Counts collections. Relative paths use the collection directory. |

Repeated mentions of a stored value in the same field count once per project. Repair covers all matching occurrences. Absolute and relative fields for one asset may both appear. Preview also checks references pointing out of a moving project. Applications can have fallback paths.

Scans recurse through the selected folders. Unsupported formats, .git, .svn, node_modules, links, offline items and network references are excluded. Scan limits after decompression are 16 MiB for web and JSON, 256 MiB for XML and 1 GiB for Blender. Repair requires UTF-8 and limits project files and expanded XML to 64 MiB. A clean scan cannot rule out undetected dependencies.

## Command line

Repeat `--root` for multiple project folders. By default the CLI only scans and simulates. These PowerShell examples use the portable folder.

```powershell
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples
.\relink-cli.exe .\Examples\Assets\Music --root .\Examples --to .\Examples\Assets\Sound --save .\music.plan.json
```

To perform an actual move on your own workspace, review the preview first. Replace the example locations and ID below. Add `--allow-review` only if you accept leaving flagged paths unresolved. Saved plans cannot be executed.

```powershell
.\relink-cli.exe .\Music --root .\Projects --to .\Sound
.\relink-cli.exe .\Music --root .\Projects --to .\Sound --apply
.\relink-cli.exe --history
.\relink-cli.exe --undo MOVE_ID
```

Use `--json` for machine-readable results. Exit codes are 0 for success, 1 for errors, 2 for a partial scan and 130 for cancellation.

## Build and test

Install the .NET 10 SDK. The engine and Avalonia desktop app target Windows, Linux and macOS. Run the tests without a display. Omit the screenshots directory to run core checks only.

```powershell
dotnet build
dotnet run --project tests/Relink.Tests -- artifacts/screens
dotnet run --project src/Relink.Desktop
dotnet run --project src/Relink.Cli -- Examples/Assets/Music --root Examples
```

On Windows x64, run `.\Publish-Windows.ps1` with PowerShell 7 to generate the installer, ZIP and SHA-256 checksums. The script can use a local NSIS compiler or fetch a checksum-verified portable copy.

## Licensing and support

The [source-available terms](LICENSE.md) allow free personal and noncommercial use. Business use and paid client work require a [paid commercial agreement](COMMERCIAL.md). Contributors retain their rights and must accept the [contributor agreement](CLA.md) before their changes are merged. Third-party components retain their own licenses.

If Relink saves you time, you can [support development on Ko-fi](https://ko-fi.com/ygsnaffy). Donations are optional and do not grant commercial rights.
