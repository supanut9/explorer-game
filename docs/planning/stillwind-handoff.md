# Stillwind after M25

31 December 2026. **Start M25 on the Mac. A robot has played the whole story.** The work is on the branch `sprint/10`. The first game's code and scenes are untouched. Unity updated the version stamp on its material files.

## What there is
| What | Where |
|---|---|
| Mac app | M25 in `Builds/Play/Stillwind.app` and `Builds/Mac/`. |
| Windows version | `Builds/Windows/Stillwind.exe` has never been started on a PC. |
| Trailer | `Builds/Stillwind_trailer.mp4` (1080p, 73.5 seconds) and `Builds/Stillwind_trailer_small.mp4`, filmed on 30 December. The raw recordings are gone. `FilmRoll` in the Editor makes new ones in about nine minutes. |
| Game book | [Stillwind-Game-Book.pdf](../game-book/Stillwind-Game-Book.pdf), 61 pages for players of version 2.0.0, also beside the apps. How to rebuild it: [game-book/README.md](../game-book/README.md) |
| Report | [Evaluation](../ai-evaluation.md) and [diary](../evaluation/notes.md) |
| How an AI drives Unity here | [tools/dev/README.md](../../tools/dev/README.md) |

The builds folder is not in git. `Builder.Mac` and `Builder.Windows` make everything in it again, except the trailer.

