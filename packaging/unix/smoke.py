"""Launch the actual desktop backend and test a transfer on disposable media."""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile

desktop, cli = sys.argv[1:3]
appimage = desktop.endswith(".AppImage")
with tempfile.TemporaryDirectory(prefix="Relink-package-") as temp:
    work = Path(temp).resolve()
    env = dict(os.environ, HOME=str(work), XDG_DATA_HOME=str(work / "user-data"))
    if appimage:
        env["APPIMAGE_EXTRACT_AND_RUN"] = "1"
    desktop_check = subprocess.run([desktop, "--check-desktop"], env=env, cwd=work,
                                   timeout=90, check=True, text=True, stdout=subprocess.PIPE)
    assert "Relink desktop ready" in desktop_check.stdout, desktop_check.stdout
    print("Verified desktop window", desktop, flush=True)

    def run(*args):
        cmd = [cli, "--cli"] if appimage else [cli]
        return json.loads(subprocess.check_output([*cmd, *args, "--json"], cwd=work, env=env, timeout=90))

    if not appimage:
        binaries = Path(cli).resolve().parent
        sample = (binaries.parent / "Resources" if sys.platform == "darwin" else binaries) / "Examples"
        check = run(sample / "Assets/Music", "--root", sample)
        assert check["projects"] == 15 and len(check["findings"]) == 36
        assert not (sample.parent / "Explorer.ps1").exists()
    media = work / "Audio material"
    projects = work / "Projects"
    output = work / "Library copy"
    projects.mkdir()
    media.mkdir()
    song = media / "موسيقى.wav"
    song.write_bytes(b"Relink package smoke test")
    playlist = projects / "Playlist.m3u8"
    playlist.write_text(str(song) + "\n", encoding="utf-8")
    original = playlist.read_bytes()
    args = ["--library", "copy", projects, "--from", media, "--to", output]
    preview = run(*args)
    assert preview["updates"] == 1 and preview["enoughSpace"] and not output.exists()
    result = run(*args, "--apply", "--confirm", preview["confirmation"])
    assert result["updates"] == 1 and result["state"] == "Applied"
    assert Path(playlist.read_text().strip()) == output / media.name / song.name
    assert (output / media.name / song.name).read_bytes() == song.read_bytes()
    assert any(row["id"] == result["id"] for row in run("--history"))
    assert run("--undo", result["id"])[0]["state"] == "Undone"
    assert playlist.read_bytes() == original and output.is_dir()
    assert not (work / "Relink").exists()
    print("Verified Unicode library copy, project links, persistent history and undo", cli, flush=True)
