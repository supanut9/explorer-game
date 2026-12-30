# Letting an AI work in Unity

These scripts drive a Unity Editor without a window. An AI (or a person in a terminal) can compile, build the scene, play, take pictures, test and make the apps with them.

They use small text files instead of Unity's own command-line tool, because that tool kept asking for the Mac's keychain. Everything they write goes to `Logs/dev`, which git ignores.

## First steps
Close the project in Unity first. It can only be open once. On a Mac with 16 GB never run two Editors, not even with two copies of the project: memory goes to the disk, the disk fills up, and Unity then writes files full of zeros without saying so. That is why `check`, `test` and everything that builds refuse to run with less than 2.5 GB of free disk (`ROOM=1000` in front lowers that).

```
tools/dev/unity.sh start            # takes a minute, or several the first time
tools/dev/unity.sh check            # takes in changed files, says whether they compile
tools/dev/unity.sh test edit        # quick tests
tools/dev/unity.sh test play        # tests that play the game, a few minutes
WAIT=3600 tools/dev/unity.sh test play HomeTests   # one group, with an hour instead of 15 minutes: a hot Mac without a fan gets four times slower. Tests draw only a sixth of the points; one that looks at real pictures calls EveryPoint(true) first
tools/dev/unity.sh stop
```
Also useful: `state` says what the Editor is doing. `play 60` opens the scene, starts it and says after 60 seconds what it is doing. `leave` stops it. `errors 20` lists the errors since the last `mark`, the most frequent first. `test play Movement` runs only tests with "Movement" in the name. If Unity is not in the usual folder, put `UNITY=/path/to/Unity` in front.

## Any method can be called
`unity.sh Type.Method argument argument` calls a static method in the Editor and prints what it returns. `unity.sh get Type.member` and `set Type.member value` read and change values. `WAIT=900` in front gives a slow command 900 seconds.

| Command | What it does |
|---|---|
| `WAIT=900 tools/dev/unity.sh WorldBuilder.Assets` | takes in models, sounds, materials and the island's plan |
| `WAIT=400 tools/dev/unity.sh WorldBuilder.Scene` | builds the scene again from the plan. Always do this after the line above |
| `tools/dev/unity.sh Shots.Set Logs/dev/pictures/a 01_arrival,03_plaza` | takes pictures of fixed views |
| `WAIT=1800 tools/dev/unity.sh Builder.Mac Builds/Mac/Stillwind.app` | makes the Mac app |
| `WAIT=1800 tools/dev/unity.sh Builder.Windows Builds/Windows/Stillwind.exe` | makes the Windows app. Every build fills the list `m_RuntimeSettings` in `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`: leave that change out of commits |

## Robots that play
```
tools/dev/robot.sh journey run1 "*"             # the whole journey with stick and buttons only
tools/dev/robot.sh touch run2 "Swing,Seat"      # uses these things
tools/dev/robot.sh moods run3 "pier 6 -262 0 8 clear 0 2, plaza 0 -214 0 21 rain 0 2"
tools/dev/robot.sh toys run7 "*"                # plays with the toys
tools/dev/robot.sh visit run9 "wren,sea,whale"  # knocks at doors, uses the rooms, rides a dolphin, climbs on the whale
tools/dev/robot.sh menus run4 new               # goes through the menus with real key presses (new, thai, again, title or pad)
AWAKE=1 tools/dev/robot.sh scenes run5 "run,dog,glide"        # plays short scenes and films them (Dev/TrailerBot.cs)
tools/dev/robot.sh films run6 "stones,bell@20.5,whale@17"     # plays these parts of the journey and records the game's own films, @ sets the clock
```
What does a part of the picture cost? `Stillwind.app/Contents/MacOS/Stillwind -batchmode -screen-width 1440 -screen-height 900 -logFile <log> -into <folder> -robot worth <file>` measures it in the finished app. Each line of the file is one question, for example `1,4 | same | Levels.AllTimed=true | 14`: places 1 and 4 of the speed test, with the first setting and with the second, 14 turns. `look | 1 | small: pipe.renderScale=0.5` keeps a picture instead, and `walk | 4 | 5.2 | 10 | same | Levels.AllTimed=true` flies through the place. More in the head of `Dev/Worth.cs`. The answers are in `notes_worth.txt`.