## New since the evening of 28 December
- **Six furnished houses.** Knock, walk in, use what is there. One is empty and becomes the player's own: a bed, six picture frames for photographs, a barometer, a model of the island. Code in `Assets/Game/Stillwind/Homes`, places and sizes in `Assets/UI/Resources/Stillwind/homes.txt`, models from `tools/art/blender/home_shell.py`, `homes_a.py` and `homes_b.py`.
- **Dolphins.** They come to whoever swims or rows far out, and one offers its fin. `Life/Species/Dolphin*.cs`, `Interact/DolphinRide.cs`.
- **The whale's scarf.** The whale wears it once the player brings it from the house. If nobody asks for it, the whale wears it the next morning. See `Landmarks/SkyWhaleScarf.cs`.
- Walls keep out sound, wind and rain (`Audio/AudioEngine.cs`, `Shaders/SwRoom.hlsl`).
- **People come home.** In the evening they open their door, walk to their chair and sit down, also while the player is in the room (`People/Homecoming.cs`, `Homes/HomeWays.cs`). Front doors stop at whoever stands in their way (`Interact/Door.cs`).
- **They reach every place of their day.** How they walk is in `People/VillageGrid.cs`. `PlaceTests.EveryWalkOfTheDayArrivesAtAnyPictureRate` works out all their walks in seconds. After moving anything in the village or a line in `VillagerBook.cs`, run it. `PlayProbe.Leg fisher 0` shows one walk step by step.
- **Windows show a room** (`Shaders/Homes/SwWindow.shader`, material slot `glass_warm_room`). They light up in the evening and in heavy rain (`Interact/HouseLights.cs`).
- **The red arrow** leads to the six places and then to the house with the scarf. It goes round rocks and over bridges (`Core/Ways.cs`, `Dev/WayBaker.cs`). After moving anything on the island run `tools/dev/ways.sh`, then the edit tests. `EveryArrowLeadsToItsPlace` starts from every metre.
- What one sees and what is solid now fit together: in the old tree, on bridges, on the stair of the lighthouse. `GhostProbe` looks for places where they don't, `CrossProbe` for things that swing through others.
- **Railings on the mountain.** `rails()` in `tools/world/dress_island.py` sets them wherever whoever runs straight on would fall off a cliff. `GroundTests` runs against each of them, and over every bend.
- **Small things before the camera fade as a whole** (`Compact` in `Player/Veil.cs`): bells, signposts, barrels, swings. Large ones are still thinned out where they are in the way. What the explorer stands on never fades, and neither does a door that cannot be opened. The explorer, what they hold, and the villagers are whole or gone as well when the camera comes very close. In photo mode all of them come back.
- **Who hides what:** fading and the light in the rooms both change how a part throws its shadow. They do it through `Shadows` in `Player/BodyFade.cs`, which knows what was usual before. Nothing else should set `shadowCastingMode` while the game runs.
- An `id` in `dress_island.py` may name a whole as well: `"Mountain/snowman of snow/hat"`. Its pieces then hang below one object and fade together.
- **After the whale, fetch the scarf.** Look for the arrow, a mark on the map and a line in the journal (`Errand` in `UI/HintLine.cs`).
- [M] opens the journal on the map (`UiKey.Map`). The pause menu shows a slip of paper with all keys (`UI/PauseMenu.cs`).
- **Everything can be done with a gamepad**, as far as the code and a pretended one can say. Only what is in the player's hands counts (`InHand` in `Core/GameInput.cs`): a bumped mouse or the worn stick of a second gamepad does nothing. When the gamepad switches off, the game pauses.
- Together with Cmd, Alt or the Windows key a key press belongs to the computer (`GameInput.Theirs`).
- **Settings:** the camera turns from a tenth to three times the usual speed. If the computer cannot keep up, the picture quality goes to Low once by itself and says so (`Lighten` in `World/Sharpness.cs`), but never when somebody has picked it. The photo mode has a button that opens the folder with the photographs.
- **The hour on the dial of the photo mode is only borrowed.** Whatever counts days or writes a page because of the hour asks `Clock.Real` and `Clock.Borrowed` (`Core/Wind.cs`).
- `Dev/ScreenLike.cs` matches the screen's brightness range and smooth edges. Pictures from before 29 December, 23:30, have harder edges and less glow. **Hidden pictures cannot show whether the interface clears the island in a real window.**
- `Builder.Windows` puts a letter beside the program (`tools/release/READ ME FIRST.txt`), because Windows warns of programs without a paid signature.
- Every cut in a film shows a whole picture at once (`World/Levels.cs`): meshes and small things used to be one picture late.
- Animals close their eyes to a line instead of painting them over (`Life/Rig/ShutEyes.cs`). `PlayProbe.Lids <folder> cat,dog,…` shows them all.
- **Every page of the journal has a test** that earns it the way its hint says, or names the test that does (`JournalTests`). Once there was a page that nobody could earn.
- The ground of the mountain is smoother (`soften` in `tools/world/build_island.py`). Feet hung on it before.
- Out of the water without a button: swim on against a ladder, a pier or a low rock.
- A butterfly sits down on a hand or in the hair of somebody who stands still among flowers.
- Tests and hidden pictures always have the shape 1280 x 800 now (`Bot.Window`). For that an entry "Stillwind" stands in the list of sizes in Unity's Game view, on this Mac only.
- `World/Sharpness.cs` chooses how many pixels to draw for the world. `World/EdgeEnlarger.cs` enlarges the result. Apple's MetalFX cannot read several samples per pixel. That tore the picture. `Dev/HiddenCamera.cs` now enlarges too. `ViewTests.FewerPointsShowTheSamePicture` compares four sizes. That comparison missed the black screen.
- **`EdgeEnlarger` and `World/LateShade.cs` use private parts of Unity's render pipeline.** After an update of Unity look at these two first, and look at the picture in the real window.
- **"Less camera movement"** limits automatic cuts with `MayCut` (`Comfort.CalmCamera`, `Player/CameraRig.cs` and `CameraPlace.cs`). The old test stood still. After repair, slow turns past a trunk worked in 36 of 36 simulations, up from 6.
- **One hand is enough:** [R] walks on by itself, also with a cart, at the big wheel and in the boat. A tap does what holding a key did at the bell, the lever and the lamp.
- `TagPlace` in `UI/PromptTag.cs` places labels beside things. All three label faults were fixed at 16:53. You can click the keys at the foot of a page (`UI/UiKeys.cs`).
- Helpers remade 85 of the 203 models on 30 December for close views. After changing a model shape, run `tools/world/dress_island.py`. It places the base of the model on the ground.
- A robot measures in the finished app what a way of drawing costs: `Stillwind -robot worth <file with orders>` (`Dev/Worth.cs`).
- Tools for looking at all this: `RoomLab`, `DolphinLab` and `WhaleLab` in `Assets/Game/Editor/Stillwind`, and a robot that goes visiting: `tools/dev/robot.sh visit <folder> "*"`. `Bot.Pictures 14` runs the tests as on a slow computer.

## Checked on this state

**M25 replaced M24 on 30 December.** The Mac build finished at 23:44. The owner got it at 23:58. Two things differ from M24: the window frames that hung into three rooms as a dark triangle, and the recorded drawing states.

