using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Everything the journal promises can be found by doing what its hint says. Nobody should look for a page that cannot be filled:
    /// once a snowball could not grow as large as its page wanted it, and no other test had noticed.</summary>
    public sealed class JournalTests : PlayTest
    {
        // Found by the journey and visiting robots or by tests of their own.
        static readonly string[] s_Elsewhere =
        {
            "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit", "whale", "sky_back", // the journey robot
            "home", // HomeTests go through that door
            "dolphins", // DolphinTests
        };
        static readonly string[] s_Places = { "village plaza", "forest giant_tree", "cherry cherry", "ruins ruins", "viewpoint viewpoint", "islet islet", "waterfall waterfall", "hot_spring hot_spring" };
        static readonly string[] s_Shy = { "deer", "rabbit", "owl", "turtle", "crab" };
        static readonly string[] s_Here =
        {
            "fox", "sheep", "cat", "ducks", "frog", "butterfly", "fish", "glide", "updraft", "skip_stone", "mushroom", "swing", "snowball", "boat", "music", "campfire", "chest",
            "stargazing", "sunrise", "rainbow", "aurora", "scarf", "fireflies"
        };

        static IEnumerator Press()
        {
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
        }

        /// <summary>Turns the view toward something with the stick, as a thumb does.</summary>
        static void Look(Vector3 at)
        {
            Vector3 v = Cam.Rig.Camera.transform.InverseTransformPoint(at);
            float yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, pitch = Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg;
            GameInput.FakeLook = new Vector2(Mathf.Clamp(yaw * 0.03f, -0.5f, 0.5f), Mathf.Clamp(pitch * 0.03f, -0.5f, 0.5f)); // any harder and the view swings to and fro
        }

        /// <summary>Goes on tiptoe.</summary>
        static void Creep(Vector3 way) { Push(way); GameInput.FakeMove *= 0.3f; }

        /// <summary>A place to stand, so far from something and with nothing in between.</summary>
        static bool Spot(Vector3 at, float away, out Vector3 feet, bool swims = false, bool clear = true)
        {
            for (int i = 0; i < 48; i++)
            {
                float far = away * (i < 24 ? 1f : 0.7f);
                Vector3 q = at + Compass(i * 15f) * far;
                feet = Land(q.x, q.z);
                bool wet = WaterSurface.TryGet(new Vector3(q.x, 1f, q.z), out float level, out _) && level > feet.y + 0.3f;
                if (wet && !swims) continue;
                if (wet) feet.y = level - 1.1f;
                else if (Island.Normal(q.x, q.z).y < 0.82f || !Inside.Fits(feet + Vector3.up * 0.05f)) continue;
                if (clear && Physics.Linecast(feet + Vector3.up * 1.7f, at + Vector3.up * 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            feet = at;
            return false;
        }

        /// <summary>The quieter the island, the fewer animals live on it: four places are awake.</summary>
        static IEnumerator Lively()
        {
            for (int i = 0; i < 4; i++) if (!Progress.Now.woken.Contains(i)) Progress.Now.woken.Add(i);
            Clock.Paused = true;
            yield return Seconds(8f);
        }

        /// <summary>The sky is watched by the real clock, and tests run much faster than that.</summary>
        static IEnumerator Watch(string id, float seconds, System.Action look)
        {
            float real = Now;
            for (float t = 0f; (t < seconds || Now - real < seconds) && !Progress.Found(id); t += Time.deltaTime) { look(); yield return null; }
            LetGo();
        }

        static float Toward(Vector3 from, Vector3 to) => Quaternion.LookRotation(new Vector3(to.x - from.x, 0f, to.z - from.z)).eulerAngles.y;

        static IEnumerator Found(string id, float most, string by) => Until(() => Progress.Found(id), most, $"the page \"{id}\" to be written by {by}");

        [Test]
        public void EveryPageHasSomebodyWhoTriesToFillIt()
        {
            var tried = s_Elsewhere.Concat(s_Places.Select(p => p.Split(' ')[0])).Concat(s_Shy).Concat(s_Here).ToList();
            Assert.That(Journal.All.Select(d => d.Id), Is.EquivalentTo(tried), "A page has come or gone. Give it a test that earns it, or put it on the list of those who do.");
        }

        [UnityTest]
        public IEnumerator EveryPlaceIsNoticed([ValueSource(nameof(s_Places))] string what)
        {
            string id = what.Split(' ')[0];
            Vector3 middle = Island.Place(what.Split(' ')[1]);
            if (id == "waterfall") Progress.Now.woken.Add((int)Landmark.Sluice); // before that there is no water in it
            Assert.That(Spot(middle, id == "hot_spring" ? 4.6f : 13f, out Vector3 feet, false, false), $"There is no place to stand near {what}.");
            yield return Put(feet, Toward(feet, middle));
            if (id == "hot_spring")
            {
                yield return Until(() => Interactor.Target is HotSpring, 5f, "the pool to be offered");
                yield return Press();
            }
            yield return Found(id, 6f, "somebody who stands there");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryShyAnimalCanBeWatched([ValueSource(nameof(s_Shy))] string kind)
        {
            if (kind == "owl") Clock.Hour = 22.2f;
            yield return Lively();
            float near = kind == "deer" ? 6f : kind == "rabbit" ? 8f : kind == "owl" ? 5f : kind == "turtle" ? 5f : 2.5f, begin = kind == "crab" ? 9f : 18f, spent = 0f;
            var tried = new HashSet<Animal>();
            int tries = 0;
            for (; tries < 9 && !Progress.Found(kind); tries++)
            {
                Animal one = WildlifeSystem.Current.Animals.Where(a => a.Kind == kind && a.Present && !tried.Contains(a)).OrderBy(a => Flat(a.Position, Me.Position)).FirstOrDefault();
                if (one == null) break;
                tried.Add(one);
                if (!Spot(one.Position, begin, out Vector3 feet, kind == "turtle")) continue;
                yield return Put(feet, Toward(feet, one.Position), 0.3f);
                for (float t = 0f; t < 25f && !Progress.Found(kind); t += Time.deltaTime)
                {
                    if (Flat(one.Position, Me.Position) > near) Creep(one.Position - Me.Position); else GameInput.FakeMove = null;
                    Look(one.Position + Vector3.up * 0.3f);
                    spent += Time.deltaTime;
                    yield return null;
                }
                LetGo();
            }
            Assert.That(Progress.Found(kind), $"Crept up to {tried.Count} of this kind for {spent:F0} s altogether and none of them got into the journal: {kind}. {Where()}");
            TestContext.WriteLine($"{kind}: {tried.Count} tried, {spent:F0} s");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheFoxComesToWhoeverStandsStill()
        {
            yield return Lively();
            Fox fox = WildlifeSystem.Current.Fox;
            float t = 0f;
            int meetings = 0;
            string why = "";
            Vector3 edge = Island.Place("forest_gate"), outside = (Vector3.zero - edge).normalized;
            bool Gone() => (bool)Inside.Get(fox, "_gone");
            // It runs away twice. The third time it wants to come closer.
            for (; meetings < 12 && !Progress.Found("fox"); meetings++)
            {
                for (int k = 0; k < 8 && Gone(); k++) // it lives at the edge of the forest, and comes out when somebody is there
                {
                    if (!Spot(edge + outside * (6f + 4f * k), 3f, out Vector3 wait, false, false)) continue;
                    yield return Put(wait, Toward(wait, edge));
                    yield return Try(() => !Gone(), 12f, _ => { });
                }
                if (!Spot(fox.Position, 15f, out Vector3 feet)) { why += $" no place near {fox.Position:F0} (there {fox.Present}, gone {Inside.Get(fox, "_gone")});"; yield return Seconds(4f); continue; }
                yield return Put(feet, Toward(feet, fox.Position), 0.2f);
                for (float s = 0f; s < 60f && !Progress.Found("fox") && !Gone(); s += Time.deltaTime) { Look(fox.Position + Vector3.up * 0.3f); t += Time.deltaTime; yield return null; }
                LetGo();
                yield return Seconds(3f);
            }
            Assert.That(Progress.Found("fox"), $"Stood still before the fox {meetings} times, {t:F0} s altogether, and it never came.{why} {Where()}");
            TestContext.WriteLine($"the fox came at meeting {meetings}, after {t:F0} s of standing still");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverIsTameCanBePetted([Values("sheep", "cat")] string kind)
        {
            yield return Lively();
            for (int i = 0; i < 5 && !Progress.Found(kind); i++)
            {
                Animal one = WildlifeSystem.Current.Animals.Where(a => a.Kind == kind && a.Present).OrderBy(a => Flat(a.Position, Me.Position)).ElementAtOrDefault(kind == "cat" ? 0 : i);
                Assert.IsNotNull(one, $"There is no {kind}.");
                if (!Spot(one.Position, 6f, out Vector3 feet)) continue;
                yield return Put(feet, Toward(feet, one.Position), 0.3f);
                for (float t = 0f; t < 25f && !Progress.Found(kind); t += Time.deltaTime)
                {
                    if (Interactor.Target is PetSpot p && p.GetComponentInParent<Transform>().name == kind) { LetGo(); yield return Press(); yield return Seconds(2f); continue; }
                    if (Flat(one.Position, Me.Position) > 1f) Creep(one.Position - Me.Position); else GameInput.FakeMove = null;
                    Look(one.Position + Vector3.up * 0.3f);
                    yield return null;
                }
                LetGo();
            }
            Assert.That(Progress.Found(kind), $"Nobody can pet a {kind}. {Where()}");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheDucksComeForBread()
        {
            yield return Lively();
            for (int i = 0; i < 4 && !Progress.Found("ducks"); i++)
            {
                Animal mother = WildlifeSystem.Current.Animals.First(a => a.Kind == "duck");
                Vector3 feet = Vector3.zero;
                bool shore = false;
                for (float far = 3f; far < 60f && !shore; far += 3f) shore = Spot(mother.Position, far, out feet);
                Assert.That(shore, $"There is no shore near the ducks at {mother.Position:F0}.");
                yield return Put(feet, Toward(feet, mother.Position));
                Food bread = Food.Make(Food.Kind.Bread, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
                yield return Until(() => Interactor.Target == bread, 5f, "the bread to be offered");
                yield return Press();
                yield return Until(() => HandItem.Current == bread, 3f, "the bread to be in the hand");
                for (float t = 0f; t < 0.8f; t += Time.deltaTime) { Look(mother.Position + Vector3.up); GameInput.FakeUse = t > 0.3f; yield return null; }
                LetGo();
                for (float t = 0f; t < 20f && !Progress.Found("ducks"); t += Time.deltaTime) yield return null;
            }
            Assert.That(Progress.Found("ducks"), $"Four loaves of bread, and the ducks never came. {Where()}");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AFlatStoneSkipsThreeTimes()
        {
            Vector3 lake = Island.Place("lake_centre");
            int thrown = 0;
            for (; thrown < 8 && !Progress.Found("skip_stone"); thrown++)
            {
                StoneSkipper shore = All<StoneSkipper>().OrderByDescending(k => Flat(k.transform.position, Island.Place("lake_dock"))).First(); // away from the boards of the dock
                yield return Put(Land(shore.transform.position.x, shore.transform.position.z), Toward(shore.transform.position, lake), 1.5f);
                SkipStone stone = Interactable.All.OfType<SkipStone>().Where(s => s.Available && Flat(s.transform.position, shore.transform.position) < 9f).OrderBy(s => Flat(s.transform.position, lake)).ElementAtOrDefault(thrown % 3);
                Assert.IsNotNull(stone, "No flat stone lies anywhere.");
                Vector3 at = stone.transform.position, back = (at - lake).normalized;
                yield return Put(Land(at.x + back.x * 0.5f, at.z + back.z * 0.5f), Toward(at, lake));
                yield return Until(() => Interactor.Target is SkipStone, 4f, "the stone to be offered");
                yield return Press();
                yield return Until(() => HandItem.Current is SkipStone, 3f, "the stone to be in the hand");
                for (float t = 0f; t < 1.6f; t += Time.deltaTime) { Look(new Vector3(lake.x, Island.Data.lakeLevel + 1f, lake.z)); GameInput.FakeUse = t > 0.4f; yield return null; }
                LetGo();
                yield return Try(() => Progress.Found("skip_stone"), 6f, _ => { });
            }
            Assert.That(Progress.Found("skip_stone"), $"{thrown} stones thrown with all one's might, and none skipped three times.");
            TestContext.WriteLine($"{thrown} stones");
        }

        [UnityTest]
        public IEnumerator SomebodyWhoSwingsCanJumpOff()
        {
            SwingSeat swing = Nearest<SwingSeat>(Island.Place("swing"));
            yield return Put(swing.transform.position - swing.transform.forward * 0.9f, swing.transform.eulerAngles.y);
            yield return Until(() => Interactor.Target == swing, 5f, "the swing to be offered");
            yield return Press();
            yield return Until(() => Me.State == MoveState.Attached, 4f, "the player to sit on the swing");
            for (float t = 0f; t < 45f; t += Time.deltaTime)
            {
                float a = (float)Inside.Get(swing, "a"), w = (float)Inside.Get(swing, "w");
                if (a > 0.65f && w > 0f) break;
                GameInput.FakeMove = new Vector2(0f, w >= 0f ? 1f : -1f);
                yield return null;
            }
            GameInput.FakeMove = null;
            GameInput.FakeJump = true;
            yield return Seconds(0.1f);
            LetGo();
            yield return Found("swing", 3f, "a jump from the swing");
            yield return Safe(12f, "the jump from the swing");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ASnowballGetsAsLargeAsItsPageWants()
        {
            // The only level snow of the island lies up there behind the bell house, between a cairn and a rock. Round and round, as on a race track.
            Vector3 middle = new Vector3(29.6f, 0f, 230.6f); // a little further east the ball rubs against the cairn
            Vector3 Track(float far)
            {
                const float straight = 2.6f, bend = 1.2f, half = bend * Mathf.PI;
                far = Mathf.Repeat(far, 2f * (straight + half));
                bool back = far >= straight + half;
                if (back) far -= straight + half;
                Vector3 p = far < straight ? new Vector3(far - straight * 0.5f, 0f, -bend) : new Vector3(straight * 0.5f + bend * Mathf.Sin((far - straight) / bend), 0f, -bend * Mathf.Cos((far - straight) / bend));
                return middle + (back ? -p : p);
            }
            const float begin = 6.37f; // the far corner: from the near one the rope of the bell is offered, and it goes before the snowball
            yield return Put(Land(Track(begin).x, Track(begin).z), 270f);
            yield return Until(() => Interactor.Target is SnowPatch, 3f, "a snowball to be offered"); // by keys only, as a player does it
            yield return Press();
            yield return Until(() => HandItem.Current is SnowInHand, 3f, "the snowball in the hand");
            yield return Seconds(0.5f);
            yield return Press();
            yield return Until(() => Me.State == MoveState.Attached, 3f, "the player to start rolling it");
            yield return Seconds(0.4f);
            Snowball ball = All<Snowball>().FirstOrDefault();
            Assert.IsNotNull(ball, "There should be a snowball in front of the player.");
            float rolled = 0f;
            Vector3 last = ball.transform.position;
            float along = begin;
            for (float t = 0f; t < 70f && ball != null && !Progress.Found("snowball"); t += Time.deltaTime)
            {
                while (Flat(Track(along), ball.transform.position) < 1.4f) along += 0.1f; // always a little ahead of the ball
                Push(Track(along) - ball.transform.position);
                yield return null;
                if (ball == null) break;
                rolled += Flat(ball.transform.position, last);
                last = ball.transform.position;
            }
            LetGo();
            Assert.That(Progress.Found("snowball"), ball == null ? $"The snowball broke after {rolled:F0} m, at {last}." : $"After {rolled:F0} m through the snow the ball lies at {last} and is only {(float)Inside.Get(ball, "r") * 2f:F2} m across.");
        }

        /// <summary>A new rule against snowballs on flagstones took the land itself for one, and for a morning nobody could make a snowball any more.</summary>
        [UnityTest]
        public IEnumerator ASnowballIsOfferedWhereSnowLiesAndNowhereElse()
        {
            string wrong = "";
            foreach (var (x, z, yaw, snow) in new[] { (-16.8f, 267f, 90f, true), (-15.2f, 266f, 0f, true), (12f, 290f, 0f, true), (10f, 295f, 0f, false), (24f, 300f, 180f, true), (35f, 212f, 90f, true), (-14f, 252f, 270f, true),
                                                      (52f, -24f, 0f, false), (0f, -208f, 0f, false), (28f, 218.6f, 200f, false) }) // a meadow, the plaza, the stone floor of the bell house, and bare earth between the snow
            {
                Vector3 feet = Land(x, z);
                if (Physics.Raycast(feet + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 4f, 1, QueryTriggerInteraction.Ignore)) feet.y = Mathf.Max(feet.y, hit.point.y);
                yield return Put(feet, yaw);
                bool asked = false;
                yield return Try(() => Interactor.Target is SnowPatch, 2.5f, yes => asked = yes);
                if (asked != snow) wrong += $"\n({x}, {z}): {(asked ? "a snowball, but there is no snow under the feet" : "no snowball, and the target is " + (Interactor.Target == null ? "nothing" : Interactor.Target.name))}";
            }
            Assert.That(wrong, Is.Empty, "Snowballs in the wrong places:" + wrong);
        }

        // ---- things to do
        [UnityTest]
        public IEnumerator TheGliderAndTheRisingAir([Values("glide", "updraft")] string id)
        {
            Vector3 from = Land(52f, -24f) + Vector3.up * 40f;
            if (id == "updraft")
            {
                Updrafts.Awake = true;
                from = Updrafts.Columns[0].transform.position + Vector3.up * 14f;
            }
            Me.Teleport(from, 0f);
            Me.Launch(Vector3.up * 2f);
            Cam.Rig.Snap();
            for (float t = 0f; t < 2f && Me.State != MoveState.Glide; t += Time.deltaTime) { GameInput.FakeJump = t > 0.3f && !GameInput.FakeJump; yield return null; }
            GameInput.FakeJump = false;
            Assert.That(Me.State, Is.EqualTo(MoveState.Glide), "The second press in the air opens no wing.");
            yield return Found(id, 6f, "somebody under a wing");
        }

        [UnityTest]
        public IEnumerator ARedMushroomThrowsPeopleUp()
        {
            BounceMushroom one = Nearest<BounceMushroom>(new Vector3(-143.2f, 0f, 24.6f));
            Me.Teleport(one.Top + Vector3.up * 1.6f, 0f);
            yield return Found("mushroom", 5f, "somebody who falls on it");
        }

        [UnityTest]
        public IEnumerator FourStrokesMakeARower()
        {
            Rowboat boat = Nearest<Rowboat>(new Vector3(9f, 0f, -260.5f));
            boat.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 4f, "the player to sit in the boat");
            yield return Seconds(1f);
            for (float t = 0f; t < 25f && !Progress.Found("boat"); t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; yield return null; }
            LetGo();
            Assert.That(Progress.Found("boat"), "Rowed for 25 s and it does not count.");
        }

        [UnityTest]
        public IEnumerator ThreeNotesAreASong()
        {
            Instrument one = Nearest<Instrument>(new Vector3(-152f, 0f, 196f));
            one.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 4f, "the player to sit down with the instrument");
            yield return Seconds(1f);
            for (int i = 1; i < 6 && !Progress.Found("music"); i++) { Assert.That((bool)Inside.Call("Instrument", "PlayNote", i), "It gives no sound."); yield return Seconds(0.4f); }
            Assert.That(Progress.Found("music"), "Five notes, and it is still no music.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SomebodyLightsAFireAfterDark()
        {
            Clock.Hour = 21.5f;
            WeatherDirector.Current.Clear(400f, 0.5f);
            Campfire fire = Nearest<Campfire>(new Vector3(141f, 0f, -204.6f));
            Assert.That(Spot(fire.transform.position, 1.4f, out Vector3 feet), "There is no way to the fire on the beach.");
            yield return Put(feet, Toward(feet, fire.transform.position));
            yield return Until(() => Interactor.Target == fire, 5f, "the fire to be offered");
            GameInput.FakeInteract = true;
            yield return Try(() => Progress.Found("campfire"), 12f, _ => { });
            LetGo();
            yield return Found("campfire", 8f, "somebody who lights a fire at night");
        }

        [UnityTest]
        public IEnumerator AnOldChestHoldsSomething()
        {
            Chest chest = All<Chest>().OrderBy(c => Flat(c.transform.position, new Vector3(187.4f, 0f, -191.6f))).First();
            Assert.That(Spot(chest.transform.position, 1.2f, out Vector3 feet), "There is no way to the chest.");
            yield return Put(feet, Toward(feet, chest.transform.position));
            chest.Interact(Me);
            yield return Found("chest", 12f, "an opened chest");
        }

        // ---- the sky
        static IEnumerator Outside(float hour)
        {
            Clock.Hour = hour;
            WeatherDirector.Current.Clear(400f, 0.5f);
            yield return Put(Land(52f, -24f), 0f, 2f);
        }

        [UnityTest]
        public IEnumerator TheStarsAreSeenByWhoeverLooksUp()
        {
            yield return Outside(23f);
            yield return Watch("stargazing", 14f, () => GameInput.FakeLook = new Vector2(0f, 1f));
            Assert.That(Progress.Found("stargazing"), $"Looked up at a clear night sky for 20 s, and no word of the stars. The view goes up {Cam.Rig.Camera.transform.forward.y:F2}, clouds {Weather.Clouds:F2}.");
        }

        [UnityTest]
        public IEnumerator TheStarsAreSeenByWhoeverLiesDown([Values("hammock", "blanket")] string where)
        {
            Clock.Hour = 23f;
            WeatherDirector.Current.Clear(400f, 0.5f);
            Mount bed = where == "hammock" ? Nearest<LieSpot>(new Vector3(-13.8f, 0f, 88.6f)) : Nearest<StarPictures>(new Vector3(1.4f, 0f, 92f));
            Vector3 feet = Vector3.zero;
            bool offered = false;
            for (int k = 0; k < 8 && !offered; k++) // a hammock hangs between two trees, one gets in from the side
            {
                feet = bed.transform.position + Compass(k * 45f) * 1.3f;
                feet = Land(feet.x, feet.z);
                if (!Inside.Fits(feet + Vector3.up * 0.05f)) continue;
                yield return Put(feet, Toward(feet, bed.transform.position));
                yield return Try(() => Interactor.Target == bed, 1f, so => offered = so);
            }
            Assert.That(offered, $"One cannot lie down on the {where}.");
            yield return Press();
            yield return Found("stargazing", 12f, "somebody who lies there at night");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheSunriseIsSeenFromTheCamp()
        {
            Clock.Hour = 5.3f;
            WeatherDirector.Current.Clear(400f, 0.5f);
            Vector3 camp = Island.Place("camp");
            Assert.That(Spot(camp, 5f, out Vector3 feet), "There is no place to stand at the camp.");
            yield return Put(feet, 90f);
            SkyWatcher eye = All<SkyWatcher>().First();
            for (float t = 0f; t < 150f && !Progress.Found("sunrise"); t += Time.deltaTime)
            {
                Look(Cam.Rig.Camera.transform.position + SkySystem.Current.SunDirection * 500f);
                Clock.Paused = (float)Inside.Get(eye, "m_Sun") > 0f; // the eye goes by the real clock, and on a fast computer the sun was high before it had looked long enough. Behind a tree it rises on
                yield return Clock.Paused ? new WaitForSecondsRealtime(0.05f) : null;
            }
            LetGo();
            Assert.That(Progress.Found("sunrise"), $"Watched the sun come up from the camp until {Clock.Hour:F1} h, and it is not in the journal.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AfterTheRainThereIsARainbow()
        {
            yield return Outside(16.6f);
            WeatherDirector.Current.StartRain(30f, 2f);
            yield return Seconds(32f);
            WeatherDirector.Current.Clear(200f, 10f);
            float best = 0f;
            for (float t = 0f; t < 70f && !Progress.Found("rainbow"); t += Time.deltaTime)
            {
                Vector3 away = -SkySystem.Current.SunDirection;
                Look(Cam.Rig.Camera.transform.position + new Vector3(away.x, 0.25f, away.z) * 500f);
                best = Mathf.Max(best, Weather.Rainbow);
                if (Weather.Rainbow > 0.4f) Clock.Paused = true; // the bow stands for half a minute, but the eye that looks for it goes by the real clock
                yield return Weather.Rainbow > 0.4f ? new WaitForSecondsRealtime(0.05f) : null;
            }
            LetGo();
            Assert.That(Progress.Found("rainbow"), $"No rainbow when the rain stopped at half past four. The strongest was {best:F2}, the sun stands {SkySystem.Current.SunHeight:F0} degrees high.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheNightAfterTheBellHasItsLights()
        {
            Progress.Now.woken.Add((int)Landmark.SummitBell);
            Clock.Hour = 20.5f;
            yield return Put(Land(52f, -24f), 0f, 2f);
            for (float t = 0f; t < 200f && !Progress.Found("aurora"); t += Time.deltaTime) { Look(Cam.Rig.Camera.transform.position + new Vector3(0f, 0.45f, 1f) * 500f); yield return null; }
            LetGo();
            Assert.That(Progress.Found("aurora"), $"No green lights in the north until {Clock.Hour:F1} h: they are {Weather.Aurora:F2} strong, clouds {Weather.Clouds:F2}.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheScarfIsSeenOnTheWhale()
        {
            var saved = new Progress.State { whaleAwake = true }; // as in a saved game: the whale is on its round
            for (int i = 0; i < 6; i++) saved.woken.Add(i);
            saved.flags.Add((string)Inside.Get("SkyWhaleScarf", "Worn"));
            Progress.Load(saved);
            yield return Put(Land(52f, -24f), 0f, 2f);
            float t = 0f;
            for (; t < 170f && !Progress.Found("scarf"); t += Time.deltaTime)
            {
                // Nobody sees it being put on: first the back to the whale. Wren's house has walls for that.
                SkyWhale whale = SkyWhale.Current;
                if (whale != null) Look(whale.Scarf ?? 2f * Cam.Rig.Camera.transform.position - whale.Body.position);
                yield return null;
            }
            LetGo();
            Assert.That(Progress.Found("scarf"), $"Looked up at the whale for {t:F0} s, and its scarf is not in the journal. {(SkyWhale.Current != null ? "It is " + SkyWhale.Current.Now + (SkyWhale.Current.Scarf == null ? ", without a scarf." : ", with its scarf.") : "There is no whale.")}");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FirefliesAndButterfliesAndFishAndFrogs([Values("fireflies", "butterfly", "fish", "frog")] string id)
        {
            WeatherDirector.Current.Clear(600f, 0.5f);
            Clock.Hour = id == "fireflies" ? 21.5f : 11f;
            Clock.Paused = true;
            Vector3 at = id == "fireflies" ? Island.Place("giant_tree") : id == "butterfly" ? Land(0f, -14f) : id == "fish" ? new Vector3(6f, 1.36f, -262f) : Vector3.zero;
            yield return Seconds(1f);
            if (id == "frog")
            {
                Animal frog = WildlifeSystem.Current.Animals.First(a => a.Kind == "frog");
                Assert.That(Spot(frog.Position, 7f, out Vector3 feet), "There is no way to the frogs.");
                yield return Put(feet, Toward(feet, frog.Position));
                for (float t = 0f; t < 40f && !Progress.Found(id); t += Time.deltaTime)
                {
                    if (Flat(frog.Position, Me.Position) > 2f && !(Interactor.Target is PetSpot)) Creep(frog.Position - Me.Position); else GameInput.FakeMove = null;
                    Look(frog.Position);
                    if (Interactor.Target != null && Interactor.Target.name == "frog") { yield return Press(); yield return Seconds(1f); }
                    yield return null;
                }
            }
            else if (id == "fish")
            {
                yield return Put(at, 90f);
                for (float t = 0f; t < 60f && !Progress.Found(id); t += Time.deltaTime) { Look(new Vector3(12f, -1.5f, -262f)); yield return null; }
            }
            else
            {
                Assert.That(Spot(at, id == "butterfly" ? 1f : 14f, out Vector3 feet, false, false), "There is no place to stand.");
                yield return Put(feet, 0f);
                for (float t = 0f; t < 90f && !Progress.Found(id); t += Time.deltaTime) { GameInput.FakeLook = new Vector2(0.12f, 0f); yield return null; }
            }
            LetGo();
            Assert.That(Progress.Found(id), $"Not found where its hint sends one: {id}. {Where()}");
        }

        /// <summary>Every page of the book, with one thing found and with everything: no word is too long for its line, no hint runs into the picture below it or off
        /// the paper, and one thing is not called "1 things". Large text and Thai need the most room, and hardly anybody reads the whole book in both.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryPageHasRoomForItsWords([Values(0, 1)] int language, [Values] bool large)
        {
            Settings.Language = language;
            Comfort.LargeText = large;
            Settings.Notify();
            Time.captureDeltaTime = 0f;
            object root = All<UiRoot>().Single(), book = Inside.Get(root, "journal");
            var bad = new List<string>();
            int words = 0;
            foreach (bool full in new[] { false, true })
            {
                var state = new Progress.State { hour = 12f, playSeconds = 7500f, whaleAwake = full };
                state.woken.AddRange(full ? new[] { 0, 1, 2, 3, 4, 5 } : new int[0]);
                state.found.AddRange(full ? Journal.All.Select(d => d.Id) : new[] { "village" });
                Progress.Load(state);
                Clock.Paused = true;
                yield return Real(0.3f);
                Inside.Do(root, "ToJournal");
                yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open");
                yield return Real(1f);
                for (int k = 0; k < (int)Inside.Get(book, "Spreads"); k++)
                {
                    Inside.Set(book, "spread", k);
                    Inside.Do(book, "Settle", true);
                    yield return Frames(4);
                    string where = $"double page {k}, {(full ? "everything" : "one thing")} found: ";
                    bad.AddRange(WordCheck.Look().Select(w => where + w));
                    var page = All<UIDocument>().Select(d => d.rootVisualElement).First(r => r.Q(className: "entry") != null || r.Q(className: "last-text") != null);
                    bool Here(VisualElement e) { for (; e != null; e = e.parent) if (e.resolvedStyle.display == DisplayStyle.None) return false; return true; }
                    var cards = page.Query<VisualElement>(className: "entry").ToList().Where(Here).ToList();
                    foreach (TextElement t in page.Query<TextElement>().ToList().Where(Here))
                    {
                        words++;
                        if (language == 0 && Regex.IsMatch(t.text, @"(^|[^0-9.,])1 [a-z]+s\b")) bad.Add(where + $"\"{t.text}\"");
                    }
                    foreach (VisualElement card in cards)
                    {
                        Rect note = card.Q<TextElement>(className: "entry-note").worldBound, paper = card.parent.worldBound;
                        string says = card.Q<TextElement>(className: "entry-note").text;
                        if (note.yMax > paper.yMax - 6f) bad.Add(where + $"the note \"{says}\" ends {note.yMax - paper.yMax:F0} from the edge of the paper");
                        foreach (VisualElement other in cards.Where(c => c != card))
                        {
                            Rect below = other.Q(className: "entry-paper").worldBound;
                            if (below.yMin > note.yMin && note.yMax > below.yMin + 2f && note.xMax > below.xMin + 4f && note.xMin < below.xMax - 4f)
                                bad.Add(where + $"the note \"{says}\" runs {note.yMax - below.yMin:F0} into the picture below it");
                        }
                    }
                }
                Game.Enter(GameMode.Play);
                yield return Real(0.7f);
            }
            Assert.That(words, Is.GreaterThan(200), "The book was not looked at.");
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Select(b => b.Replace("\u200B", ""))));
        }

        /// <summary>Nobody noticed when the book was full. Now there is a card for it, once, after the card of the page itself.</summary>
        [UnityTest]
        public IEnumerator WhoeverFindsTheLastPageIsToldSo()
        {
            const string last = "skip_stone";
            var late = new Progress.State { hour = 12f, playSeconds = 4000f, whaleAwake = true };
            late.woken.AddRange(new[] { 0, 1, 2, 3, 4, 5 });
            late.found.AddRange(Journal.All.Select(d => d.Id).Where(d => d != last));
            Progress.Load(late);
            Clock.Paused = true;
            yield return Put(Land(52f, -24f), 0f, 1f);
            object cards = Inside.Get(Hud.Screen, "toasts");
            string Title() => Inside.Get(cards, "now") is object news ? (string)Inside.Get(news, "Title") : "";
            yield return Until(() => Title() == "", 30f, "the screen to be free");
            Progress.Discover(last);
            yield return Until(() => Title() == Journal.All.First(d => d.Id == last).Title, 10f, "the card of the page");
            yield return Until(() => Title() == "The Last Page", 30f, "the card for the full book");
            float came = Now; // cards run on the real clock
            while (Title() == "The Last Page" && Now - came < 20f) yield return null;
            float gone = Now;
            Assert.That(gone - came, Is.InRange(3f, 15f), "Nobody can read this card, or it never leaves.");
            while (Now - gone < 4f)
            {
                Assert.That(Title(), Is.Not.EqualTo("The Last Page"), "The card comes twice.");
                yield return null;
            }
        }

        // ---- the card held close to the eyes
        /// <summary>Opens the journal of somebody who has found everything, or nothing.</summary>
        static IEnumerator OpenBook(bool full)
        {
            var state = new Progress.State { hour = 12f, playSeconds = 7500f, whaleAwake = full };
            if (full) { state.woken.AddRange(new[] { 0, 1, 2, 3, 4, 5 }); state.found.AddRange(Journal.All.Select(d => d.Id)); }
            Progress.Load(state);
            Clock.Paused = true;
            yield return Real(0.3f);
            Inside.Do(All<UiRoot>().Single(), "ToJournal");
            yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open");
            yield return Real(1f);
        }

        static object View => Inside.Get(Inside.Get(All<UiRoot>().Single(), "journal"), "view");

        /// <summary>The drawing began to draw itself only when the card had come up, and for more than a second a guest looked at an empty window.</summary>
        [UnityTest]
        public IEnumerator TheEnlargedCardIsFullFromTheFirstMoment()
        {
            Time.captureDeltaTime = 0f;
            yield return OpenBook(true);
            object view = View, sketch = Inside.Get(view, "sketch");
            float Drawn() => (float)Inside.Get(sketch, "Part");
            Inside.Do(view, "Show", Journal.All.First(d => d.Id == "windmill"));
            Assert.That(Drawn(), Is.GreaterThan(0.7f), "The card comes up with an empty window.");
            yield return Real(1f);
            Assert.That(Drawn(), Is.EqualTo(1f).Within(0.001f), "The last strokes never come.");
        }

        /// <summary>With "Bigger text" somebody held a card close to the eyes and still could not read it: the words were hardly larger than on the page. Every entry, found and not found.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator TheEnlargedCardHasRoomForLargeWords([Values(0, 1)] int language, [Values] bool large)
        {
            Settings.Language = language;
            Comfort.LargeText = large;
            Settings.Notify();
            Time.captureDeltaTime = 0f;
            var bad = new List<string>();
            foreach (bool full in new[] { true, false })
            {
                yield return OpenBook(full);
                object view = View;
                VisualElement card = (VisualElement)Inside.Get(view, "card"), title = (VisualElement)Inside.Get(view, "title"), text = (VisualElement)Inside.Get(view, "text");
                Inside.Do(view, "Show", Journal.All[0]);
                yield return Real(0.8f); // it comes up once, then only the words change
                Rect screen = card.panel.visualTree.worldBound;
                if (card.layout.height > screen.height - 8f || card.layout.width > screen.width - 8f) bad.Add($"the card is {card.layout.width:F0} by {card.layout.height:F0} on a screen of {screen.width:F0} by {screen.height:F0}");
                foreach (Discovery d in Journal.All)
                {
                    Inside.Do(view, "Show", d);
                    yield return Frames(3);
                    string where = $"{d.Id}, {(full ? "found" : "not found")}: ";
                    if (title.layout.yMax > text.layout.yMin + 10f) bad.Add(where + $"the title ends {title.layout.yMax - text.layout.yMin:F0} below the beginning of the note");
                    if (text.layout.yMax > card.layout.height - 14f) bad.Add(where + $"the note ends at {text.layout.yMax:F0} on a card {card.layout.height:F0} high");
                    if (text.layout.width > card.layout.width - 20f) bad.Add(where + $"the note is {text.layout.width:F0} wide on a card of {card.layout.width:F0}");
                    bad.AddRange(WordCheck.Look().Select(w => where + w));
                }
                float seen = text.resolvedStyle.fontSize * 1280f / screen.width; // on a small laptop
                if (large && seen < 29f) bad.Add($"with bigger text the words on the card are {seen:F0} pixels high, and 30 were asked for");
                Game.Enter(GameMode.Play);
                yield return Real(0.7f);
            }
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Distinct().Take(40).Select(b => b.Replace("\u200B", ""))));
        }

        /// <summary>"Bigger text" made the settings a fifth larger and the pages of the journal a twentieth.</summary>
        [UnityTest]
        public IEnumerator BiggerTextIsBiggerInTheBookToo()
        {
            Time.captureDeltaTime = 0f;
            yield return OpenBook(false); // hints are written there, and they are the longest
            object book = Inside.Get(All<UiRoot>().Single(), "journal");
            var sizes = new Dictionary<string, float[]>();
            foreach (bool large in new[] { false, true })
            {
                Comfort.LargeText = large;
                Settings.Notify();
                yield return Frames(4);
                for (int k = 0; k < (int)Inside.Get(book, "Spreads"); k++)
                {
                    Inside.Set(book, "spread", k);
                    Inside.Do(book, "Settle", true);
                    yield return Frames(4);
                    foreach (string kind in new[] { "entry-note", "page-under", "page-remark", "map-small", "flower-small" })
                        foreach (TextElement t in All<UIDocument>().Select(d => d.rootVisualElement).First(r => r != null).Query<TextElement>(className: kind).ToList())
                        {
                            if (t.worldBound.width < 1f) continue;
                            if (!sizes.TryGetValue(kind, out float[] both)) sizes[kind] = both = new float[2];
                            both[large ? 1 : 0] = t.resolvedStyle.fontSize;
                        }
                }
            }
            Assert.That(sizes.Count, Is.GreaterThan(3), "Hardly any words were found in the book: " + string.Join(", ", sizes.Keys));
            foreach (var one in sizes)
                Assert.That(one.Value[1], Is.GreaterThanOrEqualTo(one.Value[0] * 1.15f), $"\"{one.Key}\" is {one.Value[0]:F0} high, and with bigger text {one.Value[1]:F0}.");
        }

        // ---- slanted letters
        static readonly string[] s_Pairs = { "Wa", "We", "Wo", "Vo", "Ta", "Te" };

        /// <summary>"W ake them up": behind a slanted capital stood a gap as wide as a space. The font has a table of the pairs that belong closer together, and it was not read.</summary>
        [UnityTest]
        public IEnumerator BehindASlantedCapitalThereIsNoGap()
        {
            const string words = "Wake them up. Start here, at the old windmill.";
            Time.captureDeltaTime = 0f;
            object film = Inside.Get(Hud.Screen, "film");
            var said = (TextElement)Inside.Get(film, "said");
            Hud.Screen.Caption(words, 4f);
            yield return Until(() => (bool)Inside.Get(film, "Speaks") && said.worldBound.width > 10f, 6f, "the caption");
            yield return Frames(3);
            Assert.IsFalse(said.text.Contains("<"), $"There is a mark in the caption that nobody should see: {said.text}");
            float Wide(string s) => said.MeasureTextSize(s, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
            string Eight(string s) => string.Concat(Enumerable.Repeat(s, 8)); // a measure is rounded to whole points
            foreach (string pair in s_Pairs)
            {
                float closer = (Wide(Eight(pair.Substring(0, 1))) + Wide(Eight(pair.Substring(1))) - Wide(Eight(pair))) / 8f / said.resolvedStyle.fontSize;
                Assert.That(closer, Is.GreaterThan(0.08f), $"In \"{pair}\" the second letter moves {closer:F3} of the size closer to the first one, and the font wants more than a tenth.");
            }
        }
    }
}
