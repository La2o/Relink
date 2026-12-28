#!/usr/bin/env bash
set -euo pipefail
work=$1
out=$2
version=$3
payload="$work/payload"
deb="$work/debian"
app="$work/AppDir"
pkg="$out/Relink-Linux-x64.deb"
image="$out/Relink-Linux-x64.AppImage"
test -f "$payload/libSkiaSharp.so" && test -f "$payload/libHarfBuzzSharp.so"
mkdir -p "$deb/DEBIAN" "$deb/usr/bin" "$deb/usr/lib" "$deb/usr/share/applications" \
    "$deb/usr/share/icons/hicolor/256x256/apps" "$app"
cp -R "$payload" "$deb/usr/lib/relink"
ln -s ../lib/relink/Relink "$deb/usr/bin/relink"
ln -s ../lib/relink/relink-cli "$deb/usr/bin/relink-cli"
cp docs/Relink.png "$deb/usr/share/icons/hicolor/256x256/apps/relink.png"
cp packaging/unix/relink.desktop "$deb/usr/share/applications/"
desktop-file-validate "$deb/usr/share/applications/relink.desktop"
install -Dm644 packaging/unix/menus/relink-inspect.desktop "$deb/usr/share/kio/servicemenus/relink-inspect.desktop"
install -Dm644 packaging/unix/menus/relink.nemo_action "$deb/usr/share/nemo/actions/relink.nemo_action"
install -Dm644 packaging/unix/menus/relink.py "$deb/usr/share/nautilus-python/extensions/relink.py"
cat > "$deb/DEBIAN/control" <<EOF
Package: relink
Version: $version
Architecture: amd64
Section: utils
Priority: optional
Maintainer: La2o <La2o@users.noreply.github.com>
Homepage: https://github.com/La2o/Relink
Installed-Size: $(du -sk "$deb/usr" | cut -f1)
Depends: libc6 (>= 2.39), libgcc-s1, libstdc++6, libfontconfig1, libfreetype6, libx11-6, libxext6, libxrender1, libice6, libsm6, libxi6, libxrandr2, libxcursor1, libxfixes3, libicu74 | libicu76 | libicu78 | libicu-dev, libssl3t64 | libssl3, zlib1g
Recommends: python3-nautilus
Description: Check and repair links in creative projects
 Relink previews folder moves and reconnects projects to their local media.
EOF
dpkg-deb --root-owner-group --build "$deb" "$pkg"
test "$(dpkg-deb -f "$pkg" Version)" = "$version"

# Type 2 AppImage. Keep the executable runtime pinned and verify before running.
curl -fLsS --retry 3 'https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64' -o "$work/runtime"
curl -fLsS --retry 3 'https://raw.githubusercontent.com/AppImage/type2-runtime/fedfad51acc2860b2916a1eef32ba4a500ff31ef/LICENSE' -o "$work/runtime-license"
echo "617aa77314d57c8b8e4fae9c3f0b35af7b30d5529cb69e98f64f92510ed98a46  $work/runtime" | sha256sum -c -
echo "aa154fc9070614bbe7921f89db11efd1dba7a1f3a41685958110e2230f9c0ca1  $work/runtime-license" | sha256sum -c -
cp -R "$deb/usr" "$app/"
rm -r "$app/usr/share/kio" "$app/usr/share/nemo" "$app/usr/share/nautilus-python"
cp "$work/runtime-license" "$app/usr/lib/relink/third-party/AppImage-runtime.txt"
cp packaging/unix/relink.desktop "$app/"
cp docs/Relink.png "$app/relink.png"
ln -s relink.png "$app/.DirIcon"
cat > "$app/AppRun" <<'EOF'
#!/bin/sh
set -eu
base=$(dirname "$(readlink -f "$0")")/usr/lib/relink
if [ "$#" -gt 0 ] && [ "$1" = --cli ]; then
    shift
    exec "$base/relink-cli" "$@"
fi
exec "$base/Relink" "$@"
EOF
chmod 755 "$app/AppRun"
mksquashfs "$app" "$work/root.sfs" -noappend -all-root -comp gzip -no-progress
cat "$work/runtime" "$work/root.sfs" > "$image"
chmod 755 "$image"
