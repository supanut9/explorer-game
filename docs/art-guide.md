# Art Guide

Every model, texture and sound is made by code in `tools/`. Nothing is downloaded except six free fonts, three of them Thai. Shaders, water and toys are game code. This file is the single source for scale, naming, colour and technical rules, so parts made separately still look like one world.

## The game in one paragraph
**Stillwind** is a calm third-person exploration game. An explorer lands on an island whose wind has fallen asleep. Six landmarks can be woken by hands-on interaction, and each one puts the island back in motion: sails turn, water falls, flowers open, lamps sweep. High above floats a mossy rock island. When all six are awake it turns out to be a sleeping whale, and it wakes too. No combat, no fail state.

## Look
- Painterly and stylised, like a hand-painted animated film. Soft, chunky, rounded shapes with bevelled edges. Slight hand-made wobble. Clear silhouettes that read from 60 m.
- Warm sunlight, cool blue shade. Bright but not neon.
- Every surface has texture and every object has something that can move.
- Avoid: thin fragile parts, perfectly straight lines, empty flat walls, plain untouched primitives, real brands, readable text, religious symbols, and copying designs from existing games or films.

## Colour anchors
| Use | Colours |
|---|---|
| Meadow | `#9CC24A` sunlit, `#5E9A3E` mid, `#2F5D3A` shade, `#D8CC5A` dry tips |
| Earth | `#8A6A45` path, `#E9D3A1` sand, `#A9A399` warm rock, `#6F727A` cool rock, `#F4F8FC` snow |
| Water | `#6FD8CB` shallow, `#2A8FA8` mid, `#14506F` deep |
| Village | `#F3E8D2` plaster, `#C9583B` red roof, `#3F8086` teal roof, `#B07A4A` wood, `#6E4A33` dark wood |
| Accents | `#E3A93B` mustard, `#E8694A` coral, `#3E9C97` teal cloth, `#4B5A92` indigo |
| Wind magic | `#8FF0E0` aqua glow, `#FFE9A8` warm glow |

## Models
- Use `tools/art/blender/swlib.py`. Read it first. `finish()` joins, bakes shade, exports and renders a preview.
- Metres, Z up, front faces **-Y** in Blender (that becomes +Z in Unity). Origin on the ground at the centre unless a pivot is given.
- Material slots are only the names in `swlib.PALETTE`. Unity swaps them for textured materials, so never paint details as textures: model them. `glass_warm` is plain lit glass. `glass_warm_room` is a window one can look into: the shader paints a room behind it. Build it with `glass()` in `arch_parts.py`, because the shader reads the size of the window from its UV. `window_sky` is real glass, for looking out of a room, and `glass_port` is the round window in a front door.
- Vertex colour is baked for you: R shade, G per-piece tint, B worn edge, A wind sway. Build things from many separate pieces (planks, stones, tiles) so the tint varies.
- Cloth, rope ends, leaves and hanging things get a `sway` weight: 0 where fixed, 1 at the free end.
- Anything that moves on its own is a child with its pivot where it hinges. Game code looks for some child names, for example `door`, `lid` and `sails`. The list is `Contracts()` in `Assets/Game/Tests/StillwindEditMode/ModelTests.cs`, and a test fails when a model lacks one.
- Children named `col_*` are invisible collision shapes (ramps over stairs, simple walls). Use them when the real mesh would snag a walking player: stairs, railings, boats, bridges. Without them the visible mesh is the collider.
- The camera reads some of these names. `col_rail*` never stops it. `col_deck` is a floor: it stops the camera, and it stays solid under whoever stands on it, but whoever swims below is seen through it. `col_hull` is a boat: whoever swims beside it is seen through it. Make each post a shape of its own, or the camera takes a whole pier for a wall.
- Vertex alpha 1 on wood that never sways marks the outer frame of a window in a house with a room. It is not drawn for whoever stands inside, because the room has its own frames (`window()` in `arch_parts.py`).
- Budgets in triangles: small prop 150-1,200, large prop 1,000-5,000, house 8,000-14,000, landmark up to 21,000, villager 7,000, explorer 9,600, animal 1,000-5,000. The whale has 26,600 and the old hollow tree 27,600: there is only one of each.
- People are about 1.55 m tall, doors 2.0 m, rails 0.95 m, steps rise at most 0.22 m and are at least 0.32 m deep.

## Textures
- Tileable PNG, power of two. `<name>_a.png` = colour (sRGB) with height in alpha. `<name>_n.png` = normal XY in RG (OpenGL, +Y up), smoothness in B, occlusion in A (linear).
- Painterly: readable shapes and brushy variation, no photo noise, no baked directional light, no obvious repeating blotch.

## Audio
- WAV, 44.1 kHz, 16-bit, peak at or below -1 dBFS. Loops are seamless. World sounds are mono, ambience beds and music are stereo.

## Make parts again
Needs Blender and Python 3 with numpy, scipy and Pillow.

```
blender -b --factory-startup -t 4 -P tools/art/blender/props.py -- bench crate    # models. Other scripts there: people, animals, trees, nature, landmarks, buildings, whale, homes_a, homes_b
python3 tools/art/textures/build.py grass_meadow                                   # textures
python3 tools/audio/build.py 'foot_*'                                              # sounds. --list shows every name
WAIT=900 tools/dev/unity.sh WorldBuilder.Assets                                    # then let Unity take them in (start it first: tools/dev/unity.sh start)
```
