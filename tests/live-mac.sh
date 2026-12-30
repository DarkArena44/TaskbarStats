#!/bin/bash
# Installs the disk image, starts the app, clicks every item of the strip and takes screenshots. Argument: the disk image.
. "$(dirname "$0")/desktop-mac.sh"
install "$1"
open_app
read -r x y w h <<< "$(windows)"
echo "Strip: $x,$y $w x $h on a screen of $screen, below $edge"
middle=$((2 * x + w - screen))
[ "${middle#-}" -le 2 ] || fail 'The strip is not in the middle'
[ "$y" = "$edge" ] || fail 'The strip is not at the top'
pid=$(pgrep -n -x TaskbarStats)
seconds() { ps -o time= -p "$pid" | awk -F'[:.]' '{print $1 * 6000 + $2 * 100 + $3}'; }
sleep 3; before=$(seconds); sleep 10; after=$(seconds)
echo "Idle: $(( (after - before) / 10 )) % of one core, $(( $(ps -o rss= -p "$pid") / 1024 )) MB"
shot bar
at() { echo "$((x + w * $1 / 100)) $((y + h / 2))"; }
for item in cpu:11 ram:28 disk:46 net:70 gpu:91; do
    "$tool" click $(at "${item#*:}"); sleep 4; shot "${item%:*}"
    [ "$(count)" = 2 ] || fail "Panel ${item%:*} did not open"
    echo "ok: ${item%:*} opens"
done
read -r _ top _ _ <<< "$(windows | awk '$4 > 200')"
[ "$top" -ge $((y + h)) ] || fail 'The panel does not open under the strip'
"$tool" click $(at 91); sleep 1
[ "$(count)" = 1 ] || fail 'A second click did not close the panel'
echo 'ok: a second click closes the panel'
"$tool" click $(at 11); sleep 1.5
[ "$(count)" = 2 ] || fail 'The panel did not open again'
"$tool" click 60 $((edge + 500)); sleep 1.5
[ "$(count)" = 1 ] || fail 'A click elsewhere did not close the panel'
echo 'ok: a click elsewhere closes the panel'
"$tool" rightclick $(at 11); sleep 1.5; shot menu
[ "$(count)" = 2 ] || fail 'The menu did not open'
"$tool" escape; sleep 1.5
[ "$(count)" = 1 ] || fail 'Escape did not close the menu'
echo 'ok: the menu opens and closes'
kill "$pid"
