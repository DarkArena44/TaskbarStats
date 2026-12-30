#!/bin/bash
# Installs an old version by opening its file, then clicks its update button. Arguments: the old and the new AppImage.
. "$(dirname "$0")/desktop-linux.sh"
data=$XDG_DATA_HOME/TaskbarStats
python3 "$(dirname "$0")/server.py" "$2" 2> /dev/null & started="$started $!"
trap 'pkill -x TaskbarStats || true; kill $started 2> /dev/null || true' EXIT
"$1" &
for _ in $(seq 40); do sleep 0.5; [ "$(count)" = 1 ] && break; done
sleep 2
cmp -s "$1" "$data/TaskbarStats.AppImage" || fail 'The app did not install itself'
[ -f "$XDG_CONFIG_HOME/autostart/taskbarstats.desktop" ] || [ -f ~/.config/autostart/taskbarstats.desktop ] || fail 'It will not start with the session'
[ -f ~/.local/share/applications/taskbarstats.desktop ] && [ -f ~/.local/share/icons/hicolor/256x256/apps/taskbarstats.png ] || fail 'It is not in the menu'
echo 'ok: opening the file installs the app'
read -r x y _ h <<< "$(windows)"; old=$(pgrep -x TaskbarStats)
xdotool mousemove $((x + 40)) $((y + h / 2)) click 1; sleep 2
read -r x y w _ <<< "$(windows | awk '$4 > 200')"
xdotool mousemove $((x + w - 30)) $((y + 21)) click 1
for i in $(seq 60); do sleep 0.5; new=$(pgrep -x TaskbarStats || true); [ -n "$new" ] && ! grep -qw "$old" <<< "$new" && break; done
[ "$(wc -w <<< "$new")" = 1 ] && [ "$new" != "$old" ] || fail 'The update did not start the new version'
cmp -s "$2" "$data/TaskbarStats.AppImage" || fail 'The new version is not in place'
sleep 3; shot updated
[ "$(count)" = 1 ] || fail 'The new version does not show its strip'
echo "ok: updated in $((i / 2)) s"

read -r x y w h <<< "$(windows)"
xdotool mousemove $((x + 40)) $((y + h / 2)) click 3; sleep 1
read -r x y w h <<< "$(windows | awk '$4 > 90')"
xdotool mousemove $((x + 80)) $((y + h - 22)) click 1; sleep 2
pgrep -x TaskbarStats && fail 'It still runs after its removal'
[ ! -e "$data" ] && [ ! -e ~/.local/share/applications/taskbarstats.desktop ] || fail 'It left files behind'
echo 'ok: it removes itself'
