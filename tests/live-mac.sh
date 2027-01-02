#!/bin/bash
# Installs the disk image, starts the app, clicks every item of the strip and takes screenshots. Argument: the disk image.
. "$(dirname "$0")/desktop-mac.sh"
install "$1"
# For the cleaning: what remains of a closed app, and an app that works for this script.
echo 'int pause(void); int main(void) { return pause(); }' > "$tool-idle.c"
for name in left held; do
    mkdir -p "$HOME/Applications/Tbs-$name.app/Contents/MacOS"
    clang -Wno-implicit-function-declaration "$tool-idle.c" -o "$HOME/Applications/Tbs-$name.app/Contents/MacOS/tbs-$name"
done
("$HOME/Applications/Tbs-left.app/Contents/MacOS/tbs-left" > /dev/null 2>&1 &)
"$HOME/Applications/Tbs-held.app/Contents/MacOS/tbs-held" & held=$!
started=$SECONDS
# Not the desktop: there, a click makes macOS put the windows aside.
open -a TextEdit README.md
for _ in $(seq 20); do sleep 0.5; read -r ox oy ow oh <<< "$("$tool" windows TextEdit | head -1)"; [ -n "$oh" ] && break; done
[ -n "$oh" ] || fail 'TextEdit has no window'
open_app
read -r x y w h <<< "$(windows)"
echo "Strip: $x,$y $w x $h on a screen of $screen, below $edge"
middle=$((2 * x + w - screen))
[ "$middle" -ge -2 ] && { [ "$middle" -le 2 ] || [ "$screen" -lt 1600 ]; } || fail 'The strip is not in the middle, or right of it on a small screen'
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
    echo "ok: ${item%:*} opens, focus: $("$tool" front)"
done
read -r _ top _ _ <<< "$(windows | awk '$4 > 200')"
[ "$top" -ge $((y + h)) ] || fail 'The panel does not open under the strip'
"$tool" click $(at 91); sleep 1
[ "$(count)" = 1 ] || fail 'A second click did not close the panel'
echo 'ok: a second click closes the panel'
"$tool" click $(at 11); sleep 1.5
[ "$(count)" = 2 ] || fail 'The panel did not open again'
"$tool" click $((ox + 20)) $((oy + oh - 20)); sleep 1.5
[ "$(count)" = 1 ] || fail 'A click elsewhere did not close the panel'
echo 'ok: a click elsewhere closes the panel'
"$tool" rightclick $(at 11); sleep 1.5; shot menu
[ "$(count)" = 2 ] || fail 'The menu did not open'
"$tool" escape; sleep 1.5
[ "$(count)" = 1 ] || fail 'Escape did not close the menu'
"$tool" controlclick $(at 11); sleep 1.5
[ "$(windows | awk '$4 > 40 && $4 < 200' | wc -l | tr -d ' ')" = 1 ] || fail 'A click with the control key did not open the menu'
"$tool" escape; sleep 1
echo 'ok: the menu opens and closes'
# The cross on the line of a program ends it, and a second click must not end the next one. This one uses three processors, so it is on the first line, and it does not listen.
echo '#include <pthread.h>
#include <signal.h>
void *work(void *p) { for (;;) __asm__(""); }
int pause(void);
int main(int n, char **a) { pthread_t t; signal(SIGTERM, SIG_IGN); if (n > 1) return pause(); pthread_create(&t, 0, work, 0); pthread_create(&t, 0, work, 0); work(0); }' > "$tool-busy.c"
# An app with two processes, which have one line together.
app="$HOME/Applications/Tbs-busy.app/Contents/MacOS"; mkdir -p "$app"
clang "$tool-busy.c" -o "$app/tbs-busy"
"$app/tbs-busy" & busy=$!
"$app/tbs-busy" part & part=$!
sleep 5; "$tool" click $(at 11); sleep 2; "$tool" down; sleep 1
read -r px py pw ph <<< "$(windows | awk '$4 > 200')"
"$tool" click $((px + 150 * pw / 296)) $((py + ph - 173 * pw / 296)); sleep 2; shot line
kill -0 "$busy" || fail 'A click beside the cross ended a program'
"$tool" move $((px + 279 * pw / 296)) $((py + ph - 173 * pw / 296)); sleep 2; shot cross
"$tool" click $((px + 279 * pw / 296)) $((py + ph - 173 * pw / 296)); sleep 0.3; "$tool" click $((px + 279 * pw / 296)) $((py + ph - 173 * pw / 296)); sleep 1; shot ended; sleep 4
if kill -0 "$busy" 2> /dev/null || kill -0 "$part" 2> /dev/null; then kill -9 "$busy" "$part"; fail 'The cross did not end the whole program'; fi
[ "$(count)" = 2 ] || fail 'The panel closed with the program'
"$tool" escape; sleep 1
echo 'ok: the cross ends a program'
# The cleaning ends what remains of a closed app, and nothing else.
pgrep -x tbs-left && pgrep -x tbs-held || fail 'The apps for the cleaning do not run'
while [ $((SECONDS - started)) -lt 65 ]; do sleep 1; done
"$tool" click $(at 28); sleep 2; shot ram-before
read -r px py pw ph <<< "$(windows | awk '$4 > 200')"
"$tool" click $((px + 255 * pw / 296)) $((py + 304 * pw / 296)); sleep 1; shot cleaning
for n in 1 2 3 4; do sleep 2; shot "cleaned$n"; done
pgrep -x tbs-left && fail 'The cleaning left a closed app'
kill "$held" || fail 'The cleaning ended an app in use'
"$tool" escape; sleep 1
echo 'ok: the cleaning ends what remains of a closed app'
"$tool" click $((ox + 20)) $((oy + oh - 20)); sleep 1
"$tool" fullscreen; sleep 4; shot full
[ "$(count)" = 0 ] || fail 'The strip stays over an app in full screen without its menu bar'
"$tool" top $((x - 40)); sleep 1.5; shot fullmenu
[ "$(count)" = 1 ] || fail 'The strip does not come with the menu bar in full screen'
"$tool" click $(at 11); sleep 2; shot fullpanel
[ "$(count)" = 2 ] || fail 'The panel does not open in full screen'
"$tool" escape; sleep 1
"$tool" click $((x - 40)) $((h + 200)); sleep 1; "$tool" fullscreen; sleep 4
[ "$(count)" = 1 ] || fail 'The strip did not come back'
echo 'ok: the strip comes with the menu bar in full screen'
if clang -fobjc-arc -framework Foundation -framework CoreGraphics -undefined dynamic_lookup "$(dirname "$0")/screen.m" -o "$tool-screen"; then
    "$tool-screen" > shots/screen.log 2>&1 & second=$!
    trap 'kill "$second" 2> /dev/null || true' EXIT
    sleep 6; "$tool" screens; windows; shot screens
    n=$("$tool" screens | wc -l | tr -d ' ')
    [ "$(count)" = "$n" ] || fail "Not one strip on each of the $n screens"
    echo "ok: one strip on each of the $n screens"
    kill "$second"; sleep 4
    [ "$(count)" = 1 ] || fail 'A strip is left from the second screen'
fi
kill "$pid"
