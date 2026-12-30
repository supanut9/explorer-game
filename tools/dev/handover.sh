#!/bin/zsh
# handover.sh <Stillwind.app that has passed window.sh> <name for the old copies>   puts it into Builds/Play and Builds/Mac. The old ones move to Builds/Old/<name>, nothing is deleted.
cd ${0:A:h:h:h} || exit 1; new=$1; old="Builds/Old/$2"
[ -d "$new" ] && [ -n "$2" ] || { sed -n 2p "$0"; exit 1; }
[ -e "$old" ] && { echo "$old exists already"; exit 1; }
playing() { ps -A -o comm= | grep -qE "Builds/(Play|Mac)/Stillwind.app/Contents/MacOS/Stillwind$"; }
playing && { echo "somebody plays: nothing done"; exit 2; }
codesign --verify --deep "$new" || exit 1
mkdir -p "$old"
for place in Play Mac; do
  playing && { echo "somebody plays: stopped before $place"; exit 2; }
  mkdir -p "Builds/$place"; cp -cR "$new" "Builds/$place/Stillwind_new.app" || exit 1
  [ -d "Builds/$place/Stillwind.app" ] && { mv "Builds/$place/Stillwind.app" "$old/$place.app" || exit 1; }
  mv "Builds/$place/Stillwind_new.app" "Builds/$place/Stillwind.app" && diff -rq "$new" "Builds/$place/Stillwind.app" > /dev/null && echo "Builds/$place: the same as $new"
done
