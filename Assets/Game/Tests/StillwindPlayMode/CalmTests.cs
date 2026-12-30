using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>"Less camera movement" has to mean that nobody but the player turns the view. A guest who gets dizzy had ticked it and was still swung round in talks, on
    /// benches and at every stone that sings.</summary>
    public sealed class CalmTests : PlayTest
    {
        /// <summary>How far the view has turned by itself. What happens within a single picture is a cut and makes nobody dizzy.</summary>
        sealed class Turning
        {
            Vector3 at, way, feet, nextFeet;
            bool begun;
            float reach;
            public float Swung, Travel, OtherTravel;
            public int Cuts;

            public void Look()
            {
                Transform lens = Camera.main.transform;
                float turned = Vector3.Angle(way, lens.forward);
                float arm = (float)Inside.Get(Cam.Rig, "m_Reach");
                if (begun && (turned > 9f || (lens.position - at).magnitude > 1.2f))
                {
                    // A wall can retract the arm in a single picture without turning or choosing another view of the speakers.
                    bool retracted = VillagerSystem.Talking && turned <= 0.1f && reach - arm > 1.2f
                        && Vector3.Dot(lens.position - at, way) > 1.2f && !(bool)Inside.Get(Cam.Rig, "m_TalkCut");
                    if (!retracted) Cuts++;
                }
                else if (begun)
                {
                    if (turned > 0.1f) Swung += turned;
                    Vector3 move = nextFeet - feet;
                    if (move.sqrMagnitude < 0.01f * Time.deltaTime * Time.deltaTime)
                    {
                        Vector3 travel = lens.position - at - move;
                        Vector3 back = Vector3.ProjectOnPlane(-way, Vector3.up).normalized;
                        Travel += travel.magnitude;
                        OtherTravel += (travel - back * Mathf.Max(0f, Vector3.Dot(travel, back))).magnitude;
                    }
                }
                // The lens still shows the last picture. This step of the feet comes into it at LateUpdate.
                feet = begun ? nextFeet : Me.Position;
                nextFeet = Me.Position;
                begun = true;
                reach = arm;
                at = lens.position;
                way = lens.forward;
            }
        }

        [SetUp] public void Calm() { Comfort.CalmCamera = true; Settings.Notify(); }

        IEnumerator Seen(Turning eye, float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) { yield return null; eye.Look(); } }

        /// <summary>A talk may cut to the two who talk, and back to the walk when it is over, but it never turns the view. After a step of one's own neither.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ATalkCutsToTheTwoAndNeverSwings([Values("fisher", "elder", "painter", "miller")] string model)
        {
            Clock.Paused = true;
            Clock.Hour = 10f;
            yield return Seconds(1.2f);
            Villager who = All<Villager>().Single(v => v.name.Contains(model));
            var bad = new List<string>();
            int talks = 0, sideways = 0, forward = 0;
            for (int side = 0; side < 12; side++)
            {
                if (!Faces.Room(who, side * 30f, out Vector3 feet, out float yaw)) continue;
                yield return Put(feet, yaw, 0f);
                Cam.Rig.Snap();
                Inside.Set(Cam.Rig, "m_Yaw", yaw + ((side & 1) == 0 ? 75f : -75f)); // the view looks past them
                yield return Seconds(0.7f);
                yield return Until(() => who.Mode == InteractMode.Tap, 10f, "the fish to let go of the hook");
                if (Interactor.Target != who) continue;
                var eye = new Turning();
                eye.Look();
                GameInput.FakeInteract = true;
                yield return Seen(eye, 0.1f);
                GameInput.FakeInteract = false;
                yield return Seen(eye, 2.6f);
                if (!VillagerSystem.Talking) { Debug.Log($"CalmTests: {model} from {side * 30} degrees had little to say"); continue; } // a fish bites just then
                talks++;
                if (eye.Cuts > 1) bad.Add($"from {side * 30} degrees it cuts {eye.Cuts} times");
                string shows = Faces.Hidden(who);
                if (shows != null) bad.Add($"from {side * 30} degrees {shows}");

                string at = $"{model} from {side * 30} degrees";
                for (int step = 0; step < 2 && VillagerSystem.Talking; step++)
                {
                    string way = step == 0 ? "sideways" : "forward";
                    int cuts = eye.Cuts;
                    Vector3 before = Me.Position;
                    float across = Vector3.Dot(who.transform.position - before, Compass(Cam.Rig.Yaw + 90f));
                    GameInput.FakeMove = step == 0 ? new Vector2(Mathf.Sign(across) * 0.5f, 0f) : Faces.ForwardStep(model);
                    yield return Seen(eye, step == 0 ? 0.45f : 0.5f);
                    LetGo();
                    yield return Seen(eye, 1.2f);
                    if (model == "fisher" && Me.State != MoveState.Ground) bad.Add($"{at}, {way}: left the pier. {Where()}");
                    if (eye.Cuts - cuts > 1) bad.Add($"{at}, {way}: {eye.Cuts - cuts} cuts");
                    if (!VillagerSystem.Talking || Flat(before, Me.Position) < 0.1f)
                    {
                        Debug.Log($"CalmTests: {at}, {way}: the words ended or the way was blocked.");
                        continue;
                    }
                    if (step == 0) sideways++; else forward++;
                    shows = Faces.Hidden(who);
                    if (shows != null) bad.Add($"{at}, {way}: {shows}");
                }
                int after = eye.Cuts;
                for (float t = 0f; t < 60f && VillagerSystem.Talking; t += Time.deltaTime) { yield return null; eye.Look(); }
                Assert.IsFalse(VillagerSystem.Talking, $"The {model} never stops talking.");
                if (eye.Cuts > after) bad.Add($"{at}: the view cut again before the words ended");
                yield return Seen(eye, 1.2f); // the view gives the words another moment before it goes back
                if (eye.Cuts - after > 1 || eye.Swung > 12f) bad.Add($"{at}: {eye.Cuts - after} late cuts, {eye.Swung:F1} degrees in all");
                if (eye.Travel > 1.5f) bad.Add($"{at}: the lens travelled {eye.Travel:F2} m while the explorer stood still");
                Debug.Log($"CalmTests: {at}: {eye.Swung:F1} degrees, {eye.Travel:F2} m, {eye.Cuts} cuts");
            }
            Assert.That(talks, Is.GreaterThan(2), $"The {model} could be asked from {talks} sides only: this proves next to nothing.");
            Assert.That(Mathf.Min(sideways, forward), Is.GreaterThan(2), $"The {model}: judged only {sideways} steps sideways and {forward} forward.");
            Assert.IsEmpty(bad, $"{bad.Count} faults in {talks} talks with the {model}:\n{string.Join("\n", bad)}");
        }

        [UnityTest]
        public IEnumerator ASlowHandCanTurnPastATrunk()
        {
            yield return Put(Land(261f, 0f) + Vector3.up * 0.05f, -40f);
            CapsuleCollider trunk = new GameObject("Trunk").AddComponent<CapsuleCollider>();
            trunk.radius = 0.35f;
            trunk.height = 7f;
            trunk.transform.position = Me.Position + Vector3.back * 2.5f + Vector3.up * 2f;
            yield return Frames(2);
            float from = Cam.Rig.Yaw;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(from, -40f)), Is.LessThan(5f));
            GameInput.FakeLook = new Vector2(0.24f, 0f); // eleven degrees a second
            float last = from, most = 0f, least = 0f;
            for (float t = 0f; t < 7.4f; t += Time.deltaTime)
            {
                yield return null;
                float by = Mathf.DeltaAngle(last, Cam.Rig.Yaw);
                most = Mathf.Max(most, by);
                least = Mathf.Min(least, by);
                last = Cam.Rig.Yaw;
            }
            LetGo();
            Assert.That(least, Is.GreaterThanOrEqualTo(-0.01f), "The view cut back against the hand.");
            Assert.That(most, Is.LessThan(16f * Step), "The view cut past the hand.");
            Assert.That(Mathf.DeltaAngle(from, last), Is.GreaterThan(75f));
        }

        [UnityTest]
        public IEnumerator WalkingBackIntoTheSongDoesNotCutTheView()
        {
            SingingStones site = All<SingingStones>().Single();
            Vector3 centre = site.transform.position;
            yield return Put(Land(centre.x, centre.z - 6.5f));
            yield return Until(() => Inside.Get(site, "stage").ToString() == "Listen" && Game.Playing, 30f, "the first song");
            yield return Put(Land(centre.x, centre.z - 18f), 90f);
            Assert.IsFalse((bool)Inside.Get(site, "inside"));
            float last = Cam.Rig.Yaw, most = 0f;
            bool asked = false, done = false;
            for (float t = 0f; t < 5f; t += Time.deltaTime)
            {
                Push(Vector3.forward);
                yield return null;
                most = Mathf.Max(most, Mathf.Abs(Mathf.DeltaAngle(last, Cam.Rig.Yaw)));
                last = Cam.Rig.Yaw;
                if (done) break; // the rig answers in the next picture
                if ((float)Inside.Get(site, "turnAt") > 0f) asked = true;
                else if (asked) done = true;
            }
            LetGo();
            Assert.IsTrue(done && Flat(Me.Position, centre) > 2.5f, $"The song never asked to turn the view. {Where()}");
            Assert.That(most, Is.LessThan(9f), "The view cut round in mid-step.");
        }

        /// <summary>A trunk comes between the lens and somebody who stands still, because they have just turned the view. Then it looks from beside the trunk, with one cut, and stays
        /// there. For an hour of its life it went to and fro instead, seven times a second, and a reader found that, not a test.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BehindATrunkTheViewCutsOnceAndStays()
        {
            Clock.Paused = true;
            var bad = new List<string>();
            int tried = 0, stepped = 0;
            for (int i = 0; i < Scatter.Trees.Count && tried < 24; i += 37)
            {
                Vector4 tree = Scatter.Trees[i];
                Vector3 way = Compass(i * 47f), feet = Land(tree.x + way.x * 1.5f, tree.z + way.z * 1.5f) + Vector3.up * 0.05f;
                if (!Island.Walkable(feet.x, feet.z) || WaterSurface.Depth(feet) > 0f || !Inside.Fits(feet)) continue;
                tried++;
                yield return Put(feet, i * 47f, 0f);
                Cam.Rig.Snap();
                Inside.Set(Cam.Rig, "m_Yaw", i * 47f + 100f);
                yield return Seconds(0.8f);
                Inside.Set(Cam.Rig, "m_Yaw", i * 47f); // the hand turns the view past the trunk and lets go
                Inside.Set(Cam.Rig, "m_Untouched", 0f);
                yield return null;
                var eye = new Turning();
                eye.Look();
                yield return Seen(eye, 3f);
                if (eye.Cuts > 0) stepped++;
                // Once the hand stops, a trunk may cause just one cut and no gradual turn, even before the cut.
                if (eye.Cuts > 1 || eye.Swung > 0f) bad.Add($"at the tree ({tree.x:F0}, {tree.z:F0}) {eye.Cuts} cuts and {eye.Swung:F0} degrees");
            }
            Debug.Log($"CalmTests: behind {tried} trunks the view stepped aside {stepped} times");
            Assert.That(stepped, Is.GreaterThan(3), $"Behind {tried} trunks the view looked for a better place only {stepped} times: this proves next to nothing.");
            Assert.IsEmpty(bad, $"In three seconds: {string.Join("; ", bad)}.");
        }

        /// <summary>One of every kind of thing on the island, used from a place where the view looks past it.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WithLessCameraMovementNothingTurnsTheView([NUnit.Framework.Range(0, 3)] int part)
        {
            Clock.Paused = true;
            var beside = Inside.Class("TouchBot").GetMethod("Beside", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var bad = new List<string>();
            int used = 0, all = 0;
            foreach (Interactable it in TouchBot.Kinds().Where((k, i) => i % 4 == part))
            {
                all++;
                var spot = new object[] { it, null };
                if (it == null || !(bool)beside.Invoke(null, spot)) continue;
                string name = $"{it.GetType().Name} \"{it.Prompt}\"";
                var feet = (Vector3)spot[1];
                Vector3 to = it.Focus - feet;
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                yield return Put(feet, yaw, 0f);
                Cam.Rig.Snap();
                Inside.Set(Cam.Rig, "m_Yaw", yaw + ((all & 1) == 0 ? 75f : -75f)); // the view looks past it
                yield return Seconds(0.7f);
                yield return Until(() => Game.Playing, 60f, "a film to end");
                if (Interactor.Target != it) continue; // something else stands nearer, and has its own turn
                used++;
                string Say() => $"yaw {Inside.Get(Cam.Rig, "m_Yaw"):F0}, aside {Inside.Get(Cam.Rig, "m_Swing"):F0}, over {Inside.Get(Cam.Rig, "m_Tilt"):F0}, pitch {Inside.Get(Cam.Rig, "m_Pitch"):F0}";
                string was = Say();
                var eye = new Turning();
                eye.Look();
                float hold = it.Mode == InteractMode.Hold ? Mathf.Min(it.HoldSeconds * 0.8f, 1.2f) : 0.1f;
                GameInput.FakeInteract = true;
                yield return Seen(eye, hold);
                GameInput.FakeInteract = false;
                for (float t = 0f; t < 2.6f && Game.Playing; t += Time.deltaTime) { yield return null; eye.Look(); }
                if (Game.Playing && eye.Swung > 12f) bad.Add($"{name} {eye.Swung:F0} degrees");
                // Boarding the rowboat backs the lens straight out by 2 m, while sideways, vertical and forward travel still have the old limit.
                if (Game.Playing && (eye.Travel > 2.5f || eye.OtherTravel > 1.5f))
                    bad.Add($"{name} {eye.Travel:F2} m ({eye.OtherTravel:F2} m other than back)");
                if (Game.Playing && eye.Cuts > 2) bad.Add($"{name} {eye.Cuts} cuts");
                Debug.Log($"CalmTests: {name}: turned {eye.Swung:F1} degrees by itself, {eye.Travel:F2} m, {eye.Cuts} cuts, {Me.State}{(Game.Playing ? "" : ", a film")}{(eye.Swung > 5f ? $" ({was} > {Say()})" : "")}");
                yield return Until(() => Game.Playing, 60f, "a film to end");
                if (HandItem.Current != null) HandItem.PutAway();
                if (Me.State == MoveState.Attached) Me.Detach();
                yield return Frames(3);
            }
            Assert.That(used, Is.GreaterThan(all / 2), $"Only {used} of {all} kinds of things could be used: this measures next to nothing.");
            Assert.IsEmpty(bad, $"The view still swings round by itself at {bad.Count} of {used} things: {string.Join(", ", bad)}.");
        }
    }

    /// <summary>Two people talk: can both faces be seen? What stands in the way is a wall, the other one or the brim of their hat, or the edge of the picture.</summary>
    static class Faces
    {
        // Half stick gives one walking step on Tam's narrow pier, where a full push runs past the speaker into the sea.
        public static Vector2 ForwardStep(string model) => Vector2.up * (model == "fisher" ? 0.5f : 1f);

        /// <summary>A free place an arm's length before somebody, seen from so many degrees beside their front, and the way to look from there.</summary>
        public static bool Room(Villager who, float round, out Vector3 feet, out float yaw)
        {
            Vector3 at = who.transform.position, way = Quaternion.Euler(0f, who.transform.eulerAngles.y + round, 0f) * Vector3.forward;
            feet = at + way * 1.15f;
            yaw = Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg;
            if (!Physics.Raycast(feet + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 2f, 1, QueryTriggerInteraction.Ignore)) return false;
            feet.y = floor.point.y + 0.03f;
            if (Physics.Linecast(at + Vector3.up * 1.1f, feet + Vector3.up * 1.1f, 1, QueryTriggerInteraction.Ignore)) return false; // a wall between the two: Bram sits with the back to the door of the mill
            return Mathf.Abs(feet.y - Island.Height(at)) < 6f && WaterSurface.Depth(feet) < 0.3f && Inside.Fits(feet + Vector3.up * 0.05f);
        }

        /// <summary>What is wrong with the picture of the two, or null.</summary>
        public static string Hidden(Villager who)
        {
            Transform head = Bank.Child(who.transform, "head");
            Vector3 them = head.position + Vector3.up * 0.14f, me = Player.Current.Head.position + Vector3.up * 0.10f;
            return One(who.name, them, me, Player.Current.Position, 0.2f) ?? One("the explorer", me, them, who.transform.position, who.name.Contains("fisher") ? 0.3f : 0.2f);
        }

        static string One(string name, Vector3 face, Vector3 other, Vector3 feet, float clearance)
        {
            Camera eye = Camera.main;
            Vector3 from = eye.transform.position, on = eye.WorldToViewportPoint(face), way = face - from;
            if (on.z < 0.3f || on.x < 0.03f || on.x > 0.97f || on.y < 0.03f || on.y > 0.97f) return $"{name} is not in the picture ({on:F2})";
            if (Physics.Raycast(from, way.normalized, out RaycastHit hit, way.magnitude - 0.35f, 1, QueryTriggerInteraction.Ignore)) return $"{name} is behind {hit.collider.name}";
            float past = (float)Inside.Call("RigMath", "Beside", from, face, feet, Mathf.Max(1.4f, other.y - feet.y + 0.15f));
            return past < clearance ? $"{name} is behind the other one ({past:F2} m)" : null;
        }
    }
}
