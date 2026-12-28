<h1 align="center">
  <img src="docs/Relink.png" width="68" alt=""><br>
  Relink
</h1>

<p align="center">
  <strong>See which projects use a file before you move it.</strong><br>
  Already moved a folder? Find missing files and fix links across multiple projects.<br>
  Created by <a href="https://github.com/La2o">La2o</a> · <a href="https://ko-fi.com/ygsnaffy">Support on Ko-fi</a> · <a href="COMMERCIAL.md">Commercial licensing</a>
</p>

<p align="center">
  <a href="https://github.com/La2o/Relink/releases/latest"><img src="https://img.shields.io/github/v/release/La2o/Relink?sort=date&amp;style=flat&amp;labelColor=172744&amp;color=2069eb&amp;label=release" alt="Latest release"></a>
  <a href="https://github.com/La2o/Relink/actions/workflows/ci.yml"><img src="https://github.com/La2o/Relink/actions/workflows/ci.yml/badge.svg?branch=main" alt="Desktop and CLI tests"></a>
  <a href="https://github.com/La2o/Relink/releases"><img src="https://img.shields.io/github/downloads/La2o/Relink/total?style=flat&amp;labelColor=172744&amp;color=007f78&amp;label=all%20downloads&amp;displayAssetName=false" alt="All release asset downloads"></a>
  <a href="https://github.com/La2o/Relink/releases/latest"><img src="https://img.shields.io/github/downloads/La2o/Relink/latest/total?sort=date&amp;style=flat&amp;labelColor=172744&amp;color=6446ce&amp;label=latest%20release%20downloads&amp;displayAssetName=false" alt="Latest release downloads"></a>
</p>

## Downloads

**Relink 2.4 runs on Windows, macOS and Linux.** The desktop app and command line are included. No separate .NET installation is needed.

