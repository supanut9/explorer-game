# Architecture

## Runtime flow
- `GameSession` is the only persistent runtime state holder.
- `BootstrapFlowController` ensures the session exists and routes the player into `CharacterSelect`.
- `CharacterSelectionView` stores the selected character and loads `WorldPersistent`.
- Zone scenes are identified by stable scene-name contracts in `GameConstants`.

## Design rules
- Shared identifiers live in `Game.Core`.
- Systems read content from catalogs instead of embedding scene-specific assumptions.
- Scene assembly should be reproducible through editor tooling in `Game.Editor`.
- Runtime modules should not reference editor-only APIs.

## World shape
- `VillageZone` is the initial playable area.
- `ForestZone` and `MountainZone` are connected follow-on zones.
- Interaction is intentionally shallow in v1: inspect, talk, observe.

## AI editing guardrails
- Add new systems in the nearest module instead of growing a generic utils folder.
- Do not couple UI logic directly to scene objects when a config or runtime state object can own the decision.
- Keep scene names and content IDs stable once referenced by code.

## Stillwind (v2)
- One assembly, `Game.Stillwind`, with one folder per system. Systems meet through the contracts in `Core` (`Player.Current`, `Cam.Rig`, `Sfx`, `Fx`, `Hud.Screen`, `Island`, `Wind`, `Clock`, `Weather`, `Progress`, `Game`), and any of them may be missing. Some systems also use each other directly, for example `Interactable`, `VillagerSystem.Taken` and `Scatter.Trees`.
- The scene is a product, not a source. `tools/world` makes the island and the list of placed things, `tools/art` and `tools/audio` make models, textures and sound, and `WorldBuilder` builds the scene from them (`WAIT=900 tools/dev/unity.sh WorldBuilder.Assets`, then `WAIT=400 tools/dev/unity.sh WorldBuilder.Scene`). The menu `Stillwind` makes the apps and builds the scene again first. Changes made by hand in `Stillwind.unity` are lost with the next build of the scene.
- The ground has a TerrainCollider, so that loose things can lie on it. The player, the animals and the water take the height of the ground from `Island.Height`, which uses the same heights.
- Grass, flowers, crowds of small animals and rain are drawn on the graphics chip and have no GameObjects. Trees, bushes, ferns and rocks are GameObjects: `World/Scatter.cs` puts about 6,000 of them into the scene when it loads, and trunks and rocks get simple colliders.
- The six houses can be entered without a loading screen (`Homes`). Furniture, things and lamps of a room exist only while the player is inside or the door is moving (`Home.Show`). Where everything stands is in `Assets/UI/Resources/Stillwind/homes.txt`. The room behind a window seen from the street is painted by a shader.
- Villagers walk on a map of 1 m cells that `People/VillageGrid.cs` works out after the start, about 370 pictures long. It knows the ground and the pier, and no other bridge or deck. They have no colliders of their own.
- `Sharpness` adjusts how many pixels the game draws for the world. It aims for 60 pictures a second. Words and menus use every pixel. `Sharpness` does nothing in the Editor.
- The processor bends the figures (`PlayerSettings.meshDeformation = CPU`, set by `PipelineSetup`). With Unity's "GPU (Batched)" way a villager's face was once torn into spikes in the finished app. The cause was never proven, so check this again before going back.
- Shaders are source code in `Assets/Art/Shaders`: 48 shaders and 4 compute shaders. Four general ones lie at the top, the rest in one folder for each system. Most of them share `SwGlobals.hlsl` and `SwLighting.hlsl`. One more, `StillwindCard.shader`, lies in `Interact/Resources`.
- `World/StateList.cs` can prepare every way of drawing while the title is shown, so that the picture does not stop when something is seen for the first time. It needs a recorded list. There is one for Macs (`Assets/UI/Resources/Stillwind/States_Metal.graphicsstate`) and none for Windows, because it can only be recorded on such a computer (see [tools/dev/README.md](../tools/dev/README.md)). After a new shader the list has to be recorded again.
- `Dev` holds the robots that play the game for tests and pictures (`JourneyBot`, `TouchBot`, `ToyBot`, `VisitBot`, `MoodBot`, `MenuBot`, `SkinBot`, `BodyBot`, `TrailerBot`, `GuestBot`), `AppRobot`, which runs some of them in the finished app, and `SpeedTest`. `tools/dev` drives them from a terminal. Nothing in the game needs them.
