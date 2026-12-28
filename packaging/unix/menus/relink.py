"""Add Relink to the right-click menu in GNOME Files."""
from gi.repository import Gio, GObject, Nautilus


class RelinkMenu(GObject.GObject, Nautilus.MenuProvider):
    def get_file_items(self, files):
        path = files[0].get_location().get_path() if len(files) == 1 and files[0].get_uri_scheme() == "file" else None
        if not path:
            return []
        item = Nautilus.MenuItem(name="Relink::inspect", label="What depends on this?")
        item.connect("activate", lambda _: Gio.Subprocess.new(["/usr/bin/relink", path], Gio.SubprocessFlags.NONE))
        return [item]

    def get_background_items(self, folder):
        return []
