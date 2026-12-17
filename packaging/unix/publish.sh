#!/usr/bin/env bash
set -euo pipefail
rid=$1
case "$rid" in
    osx-arm64|osx-x64|linux-x64) ;;
    *) echo "Unsupported platform $rid" >&2; exit 1 ;;
esac
mkdir -p artifacts
out="$(pwd -P)/artifacts"
work=$(mktemp -d "$out/build-$rid-XXXXXX")
payload="$work/payload"
mkdir -p "$payload"
version=$(python3 -c 'import xml.etree.ElementTree as et; print(et.parse("Directory.Build.props").findtext(".//Version"))')
for project in Relink.Desktop Relink.Cli; do
    dotnet publish "src/$project" -c Release -r "$rid" -o "$work/$project" --self-contained true \
        -p:PublishAot=true -p:DebugType=None -p:ILLinkTreatWarningsAsErrors=true -warnaserror
done
cp "$work/Relink.Desktop/Relink" "$work/Relink.Cli/relink-cli" "$payload/"
cp -R "$work/Relink.Desktop/Examples" third-party docs README.md LICENSE.md CLA.md CONTRIBUTING.md COMMERCIAL.md "$payload/"
test -f "$payload/Examples/Projects/Trailer.prproj"
chmod 755 "$payload/Relink" "$payload/relink-cli"
python3 - "$rid" "$payload" <<'PY'
import json,sys,shutil
from pathlib import Path
rid,payload=sys.argv[1:]
target=Path(payload)/'third-party'
assets=json.loads(Path("src/Relink.Desktop/obj/project.assets.json").read_text())
packages=Path(next(iter(assets["packageFolders"])))
runtime="microsoft.netcore.app.runtime.nativeaot."+rid
for name in [runtime,"skiasharp.nativeassets."+("linux" if rid.startswith("linux") else "macos"),
             "harfbuzzsharp.nativeassets."+("linux" if rid.startswith("linux") else "macos")]:
    for path in (packages/name).glob("*/*"):
        if path.is_file() and path.name.upper().startswith(("LICENSE", "THIRD-PARTY-NOTICES")):
            shutil.copy2(path,target/(name+"-"+path.name))
assert list(target.glob(runtime+"-LICENSE*")), "Native runtime license missing"
PY
case "$rid" in
    linux-*)
        cp "$work/Relink.Desktop/"*.so "$payload/"
        bash packaging/unix/linux.sh "$work" "$out" "$version" ;;
    osx-*)
        cp "$work/Relink.Desktop/"*.dylib "$payload/"
        bash packaging/unix/macos.sh "$work" "$out" "$version" "$rid" ;;
esac
