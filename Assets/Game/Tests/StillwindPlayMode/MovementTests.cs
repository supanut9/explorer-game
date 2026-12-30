using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>Nobody gets stuck, wherever they fall, swim or fly, and a slow machine moves nobody further than a fast one.</summary>
    public sealed class MovementTests : PlayTest
    {
        float farthest;
        Vector3 last;
        bool watching;

        /// <summary>From here on, note the longest way between two frames. A rescue shows up as a jump.</summary>
        void Watch() { farthest = 0f; last = Me.Position; watching = true; }
        void Look() { if (watching) { farthest = Mathf.Max(farthest, Vector3.Distance(last, Me.Position)); last = Me.Position; } }

        IEnumerator Run(Vector3 way, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { Push(way, true); yield return null; Look(); }
            LetGo();
        }

        /// <summary>Waits until the player has come to rest, then checks that they can go on and that nobody had to save them.</summary>
        IEnumerator Rests(float most, string after)
        {
            float still = 0f;
            for (float t = 0f; t < most && still < 0.5f; t += Time.deltaTime)
            {
                yield return null;
                Look();
                still = Me.State != MoveState.Air && Me.State != MoveState.Glide && Me.Velocity.magnitude < 0.4f ? still + Time.deltaTime : 0f;
            }
            Assert.That(still, Is.GreaterThanOrEqualTo(0.5f - Step), $"{most:F0} s after {after} the player still has not come to rest. {Where()} Speed {Me.Velocity.magnitude:F1} m/s.");
            Assert.That(farthest, Is.LessThan(2.5f), $"After {after} the player jumped {farthest:F1} m in one frame: they got stuck or fell out of the world and had to be rescued. {Where()}");
            watching = false;
            yield return Safe(1f, after);
            yield return Free(after);
        }

        [UnityTest]
        public IEnumerator SwimmersGetOutOfDeepWaterOnTheirOwn([Values("lake", "sea")] string water)
        {
            Vector3 from = water == "lake" ? new Vector3(220f, 0f, 32f) : new Vector3(165f, 0f, -220.6f), way = Compass(water == "lake" ? 90f : 20f);
            Assert.IsTrue(WaterSurface.TryGet(from, out float surface, out _), $"There is no {water} at {from} any more. Choose another spot for this test.");
            Assert.That(surface - Island.Height(from), Is.GreaterThan(2f), $"The {water} at {from} is not deep any more. Choose another spot for this test.");
            yield return Put(new Vector3(from.x, surface - 1.1f, from.z), water == "lake" ? 90f : 20f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"In deep water the player has to swim. {Where()}");
            float t = 0f;
            for (; t < 30f && !(Me.State == MoveState.Ground && WaterSurface.Depth(Me.Position) < 0.4f); t += Time.deltaTime) { Push(way); yield return null; }
            Assert.That(t, Is.LessThan(30f), $"After 30 s of swimming toward the shore of the {water} the player is still in it, {Flat(from, Me.Position):F1} m on. {Where()}");
            Vector3 shore = Me.Position;
            yield return Go(way, 2f);
            Assert.That(Flat(shore, Me.Position), Is.GreaterThan(3f), $"The player left the {water} at {shore:F1} and could not walk on. {Where()}");
        }

        /// <summary>In the corner of a field the explorer ran in small circles: out of the corner one slides along the fence, and the turn back led through it.</summary>
        [UnityTest]
        public IEnumerator WhoeverRunsIntoACornerStaysThere([Values(-32f, -30.5f, -29.5f, -34f)] float x)
        {
            // toward a point behind the two fences of the wheat field that meet at (-28.2, -139.2)
            Vector3 goal = Land(-22.5f, -137.5f), from = Land(x, -146.5f);
            yield return Put(from + Vector3.up * 0.05f, 45f);
            for (float t = 0f; t < 3f; t += Time.deltaTime) { Push(goal - Me.Position, true); yield return null; }
            Vector3 there = Me.Position;
            float far = 0f, moved = 0f;
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                Vector3 was = Me.Position;
                Push(goal - was, true);
                yield return null;
                far = Mathf.Max(far, Flat(there, Me.Position));
                moved += Flat(was, Me.Position);
            }
            LetGo();
            Debug.Log($"MovementTests: corner, from {x}: at {there:F1}, {far:F2} m away, {moved:F2} m walked");
            Assert.That(there.x, Is.LessThan(-27.9f), $"The fences of the wheat field stop nobody. {Where()}");
            Assert.That(moved, Is.LessThan(1.5f), $"From {x}: in the corner of the fences the explorer runs {moved:F1} m to and fro. {Where()}");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator FallingOffTheSummitEndsOnTheFeet()
        {
            for (int k = 0; k < 8; k++)
            {
                yield return Put(Land(26f, 214f), k * 45f);
                Watch();
                yield return Run(Compass(k * 45f), 5f);
                yield return Rests(25f, $"running off the summit toward {k * 45}°");
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator FallingOffARoofEndsOnTheFeet()
        {
            Door[] houses = All<Door>().Where(d => d.Prompt == "Knock").OrderBy(d => d.transform.position.x).ToArray();
            Assert.That(houses.Length, Is.GreaterThan(3), "The village should have houses with doors to knock on.");
            for (int i = 0; i < houses.Length; i++)
            {
                Vector3 house = houses[i].transform.position;
                Assert.IsTrue(Physics.Raycast(house + Vector3.up * 30f, Vector3.down, out RaycastHit roof, 40f, 1, QueryTriggerInteraction.Ignore), $"'{houses[i].name}' at {house:F0} has no roof to stand on.");
                yield return Put(roof.point + Vector3.up * 0.1f, i * 75f, 0.2f);
                Watch();
                yield return Run(Compass(i * 75f), 3f);
                yield return Rests(12f, $"running off the roof of '{houses[i].name}' at {house:F0} toward {i * 75}°");
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator AGliderCarriesFromTheSummitToTheHarbour()
        {
            var start = new Vector3(26f, 128f, 200f);
            var harbour = new Vector3(6f, 0f, -262f);
            yield return Aloft(start, 180f);
            Watch();
            float t = 0f, top = 0f;
            for (; t < 70f && Me.State == MoveState.Glide && Me.Position.z > -250f; t += Time.deltaTime)
            {
                Push(harbour - Me.Position);
                yield return null;
                Look();
                top = Mathf.Max(top, Me.Velocity.magnitude);
            }
            LetGo();
            float flown = Flat(start, Me.Position);
            Assert.That(flown, Is.GreaterThan(430f), $"The flight from the summit to the harbour ended after {flown:F0} m and {t:F0} s, {(Me.State == MoveState.Glide ? "too slowly" : "too early")}. {Where()}");
            Assert.That(top, Is.LessThan(30f), $"A glider at {top:F0} m/s is no glider.");
            GameInput.FakeJump = true; // fold the wing
            yield return Frames(2);
            GameInput.FakeJump = false;
            yield return Rests(20f, "folding the glider over the harbour");
        }

        /// <summary>Puts the player into the air and opens the glider.</summary>
        IEnumerator Aloft(Vector3 at, float yaw)
        {
            Me.Teleport(at, yaw);
            Cam.Rig.Snap();
            yield return Seconds(0.3f);
            GameInput.FakeJump = true;
            yield return Seconds(0.1f);
            GameInput.FakeJump = false;
            yield return null;
            Assert.That(Me.State, Is.EqualTo(MoveState.Glide), $"A press of the jump button high in the air has to open the glider. {Where()}");
        }

        // ---- carried away while sitting on something
        [UnityTest]
        public IEnumerator TeleportingOffAMountLeavesThePlayerFree([Values("Seat", "SwingSeat", "Rowboat")] string kind, [Values(0.2f, 2f)] float after)
        {
            Mount mount = null;
            Vector3 feet = default;
            foreach (Mount m in All<Mount>().Where(m => m.GetType().Name == kind && m.Available).OrderBy(m => (m.transform.position - Me.Position).sqrMagnitude))
            {
                if (kind == "Rowboat" && WaterSurface.Depth(m.transform.position) < -0.5f /* on the sand; a boat on a wave may be a little above the water */ || !PlaceTests.Beside(m, out feet)) continue;
                mount = m;
                break;
            }
            Assert.IsNotNull(mount, $"No free {kind} with room to stand beside it was found on the island.");
            yield return Put(feet);
            mount.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 5f, $"the player to get on '{mount.name}' at {mount.transform.position:F0}");
            yield return Seconds(after);
            Vector3 square = Land(2f, -222f);
            Me.Teleport(square, 0f);
            Cam.Rig.Snap();
            for (float t = 0f; t < 2.5f; t += Time.deltaTime)
            {
                yield return null;
                if (Me.State == MoveState.Attached || Flat(Me.Position, square) > 1.5f)
                    Assert.Fail($"{t:F1} s after a teleport off '{mount.name}' ({kind}, {after} s after getting on) it has pulled the player back. {Where()}");
            }
            Assert.IsFalse(mount.Ridden, $"'{mount.name}' ({kind}) still believes that somebody is on it, so nobody can use it again.");
            yield return Free($"a teleport off '{mount.name}'");
        }

        // ---- the same at every speed of the machine
        static readonly int[] s_Rates = { 20, 60, 144 };

        static void Alike(string what, Dictionary<int, float> got, float share, float metres = 0f)
        {
            float middle = got[60];
            string all = string.Join(", ", got.Select(g => $"{g.Value:F2} at {g.Key} pictures a second"));
            foreach (var g in got)
                Assert.That(Mathf.Abs(g.Value - middle), Is.LessThanOrEqualTo(Mathf.Max(Mathf.Abs(middle) * share, metres)), $"{what} depends on the speed of the machine: {all}.");
        }

        [UnityTest]
        public IEnumerator RunningIsAsFastOnEveryMachine([Values(false, true)] bool sprint)
        {
            var far = new Dictionary<int, float>();
            foreach (int rate in s_Rates)
            {
                Time.captureDeltaTime = 1f / rate;
                yield return Put(Land(261f, 3f), 0f, 1f);
                Vector3 from = Me.Position;
                for (int i = 0; i < rate * 4; i++) { Push(Vector3.forward, sprint); yield return null; }
                LetGo();
                yield return Seconds(1.5f);
                far[rate] = Flat(from, Me.Position);
            }
            Assert.That(far[60], Is.GreaterThan(sprint ? 24f : 17f), $"Four seconds of {(sprint ? "sprinting" : "running")} over level ground at (261, 3) lead only {far[60]:F1} m on: is something in the way? {Where()}");
            Alike($"The way of four seconds {(sprint ? "sprinting" : "running")} in metres", far, 0.03f);
        }

        // ---- walking without holding a key
        static readonly string[] s_Ends = { "another tap", "a direction", "use", "a seat", "a menu", "the wind that carries them back", "nothing, after a key that was down" };

        /// <summary>It is a long way to the mountain, and not everybody can keep a key down for so long.</summary>
        [UnityTest]
        public IEnumerator OneTapWalksOnByItselfUntil([ValueSource(nameof(s_Ends))] string end)
        {
            bool On() => (bool)Inside.Get(Me, "WalksOn");
            float Pace() => Flat(Me.Velocity, Vector3.zero);
            IEnumerator Tap() { GameInput.FakeWalkOn = true; yield return null; GameInput.FakeWalkOn = false; yield return null; }
            yield return Put(Land(261f, 3f), 0f, 1f);
            Vector3 from = Me.Position;
            bool down = end.StartsWith("nothing");
            if (down) GameInput.FakeMove = Vector2.up; // the key they held already may come up
            if (down) yield return Seconds(0.5f);
            yield return Tap();
            if (down) yield return Seconds(0.5f);
            LetGo();
            yield return Seconds(2f);
            Assert.IsTrue(On() && Pace() > 4f, $"After one tap nobody walks on: {Pace():F1} m/s. {Where()}");
            Assert.That(Flat(from, Me.Position), Is.GreaterThan(7f), $"They have hardly come along. {Where()}");
            // where the view looks, there they go
            Vector3 way = Me.Velocity.normalized;
            for (float t = 0f; t < 1f; t += Time.deltaTime) { GameInput.FakeLook = new Vector2(0.5f, 0f); yield return null; }
            GameInput.FakeLook = null;
            yield return Seconds(0.4f);
            Assert.That(Vector3.Angle(way, Vector3.ProjectOnPlane(Me.Velocity, Vector3.up)), Is.GreaterThan(20f), "The view turns, and they walk straight on as before.");
            Assert.IsTrue(On(), "A look round has ended the walk.");
            switch (end)
            {
                case "another tap": yield return Tap(); break;
                case "a direction": GameInput.FakeMove = Vector2.left; yield return Seconds(0.3f); LetGo(); break;
                case "use": GameInput.FakeInteract = true; yield return Frames(2); LetGo(); break;
                case "a seat":
                    Seat seat = Nearest<Seat>(Me.Position);
                    yield return Put(seat.transform.position + seat.transform.forward * 0.8f + Vector3.up * 0.2f, seat.transform.eulerAngles.y + 180f, 0.4f);
                    if (!On()) yield return Tap();
                    seat.Interact(Me);
                    yield return Until(() => Me.State == MoveState.Attached, 3f, "the explorer to sit down");
                    yield return Seconds(1f);
                    Assert.That(Me.State, Is.EqualTo(MoveState.Attached), "The walk goes on and pulls them off the seat.");
                    break;
                case "the wind that carries them back": Me.Teleport(Land(261f, 3f), 0f); break;
                case "a menu": Game.Enter(GameMode.Paused); yield return Frames(5); Game.Enter(GameMode.Play); break;
                default: yield return Seconds(1f); Assert.IsTrue(On() && Pace() > 4f, $"They stop by themselves. {Where()}"); yield break;
            }
            yield return Seconds(1.2f);
            Assert.IsFalse(On(), $"After {end} they still walk on.");
            Assert.That(Pace(), Is.LessThan(0.3f), $"After {end} they do not stand still. {Where()}");
        }

        /// <summary>The wing flies by itself. Back on the ground they go on as before: up there the tap had been forgotten without a word.</summary>
        [UnityTest]
        public IEnumerator AfterAFlightTheyWalkOn()
        {
            yield return Put(Land(261f, 3f), 0f, 1f);
            GameInput.FakeWalkOn = true;
            yield return null;
            GameInput.FakeWalkOn = false;
            yield return Seconds(1f);
            GameInput.FakeJump = true;
            yield return Seconds(0.3f);
            GameInput.FakeJump = false;
            yield return Seconds(0.1f);
            GameInput.FakeJump = true;
            yield return Until(() => Me.State == MoveState.Glide, 1f, "the glider to open");
            GameInput.FakeJump = false;
            yield return Seconds(0.3f);
            yield return Until(() => Me.State == MoveState.Ground, 12f, "the glider to land");
            yield return Seconds(1.2f);
            Assert.That(Flat(Me.Velocity, Vector3.zero), Is.GreaterThan(4f), $"After the flight nobody walks on. {Where()}");
        }

        /// <summary>Who walks on by a tap can run by a tap as well.</summary>
        [UnityTest]
        public IEnumerator WhoeverWalksOnByATapRunsByATap()
        {
            yield return Put(Land(261f, 3f), 0f, 1f);
            GameInput.FakeWalkOn = true;
            yield return null;
            GameInput.FakeWalkOn = false;
            yield return Seconds(1.2f);
            float walk = Flat(Me.Velocity, Vector3.zero);
            GameInput.FakeSprint = true;
            yield return Frames(3);
            GameInput.FakeSprint = false;
            yield return Seconds(1f);
            float run = Flat(Me.Velocity, Vector3.zero);
            Assert.That(run, Is.GreaterThan(walk + 1.5f), $"A tap on the key for running changes nothing: {walk:F1} m/s before, {run:F1} m/s after it. {Where()}");
            GameInput.FakeSprint = true;
            yield return Frames(3);
            GameInput.FakeSprint = false;
            yield return Seconds(1f);
            Assert.That(Flat(Me.Velocity, Vector3.zero), Is.LessThan(run - 1.5f), "A second tap does not slow them down again.");
        }

        [UnityTest]
        public IEnumerator JumpsAreAsHighAndFarOnEveryMachine()
        {
            Dictionary<int, float> high = new Dictionary<int, float>(), far = new Dictionary<int, float>();
            foreach (int rate in s_Rates)
            {
                Time.captureDeltaTime = 1f / rate;
                yield return Put(Land(261f, 3f), 0f, 1f);
                for (int i = 0; i < rate; i++) { Push(Vector3.forward); yield return null; }
                Vector3 from = Me.Position;
                GameInput.FakeJump = true;
                float top = 0f, t = 0f;
                bool up = false;
                for (; t < 3f && !(up && Me.State == MoveState.Ground); t += Time.deltaTime)
                {
                    Push(Vector3.forward);
                    if (!up) from = Me.Position;
                    yield return null;
                    up |= Me.State == MoveState.Air;
                    top = Mathf.Max(top, Me.Position.y - from.y);
                }
                LetGo();
                Assert.IsTrue(up && t < 3f, $"At {rate} pictures a second a jump on level ground {(up ? "never ended" : "never began")}. {Where()}");
                high[rate] = top;
                far[rate] = Flat(from, Me.Position);
                yield return Seconds(0.5f);
            }
            Alike("The height of a jump in metres", high, 0.06f);
            Alike("The length of a jump in metres", far, 0.05f, 0.35f); // feet touch the ground only once a picture: 0.26 m at 20 pictures a second
        }

        [UnityTest]
        public IEnumerator GlidingIsAsFastOnEveryMachine()
        {
            foreach (WakeZones z in All<WakeZones>()) z.enabled = false; // it sets the wind, and gusts would never be the same twice
            Dictionary<int, float> far = new Dictionary<int, float>(), down = new Dictionary<int, float>();
            foreach (int rate in s_Rates)
            {
                Time.captureDeltaTime = 1f / rate;
                Wind.Strength = 0f;
                yield return Aloft(new Vector3(-250f, 110f, -340f), 90f);
                yield return Seconds(3f);
                Vector3 from = Me.Position;
                for (int i = 0; i < rate * 8; i++) yield return null;
                Assert.That(Me.State, Is.EqualTo(MoveState.Glide), $"The flight over the open sea ended early at {rate} pictures a second. {Where()}");
                Assert.That(Wind.Strength, Is.Zero, "Something besides WakeZones sets the wind now. Hold it still for this test.");
                far[rate] = Flat(from, Me.Position);
                down[rate] = from.y - Me.Position.y;
            }
            Alike("The way of eight seconds of gliding in metres", far, 0.02f);
            Alike("The height lost in eight seconds of gliding in metres", down, 0.04f);
        }

        /// <summary>From the water a jump and a pull take one into a rowing boat. For half a day the pull was missing, and everybody fell back.</summary>
        [UnityTest]
        public IEnumerator WhoeverJumpsBesideABoatGetsIn()
        {
            int inside = 0;
            string wet = "";
            foreach (var (x, z, yaw) in new[] { (152.3f, -221.2f, -137f), (151.7f, -221.9f, 37f), (124.5f, 39f, -114f), (8.5f, -260.7f, 68f) })
            {
                Vector3 way = Compass(yaw), side = new Vector3(x, 0f, z);
                Assert.IsTrue(WaterSurface.TryGet(side, out float level, out _), $"There is no water at ({x}, {z}).");
                Vector3 feet = side - way * 1.1f;
                feet.y = level - 1.1f;
                yield return Put(feet, yaw, 0.5f);
                Push(way, false);
                yield return Seconds(0.9f);
                GameInput.FakeJump = true;
                yield return Frames(2);
                GameInput.FakeJump = false;
                yield return Seconds(1.6f);
                LetGo();
                yield return Seconds(0.5f);
                if (Me.State == MoveState.Ground) inside++; else wet += $"\nat ({x}, {z}) going {yaw}: {Where()}";
            }
            Assert.That(inside, Is.GreaterThan(1), $"Only {inside} of 4 swimmers get into a rowing boat:{wet}");
        }

        /// <summary>"The wind turns you round. Home is that way", it said, and one went on staring at the open sea and flew on the spot.</summary>
        [UnityTest]
        public IEnumerator TheWindTurnsWhoeverLeavesTheMap()
        {
            foreach (var (x, z, yaw) in new[] { (366f, -30f, 90f), (-366f, 40f, -90f), (20f, 366f, 0f), (-40f, -366f, 180f) })
                foreach (float stick in new[] { 1f, 0f })
                {
                    string who = $"{(stick > 0f ? "Holding the key" : "Hands off")} at ({x}, {z})";
                    yield return Aloft(new Vector3(x, 80f, z), yaw);
                    float far = 0f, back = -1f;
                    for (float t = 0f; t < 14f && back < 0f; t += Time.deltaTime)
                    {
                        GameInput.FakeMove = stick > 0f ? new Vector2(0f, stick) : (Vector2?)null;
                        yield return null;
                        Vector3 p = Me.Position;
                        float at = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
                        far = Mathf.Max(far, at);
                        if (far > 372f && at < 362f) back = t;
                    }
                    GameInput.FakeMove = null;
                    Assert.That(far, Is.GreaterThan(372f).And.LessThan(425f), $"{who} the way out ends at {far:F0} m from the middle. {Where()}");
                    Assert.That(back, Is.GreaterThan(0f), $"{who} nobody comes back within 14 seconds. {Where()}");
                    float off = Mathf.Abs(Mathf.DeltaAngle(Cam.Rig.Yaw, Yaw(-Me.Position)));
                    Assert.That(off, Is.LessThan(25f), $"{who} the view is {off:F0} degrees off the way home.");
                }
        }

        static float Yaw(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
    }
}
