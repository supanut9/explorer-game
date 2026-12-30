#!/bin/zsh
# A robot plays the game in the background Editor. Its notes and pictures go to Logs/dev/pictures/<folder>.
#   robot.sh journey <folder> "windmill,stones,sluice,tree,bell,lighthouse,whale"   walks and glides with stick and buttons only (WALK=False: takes short cuts)
#   robot.sh touch   <folder> "Swing,Seat"      uses one of every kind of thing ("*" for all)
#   robot.sh toys    <folder> "*"               plays with the toys
#   robot.sh moods   <folder> "name x z yaw hour weather walk wait, ..."            goes to places at an hour, takes pictures
#   robot.sh visit   <folder> "wren,sea,whale"  knocks at doors, uses the rooms, rides a dolphin, climbs on the whale ("*" for everything)
#   robot.sh menus   <folder> new|thai|again|title|pad                                 goes through the menus with real key presses
#   robot.sh scenes  <folder> "run,glide,row"   films short scenes, a picture for every frame (TrailerBot lists them; SIZE="1920 1080", STEP=15 for a rehearsal)
#   robot.sh films   <folder> "windmill,bell"   plays these legs and keeps every frame of the game's own films
# After that: the most seconds it may take. AWAKE=1 wakes all landmarks first, THAI=1 plays in Thai, CALM=1 with less camera movement, WORDS=True shows prompts and cards in the pictures of "touch".
D=${0:A:h}; P=${D:h:h}; kind=$1; folder=$2; what=${3:-*}; most=${4:-150}
[ -z "$folder" ] && { sed -n 2,11p $0; exit 1; }
O=$P/Logs/dev/pictures/$folder; T=$P/Logs/dev/saves/$folder
[ -e $O ] && [ "$what" != again ] && { echo "There are pictures in $O already. Take another name."; exit 1; }
u() { $D/unity.sh "$@"; }
u state | grep -q "failed=True" && { echo "The code does not compile."; exit 1; }
mkdir -p $O $T
u leave > /dev/null || { u state; exit 3; }
if [ $kind = menus ]; then u Bot.Quick False > /dev/null; u Bot.Saves $T > /dev/null; else u Bot.Quick True > /dev/null; fi
u mark; u play $([ $kind = menus ] && echo 0.2 || echo 3) > /dev/null
[ "$1" = menus ] && THAI= # there "thai" is a part of its own: the robot begins in English and presses the tag
[ -n "$THAI" ] && { u set Stillwind.Settings.Language 1; u Stillwind.Settings.Notify; } > /dev/null
[ -n "$AWAKE" ] && u Bot.WakeAll > /dev/null
[ -n "$CALM" ] && u set Stillwind.Comfort.CalmCamera True > /dev/null
[ "$what" = "*" ] && [ $kind = journey ] && what="windmill,stones,sluice,tree,bell,lighthouse,whale"
case $kind in
  journey) u Bot.Journey "$what" ${WALK:-True} | head -1; u Shots.Every $O ${EVERY:-20} ${=SIZE:-640 400} > /dev/null;; # seconds of game time between two pictures, and their size
  touch) u Bot.Touch $O "$what" 0 1000 ${WORDS:-False} | head -1;;
  toys) u Bot.Toys $O "$what" | head -1;;
  visit) u Bot.Visit $O "$what" ${=SIZE:-640 400} | head -1;;
  moods) u Bot.Moods $O "$what" | head -1 | cut -c1-100;;
  menus) [ "$what" = "*" ] && what=new; u Bot.Menus $O $what ${=SIZE:-1280 800} | head -1;;
  scenes) u FilmRoll.Scenes $O "$what" ${STEP:-1} ${=SIZE:-1920 1080} | head -1;;
  films) u FilmRoll.Films $O "$what" ${WALK:-False} ${STEP:-1} ${=SIZE:-1920 1080} | head -1;;
  *) echo "What is \"$kind\"?"; exit 1;;
esac
began=$(date +%s)
while true; do
  sleep 2; notes=$(u Bot.JourneyState 2>&1)
  case "$notes" in *DONE*) break;; *"no player"*) (( $(date +%s) - began > 20 )) && { echo "There is no player in this scene."; break; };; *"not running"*|*"has stopped"*) echo "$notes"; exit 3;; esac
  (( $(date +%s) - began > most )) && { echo "out of time after $most s"; break; }
done
[ -n "$THAI" ] && notes="$notes
shown without Thai: $(u Bot.English)"
echo "$notes" > $O/notes.txt; echo "$notes" | cut -c1-240
[ $kind = scenes -o $kind = films ] && u FilmRoll.Notes
u errors 8
u Shots.UiOff > /dev/null; u leave > /dev/null
[ $kind = menus ] && { u Bot.Saves > /dev/null; u Bot.Quick True > /dev/null; }
echo "pictures: $O"
