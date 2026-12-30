#!/bin/bash
# Builds dist/TaskbarStats-Linux.AppImage. Needs the .NET 10 SDK, curl and squashfs-tools.
set -euo pipefail
cd "$(dirname "$0")"
runtime=https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
runtime_sha=2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d
work=dist/linux app=dist/linux/AppDir
rm -rf "$work"; mkdir -p "$app/usr/bin"

dotnet publish src/Desktop/TaskbarStats.Desktop.csproj -c Release -r linux-x64 -o "$app/usr/bin" --nologo "$@"
cp installer/linux/taskbarstats.png "$app/usr/bin/"
cp installer/linux/taskbarstats.png "$app/"
cp installer/linux/taskbarstats.desktop "$app/"
cp LICENSE "$app/"
installer/notices.sh linux-x64 > "$app/THIRD-PARTY-NOTICES.txt"
cat > "$app/AppRun" <<'X'
#!/bin/sh
exec "$APPDIR/usr/bin/TaskbarStats" "$@"
X
chmod +x "$app/AppRun"

# An AppImage is a small program followed by the compressed files.
curl -sSfL "$runtime" -o "$work/runtime"
echo "$runtime_sha  $work/runtime" | sha256sum -c --quiet
mksquashfs "$app" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -quiet -no-progress
cat "$work/runtime" "$work/files" > dist/TaskbarStats-Linux.AppImage
chmod +x dist/TaskbarStats-Linux.AppImage
rm -rf "$work"
ls -l dist/TaskbarStats-Linux.AppImage
