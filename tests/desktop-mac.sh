# Tools of the macOS tests. Source it.
set -euo pipefail
mkdir -p shots
tool=$(mktemp -d)/mac
swiftc "$(dirname "$0")/mac.swift" -o "$tool"
data="$HOME/Library/Application Support/TaskbarStats"
agent="$HOME/Library/LaunchAgents/io.github.darkarena44.taskbarstats.plist"
read -r screen _ edge <<< "$("$tool" screen)"
shot() { screencapture -x "shots/mac-$1.png" || true; }
windows() { "$tool" windows; }
count() { windows | wc -l | tr -d ' '; }
fail() { echo "::error::$1"; windows; "$tool" front; cat shots/mac.log; shot failed; exit 1; }
# Mounts a disk image and copies its app in place, as the user does with the mouse.
install() {
    hdiutil attach -nobrowse -quiet -mountpoint "$RUNNER_TEMP/disk" "$1"
    [ -L "$RUNNER_TEMP/disk/Applications" ] || fail 'The disk image does not lead to Applications'
    ditto "$RUNNER_TEMP/disk/TaskbarStats.app" /Applications/TaskbarStats.app
    hdiutil detach -quiet "$RUNNER_TEMP/disk"
}
open_app() {
    open --stderr "$PWD/shots/mac.log" /Applications/TaskbarStats.app
    for _ in $(seq 40); do sleep 0.5; [ "$(count)" = 1 ] && break; done
    sleep 3
}
version() { plutil -extract CFBundleShortVersionString raw /Applications/TaskbarStats.app/Contents/Info.plist; }
