#!/bin/bash
# Builds dist/TaskbarStats-macOS.dmg (Apple processors) or, with "x64", dist/TaskbarStats-macOS-Intel.dmg.
# Needs macOS, the .NET 10 SDK and "pip3 install dmgbuild==1.6.5".
set -euo pipefail
cd "$(dirname "$0")"
cpu=${1:-arm64}; shift || true
name=TaskbarStats-macOS; [ "$cpu" = arm64 ] || name=TaskbarStats-macOS-Intel
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
work=dist/mac app=dist/mac/TaskbarStats.app
rm -rf "$work"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$work/app.iconset"

dotnet publish src/Desktop/TaskbarStats.Desktop.csproj -c Release -r "osx-$cpu" -o "$app/Contents/MacOS" --nologo "$@"
rm -rf "$app"/Contents/MacOS/*.dSYM
# The libraries come for both processors.
for file in "$app"/Contents/MacOS/*.dylib; do lipo "$file" -thin "${cpu/x64/x86_64}" -output "$file"; done
ls -l "$app/Contents/MacOS"

for size in 16 32 128 256; do
    sips -z $size $size installer/mac/icon.png --out "$work/app.iconset/icon_${size}x$size.png" > /dev/null
    [ $size = 256 ] || sips -z $((size * 2)) $((size * 2)) installer/mac/icon.png --out "$work/app.iconset/icon_${size}x$size@2x.png" > /dev/null
done
iconutil -c icns "$work/app.iconset" -o "$app/Contents/Resources/app.icns"
cp LICENSE "$app/Contents/Resources/"
installer/notices.sh "osx-$cpu" > "$app/Contents/Resources/THIRD-PARTY-NOTICES.txt"
sed "s/VERSION/$version/" installer/mac/Info.plist > "$app/Contents/Info.plist"

# Signed without an Apple account: enough to run, but the first start needs a permission.
codesign --force --sign - "$app"/Contents/MacOS/*.dylib
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

# macOS may still be looking at the new disk when it must be ejected.
dmgbuild --detach-retries 30 -s installer/mac/dmg.py -D app="$app" TaskbarStats "dist/$name.dmg"
ls -l "dist/$name.dmg"