A robot stops after 150 seconds and says "out of time". A higher number at the end gives it longer, for example `tools/dev/robot.sh films run8 "whale" 900`. `EVERY=10` in front of `journey` takes a picture every 10 seconds instead of 20.
`SIZE="1280 960"` in front of `menus` tries another shape of screen: the robot complains about every word that is cut off, too wide or missing in Thai.
`scenes` and `films` write every picture, 30 for one second. `STEP=15 SIZE="640 360"` in front makes a quick rehearsal with every 15th picture.
**Always look at the pictures, not only at the notes.** "everything worked" means that nothing crashed. It does not mean that it looks right.

`python3 tools/dev/sheet.py sheet.png 3 640 Logs/dev/pictures/run3/*.jpg` puts the pictures on one sheet.

**Can everything be used?** The game offers one thing at a time. This walks around each of them and lists what is hard to get: `tools/dev/unity.sh Bot.Quick True`, `play 3`, `PlayProbe.Reach "*" 1.2 1.9 0.3 True`, and after a minute `PlayProbe.Reached`.

## Measuring instead of guessing
Those with `Lab` in their name, and `GhostProbe`, `CrossProbe` and `PlayProbe`, need the game running (`Bot.Quick True`, then `play 3`). Folders are full paths.

| Command | The question it answers |
|---|---|
| `StuckLab.Run <folder> "*" 1 6`, then `StuckLab.State` | Can somebody get wedged in? It runs and jumps at things from six sides and tries to get away again |
| `CamLab.Corners <folder> "boulder,rock,cliff" "0 0 400" 40`, then `CamLab.State` | Does the explorer stay in sight between rocks? |
| `CamLab.Round <folder> "*" 2`, then `CamLab.State` | Beside which things does the camera get pushed into the explorer when one looks around? |
| `CamLab.Use <folder> "*" 1`, then `CamLab.State` | Uses things of every kind outdoors: does the explorer stay in sight meanwhile? |
| `RoomLab.Reach "*"`, then `RoomLab.Reached` | Is every thing in the houses offered, and from how much of the floor? |
| `CamLab.Swim <folder> "6 -262 5" 90 1 30`, then `CamLab.State` | Swims about in a circle of 5 m under the pier for 90 s: how long is the explorer out of sight? |
| `RoomLab.Lens "*" <folder> 5 12 "0,60,-60"`, then `RoomLab.Reached` | The same question as `CamLab.Use` for everything in the houses, also with the view turned 60 degrees aside. Puts a picture of every bad moment into the folder. |
| `RoomLab.Trace <house> <thing> <x> <z> 3 4 60`, then `RoomLab.Reached` | What the camera does while somebody uses that thing, line by line. The last number turns the view aside. |
| `GhostProbe.Run "*" 2 40` | Where can one stand inside of something that looks solid? Compares what one sees with what stops the body and the view |
| `CrossProbe.Run "*" 1 4 0.025`, then `CrossProbe.State` | Uses everything outdoors: which moving part goes through something else, and is what moves in the picture? Read its list with doubt: a bucket has to go down the well |
| `RoomLab.Through "*"`, then `RoomLab.Reached` | Which moving part goes through something, in the houses |
| `PoseLab.Save <file.json> cat` | Writes down how the bones of every figure (or only of this one) stand right now, so that Blender can show a new model in the same pose. `PoseLab.Heads` says how far hair and hats reach out |
| `PlayProbe.Follow 5 0 -200 120`, then `PlayProbe.Followed` | Walks where the red arrow points. 0 to 5 are windmill, stones, lake gate, old tree, lighthouse, summit, 6 is the house with the scarf |
| `Probe.Dry` | Does the plan of the island promise water where there is none? |
| `Probe.Fences` | Does any code write past the end of its memory? |

**After moving anything, work out the arrow's ways again:** `tools/dev/ways.sh`. The red arrow that helps whoever is lost does not search while the game runs. It reads `Assets/UI/Resources/Stillwind/Ways.bytes`. `IslandTests.EveryArrowLeadsToItsPlace` follows it from hundreds of places, `PlaceTests.WhoeverFollowsTheArrowGetsThere` really walks.

## A player who only sees pictures
```
tools/dev/play.sh start guest1
tools/dev/play.sh "W+Shift 3 200 0; E"      # runs for three seconds, moves the mouse to the right, presses E, shows a picture
tools/dev/play.sh stop
```
`start guest1 Builds/Mac/Stillwind.app` plays the finished app instead, without a window. That needs a quarter of the memory, and the Editor stays free.

The robots know where everything is. This one knows nothing: whoever plays gets the picture a player would see, with words and menus, and the game stands still while they think. Give it to an AI that has never seen the game and must not read the project, and ask for a diary. That shows where new players get lost.