- **Tests on M25.** 153 quick tests, 79 for the rooms and 40 for the view passed. Six of them are new. The other groups last ran on M24, which has the same game code.
- **Real window.** The title in full screen looked right, and so did the menus, the opening film, the first steps, the journal, photo mode and pause in a window. The robot finished the whole story in 411 seconds without a window.
- **The rule about window frames** is `SwPropGone` in `Assets/Art/Shaders/SwProp.shader`. It decides corner by corner, so its limits must take all corners of a face or none. After changing a house, run `HomeTests.NoWindowFrameIsPulledAcrossTheRoom`. `RoomLab.Through`, `Nearby`, `Hide` and `Level` tell what hangs into a picture.

**What M24 had passed.** The Mac build finished at 21:36.

- **Tests.** From 17:46 to 21:34 Codex worked alone. It fixed the six cases found at 17:27, ran every group and fixed what failed. After 18:02 it changed only tests. This was the first complete run on the same game code. **663 passed, 0 failed, 1 skipped on purpose.** The skipped test covers a journey the robot plays in the finished app.
- **Mac screen.** The title, menus, opening film, first steps, journal, photo mode and pause looked right in a real window. The title looked right in full screen too. The later places have not been looked at on a real screen in M24; the robot's visit to the six houses, the sea and the whale (69 pictures) was made with the version before the last camera repairs.
- **Mac without a window.** The robot played the whole story in 426 seconds. It never got stuck and reported "everything worked".
- **Windows.** `Builds/Windows` was built again on 30 December at 23:59 and has the same code as M25. Nobody has ever started it on a PC.

**Why a real window matters.** Earlier copies had two faults. From 28 December at 00:37 the picture tore during enlargement. M23 fixed that but still showed words on black. The first real window since 27 December showed this at 16:27 on 30 December. M23b brought the island back at 16:41.

- `Shots.UiOn` turns on `clearColor` for pictures. On 29 December at 10:54 `UiSetup.Build` saved it in `Assets/UI/Resources/Stillwind/Panel.asset`. M21, M22, M23 and the Windows build of 29 December all had that setting. `UiRoot.Awake`, the builder and `SourceTests.TheToolsHaveLeftNothingInTheSettings` now check the setting.
- Robots without a window put the interface over the world themselves. They missed the black screen. Their hidden camera also made whole trees look like dots. In 69 pictures from a real window the trees were whole.
- A real window confirmed that the finished app can take a photograph. The photo camera cannot take one without a window.
- A stopped test run saved a coarse picture setting in the project. A new test caught it. The tools now restore the old setting.

**Earlier full screen measurements.** On the MacBook Air M1 at 2880 x 1800 on Medium, two rounds of eleven views gave 59.5 and 57.1 pictures a second. The world used 0.60 to 0.96 million pixels. In a test of five sizes no pictures came late up to 0.91 million pixels. At 1.30 million some came late. After about three minutes macOS reported its second heat level. This Mac has no fan. It needed frequent rests during the tests.

## Next steps

1. **Let the robot visit the six houses in M25 in a real window.** On 30 December the owner was at the Mac, so the three repaired rooms were only checked without a window: `tools/dev/window.sh Builds/Mac/Stillwind.app <new folder> 420 2400 1500 0 'visit *'`.
2. **Measure what the recorded drawing states are worth.** The list now has 357 states, with as many samples per pixel as the player sees. Nobody has measured how many short stops it prevents. After an update of Unity, or when shaders get new variants, record it again: a development build with `Builder.Mac`, the robots with `-states`, then `Builder.States <folder> Metal`.

**Before each handover**, run `tools/dev/window.sh` on the new Mac app. Look at the pictures in a window and full screen before running `tools/dev/handover.sh`. The game can draw behind the lock screen.

