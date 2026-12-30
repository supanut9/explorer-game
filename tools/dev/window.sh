#!/bin/zsh
# window.sh <Stillwind.app> <new folder for pictures> [most seconds, 60] [width height, 2400 1500] [full screen 0|1] [what the robot does, "menus title"]
# Runs a finished game in a REAL window, without sound and with a save of its own, and says whether the island is on the screen.
# Nothing goes to a person before this was done and the pictures were looked at. Robots without a window lay world and interface on each other themselves:
# from 28 to 30 December every test passed while the picture on a real screen was first torn and then black.
#   IDLE=<s>    how long nobody must have touched the Mac (300)        LOCKED=1   also behind the lock screen
here=${0:A:h:h:h}; app=${1:A}; into=${2:A}; most=${3:-60}; w=${4:-2400}; h=${5:-1500}; full=${6:-0}; robot=${7:-menus title}
[ -d "$app" ] && [ -n "$2" ] || { sed -n 2,6p "$0"; exit 1; }
[ -e "$into" ] && { echo "$into exists already"; exit 1; }
idle() { ioreg -c IOHIDSystem | awk '/HIDIdleTime/ {print int($NF/1000000000); exit}'; }
locked() { ioreg -n Root -d1 | grep -q 'IOConsoleLocked" = Yes'; }
[ "$(idle)" -lt "${IDLE:-300}" ] && { echo "somebody was here $(idle) s ago: nothing done"; exit 2; }
[ -z "$LOCKED" ] && locked && { echo "the screen is locked: nothing done (LOCKED=1 works behind it)"; exit 2; }
ps -A -o comm= | grep -qE "Builds/(Play|Mac)/Stillwind.app/Contents/MacOS/Stillwind$" && { echo "somebody plays: nothing done"; exit 2; }
mkdir -p "$into/saves" "$here/Logs/dev"; D=com.explorergame.stillwind; was=$(mktemp); defaults export $D "$was"
echo '{"version":1,"master":0,"music":0,"effects":0,"ambience":0,"lookSpeed":1,"hints":true,"qualityChosen":true,"quality":1,"mouse":1}' > "$into/saves/stillwind-settings.json"
"$app/Contents/MacOS/Stillwind" -screen-fullscreen $full -screen-width $w -screen-height $h -logFile "$here/Logs/dev/window.log" -into "$into" -robot ${=robot} > /dev/null 2>&1 &
p=$!; t0=$(date +%s); busy=0
finish() { echo "$1"; kill -TERM $p; sleep 2; kill -0 $p 2>/dev/null && kill -KILL $p; }
while kill -0 $p 2>/dev/null; do
  sleep 0.5; t=$(( $(date +%s) - t0 ))
  [ $t -gt $most ] && { finish "stopped after $most s"; break; }
  if [ $t -gt 8 ] && [ "$(idle)" -lt 1 ]; then busy=$((busy + 1)); else busy=0; fi # the start of the game itself counts as one touch
  [ $busy -ge 6 ] && { finish "somebody is at the Mac: closed"; break; }
done
defaults import $D "$was" # the player's own window stays as it was
python3 - "$into" <<'P'
import sys, glob, numpy as np
from PIL import Image
bad = n = 0
for f in sorted(glob.glob(sys.argv[1] + '/*.jpg')):
    a = np.asarray(Image.open(f).convert('L')); n += 1; dark = (a < 6).mean()
    if dark > 0.4: bad += 1
    print(f"{f.split('/')[-1]}  {a.shape[1]}x{a.shape[0]}  black {dark:.0%}{'  <-- MOSTLY BLACK' if dark > 0.4 else ''}")
print(f"{n} pictures, {bad} of them mostly black. Now look at them." if n else "NO PICTURES: read Logs/dev/window.log")
sys.exit(1 if bad or not n else 0)
P
