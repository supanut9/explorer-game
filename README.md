# Explorer Game

Simple Unity 3D exploration game built for AI-assisted implementation.

## Overview
This repository holds two versions of a third-person exploration game for PC.

- **Stillwind (version 2)** is a calm game about an island whose wind has fallen asleep. You wake six landmarks by hand, and the island starts to move again. It was made almost entirely by AI, to find out how far AI can get in Unity: [docs/ai-evaluation.md](docs/ai-evaluation.md).
- **The first version** has three small zones made of placeholder shapes. Its scenes and code are unchanged, for comparison.

![Stillwind](docs/evaluation/26_around_the_island.jpg)

## Play Stillwind
Open `Assets/Scenes/Stillwind.unity` in Unity and press Play. If this computer already has finished apps, you can also start `Builds/Mac/Stillwind.app`. The folder `Builds/` is not in git, so in a fresh copy you make the apps yourself with the menu `Stillwind`.

| | Keyboard and mouse | Gamepad |
|---|---|---|
| Walk, look | WASD or arrows, mouse | Sticks |
| Jump, and glide in the air | Space | Bottom button (A) |
| Run | Shift, left or right (a tap on the right one runs until you stop) | Right trigger, or press the left stick |
| Walk softly | C, or Ctrl (on a Mac better C, because macOS uses Ctrl for itself) | Tilt the stick a little |
| Walk on without holding a key | R | - |
| Use, talk, sit, ring | E or Enter | Left button (X) |
| Throw, play | Left mouse button | Top button (Y) or left trigger |
| Wave, call the whale | G | D-pad down |
| Camera nearer or farther | Mouse wheel | Press the right stick |
| Journal, map | Tab, M | Select, D-pad right |
| Photo, pause | P, Esc | D-pad up, Start |

The [game book](docs/game-book/Stillwind-Game-Book.pdf) shows how to play and everything there is to find, with pictures.

The pause menu shows the same list for whatever you are holding. The Mac app needs a Mac with an Apple chip (M1 or newer).

## Getting Started
Install [Git LFS](https://git-lfs.com) before you clone (`brew install git-lfs`, then `git lfs install`). Pictures, sounds and models are stored with it. Without it they are only small text files and the game stays empty.

1. Install Unity `6000.7.1f1` with the Unity Hub. Add the module *Windows Build Support (Mono)* only if you want to make the Windows app. In the Hub choose *Add*, then *Add project from disk*, pick this folder and open it. The first time takes several minutes, because Unity prepares every file.
2. For Stillwind, open `Assets/Scenes/Stillwind.unity` and press Play. The menu `Stillwind` makes the apps: `Builds/Mac/Stillwind.app` and `Builds/Windows/Stillwind.exe`.
3. For the first version, open `Assets/Scenes/Bootstrap.unity` and press Play. Do not run `Tools/Explorer Game/Generate Project Scaffolding`: it saves the scenes of the first version again and takes `Stillwind.unity` out of the list of scenes for the app.
4. To change a sentence, move a house or use a bought model, see [docs/how-to-change-things.md](docs/how-to-change-things.md).
5. To let an AI or a script work in Unity without a window, see [tools/dev/README.md](tools/dev/README.md).

## Project Structure
Stillwind:
- `Assets/Game/Stillwind` - the game, one folder per system
- `Assets/Game/Editor/Stillwind` - builds the scene, takes pictures, runs tests, makes the apps
- `Assets/Art`, `Assets/Audio` - models, textures and sound, made by the scripts in `tools`. The shaders in `Assets/Art/Shaders` are source code, not made by a script
- `tools/world` - the plan of the island, `tools/art` and `tools/audio` - art and sound, `tools/dev` - remote control for Unity, `tools/trailer` - cuts the trailer
- `Assets/Game/Tests/StillwindEditMode`, `StillwindPlayMode` - tests

First version:
- `Assets/Game/Core` - shared state, enums, and constants
- `Assets/Game/Player` - avatar selection, movement, and camera
- `Assets/Game/World` - zone catalogs and scene loading
- `Assets/Game/Interaction` - prompts, inspectables, and dialogue targets
- `Assets/Game/Animals` - simple roaming behavior
- `Assets/Game/UI` - menus and HUD binders
- `Assets/Game/Editor` - repeatable setup and validation tools
- `Assets/Game/Tests` - edit mode and play mode tests
- `Assets/Scenes` - Unity scene assets
- `Assets/Resources/Configs` - shared config assets

## Documentation
Use the docs as the source of truth for implementation decisions:
- [docs/index.md](docs/index.md)
- [CONTRIBUTING.md](CONTRIBUTING.md)
- [AGENTS.md](AGENTS.md)
- [LICENSE](LICENSE)
- [docs/game-spec.md](docs/game-spec.md)
- [docs/repo-standards.md](docs/repo-standards.md)
- [docs/ai-workflow.md](docs/ai-workflow.md)

## License
- This repository is licensed under the MIT License.
- See [LICENSE](LICENSE) for the full text.
- The fonts Crimson Text, Sorts Mill Goudy and Kalam, and for Thai Taviraj, Charm and Mali, are under the SIL Open Font License. Their licences are in `Assets/StreamingAssets/Font licences/`.

## Notes
- Unity editor: `6000.7.1f1` (the first version was made with `6000.4.0f1`)
- Render pipeline: URP
- Input stack: Unity Input System
- Scope: single-player, third-person
