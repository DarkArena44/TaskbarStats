#!/bin/bash
# Starts the Linux app on a desktop, clicks every item of the strip and takes screenshots. Argument: the program.
. "$(dirname "$0")/desktop-linux.sh"
"$1" & app=$!
trap 'kill $app $started 2> /dev/null || true' EXIT
sleep 8
read -r x y w h <<< "$(windows)"
echo "Strip: $x,$y $w x $h"
[ "$w" -ge 390 ] || fail 'The strip does not use the room it has'
[ "$y" -ge 1030 ] || fail 'The strip is not on the panel'
pid=$(pgrep -n -x TaskbarStats)
cpu() { awk '{print $14 + $15}' "/proc/$pid/stat"; }
before=$(cpu); sleep 10; after=$(cpu)
echo "Idle: $(( (after - before) / 10 )) % of one core, $(awk '/RssAnon/ {print int($2 / 1024)}' "/proc/$pid/status") MB private memory"
shot bar
at() { xdotool mousemove $((x + w * $1 / 100)) $((y + h / 2)); }
for item in cpu:11 ram:28 disk:46 net:70 gpu:91; do
    at "${item#*:}"; xdotool click 1; sleep 3; shot "${item%:*}"
    [ "$(count)" = 2 ] || fail "Panel ${item%:*} did not open"
    echo "ok: ${item%:*} opens"
done
xdotool click 1; sleep 1
[ "$(count)" = 1 ] || fail 'A second click did not close the panel'
echo 'ok: a second click closes the panel'

xmessage -geometry +300+200 'A window' & other=$!
sleep 1; at 11; xdotool click 1; sleep 1.5
[ "$(count)" = 2 ] || fail 'The panel did not open over a window'
xdotool mousemove 330 215 click 1; sleep 1
[ "$(count)" = 1 ] || fail 'A click elsewhere did not close the panel'
echo 'ok: a click elsewhere closes the panel'

at 11; xdotool click 3; sleep 1; shot menu
[ "$(count)" = 2 ] || fail 'The menu did not open'
xdotool key Escape; sleep 1
[ "$(count)" = 1 ] || fail 'Escape did not close the menu'
echo 'ok: the menu opens and closes'

wmctrl -r xmessage -b add,fullscreen; wmctrl -a xmessage; sleep 2; shot fullscreen
[ "$(count)" = 0 ] || fail 'The strip covers a full screen window'
kill $other; sleep 2
[ "$(windows)" = "$x $y $w $h" ] || fail 'The strip did not come back'
echo 'ok: the strip leaves full screen windows alone'

at 11; xdotool mousedown 1; xdotool mousemove_relative --sync -- -200 -100; xdotool mousemove_relative --sync -- -200 -100; sleep 0.5; xdotool mouseup 1; sleep 1.5
read -r x2 y2 _ _ <<< "$(windows)"; shot moved
echo "Moved to $x2,$y2"
[ "$(count)" = 1 ] && [ "$x2" -lt $((x - 300)) ] && [ "$y2" -lt $((y - 150)) ] || fail 'The strip does not follow the mouse'
echo 'ok: the strip can be moved'
kill -0 $app || fail 'The app stopped'
