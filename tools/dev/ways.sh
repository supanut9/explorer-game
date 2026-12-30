#!/bin/zsh
# Works out the ways that the red arrow shows: once for the dry river bed, once for the full river. About a minute and a half.
# Run it after everything that changes the ground, houses, props or what is solid about them. Unity must be running (tools/dev/unity.sh start).
cd "${0:A:h}/../.." || exit 1
u=tools/dev/unity.sh
$u leave > /dev/null
WAIT=300 $u check | tail -1 | grep -q compiles || { echo "The code does not compile."; exit 1; }
$u Bot.Quick True > /dev/null   # straight into the game, without the title
$u play 3 > /dev/null
WAIT=500 $u Bot.Ways | head -1
$u Bot.Wake Sluice > /dev/null
for i in {1..90}; do [ "$($u get Stillwind.Island.RiverFill | head -1)" = 1 ] && break; sleep 1; done
WAIT=500 $u Bot.Ways | head -1
$u leave > /dev/null
$u Bot.Quick False > /dev/null
echo "Now run: tools/dev/unity.sh test edit EveryArrowLeadsToItsPlace"
