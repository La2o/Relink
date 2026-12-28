"""Choose Relink from the installed file manager menu and wait for its search. CI only: it uses this account's settings."""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile
import time

assert os.environ.get("CI"), "This check replaces the saved search folders. Run it on a disposable machine."
TITLE = "What depends on this?"
mac = sys.platform == "darwin"
base = Path.home() / "Library/Application Support" if mac else Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
data = base / "Relink"
index = data / "links-v1.bin"
with tempfile.TemporaryDirectory(prefix="Relink-menu-") as temp:
    work = Path(temp).resolve()
    song = work / "Media" / "It's a “mix” & more $1.wav"
    song.parent.mkdir()
    song.write_bytes(b"Relink menu test")
    (work / "Playlist.m3u8").write_text(str(song) + "\n", encoding="utf-8")
    data.mkdir(parents=True, exist_ok=True)
    (data / "folders.json").write_text(json.dumps([str(work)]), encoding="utf-8")

    def searched(what):
        # Relink only writes its index after searching for an item it was given.
        for _ in range(60):
            if index.exists():
                break
            time.sleep(0.5)
        assert index.exists(), "Relink did not search after " + what
        index.unlink()
        print("Verified", what, flush=True)

    index.unlink(missing_ok=True)
    if mac:
        call = """ObjC.import('AppKit'); function run(args) {
            const board = $.NSPasteboard.pasteboardWithUniqueName;
            board.writeObjects($(args.slice(1).map(p => $.NSURL.fileURLWithPath(p))));
            return $.NSPerformService(args[0], board); }"""

        def choose(path):
            for _ in range(20):
                done = subprocess.run(["osascript", "-l", "JavaScript", "-e", call, TITLE, str(path)],
                                      timeout=60, check=True, text=True, stdout=subprocess.PIPE).stdout.strip()
                if done == "true":
                    return
                time.sleep(1)
            raise AssertionError("macOS did not offer the Finder service")
        try:
            choose(song)
            searched("the Finder service with Relink closed")
            choose(song.parent)
            searched("the Finder service with Relink open")
        finally:
            subprocess.run(["pkill", "-x", "Relink"])
    else:
        import gi
        gi.require_version("Nautilus", "4.0")
        from gi.repository import Gio
        import importlib.util
        spec = importlib.util.spec_from_file_location("relink_menu", "/usr/share/nautilus-python/extensions/relink.py")
        module = importlib.util.module_from_spec(spec)
        sys.dont_write_bytecode = True
        spec.loader.exec_module(module)

        class Item:
            def __init__(self, uri):
                self.file = Gio.File.new_for_uri(uri)

            def get_location(self):
                return self.file

            def get_uri_scheme(self):
                return self.file.get_uri_scheme()
        menu = module.RelinkMenu()
        assert menu.get_file_items([]) == [] and menu.get_background_items(None) == []
        assert menu.get_file_items([Item(song.as_uri())] * 2) == []
        assert menu.get_file_items([Item("trash:///Old.wav")]) == []
        for path in (song, song.parent):
            entry, = menu.get_file_items([Item(path.as_uri())])
            assert entry.get_property("label") == TITLE
            try:
                entry.emit("activate")
                searched("the GNOME Files menu for " + path.name)
            finally:
                subprocess.run(["pkill", "-x", "Relink"])
        for path, command in [("kio/servicemenus/relink-inspect.desktop", "%f"), ("nemo/actions/relink.nemo_action", "%F")]:
            text = (Path("/usr/share") / path).read_text()
            assert "Name=" + TITLE in text and "Exec=/usr/bin/relink " + command in text
        print("Verified the Dolphin and Nemo menu files", flush=True)
