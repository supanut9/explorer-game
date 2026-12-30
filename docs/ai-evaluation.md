# How far can AI go in Unity?

**AI built almost all of Stillwind in Unity. A robot played the whole story on the first day.** AI made the island, models, sounds, code, English and Thai text, tests, Mac and Windows apps and trailer.

**Hundreds of tests passed while the game showed words on black.** The robots drew their own pictures. Only a real window showed that the island was missing. The owner got a working picture on 30 December.

**Start M25 on the Mac.** Its title, menus and first steps looked right in a real window. A robot finished the story without getting stuck. A person still needs to judge the controls, the sound and the fun.

The AI that built Stillwind wrote this report from its [diary](evaluation/notes.md), 27 to 31 December 2026. Another AI checked an earlier draft against the diary.

## What AI built

The AI estimates it took 3½ hours to build enough for the first full journey. It spent the other 69½ hours adding things to do, improving pictures and finding faults.

![The first game and Stillwind](evaluation/27_first_game_and_stillwind.jpg)

| | First game (March 2026) | Stillwind |
|---|---|---|
| World | 3 small zones made of placeholder shapes | 1 island with village, harbour, forest, ruins, lake, river, snowy mountain and sea |
| Things to do | Talk, inspect | About 180 different actions (counted by what the button says), 6 landmarks to wake, 6 houses to walk into, 46 journal pages, dolphins to swim with, a whale to ride |
| C# code, with editor tools, robots and tests | 29 files, 3,400 lines | 381 files, 94,400 lines |
| Models, textures, sounds | 0, 0, 0 | 203, 120, 304 |
| Automatic tests | 20 | 669 passed, 1 skipped on purpose |
| Languages | English | English and Thai (1,488 texts) |

![Around the island](evaluation/26_around_the_island.jpg)

## See it yourself in ten minutes

1. **Watch the trailer** at `Builds/Stillwind_trailer.mp4`.
2. **Start M25** at `Builds/Play/Stillwind.app`. Choose "ไทย" on the title page for Thai.
3. **Follow the red arrow** through the village to the windmill on the hill, and pull its lever. Six places like this wake the island.
4. **Jump off something high and press Space again** in the air to glide.
5. **Touch things.** Pet the dog, ring the bells, sit down at the marimba, roll a snowball, swim out until dolphins come. In the evening, knock at a house with a light in it.

All keys are on one page in the pause menu (Esc).

## Part by part

A **robot** follows a script. A **guest** is an AI that plays from pictures. A **helper** builds one part. A **reviewer** is an AI that checks work it did not build.

| Part | Verdict | What happened |
|---|---|---|
| Code | Needed review | Most code compiled and ran on the first try. Reviews and tests found more than 350 faults. |
| Plants, sky, weather | Strong | The grass (59,000 blades in one view) worked as soon as one setting was right. Snow, forest floor and footprints took one or two more tries each. |
| Houses, props | Better at a distance | Helpers used scripts in Blender, a free 3D program. They remade 42 models on 27 December. On 30 December they remade 85 of the 203 for close views. The groups may overlap. |
| Water and light | Good after repairs | For hours the AI missed that the sea had no foam or reflections. Reflections still tear near the shore and around leaping dolphins. |
| Island layout | Good after checks | Scripts placed 6,000 plants and rocks and 909 other objects. On the paths you pass something to touch at least every 18 seconds. At first a 7 m wall blocked the summit trail. The river ran uphill in two places. |
| Rooms | Good after repairs | Three helpers and the main AI furnished six houses in one evening. The lighting took several tries. |
| Dolphins | Good after repairs | One helper made the model, movement, sounds, texts and tests in under three hours. |
| Story, texts, menus, journal | Good after repairs | One journal page was impossible to earn. A tested hint never appeared. The last task ended by itself. Readers found 49 false statements in about 1,500 sentences. Tests missed all of this. |
| Thai | Needs a Thai speaker | AI editors corrected 62 of the first 1,211 texts and 20 of the last 130. AI guests praised the Thai. |
| Animation | Fair | Code moves the bodies. Sitting and petting took several tries. For two days boots floated above the lighthouse steps. |
| People and animals | Fair | Up close, a face had no eyes and a scarf looked like two extra arms. AI remade hands, hair and fur. |
| Accessibility | Needs players | A tap now rings the summit bell. With "Less camera movement" on, sitting down used to turn the view by 115 degrees. An AI guest caught it. |
| Speed | Measured in full screen | The MacBook Air M1 showed about 57 to 60 pictures a second. The game drew 0.6 to 0.96 million pixels for the world and enlarged the picture. |
| Movement and camera | Feel unknown | A robot walked, climbed and glided through the story. A person still needs to try the controls. |
| Sound and music | Unheard | Code made 304 pieces. A reader found 14 faults by reading the code. Villagers hiccuped instead of speaking. Nobody has listened. |
| Trailer | Sound unknown | The game filmed itself. A script cut the 73.5 seconds to its music. The film of 30 December shows the dolphins, an evening in a home and the scarf as well. |
| Fun | Unknown | Two AI guests reached the ending from saved games. No person has judged the game. |

