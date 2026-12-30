# A Linux desktop without screen, for the tests: XFCE's windows and panel. Source it.
set -euo pipefail
export DISPLAY=:77 XDG_CONFIG_HOME=$PWD/shots/config XDG_DATA_HOME=${XDG_DATA_HOME:-$HOME/.local/share}
mkdir -p shots "$XDG_CONFIG_HOME/xfce4/xfconf/xfce-perchannel-xml"
cat > "$XDG_CONFIG_HOME/xfce4/xfconf/xfce-perchannel-xml/xfce4-panel.xml" <<'X'
<?xml version="1.0" encoding="UTF-8"?>
<channel name="xfce4-panel" version="1.0">
  <property name="configver" type="int" value="2"/>
  <property name="panels" type="array">
    <value type="int" value="1"/>
    <property name="panel-1" type="empty">
      <property name="position" type="string" value="p=10;x=960;y=1060"/>
      <property name="length" type="uint" value="100"/>
      <property name="position-locked" type="bool" value="true"/>
      <property name="size" type="uint" value="44"/>
      <property name="plugin-ids" type="array">
        <value type="int" value="1"/><value type="int" value="2"/><value type="int" value="3"/><value type="int" value="4"/>
      </property>
    </property>
  </property>
  <property name="plugins" type="empty">
    <property name="plugin-1" type="string" value="applicationsmenu"/>
    <property name="plugin-2" type="string" value="tasklist"/>
    <property name="plugin-3" type="string" value="separator"><property name="expand" type="bool" value="true"/></property>
    <property name="plugin-4" type="string" value="clock"/>
  </property>
</channel>
X
Xvfb :77 -screen 0 1920x1080x24 > /dev/null 2>&1 & started=$!
sleep 1
dbus-run-session -- sh -c 'xfwm4 --compositor=on & xsetroot -solid "#2d5a7b"; exec xfce4-panel' > shots/desktop.log 2>&1 & started="$started $!"
trap 'kill $started 2> /dev/null || true' EXIT
sleep 5
shot() { import -window root "shots/linux-$1.png"; }
# Position and size of the windows of the app that are shown: "x y width height".
windows() { for w in $(xdotool search --onlyvisible --class TaskbarStats 2> /dev/null); do eval "$(xdotool getwindowgeometry --shell "$w")"; [ "$WIDTH" -gt 50 ] && echo "$X $Y $WIDTH $HEIGHT"; done; true; }
count() { windows | wc -l; }
fail() { echo "::error::$1"; shot failed; exit 1; }
