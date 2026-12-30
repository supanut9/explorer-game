using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>What the first people who played without a plan ran into. None of it may come back.</summary>
    public sealed class VisitorTests : PlayTest
    {
        [UnityTest]
        public IEnumerator AnAppleCanBeThrownInAJump()
        {
            yield return Put(Land(6f, -212f), 0f, 0.3f);
            Food apple = Food.Make(Food.Kind.Apple, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
            yield return Seconds(0.6f);
            apple.Interact(Me);
            yield return Seconds(1.2f);
            Assert.That(HandItem.Current == apple, "The apple cannot be picked up.");
            GameInput.FakeJump = true;
            yield return Seconds(0.1f);
            GameInput.FakeJump = false;
            yield return Seconds(0.15f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Air), $"The player should be in the middle of a jump. {Where()}");
            GameInput.FakeUse = true;
            yield return Seconds(0.1f);
            GameInput.FakeUse = false;
            yield return Seconds(0.8f);
            Assert.That(HandItem.Current == null, "A click during a jump gets lost: the apple is still in the hand.");
        }

        [UnityTest]
        public IEnumerator ASmallMushroomMakesOneHopAndLetsGoAgain()
        {
            Toadstools all = Toadstools.Now;
            Assert.IsNotNull(all, "Nobody looks after the small mushrooms of the forest.");
            Assert.That(all.Count, Is.GreaterThan(20), "There are hardly any small mushrooms left.");
            int tried = 0;
            for (int i = 0; i < all.Count && tried < 3; i++)
            {
                Vector3 at = all.Place(i) + Vector3.up * 0.1f;
                if (!Inside.Fits(at) || Physics.CheckCapsule(at + Vector3.up * 1.6f, at + Vector3.up * 5f, 0.5f, 1, QueryTriggerInteraction.Ignore)) continue;
                tried++;
                yield return Put(at, 0f, 0.3f);
                Me.Launch(Vector3.up * 6f);
                int hops = 0;
                bool falling = false;
                for (float t = 0f; t < 6f; t += Time.deltaTime)
                {
                    yield return null;
                    if (Me.Velocity.y < -1f) falling = true;
                    else if (falling && Me.Velocity.y > 1f) { falling = false; hops++; }
                }
                Assert.That(hops, Is.GreaterThan(0), $"Whoever comes down on the small mushroom at {at:F1} does not hop. {Where()}");
                Assert.That(hops, Is.LessThan(7), $"The small mushroom at {at:F1} does not let go of anybody: {hops} hops in six seconds.");
                Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"After {hops} hops on the small mushroom at {at:F1} nobody is back on their feet. {Where()}");
            }
            Assert.That(tried, Is.GreaterThan(0), "No small mushroom stands under a free sky.");
        }

        static readonly Vector3 s_Ladder = new Vector3(9.17f, 1.36f, -267.25f); // at the end of the pier, on the side of the sunrise

        [UnityTest]
        public IEnumerator SwimmingOnAgainstTheLadderLeadsUpOnThePier([Values(-0.6f, -0.3f, 0f, 0.3f, 0.6f)] float beside)
        {
            yield return Put(new Vector3(s_Ladder.x + 2f, -1.1f, s_Ladder.z + beside), 270f, 0.8f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"There should be deep water beside the pier. {Where()}");
            Push(Vector3.left);
            yield return Until(() => Me.State == MoveState.Ground && Me.Position.y > s_Ladder.y - 0.15f, 7f, "Whoever swims against the ladder should climb up without another button");
            yield return Seconds(1.6f);
            Assert.That(Me.Position.y, Is.GreaterThan(s_Ladder.y - 0.3f), $"The first steps out of the water are so fast that one falls off the other side. {Where()}");
            Assert.That(s_Ladder.x - Me.Position.x, Is.GreaterThan(0.8f), $"A bucket stood right behind the ladder, and nobody got past it. {Where()}");
            LetGo();
        }

        /// <summary>A guest got out of the boat far from land and stood on its rim.</summary>
        [UnityTest]
        public IEnumerator WhoeverLeavesABoatOnOpenWaterSwims([Values(-1f, 0f, 1f)] float side)
        {
            Rowboat boat = All<Rowboat>().OrderBy(b => b.transform.position.y).First(); // the other one is on the lake
            yield return Put(boat.transform.position + boat.transform.right * 1.2f + Vector3.up * 0.4f, 0f, 0.3f);
            boat.Interact(Me);
            yield return Seconds(1.2f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody sits in the boat. {Where()}");
            Vector3 sea = new Vector3(165f, boat.transform.position.y, -290f);
            boat.transform.position = sea;
            yield return Seconds(1f);
            Assert.That(Flat(boat.transform.position, sea), Is.LessThan(6f), "The boat does not stay where it was put.");
            Assert.That(Flat(Me.Position, sea), Is.LessThan(8f), $"The rower was left behind. {Where()}");
            if (side != 0f) Push(boat.transform.right * side);
            yield return Seconds(0.15f);
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
            LetGo();
            yield return Until(() => Me.State == MoveState.Swim, 2.5f, "somebody who has left the boat to be in the water");
            yield return Seconds(1f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"Nobody stays in the water beside the boat. {Where()}");
            Assert.That(Me.Position.y, Is.LessThan(0f), $"Whoever gets out of the boat stands on it. {Where()}");
        }

        /// <summary>A guest found the note about it, and had not seen one. Now the hand is lifted, and that must not chase it away again.</summary>
        [UnityTest]
        public IEnumerator AButterflyStaysOnTheHandThatIsLifted()
        {
            float before = Butterflies.InTheHair;
            Butterflies.InTheHair = 0f;
            try
            {
                Clock.Hour = 11f;
                WeatherDirector.Current.Clear(300f, 0.5f);
                yield return Put(Land(0f, -14f) + Vector3.up * 0.1f, 187f, 0.5f);
                Vector3 at = Me.Position;
                float low = Me.HandR.position.y - at.y;
                yield return Until(() => Progress.Found("butterfly"), 100f, "a butterfly to sit down on somebody who stands still between flowers");
                yield return Seconds(1.5f);
                Assert.That(Me.HandR.position.y - at.y, Is.GreaterThan(low + 0.2f), $"Nobody lifts the hand on which a butterfly sits. {Where()}");
                Assert.That(Flat(Me.Position, at), Is.LessThan(0.1f), $"The hand is lifted with a step, and that chases a butterfly away. {Where()}");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(Me.Root.eulerAngles.y, 187f)), Is.LessThan(12f), $"Lifting the hand turns the whole explorer. {Where()}");
            }
            finally { Butterflies.InTheHair = before; }
        }

        /// <summary>Tests run without a picture, and then nothing counts as visible.</summary>
        static void Draw(Camera eye)
        {
            var paper = RenderTexture.GetTemporary(320, 200, 24);
            RenderTexture before = eye.targetTexture;
            eye.targetTexture = paper;
            eye.Render();
            eye.targetTexture = before;
            RenderTexture.ReleaseTemporary(paper);
        }

        /// <summary>The bone the backpack hangs on is called "chest". For a guest a picture of themselves was "Someone's Treasure".</summary>
        [UnityTest]
        public IEnumerator APictureOfTheExplorerIsNoTreasure([Values(0, 1)] int character)
        {
            Inside.NewJourney(character);
            yield return Until(() => Game.Playing, 30f, "the arrival to end");
            yield return Put(Land(30f, 40f) + Vector3.up * 0.1f, 200f, 0.6f); // a meadow, with no chest for a hundred metres
            for (int turn = 0; turn < 360; turn += 90)
            {
                yield return Put(Me.Position, turn, 0.3f);
                PhotoSubjects.Gather();
                Draw(Camera.main);
                Assert.That(PhotoSubjects.InView(Camera.main), Is.Not.EqualTo("chest"), $"A picture of explorer {character} from {turn} degrees is said to show a treasure chest. {Where()}");
            }
            // and one that is there does count
            Interactable chest = All<Interactable>().Where(i => i.name.ToLowerInvariant().Contains("chest")).OrderBy(i => Flat(i.transform.position, new Vector3(187.4f, 0f, -191.6f))).First();
            Vector3 at = chest.transform.position + chest.transform.forward * 1.6f;
            yield return Put(new Vector3(at.x, Mathf.Max(at.y, Island.Height(at)) + 0.1f, at.z), chest.transform.eulerAngles.y + 205f, 0.6f);
            Camera eye = Camera.main;
            eye.transform.SetPositionAndRotation(chest.transform.position + chest.transform.forward * 2.2f + Vector3.up * 1.2f, Quaternion.LookRotation(chest.transform.position + Vector3.up * 0.3f - (chest.transform.position + chest.transform.forward * 2.2f + Vector3.up * 1.2f)));
            PhotoSubjects.Gather();
            Draw(eye);
            var seen = ((System.Collections.Generic.List<(Renderer body, string id, float radius)>)Inside.Get("PhotoSubjects", "s_Seen")).Where(x => x.id == "chest").ToList();
            Assert.That(PhotoSubjects.InView(eye), Is.EqualTo("chest"), $"A picture of the chest at {chest.transform.position:F1} does not show it. {seen.Count} chests, nearest {string.Join(", ", seen.OrderBy(x => Flat(x.body.transform.position, chest.transform.position)).Take(3).Select(x => $"{x.body.name} {x.body.bounds.center:F1} drawn {x.body.isVisible}"))}. {Where()}");
        }

        /// <summary>While somebody looks through the camera, the game looks round for things with a page again and again. That is spread over many pictures now,
        /// or everything would stop for a moment each time. What has come in the meantime still has to be noticed.</summary>
        [UnityTest]
        public IEnumerator WhatComesWhileTheCameraIsOutIsNoticed()
        {
            yield return Put(Land(30f, 40f) + Vector3.up * 0.1f, 200f, 0.6f);
            PhotoSubjects.Gather();
            var seen = (System.Collections.Generic.List<(Renderer body, string id, float radius)>)Inside.Get("PhotoSubjects", "s_Seen");
            int before = seen.Count(x => x.id == "snowball");
            var looking = Inside.Class("PhotoSubjects").GetField("s_Look", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "snowball";
            ball.transform.position = Me.Position + Vector3.up;
            try
            {
                float begun = Now, longest = 0f;
                int now = before, parts = 0;
                while (now == before && Now - begun < 40f)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    PhotoSubjects.GatherOn();
                    longest = Mathf.Max(longest, (float)watch.Elapsed.TotalMilliseconds);
                    if (looking.GetValue(null) != null) parts++;
                    now = ((System.Collections.Generic.List<(Renderer body, string id, float radius)>)Inside.Get("PhotoSubjects", "s_Seen")).Count(x => x.id == "snowball");
                    yield return null;
                }
                Assert.That(now, Is.EqualTo(before + 1), "A snowball that came while the camera was out has not been noticed in 40 seconds.");
                Assert.That(parts, Is.GreaterThan(3), "The search is done in one picture, and that picture stands still for a moment.");
                Debug.Log($"The search was spread over {parts} pictures, and its longest part took {longest:F1} ms.");
            }
            finally { UnityEngine.Object.Destroy(ball); }
        }

        /// <summary>Under the planks the posts and braces are something to swim against, and the edge one could climb onto is overhead.</summary>
        [UnityTest]
        public IEnumerator NobodyLeapsAgainstThePlanksFromBelow([Values(0f, 90f, 180f, 270f)] float way)
        {
            float deck = s_Ladder.y;
            int below = 0;
            foreach (Vector2 at in new[] { new Vector2(6f, -266.8f), new Vector2(5f, -267.6f), new Vector2(7.2f, -266f), new Vector2(6f, -262f), new Vector2(6f, -257f) })
            {
                yield return Put(new Vector3(at.x, -1.1f, at.y), way, 0.7f);
                if (Me.State != MoveState.Swim || Me.Position.y > deck - 1.6f) continue;
                below++;
                Push(Compass(way));
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    yield return null;
                    bool under = Physics.Raycast(Me.Position + Vector3.up * 1.2f, Vector3.up, 2f, 1, QueryTriggerInteraction.Ignore);
                    Assert.That(under && Me.State == MoveState.Air, Is.False, $"Whoever swims under the pier from {at} toward {way:F0} degrees leaps against the planks. {Where()}");
                }
                LetGo();
            }
            Assert.That(below, Is.GreaterThan(2), "Hardly any place under the pier can be swum to.");
        }

        /// <summary>The planks overhead and the hulls beside them pushed the lens right into the head of every swimmer, whichever way they looked.
        /// Now both give way to the view, but only to theirs: for whoever stands on it a deck is still a floor.</summary>
        [UnityTest]
        public IEnumerator WhoeverSwimsBelowAPierOrBesideABoatStaysInSight([Values(12f, 48f)] float down)
        {
            var rig = (CameraRig)Cam.Rig;
            Veil veil = All<Veil>().Single();
            int swims = 0, planks = 0;
            foreach (Vector2 at in new[] { new Vector2(6f, -266.8f), new Vector2(6f, -262f), new Vector2(6f, -257f), new Vector2(2.6f, -258.5f), new Vector2(10.3f, -260.5f), new Vector2(124.6f, 34.4f) })
                for (int turn = 0; turn < 360; turn += 60)
                {
                    Assert.IsTrue(WaterSurface.TryGet(new Vector3(at.x, 0f, at.y), out float sea, out _), $"There should be water at {at}.");
                    yield return Put(new Vector3(at.x, sea - 1.1f, at.y), turn, 0.1f);
                    Inside.Set(rig, "m_Pitch", down);
                    yield return Seconds(0.7f);
                    if (Me.State != MoveState.Swim) continue;
                    swims++;
                    float away = Vector3.Distance(Camera.main.transform.position, Me.Head.position);
                    Assert.IsNull(LensCheck.Unseen(), $"Swimming at {at}, looking {turn} degrees round and {down} down: {LensCheck.Unseen()}. {LensCheck.Moment()}");
                    Assert.That(away, Is.GreaterThan(2f), $"Swimming at {at}, looking {turn} degrees round and {down} down, the lens is {away:F1} m from the head. {LensCheck.Moment()}");
                    if (veil.Worn > 0) planks++;
                }
            Assert.That(swims, Is.GreaterThan(25), "Hardly anywhere around the piers one swims.");
            Assert.That(planks, Is.GreaterThan(15), "The planks and hulls in front of the lens do not thin out.");
            Collider deck = All<Collider>().First(c => c.name == "col_deck" && Flat(c.transform.position, new Vector3(6f, 0f, -262f)) < 3f);
            yield return Put(new Vector3(6f, -1.1f, -262f), 0f, 0.3f);
            Assert.IsTrue(Veil.Yields(deck), "The deck should give way to whoever swims below it.");
            yield return Put(new Vector3(6f, s_Ladder.y, -262f), 0f, 0.3f);
            Assert.IsFalse(Veil.Yields(deck) || Veil.Passes(deck), "Whoever stands on the pier looks through its floor.");
        }

        /// <summary>The lens goes through the hull for whoever swims beside a boat, so the hull has to give way to the view. Once the boat had been rowed away it did not any
        /// more: things were looked for only where they had been at the beginning.</summary>
        [UnityTest]
        public IEnumerator AHullGivesWayWhereverTheBoatIs([Values(0f, 34f)] float away)
        {
            Rowboat boat = All<Rowboat>().OrderBy(b => Flat(b.transform.position, new Vector3(9f, 0f, -260.5f))).First();
            yield return Put(boat.transform.position + new Vector3(3f, -1.1f, -away), 0f, 0.5f); // it has to wake up first
            Vector3 to = boat.transform.position + new Vector3(4f, 0f, -away);
            foreach (string place in new[] { "home", "park" }) Inside.Set(boat, place, to);
            boat.transform.position = to;
            var hull = boat.GetComponentsInChildren<MeshRenderer>().Where(r => r.sharedMaterials.Any(m => m != null && m.shader.name == "Stillwind/Prop")).ToArray();
            Assert.That(hull.Length, Is.GreaterThan(0), "The boat is made of something else now.");
            int tried = 0, thin = 0;
            for (int turn = 0; turn < 360; turn += 45)
            {
                Vector3 way = Compass(turn), at = boat.transform.position + way * 2.1f;
                yield return Put(new Vector3(at.x, -1.1f, at.z), turn, 0.7f);
                if (Me.State != MoveState.Swim) continue;
                tried++;
                if (hull.Any(r => r.sharedMaterials.Any(m => m != null && m.IsKeywordEnabled("_UNVEIL")))) thin++;
                Assert.IsNull(LensCheck.Unseen(), $"Swimming {turn} degrees round a boat {away:F0} m from its mooring: {LensCheck.Unseen()}. {LensCheck.Moment()}");
            }
            Assert.That(tried, Is.GreaterThan(5), $"Hardly anybody can swim round the boat at {boat.transform.position:F0}.");
            Assert.That(thin, Is.GreaterThan(tried * 0.7f), $"With the boat between the lens and the swimmer its hull thins out in {thin} of {tried} places only.");
        }

        /// <summary>A piece of the pier is small enough to thin out like a cart. So the planks behind whoever had walked on were gone, in the very first view of the game.</summary>
        [UnityTest]
        public IEnumerator ThePlanksBehindWhoeverWalksOnAPierStay()
        {
            var piers = All<Collider>().Where(c => c.name == "col_deck").Select(c => c.transform.parent).Where(p => p.position.y < 1.5f || Flat(p.position, new Vector3(120f, 0f, 34f)) < 8f).ToList();
            Assert.That(piers.Count, Is.GreaterThanOrEqualTo(9), "Where are the pieces of both piers?");
            var paint = piers.ToDictionary(p => p, p => p.GetComponentsInChildren<MeshRenderer>());
            float Lowest(Transform pier) // from which height on it dissolves
            {
                float low = 9999f;
                foreach (var r in paint[pier]) foreach (var m in r.sharedMaterials) if (m != null && m.IsKeywordEnabled("_UNVEIL")) low = Mathf.Min(low, m.GetFloat("_UnveilFrom"));
                return low;
            }
            int thin = 0;
            var stands = new List<(Vector3 at, float yaw)>();
            for (float z = -266.4f; z < -247f; z += 0.7f) { stands.Add((new Vector3(6f, s_Ladder.y, z), 0f)); stands.Add((new Vector3(6f, s_Ladder.y, z), 180f)); }
            for (float x = 115.6f; x < 124.5f; x += 0.7f) { stands.Add((new Vector3(x, 20.85f, 34f), 90f)); stands.Add((new Vector3(x, 20.85f, 34f), 270f)); }
            foreach (var (at, yaw) in stands)
            {
                yield return Put(at, yaw, 0.1f);
                yield return Frames(2);
                foreach (var pier in piers)
                {
                    float low = Lowest(pier);
                    if (low > 9000f) continue;
                    thin++;
                    Assert.That(low, Is.GreaterThan(pier.position.y + 0.02f), $"Standing at {at}, looking {yaw}, the planks at {pier.position} dissolve. {LensCheck.Moment()}");
                }
            }
            Assert.That(thin, Is.GreaterThan(10), "The posts and ropes before the lens should thin out as before.");
            yield return Put(new Vector3(6f, s_Ladder.y, -260.4f), 0f, 0.2f);
            yield return Put(new Vector3(6f, -1.1f, -260.4f), 0f, 0.4f);
            Assert.That(piers.Min(Lowest), Is.LessThan(-900f), "Whoever fell from the pier is seen through its planks.");
        }

        [UnityTest]
        public IEnumerator WhoeverTurnsTheViewAwayIsNotTurnedBack()
        {
            float Way() { Vector3 f = Camera.main.transform.forward; return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; }
            yield return Put(Land(0f, -208f) + Vector3.up * 0.05f, 0f, 1f);
            Vector3 thing = Me.Position + Me.Forward * 0.9f + Vector3.up * 0.6f;
            float before = Way();
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) { Cam.Rig.Regard(thing, 0.4f, 90f); yield return null; }
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before, Way())), Is.GreaterThan(30f), $"The view does not go round to show anything. {Where()}");
            GameInput.FakeLook = new Vector2(Mathf.DeltaAngle(before, Way()) > 0f ? -1f : 1f, 0f); // back again
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { Cam.Rig.Regard(thing, 0.4f, 90f); yield return null; }
            GameInput.FakeLook = null;
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { Cam.Rig.Regard(thing, 0.4f, 90f); yield return null; }
            float left = Way();
            for (float t = 0f; t < 2f; t += Time.deltaTime) { Cam.Rig.Regard(thing, 0.4f, 90f); yield return null; }
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(left, Way())), Is.LessThan(9f), $"The view goes back to what one has just turned away from. {Where()}");
            yield return Seconds(1f);
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) { Cam.Rig.Regard(thing, 0.4f, 90f); yield return null; }
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(left, Way())), Is.GreaterThan(15f), $"A second later it is shown again to whoever asks for it. {Where()}");
        }

        [UnityTest]
        public IEnumerator WhatStandsOnThePierIsNotOfferedToSwimmersBelow()
        {
            float deck = s_Ladder.y;
            int below = 0;
            for (float x = 4.4f; x <= 7.7f; x += 1.1f)
                for (float z = -266.6f; z >= -268.4f; z -= 0.9f)
                {
                    yield return Put(new Vector3(x, -1.1f, z), 180f, 0.7f);
                    if (Me.State != MoveState.Swim || Me.Position.y > deck - 1.6f) continue;
                    below++;
                    Interactable it = Interactor.Target;
                    Assert.That(it == null || it.Focus.y < deck, $"A swimmer under the pier is offered \"{(it != null ? it.Prompt : "")}\", which is on top of it. {Where()}");
                }
            Assert.That(below, Is.GreaterThan(5), "Hardly any place under the pier can be swum to.");
        }

        /// <summary>The line stuck out stiffly beside rods that lean, and one rod floated in the air.</summary>
        [UnityTest]
        public IEnumerator TheLineOfARestingRodHangsDown()
        {
            Clock.Hour = 22f;
            Clock.Paused = true;
            yield return Seconds(1f);
            var tip = (Vector3)Inside.Get("Curio", "Tip");
            int rods = 0;
            foreach (Transform rod in Interactable.All.Where(i => i.name.StartsWith("fishing rod")).Select(i => i.transform).ToArray())
            {
                rods++;
                yield return Put(Land(rod.position.x - 3f, rod.position.z) + Vector3.up * 0.05f, 90f, 0.5f);
                Transform cork = rod.Find("float"), line = rod.Find("parked line");
                Assert.That(cork != null && line != null, $"The line of the rod at {rod.position:F1} is one piece with the stick.");
                Assert.That(line.gameObject.activeInHierarchy, $"The rod at {rod.position:F1} has no line.");
                Vector3 top = rod.TransformPoint(tip);
                Assert.That(Vector3.Angle(cork.position - top, Vector3.down), Is.LessThan(25f), $"The float of the rod at {rod.position:F1} does not hang below the tip.");
                Assert.That(Vector3.Angle(rod.up, Vector3.up), Is.InRange(10f, 70f), $"The rod at {rod.position:F1} leans on nothing.");
            }
            Assert.That(rods, Is.GreaterThanOrEqualTo(3));
        }

        /// <summary>In strong wind the tunic was blown right through the trousers. Cloth lies on the legs or flies away from them.</summary>
        [UnityTest]
        public IEnumerator TheWindBlowsNoLegsThroughTheClothes([Values(0, 1)] int character)
        {
            var windy = new Progress.State { character = character, hour = 11f };
            for (int i = 0; i < 4; i++) windy.woken.Add(i);
            Progress.Load(windy);
            Clock.Paused = true;
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 2f);
            Assert.That(Wind.Strength, Is.GreaterThan(0.6f), "There is hardly any wind.");
            object rig = Inside.Get(Inside.Get(Me, "m_Show"), "Rig");
            foreach (SkinnedMeshRenderer skin in Me.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (Material m in skin.sharedMaterials)
                    if (m != null && m.HasFloat("_SwayMode")) Assert.That(m.GetFloat("_SwayMode"), Is.Not.EqualTo(1f), $"{m.name} on {skin.name} blows like a flag, with somebody inside.");
            const int Hips = 1;
            float worst = 0f;
            string where = "";
            for (int k = 0; k < 8; k++)
            {
                yield return Put(Me.Position, k * 45f, 0.6f);
                for (float t = 0f; t < 1f; t += Time.deltaTime)
                {
                    yield return null;
                    var turned = (Quaternion[])Inside.Get(rig, "m_T");
                    foreach (object tail in (System.Array)Inside.Get(rig, "m_Tail"))
                    {
                        int bone = (int)Inside.Get(tail, "Bone");
                        if (bone != 25 && bone != 26) continue; // the hem in front and behind
                        var rest = (Vector3)Inside.Get(tail, "Rest");
                        float into = (Vector3.Lerp(turned[Hips] * rest, rest, (float)Inside.Get(tail, "Level")) - turned[bone] * rest).z * (bone == 25 ? 1f : -1f);
                        if (into > worst) { worst = into; where = $"{(bone == 25 ? "in front" : "behind")}, looking toward {k * 45} degrees"; }
                    }
                }
            }
            Debug.Log($"VisitorTests: explorer {character}, the hem goes {Mathf.Asin(Mathf.Clamp01(worst)) * Mathf.Rad2Deg:F1} degrees inward at most");
            Assert.That(worst, Is.LessThan(0.05f), $"The wind presses the tunic into the legs {where}, by {Mathf.Asin(Mathf.Clamp01(worst)) * Mathf.Rad2Deg:F0} degrees.");
        }

        [UnityTest]
        public IEnumerator TamsFloatHangsOnHisLine()
        {
            Clock.Hour = 10f;
            yield return Put(new Vector3(6f, 1.4f, -262f), 180f, 0.5f);
            LineRenderer line = null;
            yield return Until(() => (line = GameObject.Find("Tam's line")?.GetComponent<LineRenderer>()) != null && line.enabled, 40f, "Tam should fish in the morning, with his line in the water");
            Transform rod = Interactable.All.First(i => i.name.StartsWith("fishing rod") && Flat(i.transform.position, s_Ladder) < 4f).transform;
            Transform cork = rod.Find("float"), parked = rod.Find("parked line");
            Assert.IsNotNull(cork, "The float cannot be taken off the rod.");
            Assert.IsNotNull(parked, "The line that hangs from the resting rod cannot be taken off.");
            Assert.That(parked.gameObject.activeSelf, Is.False, "A second line with a hook hangs in the air while Tam fishes.");
            Vector3 top = line.GetPosition(0), end = line.GetPosition(line.positionCount - 1);
            Assert.That(top.y, Is.GreaterThan(rod.position.y + 1.7f), "The line does not start at the tip of the rod.");
            Assert.That((end - cork.position).magnitude, Is.LessThan(0.3f), "The float is not tied to the line.");
            Assert.That(Mathf.Abs(cork.position.y), Is.LessThan(0.6f), $"The float is not in the water: {cork.position:F2}");
        }

        [UnityTest]
        public IEnumerator TheLakeIsKnownRightUpToItsGate()
        {
            Vector3 dam = Island.Place("sluice"), down = Compass(194f), right = Compass(284f);
            for (float along = -3f; along <= 0.3f; along += 0.3f)
                for (float aside = -1.4f; aside <= 1.4f; aside += 0.7f)
                {
                    Vector3 p = dam + down * along + right * aside;
                    float level = Island.WaterLevel(p.x, p.z, out WaterKind kind);
                    Assert.That(kind, Is.EqualTo(WaterKind.Lake), $"There is water in the picture at {p:F1}, {along:F1} m from the lake gate, but the game takes it for {kind}: one would walk there under water.");
                    Assert.That(level, Is.EqualTo(Island.WaterLevel(dam.x - down.x * 6f, dam.z - down.z * 6f, out _)).Within(0.3f), $"The water at {p:F1} should be as high as the lake.");
                }
            Vector3 below = dam + down * 2.5f;
            Island.WaterLevel(below.x, below.z, out WaterKind under);
            Assert.That(under, Is.Not.EqualTo(WaterKind.Lake), "Below the closed gate the lake goes on.");
            yield break;
        }

        [UnityTest]
        public IEnumerator NobodyFitsOnTheCounterOfAMarketStall()
        {
            Physics.SyncTransforms();
            int stalls = 0, looked = 0;
            foreach (Transform t in All<Transform>().Where(t => t.name == "Stall"))
            {
                stalls++;
                for (float x = -1.6f; x <= 1.6f; x += 0.2f)
                    for (float z = -1.1f; z <= 1.1f; z += 0.2f)
                        for (float y = 0.6f; y <= 1.8f; y += 0.1f)
                        {
                            Vector3 p = t.TransformPoint(new Vector3(x, y, z));
                            // under the cloth
                            if (!Physics.Raycast(p + Vector3.up * 0.1f, Vector3.up, out RaycastHit roof, 3f, 1, QueryTriggerInteraction.Ignore) || !roof.transform.IsChildOf(t)) continue;
                            if (!Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, out RaycastHit board, 0.5f, 1, QueryTriggerInteraction.Ignore) || !board.transform.IsChildOf(t)) continue;
                            looked++;
                            Assert.IsFalse(Inside.Fits(p), $"Somebody can stand at {p:F1}, among the goods of '{t.name}' and under its roof, and will not get out by themselves.");
                        }
            }
            Assert.That(stalls, Is.GreaterThan(1), "The market stalls are gone.");
            yield break;
        }

        [UnityTest]
        public IEnumerator AHandThatIsTooEarlyIsNoMistakeAtTheStones()
        {
            SingingStones site = All<SingingStones>().Single();
            string Stage() => Inside.Get(site, "stage").ToString();
            Vector3 centre = site.transform.position;
            yield return Put(Land(centre.x, centre.z - 6.5f), 0f, 0.5f);
            yield return Until(() => Stage() == "Listen" && Game.Playing, 30f, "the stones to sing for the first time");

            SingingStone first = site.NextStone, wrong = All<SingingStone>().Where(s => s != first).OrderBy(s => s.name).First();
            Vector3 out_ = wrong.transform.position - centre;
            Vector3 at = wrong.transform.position - new Vector3(out_.x, 0f, out_.z).normalized * 1.2f;
            yield return Put(Land(at.x, at.z), Quaternion.LookRotation(new Vector3(out_.x, 0f, out_.z)).eulerAngles.y, 0.4f);
            wrong.Interact(Me);
            yield return Until(() => Stage() == "Song", 8f, "the stones to sing again after a wrong one");
            int misses = (int)Inside.Get(site, "misses");
            Assert.That(misses, Is.EqualTo(1), "A wrong stone should count once.");

            // they stand behind the back of whoever touches one of them, so the view has to come round
            yield return Seconds(2.9f);
            Assert.That(Stage(), Is.EqualTo("Song"), "The song is over too soon for this test.");
            foreach (SingingStone s in All<SingingStone>())
            {
                Vector3 v = Camera.main.WorldToViewportPoint(s.transform.position + Vector3.up);
                Assert.That(v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f, $"'{s.name}' sings out of sight, at {v:F2} of the picture. The camera looks along {Cam.Rig.Yaw:F0} degrees from {Camera.main.transform.position:F1}, {Camera.main.fieldOfView:F0} degrees high, {Camera.main.aspect:F2} times as wide. {Where()}");
            }

            wrong.Interact(Me);
            yield return Seconds(1f);
            Assert.That(Stage(), Is.EqualTo("Song"), "A hand on a stone during the song ends it, so nobody can hear it to the end.");
            Assert.That((int)Inside.Get(site, "misses"), Is.EqualTo(misses), "A hand that is too early counts as a mistake.");
            yield return Until(() => Stage() == "Listen", 25f, "the second song to end");
        }

        [UnityTest]
        public IEnumerator PipKeepsTheWordAndPlaysRightAfterTheHello()
        {
            Villager pip = All<Villager>().First(v => v.name.Contains("kid"));
            yield return Seconds(1f);
            bool near = false;
            for (int k = 0; k < 12 && !near; k++)
            {
                Vector3 from = pip.transform.position + Compass(k * 30f) * 1.5f;
                from = Land(from.x, from.z);
                if (!Inside.Fits(from + Vector3.up * 0.05f)) continue;
                near = true;
                yield return Put(from, k * 30f + 180f, 0.4f);
            }
            Assert.That(near, "There is no room beside Pip.");
            Assert.That(pip.Prompt, Does.Not.Contain("catch"), "Pip wants to play before anybody has said hello.");
            pip.Interact(Me);
            yield return Seconds(0.7f);
            Assert.That(pip.Prompt, Does.Contain("catch"), "Pip says that nobody can catch them, and then there is no way to try.");
            pip.Interact(Me);
            yield return Seconds(0.5f);
            Assert.That((bool)Inside.Get(Inside.Get(pip, "activity"), "Busy"), "Pip does not run away when the game begins.");
        }

        [UnityTest]
        public IEnumerator ALandmarksTitleWaitsUntilSomebodyHasFinishedTalking()
        {
            object cards = Inside.Get(Hud.Screen, "toasts");
            bool Big() => Inside.Get(cards, "now") is object news && (bool)Inside.Get(news, "Big");
            yield return Put(Land(6f, -212f), 0f, 0.3f);
            Hud.Screen.Say(Me.Root, "Somebody", "This is a sentence that takes a moment to read.");
            Progress.Discover("windmill");
            yield return Real(1f); // the interface has its own clock
            yield return Seconds(1f);
            Assert.IsFalse(Big(), "The wide letters of a landmark lie over the words of somebody who talks.");
            Hud.Screen.Say(Me.Root, null, null);
            yield return Until(Big, 12f, "the title of the landmark after the talk");
        }

        /// <summary>From behind one only saw a backpack. And nobody ever stepped back on grass.</summary>
        [UnityTest]
        public IEnumerator WhoeverStrokesTheDogIsSeenBesideIt()
        {
            PetSpot dog = All<PetSpot>().First(p => p.name == "dog");
            bool petted = false;
            for (int k = 0; k < 12 && !petted; k++)
            {
                Vector3 from = dog.transform.position + Compass(k * 100f) * 1.1f;
                yield return Put(Land(from.x, from.z) + Vector3.up * 0.03f, k * 100f + 180f, 0.25f);
                if (!dog.Available || Flat(Me.Position, dog.Focus) > dog.Range) continue;
                dog.Interact(Me);
                petted = true;
            }
            Assert.That(petted, "The dog does not let anybody come near.");
            yield return Seconds(2.6f);
            Vector3 to = dog.transform.position - Me.Position, view = Camera.main.transform.forward;
            to.y = view.y = 0f;
            Assert.That(Vector3.Angle(to, view), Is.InRange(50f, 130f), $"The explorer hides the dog, or the dog the explorer. {Where()}");
            Assert.That(Flat(Me.Position, dog.Focus), Is.GreaterThan(0.33f), $"The knees are in the dog. {Where()}");
        }

        [UnityTest]
        public IEnumerator NobodyStandsInsideSomebodyElse()
        {
            int seen = 0;
            foreach (Villager v in All<Villager>().Where(x => x.isActiveAndEnabled && !x.Sits && !x.name.Contains("kid"))) // Pip does not stand still for that
            {
                yield return Put(v.transform.position + Compass(40f) * 0.12f + Vector3.up * 0.05f, 220f, 1.5f);
                if (v.Sits || Mathf.Abs(Me.Position.y - v.transform.position.y) > 1f) continue;
                seen++;
                float far = Flat(Me.Position, v.transform.position);
                Assert.That(far, Is.GreaterThan(0.45f), $"Whoever stops inside {v.name} stays there, {far:F2} m from the middle of their body. {Where()}");
            }
            Assert.That(seen, Is.GreaterThan(1), "Hardly anybody can be visited any more.");
        }

        /// <summary>The great bell swings, so it was left out of the physics, and a guest stood in the middle of it.</summary>
        [UnityTest]
        public IEnumerator NobodyWalksIntoTheGreatBell()
        {
            Transform bell = LandmarkSite.Of(Landmark.SummitBell).transform.Find("bell");
            Assert.IsNotNull(bell, "The bell house has no part called bell any more.");
            Vector3 axis = bell.position;
            int sides = 0;
            float best = 99f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 way = Compass(k * 45f + 20f), feet = new Vector3(axis.x, 121.66f, axis.z) - way * 1.9f;
                if (!Inside.Fits(feet)) continue;
                yield return Put(feet, k * 45f + 20f, 0.3f);
                if (Mathf.Abs(Me.Position.y - feet.y) > 0.4f) continue;
                sides++;
                float nearest = 99f;
                for (float t = 0f; t < 1.3f; t += Time.deltaTime)
                {
                    Push(way);
                    yield return null;
                    nearest = Mathf.Min(nearest, Flat(Me.Position, axis));
                }
                LetGo();
                best = Mathf.Min(best, nearest);
                Assert.That(nearest, Is.GreaterThan(0.9f), $"Going {k * 45 + 20} degrees somebody comes within {nearest:F2} m of the axis of the bell, which is 0.86 m wide to each side. {Where()}");
            }
            Assert.That(sides, Is.GreaterThan(4), "There is hardly any room round the bell, so this proves nothing.");
            Assert.That(best, Is.LessThan(1.5f), $"Nobody got nearer to the bell than {best:F2} m, so this proves nothing.");
        }

        /// <summary>A guest tapped a crystal, heard one note, and that was all.</summary>
        [UnityTest]
        public IEnumerator ATappedCrystalLightsUpAndTheOthersAnswer()
        {
            var block = new MaterialPropertyBlock();
            float Light(Curio c)
            {
                float most = 0f;
                foreach (var r in c.GetComponentsInChildren<MeshRenderer>())
                    for (int i = 0; i < r.sharedMaterials.Length; i++)
                    {
                        if (r.sharedMaterials[i] == null || !r.sharedMaterials[i].name.StartsWith("crystal")) continue;
                        r.GetPropertyBlock(block, i);
                        Vector4 g = block.isEmpty ? r.sharedMaterials[i].GetVector("_Glow") : block.GetVector("_Glow");
                        most = Mathf.Max(most, g.y * g.w);
                    }
                return most;
            }
            Vector3 tree = Island.Place("giant_tree");
            Curio[] family = Interactable.All.OfType<Curio>().Where(c => c.name.StartsWith("crystal") && Flat(c.transform.position, tree) < 22f).OrderBy(c => c.transform.position.z).ToArray();
            Assert.That(family.Length, Is.GreaterThan(3), "Four crystals stood round the giant tree.");
            Curio first = family[family.Length - 1];
            Vector3 aside = (first.transform.position - tree).normalized * 1.1f;
            yield return Put(Land(first.transform.position.x + aside.x, first.transform.position.z + aside.z) + Vector3.up * 0.05f, Quaternion.LookRotation(new Vector3(-aside.x, 0f, -aside.z)).eulerAngles.y, 1f);
            float[] before = family.Select(Light).ToArray(), most = new float[family.Length], when = new float[family.Length];
            first.Interact(Me);
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                yield return null;
                for (int i = 0; i < family.Length; i++) { float l = Light(family[i]); if (l > most[i] + 0.01f) { most[i] = l; when[i] = t; } }
            }
            for (int i = 0; i < family.Length; i++) Assert.That(most[i], Is.GreaterThan(before[i] * 4f), $"{family[i].name} at {family[i].transform.position:F0} gives no light, neither tapped nor as an answer.");
            Assert.That(when.Take(family.Length - 1).Min(), Is.GreaterThan(when[family.Length - 1] + 0.3f), "The others answer before the first one has sounded.");
            Assert.That(when.Distinct().Count(), Is.EqualTo(when.Length), "They answer all at once and not one after the other.");
            yield return Seconds(3.5f);
            for (int i = 0; i < family.Length; i++) Assert.That(Light(family[i]), Is.EqualTo(before[i]).Within(0.01f), $"{family[i].name} goes on shining.");
        }

        /// <summary>Every villager has ten syllables of a seventh of a second, made to be chained to words. They said one of them each second, like a hiccup.</summary>
        [UnityTest]
        public IEnumerator AVillagerSpeaksInWords([Values("elder", "kid", "fisher")] string model)
        {
            Clock.Paused = true;
            Villager who = All<Villager>().Single(v => v.name.Contains(model));
            Vector3 at = who.transform.position + who.transform.forward * 2f;
            yield return Put(new Vector3(at.x, Mathf.Max(who.transform.position.y, Island.Height(at)) + 0.05f, at.z), who.transform.eulerAngles.y + 180f, 1f);
            object speech = Inside.Get(who, "Speech");
            Assert.IsTrue((bool)Inside.Get(speech, "voiced"), $"The {model} has no voice at all.");
            speech.GetType().GetMethod("Say").Invoke(speech, new object[] { "A sentence that takes about three seconds to say aloud.", null, Mention.You, false });
            int syllables = 0;
            float longest = 0f, since = 0f, before = 0f;
            for (float t = 0f; t < 2f; t += Time.deltaTime, since += Time.deltaTime)
            {
                yield return null;
                float next = (float)Inside.Get(speech, "mumble");
                if (next > before) { syllables++; if (syllables > 1) longest = Mathf.Max(longest, since); since = 0f; }
                before = next;
            }
            Assert.That(syllables, Is.InRange(7, 16), $"In two seconds the {model} says {syllables} syllables.");
            Assert.That(longest, Is.LessThan(0.5f), $"The {model} stops for {longest:0.0} s in the middle of a sentence.");
        }

        /// <summary>Whoever stands at work turns round to a guest and has the work behind them then. Juno went on playing there, Tam held the net and Sol the telescope.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NobodyWorksBehindTheirBack([Values("musician", "fisher", "keeper")] string model)
        {
            Clock.Paused = true;
            Clock.Hour = model == "musician" ? 8.5f : model == "fisher" ? 13f : 11.5f;
            yield return Seconds(1f);
            Villager who = All<Villager>().Single(v => v.name.Contains(model));
            Vector3 at = who.transform.position, front = who.transform.forward, behind = at - front * 1.7f;
            yield return Put(new Vector3(behind.x, Mathf.Max(at.y, Island.Height(behind)) + 0.05f, behind.z), who.transform.eulerAngles.y, 1f);
            HumanRig rig = (HumanRig)Inside.Get(who, "Rig");
            object speech = Inside.Get(who, "Speech");
            float Reach()
            {
                float back = 0f;
                for (int hand = 0; hand < 2; hand++) back = Mathf.Min(back, Vector3.Dot(rig.Palm(hand) - rig.ChestPosition, who.transform.forward));
                return back;
            }
            speech.GetType().GetMethod("Say").Invoke(speech, new object[] { "Sit with me for a while. I know a story that you will like, and it is a long one.", null, Mention.You, false });
            yield return Seconds(1.8f);
            Assert.That(Vector3.Dot(who.transform.forward, front), Is.LessThan(0f), $"The {model} does not turn to the guest, so this proves nothing. {Where()}");
            float most = 0f, seen = 0f;
            for (; (bool)Inside.Get(speech, "Showing") && seen < 30f; seen += Time.deltaTime) { most = Mathf.Min(most, Reach()); yield return null; }
            Assert.That(seen, Is.GreaterThan(5f), "The words were gone too early.");
            Assert.That(most, Is.GreaterThan(-0.3f), $"While they talk a hand of the {model} is {-most:F2} m behind their back.");
        }

        /// <summary>What somebody says stays twice as long as most people need. For all of that time bread in the hand could not be given.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BreadCanBeGivenAsSoonAsTheSentenceIsSaid()
        {
            Clock.Paused = true;
            Clock.Hour = 7.5f;
            yield return Seconds(1f);
            Villager who = All<Villager>().Single(v => v.name.Contains("elder"));
            object speech = Inside.Get(who, "Speech");
            string share = (string)Inside.Get(Inside.Get(who, "Book"), "Share");
            Vector3 at = who.transform.position + who.transform.forward * 1.3f;
            yield return Put(new Vector3(at.x, Island.Height(at) + 0.05f, at.z), who.transform.eulerAngles.y + 180f, 0.5f);
            Inside.Set(speech, "<Met>k__BackingField", true);
            Food bread = Food.Make(Food.Kind.Bread, Me.Position + Me.Forward * 0.3f + Vector3.up * 0.3f);
            bread.Take(Me);
            yield return Until(() => HandItem.Current == bread, 3f, "the bread to be in the hand");
            Assert.That(who.Prompt, Is.EqualTo(share), "Bread cannot be given at all, so this proves nothing.");
            speech.GetType().GetMethod("Say").Invoke(speech, new object[] { "Sit with me for a while. I know a story that you will like.", null, Mention.You, false });
            yield return Frames(3);
            Assert.That(who.Prompt, Is.Not.EqualTo(share), "Somebody is interrupted in the middle of a sentence.");
            yield return Until(() => !(bool)Inside.Get(speech, "Telling"), 20f, "the sentence to be said");
            yield return Frames(2);
            Assert.That(who.Prompt, Is.Not.EqualTo(share), "Whoever presses the key to go on, just when they have read it, gives the bread away.");
            yield return Until(() => who.Prompt == share, 3f, "the bread to be wanted");
            Assert.IsTrue((bool)Inside.Get(speech, "Showing"), "The words are gone already.");
            who.Interact(Me);
            yield return Until(() => HandItem.Current != bread, 4f, "the bread to be taken");
        }

        /// <summary>They sat nine centimetres over the wood, because benches are dug in, and Tam sat where no bench was.</summary>
        [UnityTest]
        public IEnumerator WhoeverSitsDownSitsOnWood()
        {
            Clock.Paused = true;
            var bad = new List<string>();
            foreach (var (model, hour) in new[] { ("elder", 7f), ("elder", 16.5f), ("fisher", 8f), ("fisher", 18.6f), ("painter", 9f), ("painter", 13f), ("musician", 11.6f), ("musician", 18.6f) })
            {
                Clock.Hour = hour;
                yield return Seconds(1.2f);
                Vector3 at = All<Villager>().Single(v => v.name.Contains(model)).transform.position;
                float beside = float.MaxValue, over = 0f;
                foreach (Seat seat in All<Seat>())
                    foreach (Vector4 place in seat.places ?? new Vector4[0])
                    {
                        Vector3 wood = seat.transform.TransformPoint(place);
                        if (Flat(wood, at) >= beside) continue;
                        beside = Flat(wood, at);
                        over = at.y - wood.y;
                    }
                if (beside > 0.15f || Mathf.Abs(over) > 0.03f) bad.Add($"{model} at {hour:F1} h: {beside:F2} m beside the next seat, {over:F2} m over it");
            }
            Assert.That(bad, Is.Empty, "Somebody sits on air:\n" + string.Join("\n", bad));
        }

        /// <summary>Whoever took Wren's end of the bench first made Wren walk to and fro before their knees, or had Wren on their lap. Now Wren takes the other end.</summary>
        [UnityTest]
        public IEnumerator WhoeverFindsTheirPlaceTakenSitsDownBesideTheGuest([Values("elder", "painter")] string model, [Values(false, true)] bool middle)
        {
            bool wren = model == "elder";
            Vector3 place = wren ? Land(4.28f, -218.36f) : Land(0.19f, 85.49f);
            Clock.Paused = true;
            Clock.Hour = wren ? 14f : 10f;
            yield return Seconds(1f);
            Seat bench = All<Seat>().OrderBy(s => Flat(s.transform.position, place)).First();
            if (middle) place = Land(bench.transform.position.x, bench.transform.position.z);
            yield return Put(place + bench.transform.forward * 0.75f + Vector3.up * 0.1f, bench.transform.eulerAngles.y, 0.5f);
            bench.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 3f, "the explorer to sit down");
            yield return Seconds(1.5f);
            Clock.Hour = wren ? 16.3f : 12.9f;
            yield return Seconds(0.1f);
            Villager who = All<Villager>().Single(v => v.name.Contains(model));
            object walk = Inside.Get(who, "Walk");
            Vector3 last = who.transform.position;
            float way = 0f, t = 0f;
            for (; t < 50f && !(bool)Inside.Get(walk, "Seated"); t += Time.deltaTime) // at few pictures a second it takes half a minute until the map of the ground is drawn
            {
                yield return null;
                way += Flat(last, who.transform.position);
                last = who.transform.position;
            }
            Assert.IsTrue((bool)Inside.Get(walk, "Seated"), $"{model} still stands after {t:F0} s and {way:F1} m of walking, at {last}. {Where()}");
            yield return Seconds(1f);
            Debug.Log($"VisitorTests: {model} sat down after {t:F1} s and {way:F1} m, {Flat(who.transform.position, Me.Position):F2} m from the explorer");
            Assert.That(Flat(who.transform.position, Me.Position), Is.GreaterThan(middle ? 0.52f : 0.7f), $"{model} sits on somebody's lap. {Where()}");
            Assert.That(way, Is.LessThan(6f), $"{model} walks to and fro before the bench.");
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Somebody was pushed off the bench. {Where()}");
        }

        /// <summary>When it left the hand it was gone in one picture: it began its flight in the middle of the island. And the camera chased it away before anybody had a photograph.</summary>
        [UnityTest]
        public IEnumerator AButterflyFliesOffFromTheHand([Values(false, true)] bool photograph)
        {
            float before = Butterflies.InTheHair;
            Butterflies.InTheHair = 0f;
            GameObject eye = null;
            try
            {
                Clock.Hour = 11f;
                WeatherDirector.Current.Clear(300f, 0.5f);
                yield return Put(Land(0f, -14f) + Vector3.up * 0.1f, 187f, 0.5f);
                yield return Until(() => Progress.Found("butterfly"), 100f, "a butterfly to sit down on somebody who stands still between flowers");
                object crowd = Inside.Get(WildlifeSystem.Current, "_butterflies");
                int guest = (int)Inside.Get(crowd, "_guest");
                Assert.That(guest, Is.GreaterThanOrEqualTo(0), "Its page is written, and it is gone.");
                if (photograph)
                {
                    Time.captureDeltaTime = 0f;
                    Inside.Do(All<UiRoot>().Single(), "ToPhoto");
                    yield return Real(2f);
                    Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera did not open.");
                    Assert.That((int)Inside.Get(crowd, "_guest"), Is.EqualTo(guest), $"The camera chases the butterfly away. {Where()}");
                    Game.Enter(GameMode.Play);
                    yield return Real(0.5f);
                    Time.captureDeltaTime = Step;
                    Assert.That((int)Inside.Get(crowd, "_guest"), Is.EqualTo(guest), $"It is gone when the camera is put away. {Where()}");
                }
                Vector3 sat = default, now = default;
                float gone = -1f, far = 0f;
                eye = new GameObject("Watch");
                eye.AddComponent<AfterAll>().Look = () =>
                {
                    now = ((Unity.Collections.NativeArray<Flier>)Inside.Get(crowd, "_fliers"))[guest].At;
                    if ((int)Inside.Get(crowd, "_guest") == guest) { sat = now; return; }
                    gone = Mathf.Max(gone, 0f) + Time.deltaTime;
                    if (gone < 0.35f) far = Mathf.Max(far, Vector3.Distance(sat, now));
                };
                yield return Seconds(0.3f);
                Push(Vector3.forward);
                yield return Until(() => gone > 0.4f, 6f, "the butterfly to leave a hand that walks away");
                LetGo();
                Debug.Log($"VisitorTests: the butterfly was at most {far:F2} m from the hand in the first third of a second");
                Assert.That(far, Is.LessThan(1.6f), $"The butterfly does not fly off, it is suddenly elsewhere. {Where()}");
            }
            finally { Butterflies.InTheHair = before; if (eye != null) Object.Destroy(eye); }
        }

        /// <summary>Looks when everything has moved and no job writes any more.</summary>
        [DefaultExecutionOrder(20000)]
        sealed class AfterAll : MonoBehaviour
        {
            public System.Action Look;
            void LateUpdate() => Look?.Invoke();
        }

        /// <summary>Pip offered a game of tag at seven in the evening and went home in the middle of it.</summary>
        [UnityTest]
        public IEnumerator NobodyOffersAGameOnTheWayHome()
        {
            Clock.Paused = true;
            Clock.Hour = 17f;
            yield return Seconds(1f);
            object game = Inside.Get(All<Villager>().Single(v => v.name.Contains("kid")), "activity");
            Assert.That(Inside.Get(game, "Offer"), Is.Not.Null, "Pip offers no game in the afternoon. Then this test proves nothing.");
            Clock.Hour = 19.1f;
            Assert.That(Inside.Get(game, "Offer"), Is.Null, "Pip begins a game and has to go home.");
        }
    }
}
