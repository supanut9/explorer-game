# Game Spec

## Game summary
A simple 3D exploration game where the player selects `Male` or `Female`, then explores a natural environment with trees, animals, mountains, houses, and NPCs.

## V1 scope
- Third-person controller on PC.
- Two avatar choices only: male and female.
- One persistent flow with multiple zones.
- Light interaction only: talk, inspect, observe.
- Placeholder assets are acceptable for the first playable pass.

## Out of scope for v1
- Combat
- Inventory
- Quest chains
- Combat stats or leveling
- Multiplayer
- Complex character customization

## World structure
- `VillageZone` is the starting area.
- `ForestZone` is a connected exploration area.
- `MountainZone` is a connected exploration area.
- The world should feel natural, not system-heavy.

## Interaction rules
- NPCs should present a simple talk prompt and dialogue placeholder.
- Objects can be inspectable with a short description.
- Animals should move or idle naturally, but remain non-hostile.

## UI rules
- Character select should be minimal and obvious.
- On-screen prompts should be lightweight.
- The game should not introduce extra UI systems until the core loop is stable.

## Technical assumptions
- Unity `6000.7.1f1` LTS (v1 was made with `6000.4.0f1`)
- URP
- Input System
- Single-player only
- Code-driven bootstrap and repeatable editor tooling

## V2: Stillwind
V2 is a new world made for the AI showcase. It has its own scene (`Assets/Scenes/Stillwind.unity`), code (`Assets/Game/Stillwind`) and art (`Assets/Art`). The v1 scenes above stay in the project unchanged.

- **Story:** the wind of an island has fallen asleep. Wake six landmarks in any order, and each one changes the island and adds an instrument to its music. When all six are awake, the mossy rock in the sky opens an eye: it is a whale, and it comes when it is called.
- **Landmarks:** windmill (pull the lever), singing stones (play the melody back), lake gate (push the capstan), heart tree (lead three lights home), lighthouse (light the lamp), summit bell (swing the log).
- **Movement:** walk, run, jump, glide, swim, bounce, row, swing, ride the whale, hold on to a dolphin.
- **Small play:** pet, feed, help to pull in a fish, skip stones, shake trees, play instruments, light fires, roll snow, sit, lie in a hammock, look through telescopes, take photographs. Eight toys: paint a picture, build a sand castle, fly a kite, blow soap bubbles, fold paper boats, light sky lanterns, draw pictures between the stars, blow dandelions. 46 discoveries in the journal.
- **Houses:** six houses can be entered. Four belong to villagers, who are at home in the evening. One is a painter's studio. The empty one becomes the player's own: a bed to sleep in until the morning, their own photographs on the wall, a souvenir for every place they have woken, and a small moving model of the island.
- **People and animals:** seven villagers who follow their day, and animals that notice the player. Far out at sea three dolphins come to whoever waits for them.
- **There is no way to fail:** no combat, no timers, no inventory. The journey is saved by itself.
- **Platforms:** Mac and Windows, keyboard and mouse or gamepad.
- **Unity:** `6000.7.1f1` LTS for the whole project, v1 included.
