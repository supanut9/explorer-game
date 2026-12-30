#!/bin/zsh
# Plays the game step by step, from pictures alone. The game stands still while you think.
#   play.sh start <folder> [Stillwind.app [folder with a saved game]]   begins at the title of a new game, in the Editor or in a finished app (without a window)
#   play.sh "W 2"              holds W for two seconds, then shows a picture
#   play.sh "W+Shift 3 200 0"  runs for three seconds and moves the mouse 200 to the right meanwhile (the last number is up)
#   play.sh "E; - 1; LMB 0.5"  presses E, waits a second, holds the left mouse button for half a second
#   play.sh "@640,400; @640,400+LMB"  points at a place in the picture (1280 x 800, from the upper left corner) and clicks there
#   play.sh stop
# Keys: letters, Up Down Left Right, Space, Shift, Ctrl, Tab, Enter, Esc, LMB, RMB, "-" for none. Pictures: Logs/dev/pictures/<folder>.
D=${0:A:h}; P=${D:h:h}
u() { local a r; a=$($D/unity.sh "$@"); r=$?; echo "${a%%$'\n'*}"; return $r; } # the first line is the answer, the second one the time it took
[ -z "$1" ] && { sed -n 2,8p $0; exit 1; }
A=$P/Logs/dev/guest_app.txt # process and folder of a finished app that a guest plays
sheet() { # folder, number of the move
  local b
  b=($1/${2}_*.jpg(N)); b=(${b:#*_between.jpg})
  (( $#b > 1 )) && { python3 $D/sheet.py $1/${2}_between.jpg $(( $#b < 4 ? $#b : 4 )) 400 $b > /dev/null; echo "on the way (one picture a second): $1/${2}_between.jpg"; }
  echo "now: $1/$2.jpg"
}
if [ -e $A ]; then
  G=($(<$A)); O=$G[2]
  answer() {
    local i s
    for (( i = 0; i < 1800; i++ )); do
      [ -e $O/answer.txt ] && { s=$(<$O/answer.txt); rm $O/answer.txt; case "$s" in *.jpg) sheet $O ${s:r}; return 0;; *) echo "$s"; return 1;; esac; }
      kill -0 $G[1] 2>/dev/null || { echo "the game is gone, its log is $O/log.txt"; return 3; }
      sleep 0.1
    done
    echo "no answer for three minutes"; return 3
  }
  case $1 in
    start) kill -0 $G[1] 2>/dev/null && { echo "somebody plays in $O already"; exit 1; }; rm $A;;
    stop) echo stop > $O/move.new; mv $O/move.new $O/move.txt; answer > /dev/null; sleep 2; kill -0 $G[1] 2>/dev/null && kill $G[1]; rm $A; echo stopped; exit 0;;
    first) answer; exit $?;;
    *) echo "$*" > $O/move.new; mv $O/move.new $O/move.txt
       while [ -e $O/move.txt ] && kill -0 $G[1] 2>/dev/null; do sleep 0.1; done # taken, and an answer that a cut-off call left behind is gone
       answer; exit $?;;
  esac
fi
if [ "$1" = start ] && [ -n "$3" ]; then
  O=$P/Logs/dev/pictures/$2; E=${3:A}/Contents/MacOS/Stillwind
  [ -e $O ] && { echo "There are pictures in $O already. Take another name."; exit 1; }
  [ -x $E ] || { echo "There is no game in $3."; exit 1; }
  mkdir -p $O/saves
  [ -n "$4" ] && cp $4/stillwind-*.json $O/saves/
  nohup $E -batchmode -screen-width 1440 -screen-height 900 -logFile $O/log.txt -into $O -robot guest - > /dev/null 2>&1 &
  echo $! $O > $A
  exec $D/play.sh first
fi
seen() {
  local s i
  for (( i = 0; i < 600; i++ )); do s=$(u Guest.Seen 2>&1); [ "$s" = busy ] || break; sleep 0.15; done
  case "$s" in */*.jpg) ;; *) echo "$s"; return 3;; esac
  sheet ${s:h} ${s:t:r}
}
case $1 in
  start)
    O=$P/Logs/dev/pictures/$2; T=$P/Logs/dev/saves/$2
    [ -z "$2" ] && { echo "start <folder>"; exit 1; }
    [ -e $O ] && { echo "There are pictures in $O already. Take another name."; exit 1; }
    mkdir -p $O $T; u leave > /dev/null || exit 3
    u Bot.Quick False > /dev/null; u Bot.Saves $T > /dev/null
    u play 0.2 > /dev/null; u Guest.Begin $O > /dev/null; seen;;
  stop) u Shots.UiOff > /dev/null; u leave > /dev/null; u Bot.Saves > /dev/null; u Bot.Quick True > /dev/null; echo stopped;;
  *) a=$(u Guest.Do "$*"); case "$a" in <->) seen;; *) echo "$a"; exit 1;; esac;;
esac
