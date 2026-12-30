using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>What lies under one's feet, and what is above one's head. A test player needed over a hundred moves for the mountain that others climb in a
    /// few minutes: they fell at two bends, ran on the spot on steep grass, and called the whale from under a roof.</summary>
    public sealed class GroundTests : PlayTest
    {
        static readonly string[] s_Parts = { "0", "1", "2" };

        /// <summary>Where people once ran on the spot although nothing stood in their way: x, z and the way they looked.</summary>
        static readonly (float x, float z, float yaw)[] s_Spots =
        {
            (101.3f, 254.3f, 245f), (87.0f, 235.9f, 229f), (92.3f, 233.6f, 220f), (91.6f, 234.7f, 236f), (92.3f, 219.2f, 326f), (57.0f, 166.8f, 326f),
            (74.4f, 201.6f, 244f), (67.3f, 219.8f, 250f), (26.0f, 222.3f, 145f), (58.4f, 159.3f, 90f), (34.7f, 180.9f, 292f), (6.9f, 224.8f, 139f),
            (-4.0f, 270.2f, 233f), (13.0f, 280.9f, 82f), (-9.5f, 261.4f, 14f), (-10.5f, 272.1f, 99f), (-11.9f, 268.6f, 179f), (0.9f, 271.6f, 225f),
            (-2.5f, 268.7f, 90f), (-14.8f, 292.3f, 119f), (-15.2f, 278.4f, 76f), (12.6f, 280.3f, 83f), (-7.8f, 286.3f, 100f), (-13.6f, 263.4f, 51f),
            (-30.7f, 208.5f, 165f), (-24.7f, 177.3f, 128f), (-40.9f, 192.2f, 130f), (24.5f, 236.9f, 340f), (-0.9f, 234.6f, 45f), (2.2f, 221.6f, 325f),
            (-9.3f, 204.6f, 209f), (-13.7f, 209.4f, 146f), (-33.4f, 188.0f, 99f)
        };

        /// <summary>On slopes that one can just about walk up, the feet found no hold in any direction and the explorer ran without getting on.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NobodyRunsOnTheSpotOnASlope()
        {
            var dice = new System.Random(7);
            var bad = new List<string>();
            int runs = 0;
            foreach (var (x0, z0, yaw0) in s_Spots)
                for (int k = 0; k < 5; k++)
                {
                    float x = x0 + (k == 0 ? 0f : (float)dice.NextDouble() * 4f - 2f), z = z0 + (k == 0 ? 0f : (float)dice.NextDouble() * 4f - 2f), yaw = k == 0 ? yaw0 : dice.Next(0, 360);
                    if (Island.Normal(x, z, 0.5f).y < 0.66f) continue; // nobody stands there
                    yield return Put(Land(x, z) + Vector3.up * 0.05f, yaw, 0.2f);
                    if (Flat(Me.Position, Land(x, z)) > 0.5f) continue;
                    runs++;
                    Vector3 way = Compass(yaw), last = Me.Position;
                    float slow = 0f;
                    for (float t = 0f; t < 1.4f; t += Time.deltaTime)
                    {
                        Push(way, true);
                        yield return null;
                        slow = (Me.Position - last).magnitude < 0.6f * Time.deltaTime ? slow + Time.deltaTime : 0f;
                        last = Me.Position;
                    }
                    LetGo();
                    if (slow < 0.6f || !Game.Playing) continue;
                    // is there a reason one can see?
                    float rise = 0f;
                    for (float d = 0.3f; d <= 1.2f; d += 0.3f) rise = Mathf.Max(rise, (Island.Height(last.x + way.x * d, last.z + way.z * d) - Island.Height(last.x, last.z)) / d);
                    if (rise > 1f || Physics.CapsuleCast(last + Vector3.up * 0.66f, last + Vector3.up * 1.25f, 0.2f, way, out RaycastHit wall, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && wall.normal.y < 0.6f) continue;
                    bad.Add($"at {last:F1} toward {yaw:F0}");
                }
            Debug.Log($"GroundTests: {bad.Count} of {runs} runs ended on the spot");
            Assert.That(runs, Is.GreaterThan(100), "Hardly any of these places can be stood on any more. Choose others.");
            Assert.That(bad.Count, Is.LessThanOrEqualTo(2), $"{bad.Count} of {runs} times the explorer runs on the spot with nothing in the way: {string.Join(", ", bad.Take(12))}");
        }

        /// <summary>At night one sees ten metres of the way. Whoever runs straight on where it bends must not fall off the mountain.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NobodyFallsOffTheMountainAtABend()
        {
            var trail = Island.Data.paths.First(p => p.name == "mountain_trail").points.Select(p => new Vector3(p.x, 0f, p.z)).ToArray();
            var bad = new List<string>();
            float worst = 0f;
            int runs = 0;
            for (int i = 3; i < trail.Length - 3; i += 3)
                for (int hand = -1; hand <= 1; hand += 2)
                {
                    Vector3 way = (trail[i + 2 * hand] - trail[i]).normalized;
                    yield return Put(Land(trail[i].x, trail[i].z) + Vector3.up * 0.05f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0.1f);
                    runs++;
                    yield return Go(way, 2f, true);
                    yield return Seconds(1.2f); // on the way down one slides on
                    // How hard is it to get back? A step up to the trail is nothing, a climb of several metres is, and so is a long way round.
                    float back = trail.Min(q => { float up = Island.Height(q.x, q.z) - Me.Position.y, far = Flat(q, Me.Position) * 0.3f; return up > 2.5f ? up + far : far; });
                    worst = Mathf.Max(worst, back);
                    if (back > 4.5f) bad.Add($"{back:F0} m below the trail, from {trail[i].x:F0}, {trail[i].z:F0} going {(hand > 0 ? "up" : "down")}");
                }
            Debug.Log($"GroundTests: {bad.Count} falls in {runs} runs, the hardest way back {worst:F1}: {string.Join("; ", bad)}");
            Assert.That(bad, Is.Empty, "Whoever runs straight on for two seconds at these places falls off the mountain. dress_island.py puts railings there.");
        }

        /// <summary>The railings were set into the slope that they stand on, so from the way they were half as high as a fence, and whoever ran along them ran up their boards and over.
        /// Later it was the stone lanterns beside them.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NobodyRunsUpARailing()
        {
            Transform[] rails = All<Transform>().Where(t => t.name == "railing").OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToArray();
            Assert.That(rails.Length, Is.GreaterThan(50), "Where are the railings of the mountain?");
            Vector3[] ways = Island.Data.paths.SelectMany(p => p.points).Select(p => new Vector3(p.x, 0f, p.z)).ToArray();
            float Off(Vector3 p) => ways.Min(q => Flat(q, p));
            float[] slants = { 10f, 18f, 30f, 55f };
            var bad = new List<string>();
            int runs = 0;
            for (int i = 0; i < rails.Length * 2; i++)
            {
                Transform rail = rails[i / 2];
                Vector3 along = Vector3.ProjectOnPlane(rail.right, Vector3.up).normalized * (i % 2 == 0 ? 1f : -1f), across = Vector3.Cross(Vector3.up, along);
                if (Off(rail.position + across) < Off(rail.position - across)) across = -across; // away from the way
                float slant = slants[(i + i / 8) % slants.Length] * Mathf.Deg2Rad;
                Vector3 way = along * Mathf.Cos(slant) + across * Mathf.Sin(slant), from = rail.position - way * Mathf.Min(0.45f / Mathf.Sin(slant) + 0.5f, 3.4f);
                from = Land(from.x, from.z);
                if (Mathf.Abs(from.y - rail.position.y) > 0.9f) continue;
                bool within = rails.Any(r => { Vector3 p = r.InverseTransformPoint(from); return Mathf.Abs(p.x) < 1.35f && Mathf.Abs(p.z) < 0.4f; });
                if (within) continue; // at a bend that is a spot inside the next piece, which pushes people out to either side
                yield return Put(from + Vector3.up * 0.05f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0.05f);
                if (Flat(Me.Position, from) > 0.35f) continue; // something else stands there
                runs++;
                Vector3 last = Me.Position;
                for (float t = 0f; t < 1.1f; t += Time.deltaTime)
                {
                    Push(way, true);
                    yield return null;
                    Vector3 now = Me.Position;
                    Transform over = rails.FirstOrDefault(r =>
                    {
                        if (Flat(r.position, now) > 2f) return false;
                        Vector3 a = r.InverseTransformPoint(last), b = r.InverseTransformPoint(now);
                        return a.z > 0f != b.z > 0f && Mathf.Abs(Mathf.Lerp(a.x, b.x, a.z / (a.z - b.z))) < 1f;
                    });
                    last = now;
                    if (over == null) continue;
                    bad.Add($"at ({over.position.x:F1}, {over.position.z:F1}) from ({from.x:F1}, {from.z:F1}), {slant * Mathf.Rad2Deg:F0} degrees");
                    break;
                }
                LetGo();
            }
            Debug.Log($"GroundTests: {bad.Count} of {runs} over a railing without a jump: {string.Join("; ", bad)}");
            Assert.That(runs, Is.GreaterThan(90), "Hardly any railing could be tried.");
            Assert.That(bad, Is.Empty, "Whoever only runs gets over these railings. Do they stand level with the way, and does a lantern beside them make a step?");
        }

        /// <summary>The solid shape of a thing is simpler than what one sees. Where it is higher, people stand in the air; where it is lower, up to the ankles in the wood.</summary>
        [UnityTest]
        public IEnumerator TheSolesStandOnWhatOneSees()
        {
            Type probe = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Stillwind.EditorTools.GhostProbe")).FirstOrDefault(t => t != null);
            if (probe == null) Assert.Ignore("The probe only exists in the Editor.");
            yield return Seconds(1f);
            LogAssert.ignoreFailingMessages = true; // PhysX complains about the thinnest of the visible meshes
            string said = (string)probe.GetMethod("Float", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { "*", 2, 200, 0.12f, 3.5f });
            yield return null;
            LogAssert.ignoreFailingMessages = false;
            Match all = Regex.Match(said, @"^(\d+) kinds, (\d+) places");
            Assert.That(all.Success && int.Parse(all.Groups[2].Value) > 15000, "The probe hardly finds a place to stand: " + said.Split('\n')[0]);
            var rows = Regex.Matches(said, @"^  (.+?) at \(.*?\), (\d+) places: (\d+) in the air.*?; (\d+) sunk in", RegexOptions.Multiline).Cast<Match>()
                .Select(m => (name: m.Groups[1].Value, places: int.Parse(m.Groups[2].Value), wrong: int.Parse(m.Groups[3].Value) + int.Parse(m.Groups[4].Value), text: m.Value.Trim())).ToArray();
            Assert.That(rows.Length, Is.GreaterThan(10), "The probe finds nothing any more, not even the boats.");
            Debug.Log($"GroundTests: {rows.Sum(r => r.wrong)} of {all.Groups[2].Value} places to stand are more than 12 cm off");
            // boats and carts are narrow and have no even place, the rest should be right nearly everywhere
            var worst = rows.Where(r => r.wrong > 12 && r.wrong > r.places * (r.name.Contains("cart") ? 0.35f : r.name.Contains("boat") ? 0.22f : 0.09f)).Select(r => r.text).ToArray();
            Assert.That(worst, Is.Empty, "On these the feet do not stand on what one sees. Give the model solid parts (col_) that follow it, then look at it with GhostProbe.Under.");
        }

        /// <summary>Five of the eighteen columns of rising air stood so close to a wall that whoever let go of the stick was carried into the rock.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RisingAirCarriesWhoeverLetsGo([ValueSource(nameof(s_Parts))] string part)
        {
            Progress.Wake(Landmark.SummitBell);
            yield return Until(() => Updrafts.Awake && Updrafts.Columns.Count > 0 && Game.Playing && !Cam.Rig.InFilm, 60f, "the air to rise");
            Assert.That(Updrafts.Columns.Count, Is.GreaterThan(11), "There are only a few columns of rising air left.");
            var bad = new List<string>();
            for (int n = int.Parse(part); n < Updrafts.Columns.Count; n += s_Parts.Length)
            {
                Updraft air = Updrafts.Columns[n];
                Vector3 foot = air.transform.position, from = foot;
                float yaw = 0f;
                for (int k = 0; k < 24; k++) // from where the land is lowest: out there is room
                {
                    Vector3 q = foot + Compass(15f * k) * 34f;
                    if (k > 0 && Island.Height(q.x, q.z) >= Island.Height(from.x, from.z)) continue;
                    from = q;
                    yaw = 15f * k + 180f;
                }
                from.y = Mathf.Max(foot.y + 14f, Island.Height(from.x, from.z) + 12f);
                Me.Teleport(from, yaw);
                Me.Launch(Vector3.up * 3f);
                Cam.Rig.Snap();
                yield return Frames(2);
                for (float wait = 0f, press = 0.2f; wait < 1.5f && Me.State != MoveState.Glide; wait += Time.deltaTime)
                {
                    GameInput.FakeJump = wait >= press;
                    if (wait >= press) press += 0.25f;
                    yield return null;
                }
                GameInput.FakeJump = false;
                float inside = 0f, best = foot.y;
                bool entered = false;
                for (float t = 0f; t < 30f && inside < 9f && Me.State == MoveState.Glide; t += Time.deltaTime)
                {
                    Vector3 to = foot - Me.Position;
                    float far = Flat(foot, Me.Position);
                    entered |= far < air.radius * 0.7f;
                    Vector3 s = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * new Vector3(to.x, 0f, to.z).normalized;
                    GameInput.FakeMove = entered ? null : (Vector2?)new Vector2(Mathf.Clamp(s.x * 2f, -1f, 1f), 0f);
                    if (entered) { best = Mathf.Max(best, Me.Position.y); if (far < air.radius) inside += Time.deltaTime; }
                    yield return null;
                }
                LetGo();
                if (inside < 9f || best < foot.y + 28f) bad.Add($"column {n} at ({foot.x:F0}, {foot.z:F0}): {inside:F1} s in it, {best - foot.y:F0} m above its foot, then {Me.State}");
            }
            Assert.That(bad, Is.Empty, "The rising air does not keep whoever lets go of the stick.");
        }

        // ---------------------------------------------------------------- the whale

        /// <summary>The whole island is awake and the whale swims its round.</summary>
        static IEnumerator Whale()
        {
            foreach (Landmark l in Enum.GetValues(typeof(Landmark))) if (!Progress.IsAwake(l)) Progress.Now.woken.Add((int)l);
            Progress.WakeWhale();
            Clock.Paused = true;
            yield return Until(() => SkyWhale.Current != null && SkyWhale.Current.Now == SkyWhale.Doing.Swimming, 10f, "the whale to swim");
            yield return Seconds(1f);
        }

        static IEnumerator Wave()
        {
            GameInput.FakeEmote = true;
            yield return Frames(3);
            GameInput.FakeEmote = false;
        }

        static Vector3 Foot => SkyWhale.Current.Column.transform.position;

        /// <summary>At the end of the story everybody stands beside the great bell, under its roof. The whale's breath pressed them against the beams.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheWhaleLiftsNobodyThroughTheRoofOfTheBell()
        {
            yield return Whale();
            yield return Put(new Vector3(28f, 121.7f, 218.6f), 200f, 1f);
            Assert.IsFalse(OpenSky.Above(Me.Position), $"There is no roof over the bell any more. {Where()}");
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come to the summit");
            Assert.IsTrue(OpenSky.Above(Foot), $"The whale breathes against a roof or a rock at {Foot:F1}.");
            Assert.That(Flat(Foot, Me.Position), Is.LessThan(20f), $"The whale waits far from whoever called it, at {Foot:F1}. {Where()}");
            for (float t = 0f; t < 6f; t += Time.deltaTime) { yield return null; Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"The breath lifts somebody who stands under a roof. {Where()}"); }
            for (float t = 0f; t < 15f && Me.State == MoveState.Ground; t += Time.deltaTime) { if (Flat(Foot, Me.Position) > 1f) Push(Foot - Me.Position); else LetGo(); yield return null; }
            LetGo();
            Assert.That(Me.State, Is.Not.EqualTo(MoveState.Ground), $"One stands in the breath of the whale at {Foot:F1} and nothing happens. {Where()}");
            yield return Until(() => SkyWhale.Ridden, 40f, "the breath to carry the player onto the whale");
        }

        /// <summary>Whoever had finished the game and began a new journey without closing it stood beside the whale for nothing: it looked for the ground of its back on
        /// the scarf of the last journey, which was gone, and never let its breath rise.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator InASecondJourneyTheWhaleTakesOneAlongAsWell()
        {
            Progress.Load(new Progress.State { woken = { 0, 1, 2, 3, 4, 5 }, whaleAwake = true, flags = { "scarf_worn" } });
            yield return Until(() => SkyWhale.Current != null && SkyWhale.Current.Scarf != null, 10f, "the whale to wear its scarf");
            yield return Seconds(1f);
            Progress.Clear();
            yield return Seconds(1f);
            Assert.IsNull(SkyWhale.Current.Scarf, "The whale still wears the scarf of the last journey.");
            yield return Whale();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come to the meadow");
            for (float t = 0f; t < 20f && Me.State == MoveState.Ground; t += Time.deltaTime) { if (Flat(Foot, Me.Position) > 1f) Push(Foot - Me.Position); else LetGo(); yield return null; }
            LetGo();
            yield return Until(() => SkyWhale.Ridden, 40f, "the breath to carry the player onto the whale");
        }

        /// <summary>The bell had called the whale, and from then on it took every wave for the bell: nobody in the village ever heard of the wave.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AWaveAfterTheBellIsAWave()
        {
            yield return Whale();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            SkyWhale.Current.Call(true);
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come for the bell");
            Assert.IsFalse(Progress.Has("whale_called"), "The village talks about a wave, and it was the bell.");
            yield return Wave();
            yield return Until(() => Progress.Has("whale_called"), 5f, "the village to notice that somebody waved to the whale");
        }

        /// <summary>Whoever ran straight up a slope of 52 degrees ran on the spot at its foot, and a few short jumps took them over it all the same.</summary>
        [UnityTest]
        public IEnumerator SlopesUpToFiftyFiveDegreesCanBeClimbed()
        {
            int up = 0;
            string stay = "";
            foreach (var (x, z, yaw) in new[] { (233.7f, 100.2f, 66f), (42.3f, 305.7f, -143f), (-79.1f, 288.9f, 109f), (284.6f, 8.7f, 22f), (-79.2f, 258.8f, 110f), (261.8f, -44.2f, -102f), (-48.1f, 173.9f, -160f), (249f, 87.4f, -22f) })
            {
                yield return Put(Land(x, z) + Vector3.up * 0.05f, yaw, 0.6f);
                float start = Me.Position.y;
                Push(Compass(yaw), false);
                for (float t = 0f; t < 4f && Me.Position.y < start + 1.5f; t += Time.deltaTime) yield return null;
                LetGo();
                if (Me.Position.y >= start + 1.5f) up++; else stay += $"\n({x}, {z}) going {yaw}: only {Me.Position.y - start:F1} m up";
            }
            Assert.That(up, Is.GreaterThan(5), $"Only {up} of 8 slopes can be climbed:{stay}");
        }

        /// <summary>Whoever waved to it while its breath carried them up sent it away, and was left hanging in the air. And the wing leant against the breath.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverWavesOnTheWayUpArrivesOnItsBack()
        {
            yield return Whale();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            // Wren has asked for the scarf, so an arrow shows the way to the house, as long as one walks.
            Progress.Set((string)Inside.Get("NextPlace", "Asked"));
            object needle = Inside.Get(Hud.Screen, "needle");
            float Arrow() => (float)Inside.Get(Inside.Get(needle, "seen"), "Now");
            yield return Until(() => Arrow() > 0.4f, 40f, "the arrow to Wren's house");
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come to the meadow");
            Assert.That(Arrow(), Is.GreaterThan(0.4f), "The arrow has gone by itself, so this proves nothing about the back of the whale.");
            for (float t = 0f; t < 20f && Me.State == MoveState.Ground; t += Time.deltaTime) { if (Flat(Foot, Me.Position) > 1f) Push(Foot - Me.Position); else LetGo(); yield return null; }
            LetGo();
            object motor = Inside.Get(Me, "m_Motor");
            float foot = Foot.y, against = 0f;
            int waves = 0;
            for (float t = 0f, next = 0f; t < 40f && !SkyWhale.Ridden; t += Time.deltaTime)
            {
                if (Me.Position.y > foot + 13f && Me.State != MoveState.Ground && t > next) { next = t + 1.5f; waves++; yield return Wave(); }
                Assert.That(SkyWhale.Current.Now, Is.Not.EqualTo(SkyWhale.Doing.Leaving), $"It swims away from somebody who waves on the way up. {Where()}");
                if ((float)Inside.Get(motor, "Borne") > 0.2f && (bool)Inside.Get(motor, "Circles")) against += Time.deltaTime;
                yield return null;
            }
            Assert.That(waves, Is.GreaterThan(0), "Nobody waved on the way up, so this proves nothing.");
            Assert.IsTrue(SkyWhale.Ridden, $"Whoever waves on the way up does not arrive on its back. {Where()}");
            Assert.That(against, Is.LessThan(0.2f), "The wing flies its own circles while the breath of the whale carries it.");
            // Up there the arrow swung from side to side: it knew the paths of the land below.
            for (float end = Now + 1f; Now < end;) yield return null; // it fades by the clock on the wall
            for (float t = 0f; t < 14f; t += Time.deltaTime)
            {
                yield return null;
                Assert.IsTrue(SkyWhale.Ridden, $"The whale has lost its rider. {Where()}");
                Assert.That(Arrow(), Is.LessThan(0.02f), "An arrow swings about on the back of the whale.");
            }
        }

        /// <summary>It arrived where somebody had waved, and turned the view of whoever had long walked on, and with it their way.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheWhaleLeavesTheViewOfWhoeverHasGoneOnAlone()
        {
            yield return Whale();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Coming, 60f, "the whale to set out");
            yield return Put(Land(0f, 100f) + Vector3.up * 0.05f, 0f, 1f);
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come to the meadow");
            Assert.That(Flat(Foot, Me.Position), Is.GreaterThan(65f), "The second place is too close to the first for this test.");
            float yaw = Cam.Rig.Yaw;
            yield return Seconds(3f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.Rig.Yaw)), Is.LessThan(8f), $"The view turns to a whale that waits {Flat(Foot, Me.Position):F0} m away. {Where()}");
        }

        /// <summary>Whoever waved, walked on and waved again was shown a wind that rose on the other side of the hill.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverWavesAgainFromAfarIsFetchedThere()
        {
            yield return Whale();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 150f, "the whale to come to the meadow");
            Vector3 first = Foot;
            yield return Put(Land(0f, 20f) + Vector3.up * 0.05f, 0f, 1f);
            Assert.That(Flat(first, Me.Position), Is.GreaterThan(42f), "The second place is too close to the first for this test.");
            yield return Wave();
            yield return Until(() => SkyWhale.Current.Now != SkyWhale.Doing.Waiting, 5f, "the whale to set out for the new place");
            yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Waiting, 240f, "the whale to come to the new place");
            Assert.That(Flat(Foot, Me.Position), Is.LessThan(25f), $"The whale waits at {Foot:F1}, but whoever waved is somewhere else. {Where()}");
            yield return Until(() => Me.State != MoveState.Ground || Flat(Foot, Me.Position) > 4f, 20f, "the breath to lift whoever stands in it");
        }
    }
}
