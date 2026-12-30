#!/bin/bash
# Installs an old version, then clicks its update button. Arguments: the old and the new disk image.
. "$(dirname "$0")/desktop-mac.sh"
rm -rf /Applications/TaskbarStats.app "$data" "$agent"
python3 "$(dirname "$0")/server.py" "$2" 2> /dev/null & server=$!
trap 'kill $server; pkill -x TaskbarStats || true' EXIT
install "$1"
from=$(version)
open_app
plutil -lint -s "$agent" || fail 'It will not start with the session'
[ "$(plutil -extract ProgramArguments.0 raw "$agent")" = /Applications/TaskbarStats.app/Contents/MacOS/TaskbarStats ] || fail 'The start with the session opens something else'
echo 'ok: the app starts and installs itself'
read -r x y w h <<< "$(windows)"; old=$(pgrep -x TaskbarStats)
"$tool" click $((x + w * 11 / 100)) $((y + h / 2)); sleep 2
read -r x y w _ <<< "$(windows | awk '$4 > 200')"
"$tool" click $((x + w - 30)) $((y + 21))
for i in $(seq 90); do sleep 0.5; new=$(pgrep -x TaskbarStats || true); [ -n "$new" ] && ! grep -qw "$old" <<< "$new" && break; done
[ "$(wc -w <<< "$new" | tr -d ' ')" = 1 ] && [ "$new" != "$old" ] || fail 'The update did not start the new version'
[ "$(version)" != "$from" ] || fail 'The new version is not in place'
codesign --verify --deep --strict /Applications/TaskbarStats.app || fail 'The new version is damaged'
for _ in $(seq 20); do sleep 0.5; [ "$(count)" = 1 ] && break; done; shot updated
[ "$(count)" = 1 ] || fail 'The new version does not show its strip'
echo "ok: updated from $from to $(version) in $((i / 2)) s"
