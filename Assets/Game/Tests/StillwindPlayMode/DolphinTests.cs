using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>The dolphins of the open sea come, offer a fin, carry somebody and never put them down on land.</summary>
    public sealed class DolphinTests : PlayTest
    {
        static readonly Vector3 s_Sea = new Vector3(165f, -1.1f, -290f);

        static DolphinPod Pod => WildlifeSystem.Current.Dolphins;

        static IEnumerator Press()
        {
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
        }

        static float Nearest() => Enumerable.Range(0, Pod.Count).Select(Pod.Member).Where(d => !d.Away).Select(d => Flat(d.Position, Me.Position)).DefaultIfEmpty(999f).Min();

        /// <summary>Out at sea until one shows its fin, and the hand is on it.</summary>
        static IEnumerator Hold(Vector3 at, float yaw)
        {
            yield return Put(at, yaw, 1f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"Nobody swims out here. {Where()}");
            yield return Until(() => Interactor.Target is DolphinRide, 45f, "a dolphin to show its fin");
            yield return Press();
            yield return Until(() => Pod.Ride.Ridden && Me.State == MoveState.Attached, 2f, "the hand on the fin");
            yield return Seconds(1f);
        }

        [UnityTest]
        public IEnumerator TheyComeToSomebodyWhoSwimsOutToSea()
        {
            Assert.That(Pod.Count, Is.EqualTo(3), "The dolphins are missing.");
            yield return Seconds(3f);
            Assert.That(Pod.Now, Is.EqualTo(DolphinPod.Mood.Gone), "Dolphins on the way to somebody on land.");
            yield return Put(s_Sea, 200f, 6.5f);
            Assert.That(Nearest(), Is.GreaterThan(25f), "They are here at once, without any surprise.");
            float near = 999f;
            yield return Until(() => (near = Mathf.Min(near, Nearest())) < 6f, 18f, "the dolphins to come");
            yield return Until(() => Progress.Found("dolphins"), 10f, "the page in the journal");
            yield return Until(() => Interactor.Target is DolphinRide, 25f, "a dolphin to show its fin");
            Assert.That(Interactor.Target.Prompt, Is.EqualTo("Hold on to the fin"));
            // Back on land they lose interest.
            yield return Put(Land(Island.Place("plaza").x, Island.Place("plaza").z), 0f, 0.5f);
            yield return Until(() => Pod.Now == DolphinPod.Mood.Gone, 60f, "the dolphins to go home");
            Assert.That(Enumerable.Range(0, Pod.Count).All(i => Pod.Member(i).Away), "Somebody was left behind.");
        }

        [UnityTest]
        public IEnumerator WhoeverSwimsOnIsOfferedTheFinToo()
        {
            yield return Put(s_Sea, 200f, 1f);
            bool offered = false;
            for (float t = 0f; t < 75f && !offered; t += Time.deltaTime)
            {
                Push(Compass(200f + t * 4f)); // a wide circle, without a rest
                yield return null;
                offered = Interactor.Target is DolphinRide;
            }
            Assert.That(offered, $"Only somebody who stops swimming is offered a fin. The dolphins are {Pod.Now}. {Where()}");
        }

        [UnityTest]
        public IEnumerator TheFinCanBeTakenWhenOnlyTheHeadIsTurned()
        {
            yield return Put(s_Sea, 200f, 1f);
            float from = Cam.Rig.Yaw, body = Me.Root.eulerAngles.y;
            for (float t = 0f; t < 8f && Mathf.Abs(Mathf.DeltaAngle(from, Cam.Rig.Yaw)) < 125f; t += Time.deltaTime) { GameInput.FakeLook = new Vector2(0.8f, 0f); yield return null; }
            GameInput.FakeLook = Vector2.zero;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(from, Cam.Rig.Yaw)), Is.GreaterThan(120f), "The view does not turn.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(body, Me.Root.eulerAngles.y)), Is.LessThan(20f), "The body turns with the view, so this test says nothing.");
            yield return Until(() => Interactor.Target is DolphinRide, 45f, "a fin beside somebody who looks over the shoulder");
        }

        [UnityTest]
        public IEnumerator ARideWithALeapEndsInSwimming()
        {
            yield return Hold(s_Sea, 200f);
            Vector3 from = Me.Position;
            yield return Go(Compass(200f), 3f);
            Assert.That(Flat(from, Me.Position), Is.GreaterThan(12f), "The dolphin hardly moves.");
            GameInput.FakeMove = new Vector2(0f, 1f);
            GameInput.FakeJump = true;
            yield return Seconds(0.1f);
            GameInput.FakeJump = false;
            float top = -9f, wide = 0f;
            Vector3 last = Pod.Friend.World(new Vector3(0f, 0.3f, 0f));
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                yield return null;
                Vector3 fin = Pod.Friend.World(new Vector3(0f, 0.3f, 0f));
                top = Mathf.Max(top, fin.y);
                wide = Mathf.Max(wide, Mathf.Abs(Vector3.Distance(Me.Position, last) - 1.35f)); // the rider is put in place at the end of a picture, so this is where they were in the last one
                Assert.That(Vector3.Distance(fin, last), Is.LessThan(22f * Time.deltaTime), "The dolphin jumps from one place to another.");
                last = fin;
            }
            Assert.That(top, Is.GreaterThan(1.5f), "That was no leap.");
            Assert.That(wide, Is.LessThan(0.5f), "The rider does not stay with the fin.");
            Assert.That(Pod.Ride.Ridden, "The leap has thrown the rider off.");
            LetGo();
            yield return Press();
            yield return Until(() => Me.State == MoveState.Swim, 2f, "swimming after letting go");
            yield return Safe(3f, "letting go of the fin");
        }

        /// <summary>Whoever rides a dolphin wants to see it. From straight behind there was only a backpack.</summary>
        [UnityTest]
        public IEnumerator TheRiderDoesNotHideTheDolphin()
        {
            yield return Hold(s_Sea, 200f);
            float seen = 0f, all = 0f, sum = 0f;
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                Push(Compass(200f));
                yield return null;
                if (t < 2.5f) continue;
                Vector3 eye = Cam.Rig.Camera.transform.position, head = Pod.Friend.World(new Vector3(0f, 0.15f, 0.85f));
                Vector3 view = Vector3.ProjectOnPlane(head - eye, Vector3.up).normalized, back = Vector3.ProjectOnPlane(Me.Position - eye, Vector3.up);
                float beside = Vector3.Cross(view, back).magnitude; // how far from the middle of the back the look at its head goes by
                all += Time.deltaTime;
                sum += beside * Time.deltaTime;
                if (beside > 0.36f) seen += Time.deltaTime; // 0.47 as it is, 0.25 without the step to the side
            }
            LetGo();
            Debug.Log($"The look at the dolphin's head goes by {sum / all:F2} m beside the rider's back.");
            Assert.That(seen / all, Is.GreaterThan(0.8f), $"The explorer hides the dolphin: on average the look at its head goes by only {sum / all:F2} m beside the middle of the back. {Where()}");
        }

        /// <summary>The view swung behind the back of the rider, who hangs a little turned toward the dolphin, and the dolphin swims where the view looks:
        /// whoever only held "forward" went round in a circle, once in fifty seconds, and wondered why.</summary>
        [UnityTest]
        public IEnumerator WhoeverHoldsForwardRidesStraightOn()
        {
            yield return Hold(s_Sea, 270f);
            float from = 0f, turned = 0f, most = 0f;
            for (float t = 0f; t < 10f; t += Time.deltaTime)
            {
                GameInput.FakeMove = Vector2.up;
                yield return null;
                Assert.That(Pod.Ride.Ridden, $"The ride was over after {t:F1} s. {Where()}");
                float now = Pod.Friend.Yaw * Mathf.Rad2Deg;
                if (t > 2.5f) { turned += Mathf.DeltaAngle(from, now); most = Mathf.Max(most, Mathf.Abs(turned)); }
                from = now;
            }
            LetGo();
            Debug.Log($"DolphinTests: holding forward turns the dolphin by {turned:F1} degrees in 7.5 s, at most {most:F1}.");
            Assert.That(most, Is.LessThan(15f), $"Somebody who only holds forward is carried round in a circle: {turned:F0} degrees in 7.5 s. {Where()}");
        }

        [UnityTest]
        public IEnumerator TheRideNeverEndsOnLandOrUnderTheGround()
        {
            yield return Hold(s_Sea, 20f);
            // Straight at the beach, at the rock of the lighthouse, along the coast to the pier and at the small island, full speed, leaping again and again.
            string[] goals = { "beach", "lighthouse", "arrival", "islet" };
            float[] until = { 13f, 28f, 58f, 78f };
            float low = 99f, high = -99f, lasted = 0f;
            for (float t = 0f; t < 78f; t += Time.deltaTime)
            {
                Vector3 goal = Island.Place(goals[System.Array.FindIndex(until, u => t < u)]);
                Push(goal - Me.Position, t % 8f > 4f);
                GameInput.FakeJump = t % 5f < 0.1f;
                yield return null;
                if (!Pod.Ride.Ridden) { Debug.Log($"The ride ended after {t:F0} s. {Where()}"); break; }
                lasted = t;
                Vector3 p = Pod.Friend.Position;
                low = Mathf.Min(low, p.y - Island.Height(p));
                high = Mathf.Max(high, Island.Height(p));
                Assert.That(Me.Position.y, Is.GreaterThan(Island.Height(Me.Position) - 0.35f), $"The rider is pulled through the ground. {Where()}");
            }
            LetGo();
            Debug.Log($"Least depth on the ride along the coast {-high:F1} m, least room above the ground {low:F1} m. {Where()}");
            Assert.That(lasted, Is.GreaterThan(70f), $"The dolphin does not keep away from the shore by itself, the ride was over after {lasted:F0} s. {Where()}");
            Assert.That(high, Is.LessThan(-1.6f), $"The dolphin swims where the sea is only {-high:F1} m deep.");
            Assert.That(low, Is.GreaterThan(0.25f), "The dolphin dives through the bottom of the sea.");
            if (Pod.Ride.Ridden) yield return Press();
            yield return Until(() => Me.State == MoveState.Swim || Me.State == MoveState.Ground, 3f, "swimming after the ride");
            yield return Safe(4f, "the ride along the coast");
        }

        [UnityTest]
        public IEnumerator BeyondTheEdgeOfTheWorldTheRideBendsHome()
        {
            yield return Hold(new Vector3(60f, -1.1f, -372f), 180f);
            float far = 0f;
            for (float t = 0f; t < 22f; t += Time.deltaTime)
            {
                Push(Compass(180f), true);
                yield return null;
                far = Mathf.Max(far, Mathf.Max(Mathf.Abs(Me.Position.x), Mathf.Abs(Me.Position.z)));
            }
            LetGo();
            Assert.That(far, Is.LessThan(465f), $"One can ride {far:F0} m out into the empty sea.");
            Assert.That(Pod.Ride.Ridden, "The ride ended by itself at the edge.");
            yield return Press();
            yield return Safe(3f, "letting go beyond the edge");
        }

        [UnityTest]
        public IEnumerator TheRowingBoatHasCompany()
        {
            Rowboat boat = All<Rowboat>().OrderBy(b => b.transform.position.y).FirstOrDefault(); // the other one is on the lake
            Assert.IsNotNull(boat, "There is no rowing boat.");
            yield return Put(boat.transform.position + boat.transform.right * 1.2f + Vector3.up * 0.4f, 0f, 0.3f);
            boat.Interact(Me);
            yield return Seconds(1.5f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody sits in the boat. {Where()}");
            float near = 999f, ahead = 0f, touched = 9f;
            for (float t = 0f; t < 120f; t += Time.deltaTime)
            {
                Push(Compass(t < 9f ? 100f : 180f), true); // around the end of the pier, and out
                yield return null;
                if (Pod.Now != DolphinPod.Mood.Playing) continue;
                near = Mathf.Min(near, Nearest());
                for (int i = 0; i < Pod.Count; i++)
                {
                    Vector3 off = boat.transform.InverseTransformPoint(Pod.Member(i).Position);
                    if (off.z > 1.5f && off.z < 9f && Mathf.Abs(off.x) < 4f) ahead += Time.deltaTime;
                    if (Mathf.Abs(off.z) < 1.4f && Pod.Member(i).Depth < 0.7f) touched = Mathf.Min(touched, Mathf.Abs(off.x)); // deep below the keel is fine
                }
                if (ahead > 14f) break;
            }
            LetGo();
            Assert.That(near, Is.LessThan(7f), $"No dolphin comes to the boat. They are {Pod.Now}, the sea is {SeaRoom.Depth(Me.Position.x, Me.Position.z):F1} m deep. {Where()}");
            Assert.That(ahead, Is.GreaterThan(6f), "Nobody swims in front of the bow.");
            Assert.That(touched, Is.GreaterThan(0.55f), "A dolphin swims through the boat.");
            Assert.That(Interactor.Target is DolphinRide, Is.False, "One can take a fin while sitting in a boat.");
        }
    }
}