## What went wrong, and how it was found

### How a repaired game still showed a black screen

**First the picture tore.** From 28 December at 00:37 the Mac game used Apple's MetalFX to enlarge the picture. It could not read several samples per pixel. The hidden camera drew at full size and skipped that step. A speed test gave an impossible number. Its pictures showed torn tiles. The hidden camera now enlarges pictures too.

The picture on the left broke into tiles. On the right the square is whole.

![The torn picture and the whole square](evaluation/35_torn_screen.jpg)

**Then the interface wiped the island away.** An AI tool switches on `clearColor` to take pictures in the Editor. On 29 December at 10:54 another tool saved that setting. It went into M21, M22, M23 and the Windows build of 29 December.

At 08:40 on 30 December the AI handed over M23 as "repaired". The tear was gone. **M23 still showed words on black.**

At 16:27 the AI opened a real window for the first time since 27 December. The title picture was 81 % black. The first steps ashore were 100 % black. A small window was black too. That ruled out the enlarger. The AI switched off `clearColor` by changing one byte in a copy. The island came back. That took 12 minutes. The owner got M23b at 16:41.

On the left the arrow points across a black screen. On the right the path is visible again.

![The first steps ashore before and after the repair](evaluation/34_black_screen.jpg)

**Why the tests passed.** Without a window the robots put the interface over the island themselves. They missed the screen going black. The game, the builder and a test now check the setting.

**The robots also showed trees made of dots.** Both art directors flagged them. Every tree was whole in 69 pictures from a real window. The dots came from the robots' hidden camera.

A real window also gave the first proof that the finished app could take a photograph. The photo camera cannot take one without a window.

**Before anyone gets a copy, run `tools/dev/window.sh` on it in a real window and look at the pictures.** The game draws even behind the lock screen.

### A camera test that never tried to turn

With "Less camera movement" on, a slow turn past a trunk made the view jump back repeatedly. The test never turned the view. Three readers found this and nine other faults on 30 December.

Claude fixed three label faults at 16:53. From 17:02 to 17:19 Codex worked in its own copy. It fixed seven faults with the camera and how players use things. Claude checked the changes and brought them in at 17:20.

| What Codex simulated | Before | After |
|---|---|---|
| Slow turns past a trunk that worked | 6 of 36 | 36 of 36 |
| How far the rowing boat turned off course in 20 seconds with "walk on by itself" | 41 degrees | 0.8 degrees |
| Paper boats that reached the river from the lake shore | 215 of 216 | 216 of 216 |

At 17:27 stricter tests found six more cases. The view slid 25 degrees past a trunk by itself instead of cutting once. During one talk a face was at the very edge of the picture.

### One complete run

From 17:46 to 21:34 Codex worked alone. It fixed all six cases, ran every test group and fixed what failed. After 18:02 it changed only tests. The Mac has no fan and often needed a rest.

**For the first time all groups ran on the same game code.** 663 tests passed and none failed. One whole journey was skipped on purpose. A robot plays it in the finished app instead.

M24 was built at 21:36. The title, menus, opening film, first steps, journal, photo mode and pause looked right in a real window. The title looked right in full screen too. Without a window the robot finished the story in 426 seconds. It reported "everything worked" and never got stuck. The owner got M24 at 21:46 in `Builds/Play` and `Builds/Mac`.

### A wrong explanation, told too early

After the owner had M24, the AI noticed a dark triangle in its new pictures of Juno's and Ines' rooms. It was sure that the camera cut a ceiling beam open. It wrote a repair and told the owner about it. Then an exact test found almost no beam cut open, and the triangle was still there. The AI took its repair out again.

Next it switched things off one by one. Without the outside of the house the triangle was gone. While somebody is inside, a rule hides the frames on the outside of the windows. Upstairs it took only some corners of each frame and pulled the rest across the picture.