## Trailer
`tools/trailer/cut.py` puts recorded scenes together with music, sounds and words. Cuts sit on the beats of `song_finale.wav`. The list `CUT` near the top of the script says which scenes it needs. Film them like this, then put all scene folders into one folder:
- with the island asleep: `tools/dev/robot.sh scenes t1 "sea,still,dry,walk,lever"`
- with everything awake: `AWAKE=1 tools/dev/robot.sh scenes t2 "run,dog,swing,snow,dandelion,glide,dolphin,home,fire,lanterns,falls,scarf,ride,end"`
- the game's own films: `tools/dev/robot.sh films t3 "windmill,stones,tree,lighthouse,bell,whale" 3000`. They come out as `1_windmill`, `2_stones` and so on: take the number off the names.

```
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P tools/trailer/cut.py -- <folder with the scenes> <out.mp4> [width height]
```

## Icon
`AWAKE=1 SIZE="1024 1024" tools/dev/robot.sh scenes icon1 icon` takes 48 square pictures of the whale (every fourth is ready). `python3 tools/art/icon.py <picture> <left> <top> <side>` makes the app's icon of the best one, and `Builder` puts it into the app.

## Finished app
**Before anybody gets a version, look at it in a real window.** `window.sh Builds/Test/X.app <new folder>` starts it without sound, lets a robot walk through the title page, takes pictures of what is really on the screen and names those that are mostly black. `... 60 2880 1800 1` does the same in full screen, `... 120 2400 1500 0 "menus new"` goes on to the first steps. It does nothing while somebody uses the Mac, and `LOCKED=1` works behind the lock screen. Then `handover.sh Builds/Test/X.app <name>` puts it into `Builds/Play` and `Builds/Mac`.

The app has robots too. Tests should also run there, because some faults only show up in the app.

```
Builds/Mac/Stillwind.app/Contents/MacOS/Stillwind -speedtest speed.txt -smooth
Builds/Mac/Stillwind.app/Contents/MacOS/Stillwind -robot journey "windmill,stones" -into pictures -figures
```
**No hitches at the first sight of something.** The graphics chip has to prepare each way of drawing once, and that can stop the picture for a moment. So the app brings a list of them along and prepares them while the title is shown (`World/StateList.cs`). Record it again after a change of shaders, materials or quality settings. **Only a development build can record**, the engine says nothing about it in a normal one:

```
tools/dev/unity.sh Builder.Mac Builds/Test/dev.app True
Builds/Test/dev.app/Contents/MacOS/Stillwind -batchmode -states rec/journey.graphicsstate -robot journey "windmill,stones,sluice,tree,bell,lighthouse,whale" -into pictures
Builds/Test/dev.app/Contents/MacOS/Stillwind -batchmode -states rec/touch.graphicsstate -robot touch "*" -into pictures      # the same with: visit "*", menus new, menus thai
Builds/Test/dev.app/Contents/MacOS/Stillwind -batchmode -quality 0 -states rec/journey_low.graphicsstate -robot journey "windmill,stones,sluice,tree,bell,lighthouse,whale" -into pictures_low      # "Low" draws in ways of its own
tools/dev/unity.sh Builder.States "$PWD/rec"      # puts all recordings together into Assets/UI/Resources/Stillwind/States_Metal.graphicsstate
```
Then build the app again. `-cold` starts it without its list, to see the difference. A Windows app needs its own list, recorded on Windows.

**Without a window.** `-batchmode` in front of `-robot` plays the finished app unseen and without sound, and it lets the display sleep. Pictures come out all the same, except on journeys, which only write notes. `-stalls` draws every frame and writes each standstill of more than 60 ms into `stalls.txt`.
Keep other heavy work away while it runs: the game gets slow then, and the robot gives up too early.

**The first start is a case of its own.** The Mac remembers what the graphics chip has prepared once, so only a new computer shows how the first start really is. To see that here, close the game and rename the folder `$(getconf DARWIN_USER_CACHE_DIR)com.explorergame.stillwind/com.apple.metal`. Give it its name back afterwards.

The game remembers the size of its window. After a test in a small window, set it back to full screen in the settings.

## For another game
Copy `unity.sh` and `sheet.py` from this folder, and `Remote.cs` and `TestRun.cs` from `Assets/Game/Editor/Stillwind`: they need nothing from this game. `Shots.cs`, `Builder.cs`, `robot.sh`, `play.sh` and the robots in `Assets/Game/Stillwind/Dev` know this island, so use them only as examples.
