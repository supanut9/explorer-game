# Sprint 10: Stillwind

## Goal
Turn Explorer Game into **Stillwind**, a showcase of how far AI can take a Unity exploration game: movement everywhere, rich surfaces and scenery, and an island that answers to touch.

## The game
You step off a small boat onto an island whose wind has fallen asleep. Grass barely stirs, sails hang still, the river is dry. Six landmarks can be woken in any order. Each one is a hands-on interaction with no way to fail, and each one visibly changes the island and adds an instrument to its song. High above floats a mossy rock. When all six are awake it turns out to be a sleeping whale. It wakes, circles the island, and you can ride it.

No combat, no inventory, no timers. V1 zones, NPC talk and animals live on in the new world; the V1 scenes stay in the project for before/after comparison.

| Landmark | What you do | What changes |
|---|---|---|
| Windmill | Pull the lever | Sails turn, first real wind rolls through the grass |
| Singing Stones | Play their 5-note song back by touch | A wave of flowers opens across the meadow |
| Lake Gate | Push the capstan round | Waterfall, river and mill wheel come alive |
| Heart Tree | Lead three lost lights home, climb by bouncing on mushrooms | The tree glows, petals and fireflies drift |
| Lighthouse | Climb the outer stair, light the lamp | Beam sweeps the sea, boats set out |
| Summit Bell | Swing the striker | Clouds part, aurora at night, updrafts wake |

Movement: walk, run, jump, glide, swim, bounce, row, swing, ride the whale, hold on to a dolphin.
Small play: pet, feed, skip stones, shake trees, ring things, sit, light fires, roll snow, play instruments, photograph, watch the sky. 46 journal discoveries. Six houses to enter, one of them the player's own.

## Tools and versions (checked 2026-12-27)
Unity 6000.7.1f1 LTS, URP 17.7.0, Input System 6.7.0, Burst 2.0.0, Mathematics 1.4.0, Test Framework from the Editor, Blender 5.3.0, Python 3.13.0.

## Lanes
Each lane edits only its own folders. Shared contracts are in `Assets/Game/Stillwind/Core` and `Assets/Art/Shaders/Sw*.hlsl`: read them, do not change them without the integrator.

| Lane | Owns | Item |
|---|---|---|
| Integrator | `Core`, `World`, `Fx`, `Dev`, terrain, plants, prop shaders, `Shaders/World`, `Editor/Stillwind`, scene, tests, docs | EG-72, EG-73, EG-81 |
| Models, textures, sound | `tools/art`, `tools/audio`, `Assets/Art/Models`, `Assets/Art/Textures`, `Assets/Audio` | EG-74 |
| Sky and weather | `Sky/`, `Shaders/Sky` | EG-75 |
| Water | `Water/`, `Shaders/Water` | EG-76 |
| Player | `Player/` | EG-77 |
| Life and people | `Life/`, `People/`, `Shaders/Life`, `Shaders/People` | EG-78 |
| Interaction, toys and landmarks | `Interact/`, `Play/`, `Landmarks/`, `Shaders/Play`, `Shaders/Landmarks` | EG-79 |
| Screen, journal, photo, save | `UI/`, `Assets/UI` | EG-80 |
| Audio playback | `Audio/` | EG-82 |

## Rules for code in this sprint
- Namespace `Stillwind`, C# 9, one responsibility per component, no allocations in per-frame code.
- Everything a system needs is found or created by itself at start. No hand wiring in the Inspector beyond what the world builder sets.
- Talk to other systems only through `Core` (`Player.Current`, `Cam.Rig`, `Sfx`, `Fx`, `Hud.Screen`, `Island`, `Wind`, `Clock`, `Weather`, `Progress`, `Game`). Any of them may be null or silent.
- The target is a fanless M1 MacBook Air at 60 frames a second: prefer instancing, shader motion and cheap maths over many GameObjects.
- Anything that moves should ease. Nothing should snap, pop or loop visibly.