![Juno's room before and after the repair](evaluation/36_dark_triangle.jpg)

A count found the same fault in a third house, which no picture had shown. With the old rule the new test fails for exactly these three houses. With the new one it passes for all six.

**The triangle was already in the 69 pictures from that afternoon.** The AI had looked at them and called them fine.

The quick tests and the tests for rooms and view ran again, 272 in all, and passed. M25 was built at 23:44. A robot finished its story in 411 seconds. The title in full screen and the first steps in a window looked right. The repaired rooms were only checked without a window. The owner got M25 at 23:58.

### Other ways faults came to light

[How the faults were found](evaluation/how-faults-were-found.md) has 66 entries.

| Found by | Example |
|---|---|
| A test for settings left behind | A test run stopped early and left a coarse picture setting in the project. A new test caught it. The tools now restore the old setting. |
| Looking at pictures | The menu test passed. Its own picture showed the player starting under water beside the pier. |
| Fresh eyes | Five reviewers looked at 150 to 510 pictures each. Each named 15 to 20 flaws. A hand sank 13 cm into a dog. A garland hung in midair. |
| Asking what happens the second time | After the ending, in a new journey without closing the game, nobody could get on the whale. |
| Checking a repair | An earlier camera repair made the view jump 45 times in three seconds behind a tree. The test counted the jumps but only judged the turning. This fault never reached a finished version. |
| Checking each sentence | The journal sent people 150 metres away from the turtles. Two villagers promised a voyage that never happened. |
| Guests who played from pictures | One guest spent 117 of 316 moves on the mountain at night in snow. Another looked for a scarf "in my house". Which house? |
| Starting the game like a player does | The very first start, with nothing prepared, stood still for about 12 seconds. |
| Reading how a real mouse works | On a Mac Unity reports only a quarter of the mouse movement. Tests skipped that step. The game now measures it on the title page. |
| Listening to a helper | A helper reported the cause of the missing foam and reflections three hours before the main AI believed it. |
| Looking at individual runs | In 37 of 102 runs the player went straight over the new mountain railings. |
| Running a new test on the old fault | A petted cat stared like an owl. The test written for it passed with the staring cat as well. **A test that has never failed proves little.** |
| A picture of a bare meadow | The disk had been nearly full, and Unity had saved the island with 10 MB of zeros in it. Every tool had reported success. |
| You | You asked why the scenery switched on and off. Nobody had announced the speed test. Film cuts also hid small things for one frame. |
| Reading the helpers' reports | **Twice a helper began to take apart one of Unity's program files. The licence forbids that.** The files are gone. Every brief now includes the rule. |
| Looking at the finished app, **cause not proven** | A villager grew long spikes out of the face. It was seen once and could not be repeated. The likely part of the engine is no longer used. |

On the left the start passed its test under water. On the right the player arrives on the pier.

![A test that passed, and what its picture showed](evaluation/22_arrival_before_after.jpg)

The lawn grew into the sea on the left. The repaired shore is on the right.

![Lawn that grew into the sea, and the repaired shore](evaluation/28_shore_before_after.jpg)

The robot reported "everything worked" on the left. The missing wall is back on the right.

![The missing wall in the baker's house, and the repaired room](evaluation/33_wall_before_after.jpg)

## Speed on the screen

Earlier on 30 December the AI measured full screen speed for the first time since 27 December. Two rounds of eleven views gave 59.5 and 57.1 pictures a second. At 2880 x 1800 on Medium the game drew the world with 0.60 to 0.96 million pixels. Words and menus used the full resolution.

The hidden tests suggested the Mac could draw more pixels and still keep up. The table counts late pictures out of about 90 per view in a test of five sizes.

| Million pixels for the world | Pier | Square | Meadow |
|---|---|---|---|
| Up to 0.91 | 0 | 0 | 0 |
| 1.30 | 5 | 0 | 3 |
| 2.26 | 29 | 14 | 17 |

After about three minutes macOS reported its second heat level. A long session still needs checking.

## Adding something large to a finished game

On the second evening AI added rooms, dolphins and a scarf for the whale. By the time two reviewers looked, the tests were passing. The reviewers found 34 faults in the rooms, dolphins, sounds and photo mode.

![Six furnished houses in the evening](evaluation/29_six_rooms_in_the_evening.jpg)

![Dolphins](evaluation/30_dolphins.jpg)

A neighbour promised to knit a scarf for the whale. The AI made a hundred metres of knitting. It took nine looks at pictures. At first the scarf was inside out. Later it looked like a row of grubs.

![The whale wears its scarf](evaluation/31_scarf.jpg)

The next night the village got rooms behind its windows. Lights come on in heavy rain. Four villagers walk home in the evening and sit in their own chairs.

![Evening in the village](evaluation/32_evening_in_the_village.jpg)

Most of the work on 29 and 30 December went into repairs. Many brought new faults.

## What AI could not do here

- Accept licence terms, type passwords or answer the Mac's keychain questions.
- Judge feel, sound, difficulty or fun.
- Prove the cause of the torn face.
- Try a Windows PC or a real gamepad. Code reviews found nine Windows faults and ten gamepad faults.

## How well does Unity suit AI?

Without a window Unity could import assets, build the scene, play, run tests and make apps. Seeing what reached the screen took a separate check.

**What helped**
- Code is plain text, and mistakes in it come back as exact messages within seconds.
- A script rebuilds the island from its plan. Fix mistakes in the plan.
- The game can run about 12 times faster than real time in tests. A journey of 12 minutes takes about one.

**What got in the way**
- Unity ignored an old setting without a word. That cost the game its foam and reflections. MetalFX gave no warning either.
- Dialog boxes that wait for a click, such as the licence terms and the Safe Mode question.
- Unity's command-line tool kept asking for the Mac's keychain. The AI replaced it with a small remote control.
- Thirteen helpers at once were too many for this Mac. One test failed just from the load. Heat slowed tests down too. The Editor crashed three times. The finished game never crashed.

## What it cost

| | |
|---|---|
| Time | About 73 hours counted between 27 December 11:42 and 31 December 00:08. This includes time when the Mac had to rest. |
| Your part | Installing Unity, accepting its terms, power for the Mac, and about a dozen short messages. |
| AI | One main session, 44 helpers and 72 reviewers and guests. |
| How they shared the work | Claude led the work. Codex helped on day one and handled the whole test phase alone on the evening of 30 December. |
| Text written, including thinking | About 36.1 million tokens. The main session wrote 10.3 million and helpers wrote 25.8 million. |
| Tokens used | Codex reported 258,621, 85,204 and 188,940 for its three evening jobs. |
| Money | No assets were bought. Your subscriptions covered the AI work. The price without them is unknown. People made the six free fonts (SIL Open Font License). |

## How far is it from a release?

**The story is playable from start to finish.** People still need to try it. The Windows app was built from the same code as M25. Nobody has started it on a PC. Release also needs a decision on signing the Windows app, speed checks on other computers and a page saying what AI made. The [handoff](planning/stillwind-handoff.md) lists known faults and checks before release.

## Could a developer take it over?

A reviewer read about 75 files and counted the rest with a script. Nearly everything a developer would usually set up by hand exists only as C# or Python text.

| Structure | Easy to read | The way Unity is meant to be used | Hard to break | Tests | Documents |
|---|---|---|---|---|---|
| 6 of 10 | 6 | 4 | 8 | 7 | 7 |

- The reviewer praised the tests, graphics code and saved games.
- Changes made by hand in the scene disappear on the next build. Names vary across the code. All 94,400 lines still lack a history in git.
- The reviewer guessed an experienced Unity developer would need one or two weeks to take over.

A new AI tried [How to change things](how-to-change-things.md). It worked out how to change a sentence, move a bench and a house, and run faster. Each took 23 to 42 steps.

Neither reviewer started the game.

## Could AI make a horror game in one small shop?

**It looks possible.** A shop takes less work than an island. That leaves time to try each object several ways.

- **Use what AI is good at.** Try rain on the window, fog and things that move when nobody looks.
- **Plan extra time for indoor light.** It took several tries here.
- **Avoid faces close up.** Masks, silhouettes and distance hide that weakness.
- **Plan for a listener from the first day.** Sound is a large part of horror, and AI cannot hear.
- **Reuse Stillwind's interactions, menus, saving, speed control, test robots and build scripts.** The first-person view has to be new.
- **On Steam** you have to say which content that players see or hear was made by AI ([PC Gamer on the rule](https://www.pcgamer.com/software/ai/steam-updates-ai-disclosure-form-to-specify-that-its-focused-on-ai-generated-content-that-is-consumed-by-players-not-efficiency-tools-used-behind-the-scenes/)).

**What the AI would do differently next time**
1. Start the finished app in full screen on day one and **after every change to the picture**. Test a fresh start too.
2. Let a person play for ten minutes after the first hour, and every day after that.
3. Look at pictures after every change, even when all tests pass, and let somebody else look at them too.
4. Give reviewers one question each. Check their findings before dismissing them.
5. Run each new test on the old code. Check that it catches the fault.
6. Run four or five helpers at once on this Mac. Tell each one what is forbidden.

## Still to check

| What | Who |
|---|---|
| Check each new copy in a window and full screen. | Whoever hands it over must run `tools/dev/window.sh` and look at the pictures. |
| How walking and gliding feel. Turn slowly past a tree with "Less camera movement" on. Try a mouse and a trackpad. | A person |
| All sounds and music | A person |
| Where a new player gets lost or bored | A person. Only a robot has played the whole story in one go. The two guests who reached the ending started with four of the six places awake. |
| Whether the Thai sounds natural | A person who speaks Thai |
| The Windows version on a real PC | A person |
| A real gamepad | A person |
| Speed during a long session as the Mac warms up, and on other computers | A person or the AI, in full screen |
