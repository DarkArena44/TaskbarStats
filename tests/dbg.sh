. "$(dirname "$0")/desktop-mac.sh"
install "$1"; open_app; read -r x y w h <<< "$(windows)"
X=$((x+30)); Y=$((y+15)); log=shots/mac.log
t() { echo "--- $*" >> $log; "$@"; sleep 1.5; echo "count $(count)" >> $log; }
t "$tool" rightclick $X $Y; "$tool" escape; sleep 1
t "$tool" click $X $Y
t "$tool" rightclick $X $Y;  "$tool" escape; sleep 1
t "$tool" click 60 600
t "$tool" rightclick $X $Y;  shot menu; "$tool" escape; sleep 1
t "$tool" controlclick $X $Y; shot menu2; "$tool" escape; sleep 1
t osascript -e 'tell application "System Events" to get name of every process whose frontmost is true'
cat $log