| Platform | Download v2.4.0 | All-time downloads | What to do |
| --- | --- | --- | --- |
| Windows x64 | [**Installer**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-Windows-x64-Setup.exe) | ![Installer downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64-Setup.exe?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Recommended for Windows. Open it and choose **Install**. |
| Windows x64 | [**Portable ZIP**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-Windows-x64.zip) | ![Portable ZIP downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64.zip?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Extract the whole ZIP and open `Relink.exe`. |
| Mac · Apple Silicon | [**DMG for M-series**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-macOS-arm64.dmg) | ![DMG for M-series downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-macOS-arm64.dmg?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Open the disk image and drag Relink to Applications. |
| Mac · Intel | [**DMG for Intel**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-macOS-x64.dmg) | ![DMG for Intel downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-macOS-x64.dmg?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Open the disk image and drag Relink to Applications. |
| Linux x64 | [**Ubuntu package**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-Linux-x64.deb) | ![Ubuntu package downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Linux-x64.deb?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Install the package and open Relink from the app menu. |
| Linux x64 | [**AppImage**](https://github.com/La2o/Relink/releases/download/v2.4.0/Relink-Linux-x64.AppImage) | ![AppImage downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Linux-x64.AppImage?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Allow the file to run as a program and open it. |

[SHA-256 checksums](https://github.com/La2o/Relink/releases/download/v2.4.0/SHA256SUMS.txt) · [All releases](https://github.com/La2o/Relink/releases)

**Windows** · The installer includes the optional File Explorer menu. Close Relink before upgrading. Your folders and undo history stay in place. The Windows downloads are unsigned.

**Mac** · Use macOS 15 or later. In **About This Mac**, choose the M-series download for an Apple chip or the Intel download for an Intel processor. These builds have local signatures only and are not Apple-notarized. macOS may block opening them. See [Apple’s guidance](https://support.apple.com/en-us/102445). Open Relink once to add its Finder menu.

**Linux** · Tested on Ubuntu 24.04 x64 with X11. The Ubuntu package adds a menu to GNOME Files, Dolphin and Nemo. The AppImage does not. For an AppImage without FUSE, see [Linux installation](docs/Details.md#linux-installation).

On every platform, try the example first and keep backups. Choose files in the app, drop them onto its window or right-click them in your file manager. Projects that came from another system can still hold its paths. See [Moving a library](#moving-a-library-or-switching-drives).

<sub>GitHub counts repeat downloads and includes checksum files in the totals. Relink does not track what you do in the app.</sub>

## New in 2.4

**Relink now checks playlists, drawings and FL Studio projects.** Choose the file or folder you want to move and add the folder where you keep your projects. Relink finds these types automatically.

| Project | What Relink does |
| --- | --- |
| XSPF playlists (.xspf) | Finds local songs and artwork. Fixes supported links when you move them. |
| DXF drawings (.dxf) | Finds images, PDF, DWF and DGN underlays and external drawings. Fixes supported links when you move them. |
| FL Studio (.flp) | Lists channel samples to check by hand. Your project stays unchanged. |

You can undo playlist and drawing repairs. Keep a backup and open the drawing in your CAD app afterwards. Samples loaded inside FL Studio plugins are outside this check. [See supported links and limits](docs/Details.md#what-relink-can-check).

## See indirect connections

**See which projects depend on a file through other files.** A brief links to a gallery, the gallery displays a badge, and the badge uses a picture. Moving that picture can affect all three.

1. Open **Supported files → Try design example → See connections**.
2. Follow the arrows from **Brief.md** through **Gallery.html** and **Badge.svg** to **Tile.png**. Choose **Show paths** to see where each file lives.
3. Choose **Save connections** for a text report, or **Back to results** to preview a move.

![Two projects use a picture through an SVG badge](docs/Connections.png)

Relink shows one shortest connection per project. The move preview still counts only links that need attention. In this example the badge needs a new image path. The gallery and brief stay unchanged. [How the connection check works](docs/Details.md#indirect-connections)

## Build and update format packs

**Find links that only appear in some projects.** Build a format pack using up to 12 examples of the same type. Relink shows how many projects use each field and filters out fields that mix filenames with ordinary text.

1. Open **Supported files → Manage formats → Create a pack**.
2. Choose **Use practice projects**. The trailer and closing credits both have pictures. Only the credits have a separate music field.
3. Choose the fields you want, then **Review pack**. Select **Add for scanning** to install the pack or **Save a copy** to share it.

![Comparing possible file links in two storyboards](docs/Builder.png)

**Already have the pack?** Open the new version and choose **Review changes**. You can save the current pack, keep it, or replace it. Replacements start in scan-only mode. Your projects and undo history stay unchanged.

![Reviewing what a new version of a format pack adds and removes](docs/UpdatePack.png)

[Build, test and update a format pack](docs/Formats.md) without writing code.

## Install a format pack

**Add a project type without waiting for a new version of Relink.** A format pack tells Relink where a project stores its file links. You can test it on a project before adding it. Each pack starts in scan-only mode.

1. Open **Supported files → Manage formats**.
2. Choose **View Tiled JSON → Add for scanning** to try the included game maps. For a pack someone shared with you, choose **Open a .relink file**.
3. Choose **Try map example** to see which map uses the picture. To practice fixing links, choose **Manage → Allow repairs** first. You can undo the practice move.

![Managing a Tiled format pack and trying a practice map](docs/Maps.png)

Only use packs you trust. Packs work with supported relative file paths in JSON and XML. [Learn how to make, test and share a format pack](docs/Formats.md).

## Word, Excel and PowerPoint

**Moving a picture, a video or a source workbook?** Relink now checks Word, Excel and PowerPoint files. Preview the affected documents, update supported local links together and undo the move if needed. If you already moved the files, use **Find missing files**.

Choose **Supported files → Try Office example**. A brief, budget and presentation all link to the same logo. Move the practice folder, then choose **Undo this move**.

![Move preview for a Word brief, Excel budget and PowerPoint presentation](docs/Office.png)

Close Office before making changes. Relink can update supported links in ordinary .docx, .xlsx and .pptx files. Signed and macro-enabled documents are for review only. Check formulas, cloud links and connections in Office. See [supported links and limits](docs/Details.md#what-relink-can-check).

## Adobe projects to check by hand

**Before moving a logo, photo or video**, check which Adobe projects might still need it. Relink can spot imported footage in After Effects, linked Smart Objects in Photoshop, placed artwork in Illustrator and links in InDesign IDML exports.

Open **Supported files → Try Adobe example**. Four practice projects point to one logo. Choose a row marked **Check** for instructions, then **Preview a practice move → Save summary** to keep a checklist.

![Relink listing four Adobe projects with instructions for checking After Effects footage](docs/Footage.png)

**You make any fixes in the original app.** Relink leaves these four project types unchanged. Saved paths can be old or incomplete. For InDesign, export a fresh IDML file first. See [which links Relink can find](docs/Details.md#what-relink-can-check).

## Notes, books and games

**Moving a picture used in your notes, book or game?** Relink checks Markdown and Obsidian notes, LaTeX documents and Godot text projects. It can update supported paths and undo those changes.

Choose **Supported files → Try writing example**. Four projects share one picture. Preview the move, move the practice files, then choose **Undo this move** to put everything back.

![Relink showing the four practice projects that share a picture](docs/Writing.png)

Short Obsidian names like `[[Cover]]` and Godot resources with a unique ID need a manual check. Use explicit file paths for LaTeX images. See [supported links and limits](docs/Details.md#what-relink-can-check).

## Design tools and appearance

**Moving artwork or 3D models?** Relink checks linked images in SVG drawings, external images and geometry in glTF 2.0 files, and the materials and textures used by Wavefront OBJ and MTL files. Choose **Supported files → Try design example** to move a practice artwork folder and undo it.

![Design practice projects in dark mode](docs/Design.png)

**Choose a theme.** Relink follows your computer’s appearance by default. Click the moon or sun on the start screen to switch between dark and light. Choose **Settings → Appearance → System** to follow your computer again. Relink remembers your choice.

The window title shows the installed version. Click **About** on the start screen for your version, platform, release notes and license information.

## Check for updates

Open **Settings** and click **Check now**. If there’s a new stable release, choose **View release** to see the downloads on GitHub. To let Relink check once a day when you open it, tick **Check for updates when Relink starts**. This is off by default. Relink never installs updates automatically.

## Try it without using your own files

Imagine you’ve used a song in a video. If you move the song, your video editor might no longer find it. Relink can find the projects that use the song and tell them where you moved it.

![Relink start screen with Choose a file, Choose a folder and Try an example](docs/Start.png)

1. Open Relink and click **Try an example**. You’ll get a private copy of a practice music folder.
2. Click **Preview a practice move**, then **Review move**. Relink shows which projects it can fix and which you’ll need to check.
3. Tick the box and click **Move practice files**. The example moves the music into a folder called Archive.
4. Click **Undo this move**, then **Put files back** to see how undo works.

## Moving a library or switching drives?

Choose **Move a library**. To practice, click **Try reconnecting**. Two playlists use songs called Intro.wav, one from Friday and one from Saturday. Relink uses the subfolders to tell them apart.

| What happened? | What to choose |
| --- | --- |
| I already moved the files | **Reconnect a folder**. Enter the full old folder or drive and choose its new location. The subfolders and names should match. |
| I want a copy on a different drive | **Copy and reconnect**. Add files and folders, pick a destination and name the new folder. Relink checks the free space and verifies the copy. Originals stay in place. |
| I’m reorganizing one drive | **Move together**. Select files and folders, then choose an existing folder on that drive. You can also drop several items on the start screen. |

**Coming from another system?** Choose **Reconnect a folder** and type the old location the way that system wrote it, such as `D:\Music` on a Mac or `/Users/ana/Music` on Windows. **Check project health** lists these old locations if you don’t remember them.

Choose the folder where you keep your projects. Click **Preview library** and check the locations and skipped links. **Save report** creates a text summary that includes full file paths. Close your editing apps and keep a separate backup before continuing.

If the old drive is available, Relink compares both files and skips different contents. If the original is missing, Relink asks you to confirm the folder matches. Check those carefully. Matching names and subfolders alone cannot prove the files are the same.

**Undo changes** restores project links and reverses a batch move. When you copy a library, undo restores links in existing projects and leaves the verified copy in place.

![A library preview matches two songs with the same name by their folders](docs/Library.png)

## Do my projects use different copies of the same file?

1. Select **Check project health**. Click **Try duplicates** for a practice run, or choose a folder containing your projects and media.
2. Click **Review duplicates** to see how much space the extra copies take up and which projects use each file. Relink compares file contents, even if the names differ.
3. Pick **Use this copy** to preview which links would change. Close your editing apps and click **Reconnect projects**. Future edits to the shared file will affect every project using it.
4. Open your projects to check them. To go back, choose **Undo this repair** and **Restore projects**.

Reconnecting leaves every file in place and frees no disk space by itself. Keep the originals for undo and for projects Relink may have missed. To save space when transferring a project, use **Copy a project** and tick **Include identical media only once**.

![Two copies of the same song and the projects using each one](docs/Duplicates.png)

## Will my project work on another computer?

A copied playlist can still play songs from your old drive. It sounds fine until you unplug the drive. Relink can spot the problem while both copies are available.

1. Choose **Check project health**. Click **Try a check** for a practice playlist, or choose the folder you plan to share.
2. Review any links marked **Outside this folder**, **Tied to this location** or **File missing**. Use **Find missing files** if the original is gone.
3. If offered, tick **Use the identical copy**. Click **Review fixes**, close your editing apps and choose **Fix selected links**. You can undo this from **Undo changes**.
4. Click **Check folder again**. Some links still depend on the exact folder location. Open the project on the other computer to check it before removing any originals.

**Save report** creates a text file with full file locations. Check it for private details before sending it. Relink shows identical files and leaves them in place. It checks supported local links only. Plugins, online files and unsupported formats need a separate check.

![Practice playlist using a song outside the folder, with an identical copy available inside](docs/Health.png)

## Copy a project to another folder or drive

1. Choose **Copy a project**. To practice with sample files, click **Try a copy**.
2. Pick your project file. Choose where to put the copy and give the new folder a name.
3. Optionally tick **Include identical media only once** to leave extra copies out of the new folder. Click **Preview copy**. Check each file on the list, especially before sharing a copy. If a file is missing, reconnect its drive or use **Find missing files** first.
4. Check the box and click **Copy and verify**. Keep both drives connected until you see **Copy verified**.
5. Choose **Show folder**. Open the copied project in its editing app and check the result. The other files are in a folder called **Media**.

Relink keeps the original files and fixes supported links in the copy. Choose the final destination before copying because some apps store the full location. Keep the originals. Plugins, online files and unsupported links may still be needed.

![A practice copy of a web page and three audio files](docs/Copy.png)

## Already moved your files?

Since v0.5.0, you can repair links even if you moved the files yourself. If an external drive is unplugged, plug it back in first.

1. Click **Find missing files**. To try this with practice files, click **Try a repair**.
2. For your own files, choose the folder where you keep your projects. Then choose the folder where the missing files are now. Click **Search folders**.
3. **Check the paths.** The same name can belong to different files. Click **Review** to compare locations, sizes and dates, then choose **Use this file** or **Skip this file**. **Select single matches** selects files with only one matching name on each side.
4. Click **Review repairs**. Check the new locations and project names. Keep a backup, close your editing apps, then click **Fix selected links**. Your media stays where it is.
5. Open the projects to check them. To reverse the repair before making other edits, choose **Undo this repair** and **Restore projects**.

![Review missing files and possible matches before repairing any links](docs/Matches.png)

Relink searches by the original file name, including the extension. If you renamed the files, or the right copy isn't listed, skip those links and check them in the editing app. Blender, FL Studio, After Effects, Photoshop, Illustrator and InDesign links always need a manual check.

## Move or rename your own files

**Start before you move anything.** Let Relink do the moving.

1. **Pick what you want to move.** Drag a file or folder into Relink. You can also right-click it in File Explorer, Finder or a supported Linux file manager and choose **What depends on this?** On Windows 11, look under **Show more options**.
2. **Tell Relink where to look.** Add the folders where you save your projects. If you’re moving a song used in a video, add the folder where you save your video edits. Click **Find projects**. Relink remembers these folders next time.
3. **Check the results.** Click an app to see the project names. If something is missing, choose **Change search folders**. Relink can only check the folders you choose.
4. **Click Plan a move.** Pick the folder you want to move the item into. To rename it where it is, just change the name. You can stop here or click **Save summary** to keep a list of the changes.
5. **Click Review move.** Save your work and close your editing apps. Check the old and new locations. When you’re ready, click **Move and fix links** or **Rename and fix links**.

![Seventeen practice projects use the music folder and three Blender projects need a check](docs/Overview.png)

## Faster repeat searches

Relink can remember the links it found on this computer. It checks each project for changes and looks for the files again every time. Open **Settings** to turn this off or click **Clear saved links**. Your projects and undo history stay in place.

**REAPER and music playlists** are supported in v0.6.0. You can check and fix common audio and video links in REAPER projects and local entries in UTF-8 M3U and M3U8 playlists. Keep a separate backup and check the result in your editing app.

## What do the results mean?

| What you see | What to do |
| --- | --- |
| **Fix links** | Relink can update these projects when you confirm the move. |
| **Still works** | The project should find the file without a change. |
| **Check in Blender** or **Check by hand** | Open the project yourself and make sure it can still find the file. Relink leaves those links alone. |
| **No projects found here** | Check whether you added all your project folders. Other projects may still use this file. |

Relink also fixes common links in **Premiere Pro, Audition, Ableton Live, REAPER, Kdenlive, Shotcut, Final Cut XML exports, SFZ instruments, OBS Studio, local M3U and XSPF playlists, DXF drawings and web pages**. For Final Cut Pro, import the repaired XML to check it. Your original library stays unchanged. It can spot possible links in **Blender** and **FL Studio**. You’ll need to fix those yourself. Direct moves stay on one drive. To switch drives, use **Move a library → Copy and reconnect**.

## Changed your mind?

Choose **Undo changes** on the start screen. Find the change and click **Undo**. For a move, click **Put files back**. For a link repair, click **Restore projects**.

Undo works even after you close Relink. If you’ve changed the files since the move, Relink will stop to protect your newer work. If a move was interrupted, close your editing apps and look for **Finish restoring**.

## More help

[File types and limits](docs/Details.md) · [Command line](docs/Details.md#command-line) · [Build and test](docs/Details.md#build-and-test) · [Contribute](CONTRIBUTING.md) · [Roadmap](https://github.com/La2o/Relink/blob/main/ROADMAP.md)

## Licensing and support

Relink is [free for personal and other noncommercial use](LICENSE.md). If you use it for work or paying clients, you need a [paid commercial license](COMMERCIAL.md). Contributors keep their rights and must accept the [contributor agreement](CLA.md) before their work is merged. Third-party components keep their own licenses.

If Relink saves you time, you can [support development on Ko-fi](https://ko-fi.com/ygsnaffy). Donations are optional and do not grant commercial rights.
