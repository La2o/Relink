<h1 align="center">
  <img src="docs/Relink.png" width="68" alt=""><br>
  Relink
</h1>

<p align="center">
  <strong>See which projects use a file before you move it.</strong><br>
  Relink helps your projects find their files again after you move or rename them.<br>
  Created by <a href="https://github.com/La2o">La2o</a> · <a href="https://ko-fi.com/ygsnaffy">Support on Ko-fi</a> · <a href="COMMERCIAL.md">Commercial licensing</a>
</p>

<p align="center">
  <a href="https://github.com/La2o/Relink/releases"><img src="https://img.shields.io/github/v/release/La2o/Relink?include_prereleases&amp;style=flat&amp;labelColor=172744&amp;color=2069eb&amp;label=preview" alt="Latest preview"></a>
  <a href="https://github.com/La2o/Relink/actions/workflows/ci.yml"><img src="https://github.com/La2o/Relink/actions/workflows/ci.yml/badge.svg?branch=main" alt="Desktop and CLI tests"></a>
  <a href="https://github.com/La2o/Relink/releases"><img src="https://img.shields.io/github/downloads/La2o/Relink/total?style=flat&amp;labelColor=172744&amp;color=007f78&amp;label=all%20downloads&amp;displayAssetName=false" alt="All release asset downloads"></a>
  <a href="https://github.com/La2o/Relink/releases/tag/v0.4.0"><img src="https://img.shields.io/github/downloads/La2o/Relink/v0.4.0/total?style=flat&amp;labelColor=172744&amp;color=6446ce&amp;label=latest%20preview%20downloads&amp;displayAssetName=false" alt="Latest preview downloads"></a>
</p>

## Downloads

| Platform | Windows preview v0.4.0 | Downloads | What to do |
| --- | --- | --- | --- |
| Windows x64 | [**Installer**](https://github.com/La2o/Relink/releases/download/v0.4.0/Relink-Windows-x64-Setup.exe) | ![Setup downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64-Setup.exe?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Best for most people. Open it and click **Install**. |
| Windows x64 | [Portable ZIP](https://github.com/La2o/Relink/releases/download/v0.4.0/Relink-Windows-x64.zip) | ![ZIP downloads](https://img.shields.io/github/downloads/La2o/Relink/Relink-Windows-x64.zip?style=flat&labelColor=172744&color=246add&label=downloads&displayAssetName=false) | Extract the whole ZIP, then open `Relink.exe`. |

[SHA-256 checksums](https://github.com/La2o/Relink/releases/download/v0.4.0/SHA256SUMS.txt) · [All releases](https://github.com/La2o/Relink/releases)

**Start with the installer.** It puts Relink in your Start menu. Leave the second box checked if you want to use Relink when you right-click a file or folder.

**Updating from v0.3.0?** Close Relink and run the new installer. Your saved folders and undo history stay in place. For the portable version, extract the ZIP into a new folder and keep all the files together.

Both downloads now use native C# and need no extra runtime. This Windows preview is unsigned. Keep a backup of important work and try the example first.

<sub>GitHub counts repeat downloads and includes checksum files in the totals. Relink does not track what you do in the app.</sub>

## Try it without using your own files

Imagine you’ve used a song in a video. If you move the song, your video editor might no longer find it. Relink can find the projects that use the song and tell them where you moved it.

![Relink start screen with Choose a file, Choose a folder and Try an example](docs/Start.png)

1. Open Relink and click **Try an example**. You’ll get a private copy of a practice music folder.
2. Click **Preview a practice move**, then **Review move**. Relink shows which projects it can fix and which you’ll need to check.
3. Tick the box and click **Move practice files**. The example moves the music into a folder called Archive.
4. Click **Undo this move**, then **Put files back** to see how undo works.

## Move or rename your own files

**Start before you move anything.** Let Relink do the moving.

1. **Pick what you want to move.** Drag a file or folder into Relink. You can also right-click it in File Explorer and choose **What depends on this?** On Windows 11, look under **Show more options**.
2. **Tell Relink where to look.** Add the folders where you save your projects. If you’re moving a song used in a video, add the folder where you save your video edits. Click **Find projects**. Relink remembers these folders next time.
3. **Check the results.** Click an app to see the project names. If something is missing, choose **Change search folders**. Relink can only check the folders you choose.
4. **Click Plan a move.** Pick the folder you want to move the item into. To rename it where it is, just change the name. You can stop here or click **Save summary** to keep a list of the changes.
5. **Click Review move.** Save your work and close your editing apps. Check the old and new locations. When you’re ready, click **Move and fix links** or **Rename and fix links**.

![Twelve practice projects use the music folder and three Blender projects need a check](docs/Overview.png)

## What do the results mean?

| What you see | What to do |
| --- | --- |
| **Fix links** | Relink can update these projects when you confirm the move. |
| **Still works** | The project should find the file without a change. |
| **Check in Blender** or **Check by hand** | Open the project yourself and make sure it can still find the file. Relink leaves those links alone. |
| **No projects found here** | Check whether you added all your project folders. Other projects may still use this file. |

Relink can fix common links in **Premiere Pro, Ableton Live, OBS Studio and web pages**. It can spot possible links in **Blender**. You’ll need to fix those yourself. For now, Relink only moves files on the same drive and only when there’s a link it can fix.

## Changed your mind?

Choose **Undo a move** on the start screen. Find the move, click **Undo**, then **Put files back**. Relink puts the item back and restores the projects it changed.

Undo works even after you close Relink. If you’ve changed the files since the move, Relink will stop to protect your newer work. If a move was interrupted, close your editing apps and look for **Finish restoring**.

## More help

[File types and limits](docs/Details.md) · [Command line](docs/Details.md#command-line) · [Build and test](docs/Details.md#build-and-test) · [Contribute](CONTRIBUTING.md)

## Licensing and support

Relink is [free for personal and other noncommercial use](LICENSE.md). If you use it for work or paying clients, you need a [paid commercial license](COMMERCIAL.md). Contributors keep their rights and must accept the [contributor agreement](CLA.md) before their work is merged. Third-party components keep their own licenses.

If Relink saves you time, you can [support development on Ko-fi](https://ko-fi.com/ygsnaffy). Donations are optional and do not grant commercial rights.