## Acceptance
- The whole journey can be completed, by hand and by the automated JourneyBot.
- Edit mode and play mode tests pass. V1 tests still pass.
- Average 60 fps on the target Mac at the default quality.
- Playable Mac and Windows builds.
- `docs/ai-evaluation.md` reports honestly what AI did well, what took several tries, and what needs a person.

## Sprint Tasks

### EG-72 Shared contracts, world systems and scene builder
- Story Order: `24.1`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Core`, `World`, `Fx`, `Assets/Game/Editor/Stillwind`
- Acceptance: the whole scene is built from data by one command, with no hand wiring in the Inspector.

### EG-73 Island shape, plants and placement
- Story Order: `24.2`
- Status: in progress
- Owner: `Content`
- Files: `tools/world`, `Assets/Art/World`
- Acceptance: every place can be reached on foot, and nothing stands in water, in the air or inside another thing.

### EG-74 Models, textures and sound made by scripts
- Story Order: `24.3`
- Status: in progress
- Owner: `Content`
- Files: `tools/art`, `tools/audio`, `Assets/Art`, `Assets/Audio`
- Acceptance: all art and sound can be made again from the scripts in the repository.

### EG-75 Sky, time of day and weather
- Story Order: `24.4`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Sky`
- Acceptance: clouds, stars, rain, snow and light change without a visible jump.

### EG-76 Sea, lake, river and waterfall
- Story Order: `24.5`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Water`
- Acceptance: the player can swim, row and skip stones, and the water answers.

### EG-77 Player movement and camera
- Story Order: `24.6`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Player`
- Acceptance: walk, run, jump, glide, swim and ride work with keyboard, mouse and gamepad.

### EG-78 Animals and villagers
- Story Order: `24.7`
- Status: in progress
- Owner: `Game.Stillwind`, `Content`
- Files: `Assets/Game/Stillwind/Life`, `People`
- Acceptance: animals react to the player, and seven villagers follow their day.

### EG-79 Interactions, six landmarks and the whale
- Story Order: `24.8`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Interact`, `Play`, `Landmarks`
- Acceptance: every landmark can be woken in any order, and the whale can be ridden afterwards.

### EG-80 Screens, journal, photo mode and saving
- Story Order: `24.9`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/UI`, `Assets/UI`
- Acceptance: a journey can be left and continued.

### EG-81 Tests by robots, builds and the AI evaluation
- Story Order: `24.10`
- Status: in progress
- Owner: `Game.Stillwind`, `Game.Tests`
- Files: `Assets/Game/Stillwind/Dev`, `Assets/Game/Tests`, `docs/ai-evaluation.md`
- Acceptance: a robot finishes the whole journey with stick and buttons only, there are Mac and Windows builds, and the evaluation says honestly what AI did and did not do well.

### EG-82 Music and sound playback
- Story Order: `24.11`
- Status: in progress
- Owner: `Game.Stillwind`
- Files: `Assets/Game/Stillwind/Audio`
- Acceptance: the music gains an instrument with every landmark, and sounds come from where things are.

### EG-83 Unity upgrade and large files
- Story Order: `24.12`
- Status: in progress
- Owner: `Repo`
- Files: `.gitattributes`, `.gitignore`, `Packages`, `ProjectSettings`, `Assets/Settings`
- Acceptance: the project opens in Unity 6000.7.1f1 without questions, and pictures, sounds and models are stored in Git LFS.

### EG-84 Game book
- Story Order: `24.13`
- Status: in progress
- Owner: `Docs`
- Files: `docs/game-book`, `Assets/Game/Editor/Stillwind/BookShots.cs`
- Acceptance: a book for players shows how to play, every place, neighbour, house, animal, thing and find of version 2.0.0, with pictures from the game itself.

## Status
The game is finished enough to play. What is still open: [stillwind-handoff.md](stillwind-handoff.md).
