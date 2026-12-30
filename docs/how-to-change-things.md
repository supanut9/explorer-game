# How to change things in Stillwind

For whoever opens this project next: a person with Unity, or an AI.

## The one rule
**Change the plan, not the scene.** Scripts build the scene `Assets/Scenes/Stillwind.unity` from the plan in `tools/world`, the models and the code. Whatever you move by hand in the scene goes back to its old place the next time the island is built.

**One trap:** the scene keeps its own copy of some numbers, such as the speed of walking and the height of a jump (`PlayerFeel` in `Assets/Game/Stillwind/Player/PlayerMotor.cs`).
- To try a number, press Play and change it on the object `PlayerActor` in the Inspector.
- To keep it, write it into the code and build the island again. If you only change the code, the Editor goes on with the old number. The finished apps get the new one, because making them builds the island again.

## How to build the island again
In Unity, choose **Stillwind > Build the island again** in the menu. It takes some minutes.

Without a window:
```
tools/dev/unity.sh start      # once; it answers "Unity is ready"
tools/dev/unity.sh check
WAIT=900 tools/dev/unity.sh WorldBuilder.Assets
WAIT=400 tools/dev/unity.sh WorldBuilder.Scene
```
You need this after changes to the plan, models, sounds, textures or the numbers above. Changed code or sentences need no new island: press Play.

## Change a sentence
1. Find it in `Assets/Game/Stillwind`. What the villagers say is in `People/VillagerLines.cs`, and what they say when you meet or bump into them in `People/VillagerBook.cs`. A line looks like this: `Talk("No fish is a good reason to stay a little longer.", "nod", Mention.Sea)`. That is the kind of line, the words, a gesture and where they look. The other kinds, such as `News` or `Goodbye`, are explained in `VillagerBook.cs`, above the first villager.
2. Change it. A villager's line may have 84 letters at most, in both languages, and has to fit into three rows of the speech bubble.
3. Find the same English sentence in `tools/words/thai_1_game.txt`, `thai_2_people.txt` (there under the villager's name) or `thai_3_homes.txt`. Change both sides of the `=>`.
4. Run `python3 tools/words/thai.py`. It looks for mistakes and writes the list for the game. It needs a Mac.
5. Run `tools/dev/unity.sh check` and then the quick tests: `tools/dev/unity.sh test edit`. Only these notice a sentence that is too long or has no Thai.

A new line for a villager goes to the end of their list. Saved games remember lines by their number.

## Move a bench or another small thing
1. In `tools/world/dress_island.py`, find its line, such as `put("bench", x, z, yaw, …)`. x goes east, z goes north, in metres. A yaw of 0 looks north, 90 east.
2. **Does somebody sit there?** The villagers' places are numbers of their own. Look for the same x and z in `People/VillagerBook.cs` and change them as well.
3. Change the numbers and run `python3 tools/world/dress_island.py`. At the end it complains about anything that floats, sinks, stands in water or blocks a way. Two complaints are known and harmless: a lantern post on steep ground and a railing post in a rock.
   - With `--preview` it also draws a plan, for example `tools/art/previews/World/dress_village.png`.
   - On a slope, things lean, and a bench also turns by up to 20 degrees to stand on all its feet. `--slopes` names them all. If you want the bench exactly as you wrote it, give it level ground: add a line to `SPOTS` in `tools/world/layout.py` and run `build_island.py` before `dress_island.py`.
4. Build the island again.
5. After moving anything on the island, run `tools/dev/ways.sh` and the quick tests. `EveryArrowLeadsToItsPlace` checks the routes.

## Move a house
1. In `tools/world/dress_island.py`, change its place in the list `homes`. The houses belong to Juno, Wren, Pip, the player, Bram and Ines, in this order.
2. In `tools/world/layout.py`, move the level ground under it (`PADS`) and the patch without plants (`BARE`).
3. The bushes and trees beside the house are at the end of `village()` in `dress_island.py`. Look at the fences there as well.
4. Whoever lives there finds the new door by themselves. Only for Wren's house also change `wren_door` in `layout.py`, where the red arrow ends.
5. Run `python3 tools/world/build_island.py`, then `python3 tools/world/dress_island.py`, and read the complaints. In a trial, the player's house was moved five metres north, and the script said that it now stood too close to the windmill road.
6. Build the island again, then run `tools/dev/ways.sh` and all tests.

**Expect small changes far away.** A new line or number in `PADS` can give thousands of stones and bushes other places all over the island, because they are scattered afterwards with the same dice.

## Change how fast somebody runs
The three speeds are `walk`, `run` and `sprint` in `PlayerFeel`, in metres per second. Read "One trap" above first. Some other numbers were chosen to fit these speeds:
- `People/Tag.cs`: how fast Pip runs. Whoever is slower than about 4.4 never catches them.
- `Player/HumanRig.cs` (`m_Run`, `m_Sprint`): when the legs change from walking to running
- `Player/CameraRig.cs` (`sprint`): when the picture widens
- `Player/Footsteps.cs`: when grass and dust fly up

## Use a model you bought
The game finds everything by name, so the new model has to answer to the old names.
1. Save it as `.fbx` over the old one in `Assets/Art/Models/<group>/`, with the same file name.
2. Size in metres, origin on the ground in the middle, front towards +Z in Unity.
3. Keep the names of the parts the code moves, such as a door or a wheel. Keep the invisible shapes to walk on (`col_*`). The names are in `Contracts()` in `Assets/Game/Tests/StillwindEditMode/ModelTests.cs`, and `docs/art-guide.md` explains them.
4. Name its materials after the list `PALETTE` in `tools/art/blender/swlib.py`, such as `wood` or `roof_red`. An unknown name turns grey, and the Console says so. A new material needs its picture in `Assets/Art/Textures` and a line in `For` in `Assets/Game/Editor/Stillwind/MaterialLibrary.cs`.
5. Build the island again.

People and animals are harder: code moves their bones, so the bones need the names in `Assets/Game/Stillwind/Player/HumanRig.cs`. Animations that come with a bought figure are not used.

## Add a villager
This is real work, because the number seven is written into the code. An AI can do it, but should read these places first:
- `Neighbour` and the list `s_Books` in `People/VillagerBook.cs`, and their lines in `People/VillagerLines.cs`
- `People/VillagerSystem.cs`: lists with 7 and 49 places
- `People/Villager.cs`: how they stand, what they do all day, where their door is
- `Homes/HomeFurnish.cs`: who lives where
- a model `villager_<name>.fbx` in `Assets/Art/Models/Characters`, their voice in `tools/audio/voice.py`, and all their sentences in Thai

## Before you give the game to somebody
1. Run all tests: `tools/dev/unity.sh test edit` and `tools/dev/unity.sh test play`.
2. Make the apps: menu **Stillwind > Build for Mac** and **Build for Windows**.
3. Before you give anyone a copy, run `tools/dev/window.sh` on it. **Look at the pictures in a real window and in full screen.** Check the title and the first steps ashore. Tests and robots put the interface over the world themselves. They missed a black screen.

Do not use **Tools > Explorer Game > Generate Project Scaffolding**. It belongs to the first game and puts its scenes back into the list of what gets built.