## Only a person can do this
- Say how walking, camera and gliding feel, how it sounds, and where one gets lost or bored. **Nobody has listened to the 304 sounds yet.**
- Read the Thai. AI wrote and checked the 1,488 texts. No native speaker has read them. The lines for the houses, dolphins and scarf are in `tools/words/thai_3_homes.txt`.
- Play with a real gamepad.
- Try the controls on this Mac in a real window. The pictures from M24 cannot tell us how the controls feel. Try a slow turn past a tree with "Less camera movement" on.
  1. Start it from the Finder. Press Space and click while it is still dark.
  2. Turn half round with the trackpad, and once with a mouse. On a Mac Unity reports only a quarter of the mouse's way. `GameInput.Points` makes up for it. How much, the game finds out by itself on the title page, but nobody has tried that with a hand. `~/Library/Logs/Explorer Game/Stillwind/Player.log` says what it measured ("for one unit of the mouse the pointer goes …").
  3. Play for fifteen minutes on a cool Mac. Does the picture stop anywhere? Does the tip come that the picture quality is now Low?
  4. While walking, press Cmd+Tab, wait ten seconds and come back. Then try E, Space, Esc and M.
  5. Swipe with two fingers while walking, in the journal, in photo mode and at the telescope.
  6. Use every menu with clicks only.
  7. Pull out the headphones while music plays.
  8. Change from full screen to a window and back in the settings.
  9. Hold W and change the desktop with a swipe. Hold E for three seconds.
  10. Take a photograph, close the lid for a minute, and quit with Cmd+Q in the middle of the first film. Start again and choose "Continue".
- Start the Windows version on a PC. An AI has read the code for faults that only show there, and nobody has tried it. In this order:
  1. Zip the folder `Builds/Windows`, send it to the PC the way a player would get it, unpack it and start it.
  2. Read `%USERPROFILE%\AppData\LocalLow\Explorer Game\Stillwind\Player.log`: errors, and which version of Direct3D it uses.
  3. Try an office laptop and a gaming PC, there once more with `-force-d3d11`.
  4. Take a photograph after a minute. It is always drawn with every pixel. If it is much sharper than the game, `World/Sharpness.cs` judges that computer wrongly.
  5. Look at day, night, rain, water and rooms: is anything black, flashing or missing?
  6. Turn round once with the mouse: how many centimetres does that take, and does it jerk?
  7. Save, quit, continue. Then start the game twice: the second start should only bring the first window to the front.
  8. Alt+Tab, the Windows key, Alt+Enter, a second monitor: does the game catch the pointer again?
  9. Windows in Thai, a Thai user name, then both kinds of gamepad.
  10. If loading hangs, switch DirectStorage off in the player settings and build again.

## On GitHub
- Everything is on the branch `sprint/10` since 31 December. The repository is public and has the MIT licence, so anybody may use the code, the art and the sounds.
- The pull request into `main` waits until the owner has played the game.
- Pictures, sounds, models and the book are in Git LFS, about 600 MB. 241 MB of them are sounds as WAV. As OGG they would be much smaller.
- Analytics, crash reports and ads are off. Unity's own hardware statistics (`submitAnalytics`) are on, as they were in the first game. Decide on that before publishing.
- "Generate Project Scaffolding", the menu command of the first game, rewrites its scenes. Don't use it any more.

## Known and left
- Six of the 20 tests of the first game fail, in the untouched original as well:
  - `ResetState_ReturnsDefaultValues`, `SelectCharacter_UpdatesSelection` and `SessionState_PersistsAcrossSceneActivationChanges` run without the game, but the code they test only works while it runs.
  - `Probe_SelectsNearestTarget_UpdatesPrompt_AndTriggersInteraction` expects "Press E: Talk", and the game says "[E] TALK".
  - `Controller_JumpsFromGroundedState` sees no jump, and `WorldStartup_AllowsReachableNpcInteraction` finds nobody to talk to at the start.
- The camera: at two bends of the summit path, (9, 236) going down and (112, 277) going up, it shows only head and back for up to half a second.
- A sleeping cat is mostly hidden behind the explorer who strokes it. The soap bowl is half hidden.
- Grass looks stretched on very steep banks.
- Mirror images in the water are torn around leaping dolphins and in places near the shore.
- Seven of the ten short talks between villagers never happen. Two villagers never pass anybody on their walks.
- On Windows the first minutes may stutter now and then: the list of drawing states that prevents it (`World/StateList.cs`) can only be recorded on such a computer.
- Long robot runs need the charger. On battery, a MacBook sleeps as soon as its lid is closed. With the charger in and `caffeinate -ims` running, it went on working with a closed lid for two nights.
- Claude and Codex share the work. Run Codex jobs one at a time. Several at once use up its credits.
