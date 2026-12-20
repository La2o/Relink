"""Launch the actual desktop backend and test a transfer on disposable media."""
from pathlib import Path
import json
import os
import shutil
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
        assert check["projects"] == 20 and len(check["findings"]) == 41
        assert not (sample.parent / "Explorer.ps1").exists()
        practice = work / "Practice"
        shutil.copytree(sample, practice)
        projects = practice / "Projects"
        before = {p: p.read_bytes() for p in projects.rglob("*") if p.is_file()}
        args = [practice / "Assets/Music", "--root", practice, "--to", practice / "Moved music"]
        receipt = run(*args, "--apply", "--allow-review")
        assert receipt["updates"] == 36 and len(receipt["projects"]) == 17
        moved = run(practice / "Moved music", "--root", practice)
        assert len([f for f in moved["findings"] if f["exists"]]) == 36
        run("--undo", receipt["id"])
        assert all(p.read_bytes() == data for p, data in before.items())
        print("Verified practice repair and exact undo in 17 projects", flush=True)
        originals = {p: p.read_bytes() for p in practice.rglob("*") if p.is_file()}
        report = work / "Connections.txt"
        trace = run(practice / "Assets/Artwork", "--root", practice, "--trace", "--save", report)["trace"]
        assert trace["direct"] == 5 and trace["indirect"] == 2 and trace["routes"][-1]["depth"] == 3
        assert "Brief.md" in report.read_text()
        arts = run(practice / "Assets/Artwork", "--root", practice, "--to", practice / "Graphics", "--apply")
        assert arts["updates"] == 5 and len(arts["projects"]) == 4 and arts["manual"] == 0
        for name in ("Brief.md", "Gallery.html"):
            page = practice / "Studio" / name
            assert page.read_bytes() == originals[page]
        assert run(practice / "Graphics", "--root", practice, "--trace")["trace"]["indirect"] == 2
        print("Verified indirect connections and unchanged upstream projects", flush=True)
        run("--undo", arts["id"])
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified design move and byte-exact undo", flush=True)
        writing = practice / "Writing"
        notes = run(writing / "Pictures", "--root", practice, "--to", writing / "New pictures", "--apply")
        assert notes["updates"] == 4 and len(notes["projects"]) == 4 and notes["manual"] == 0
        assert len(run(writing / "New pictures", "--root", writing)["findings"]) == 4
        run("--undo", notes["id"])
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified writing move and byte-exact undo", flush=True)
        creative = practice / "Creative"
        preview = run(creative / "Images", "--root", practice, "--to", creative / "New images")
        assert preview["manual"] == 4 and preview["updates"] == 0
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified four Adobe projects for manual review", flush=True)
        office = practice / "Office"
        docs = run(office / "Images", "--root", practice, "--to", office / "New images", "--apply")
        assert docs["updates"] == 3 and len(docs["projects"]) == 3 and docs["manual"] == 0
        assert len(run(office / "New images", "--root", office)["findings"]) == 3
        run("--undo", docs["id"])
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified Office move and byte-exact undo", flush=True)
        maps = practice / "Formats"
        for syntax, project in [("JSON", "Island.tmj"), ("XML", "Forest.tmx")]:
            pack = maps / ("Tiled " + syntax + ".relink")
            assert len(run("--formats", "check", pack, maps / project)) == 1
            assert not run("--formats", "install", pack)[-1]["repair"]
        move = [maps / "Images", "--root", maps, "--to", maps / "New images"]
        assert run(*move)["manual"] == 2
        for pack_id in ["tiled-json", "tiled-xml"]:
            run("--formats", "allow-repair", pack_id)
        changed = run(*move, "--apply")
        assert changed["updates"] == 2
        for pack_id in ["tiled-json", "tiled-xml"]:
            run("--formats", "remove", pack_id)
        run("--undo", changed["id"])
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified format packs and exact undo after removal", flush=True)
        sample = practice / "Builder/Trailer.storyboard"
        pack, exported = work / "New format.relink", work / "Export.relink"
        assert len(run("--formats", "discover", sample)["fields"]) == 3
        created = run("--formats", "create", sample, "Film scenes", pack, "shots/*/sound")
        assert created["paths"] == ["shots/*/sound"] and "wav" not in pack.read_text()
        assert not run("--formats", "install", pack)[0]["repair"]
        run("--formats", "allow-repair", "storyboard")
        assert run("--formats", "export", "storyboard", exported) == created
        assert exported.read_bytes() == pack.read_bytes()
        credits = practice / "Builder/Credits.storyboard"
        combined = run("--formats", "discover", sample, credits)
        assert combined["projects"] == 2 and len(combined["fields"]) == 4
        proposed = work / "Version two.relink"
        run("--formats", "create", sample, "Film", proposed, "shots/*/sound", "credits/music", "--sample", credits)
        changes = run("--formats", "update", proposed)
        assert changes["changed"] and changes["current"]["repair"] and changes["addedFields"] == ["credits/music"]
        assert not run("--formats", "update", proposed, "--confirm", changes["confirmation"])[0]["repair"]
        run("--formats", "allow-repair", "storyboard")
        print("Verified multi-project discovery and reviewed update", flush=True)
        story = run(practice / "Assets/Music", "--root", sample.parent, "--to", practice / "Assets/Songs", "--apply")
        assert story["updates"] == 3 and "Songs/Keys.wav" in credits.read_text() and "Songs/Dawn.wav" in sample.read_text()
        run("--formats", "remove", "storyboard")
        run("--undo", story["id"])
        assert all(p.read_bytes() == data for p, data in originals.items())
        print("Verified pack builder, sharing and undo", flush=True)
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
