#!/usr/bin/env bash
set -euo pipefail
work=$1
out=$2
version=$3
arch=$(echo "$4" | cut -d- -f2)
test "$(uname -m)" = "$(if [ "$arch" = arm64 ]; then echo arm64; else echo x86_64; fi)"
app="$work/volume/Relink.app"
bin="$app/Contents/MacOS"
res="$app/Contents/Resources"
image="$out/Relink-macOS-$arch.dmg"
icons="$work/Relink.iconset"
mkdir -p "$bin" "$res" "$icons"
cp "$work/payload/Relink" "$work/payload/relink-cli" "$work/payload/"*.dylib "$bin/"
cp -R "$work/payload/Examples" "$work/payload/third-party" "$work/payload/docs" "$work/payload/"*.md "$res/"
test -f "$bin/libAvaloniaNative.dylib"
test -f "$bin/libSkiaSharp.dylib"
for size in 16 32 128 256 512; do
    twice=$((2 * size))
    sips -z "$size" "$size" docs/Relink.png --out "$icons/icon_${size}x${size}.png" >/dev/null
    sips -z "$twice" "$twice" docs/Relink.png --out "$icons/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$res/Relink.icns"
cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleDisplayName</key><string>Relink</string>
<key>CFBundleName</key><string>Relink</string>
<key>CFBundleExecutable</key><string>Relink</string>
<key>CFBundleIdentifier</key><string>com.github.la2o.Relink</string>
<key>CFBundleIconFile</key><string>Relink.icns</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>CFBundleVersion</key><string>$version</string>
<key>LSMinimumSystemVersion</key><string>15.0</string>
<key>NSHighResolutionCapable</key><true/>
<key>NSPrincipalClass</key><string>NSApplication</string>
<key>NSServices</key><array><dict>
<key>NSMenuItem</key><dict><key>default</key><string>What depends on this?</string></dict>
<key>NSMessage</key><string>inspect</string>
<key>NSPortName</key><string>Relink</string>
<key>NSSendFileTypes</key><array><string>public.item</string></array>
<key>NSRequiredContext</key><dict/>
</dict></array>
<key>NSDocumentsFolderUsageDescription</key><string>Check and repair links in projects you choose.</string>
<key>NSDesktopFolderUsageDescription</key><string>Check projects and files you choose on your desktop.</string>
<key>NSDownloadsFolderUsageDescription</key><string>Check files and projects you choose in Downloads.</string>
<key>NSRemovableVolumesUsageDescription</key><string>Check and copy media on drives you choose.</string>
</dict></plist>
EOF
plutil -lint "$app/Contents/Info.plist"
for binary in "$bin/"*.dylib "$bin/relink-cli"; do
    codesign --force --sign - --timestamp=none "$binary"
done
codesign --force --sign - --timestamp=none "$app"
codesign --verify --deep --strict --verbose=2 "$app"
ln -s /Applications "$work/volume/Applications"
hdiutil create -ov -volname Relink -srcfolder "$work/volume" -fs HFS+ -format UDZO "$image"
hdiutil verify "$image"
mount="$work/mount"
mkdir "$mount"
hdiutil attach -readonly -nobrowse -mountpoint "$mount" "$image"
trap 'hdiutil detach "$mount"' EXIT
test -L "$mount/Applications"
ditto "$mount/Relink.app" "$work/Installed Relink.app"
codesign --verify --deep --strict "$work/Installed Relink.app"
python3 packaging/unix/smoke.py "$work/Installed Relink.app/Contents/MacOS/Relink" "$work/Installed Relink.app/Contents/MacOS/relink-cli"
