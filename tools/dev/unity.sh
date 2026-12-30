#!/bin/zsh
# Drives a Unity Editor that has no window, through small text files (the other end is Assets/Game/Editor/Stillwind/Remote.cs).
# How to use it: README.md in this folder.
P=${0:A:h:h:h}; W=$P/Logs/dev; L=$W/editor.log
V=$(sed -n 's/^m_EditorVersion: //p' $P/ProjectSettings/ProjectVersion.txt)
U=${UNITY:-/Applications/Unity/Hub/Editor/$V/Unity.app/Contents/MacOS/Unity}
mkdir -p $W/remote $W/pictures
R=$(cat $W/remote/now.txt 2>/dev/null) # the folder the running Editor listens to

# an AI in a sandbox may not touch other programs: "not permitted" means that Unity is there
alive() { [ -f $W/pid.txt ] && { kill -0 $(cat $W/pid.txt) 2>/dev/null || kill -0 $(cat $W/pid.txt) 2>&1 | grep -qi "not permitted"; }; }
state() { cat $R/state.txt 2>/dev/null; }

# Hands over a command and waits for the answer.
ask() {
  alive || { echo "Unity is not running. Start it with: tools/dev/unity.sh start"; return 3; }
  local n=$(date +%s)-$RANDOM i
  printf '%s\n' "$@" > $R/$n.part && mv $R/$n.part $R/$n.cmd
  for (( i = 0; i < ${WAIT:-120} * 5; i++ )); do
    [ -f $R/$n.out ] && { cat $R/$n.out; return 0; }
    alive || { echo "Unity has stopped. Its last words are in $L"; return 3; }
    sleep 0.2
  done
  echo "no answer after ${WAIT:-120} seconds"; return 2
}

# Waits until Unity has nothing left to import or compile.
calm() {
  local i
  for (( i = 0; i < ${1:-120} * 2; i++ )); do
    alive || return 3
    [[ $(state) == *"compiling=False updating=False"* ]] && (( $(date +%s) - $(stat -f %m $R/state.txt) < 3 )) && return 0
    sleep 0.5
  done
  return 2
}

# On a full disk Unity goes on and leaves files with nothing in them, without a word.
room() {
  local free=$(df -k $P | awk 'NR == 2 {print int($4 / 1024)}')
  (( free >= ${ROOM:-2500} )) && return 0
  echo "Only $free MB are free on the disk. Make room first (at least ${ROOM:-2500} MB); a second Editor alone can take several GB."; return 4
}

mark() { wc -l < $L | tr -d ' ' > $W/mark.txt; }
since() { tail -n +$(( $(cat $W/mark.txt 2>/dev/null || echo 0) + 1 )) $L; }

case $1 in start|check|test|WorldBuilder.*|Builder.*|PipelineSetup.*) room || exit 4;; esac

case $1 in
  start)
    alive && { echo "already running"; exit 0; }
    [ -x $U ] || { echo "Unity $V is not installed here: $U"; exit 1; }
    R=$W/remote/$(date +%Y%m%d_%H%M%S); mkdir -p $R; echo $R > $W/remote/now.txt
    SW_REMOTE=$R nohup nice -n 6 $U -batchmode -projectPath $P -logFile $L > /dev/null 2>&1 &
    echo $! > $W/pid.txt
    if calm ${2:-1200}; then echo "Unity is ready"; else echo "Unity did not start. Is the project open in another window?"; tail -4 $L | cut -c1-200; exit 1; fi;;
  stop) alive && ask quit;;
  state) if alive; then state; echo; else echo "not running"; fi;;
  calm) calm ${2:-120};;
  mark) mark;;
  errors) # what went wrong since the last mark
    since | grep -aE "error CS|Shader error|Exception:|Assertion failed" | sort | uniq -c | sort -rn | cut -c1-260 | head -${2:-20};;
  check) # takes in changed files and says whether everything compiles
    ask stop > /dev/null || exit 3
    calm 60; mark; WAIT=600 ask refresh > /dev/null; sleep 2; calm 600
    if [[ $(state) == *"failed=True"* ]]; then echo "DOES NOT COMPILE"; since | grep -a "error CS" | sort -u | cut -c1-260 | head -12; exit 1; fi
    echo "compiles";;
  play)
    ask SceneManagement.EditorSceneManager.OpenScene ${SCENE:-Assets/Scenes/Stillwind.unity} > /dev/null || exit 3 # a fresh Editor has an empty one open
    ask play > /dev/null || exit 3
    for i in {1..240}; do [[ $(state) == *"playing=True"* ]] && break; sleep 0.25; done
    sleep ${2:-1}; state; echo;;
  leave) ask stop; calm 60;;
  test) # test edit|play [part of a name] [assembly]
    # Unity goes on with the old code when the new one has mistakes, and then waits for ever for tests it does not know
    if [[ $(state) == *"failed=True"* ]]; then echo "failed: the code does not compile, see: tools/dev/unity.sh errors"; exit 1; fi
    if [ "$2" = edit ]; then WAIT=900 ask TestRun.Edit "${4:-Game.Stillwind.Tests.EditMode}" "$3"; exit; fi
    [ "$2" = play ] || { echo "test edit or test play?"; exit 1; }
    [ -e $R/tests.txt ] && mv $R/tests.txt $R/tests_$(date +%s).txt
    ask TestRun.Play "${4:-Game.Stillwind.Tests.PlayMode}" "$3" | head -1
    for (( i = 0; i < ${WAIT:-900} * 2; i++ )); do [ -s $R/tests.txt ] && break; alive || { echo "Unity has stopped"; exit 3; }; sleep 0.5; done
    cat $R/tests.txt 2>/dev/null || echo "no result after $((${WAIT:-900} / 60)) minutes";;
  "") sed -n 2,3p $0;;
  *) ask "$@";;
esac
