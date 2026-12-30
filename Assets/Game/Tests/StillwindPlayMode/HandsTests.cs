using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Stillwind
{
    /// <summary>Things one pushes, rolls and carries stay where they belong.</summary>
    public sealed class HandsTests : PlayTest
    {
        static readonly Vector3 s_Sea = new Vector3(165f, 0f, -220.6f); // deep water, the beach lies toward 20 degrees

        static float Deep(Vector3 p) => Island.WaterLevel(p.x, p.z, out var kind) is float level && kind != WaterKind.None ? level - Island.Height(p.x, p.z) : -1f;

        static void Tell(object of, string method) => of.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(of, null);

        static IEnumerator Press()
        {
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
        }

        /// <summary>The papers hang on the front of the board, and it could be read from behind.</summary>
        [UnityTest]
        public IEnumerator NobodyReadsABoardFromBehind([Values("notice", "easel", "mailbox", "tent")] string what)
        {
            Curio it = Interactable.All.OfType<Curio>().Where(c => c.name.ToLowerInvariant().Replace(' ', '_').Contains(what))
                .OrderByDescending(c => All<Villager>().Min(v => Flat(v.transform.position, c.transform.position))).First(); // people come before their things
            int before = 0;
            foreach (float side in new[] { 0f, 40f, -40f, 140f, 180f, -140f }) // something else may stand right before it: a painter's stool
            {
                Vector3 way = Quaternion.Euler(0f, side, 0f) * Vector3.ProjectOnPlane(it.transform.forward, Vector3.up).normalized, at = it.transform.position + way * (what == "tent" ? 1.9f : 1.1f);
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg);
                yield return Seconds(0.8f);
                if (Mathf.Abs(side) < 90f) { if (Interactor.Target == it) before++; }
                else Assert.That(Interactor.Target, Is.Not.EqualTo(it), $"The {it.name} can be used from behind.");
            }
            Assert.That(before, Is.GreaterThan(0), $"Whoever stands before the {it.name} cannot use it.");
        }

        [UnityTest]
        public IEnumerator NobodyEndsUpInTheFire()
        {
            Campfire[] fires = All<Campfire>();
            Assert.That(fires.Length, Is.GreaterThan(0), "The island has no campfire any more.");
            int tried = 0;
            foreach (Campfire fire in fires)
            {
                Vector3 c = fire.transform.position;
                for (int i = 0; i < 3; i++)
                {
                    float way = 20f + i * 120f;
                    Vector3 from = c + Compass(way) * 1.55f;
                    from = Land(from.x, from.z);
                    if (Mathf.Abs(from.y - c.y) > 0.5f || !Inside.Fits(from + Vector3.up * 0.05f)) continue;
                    tried++;
                    yield return Put(from, way + 180f, 0.3f);
                    float nearest = 9f;
                    for (float t = 0f; t < 1.1f; t += Time.deltaTime) { fire.Holding(Me, t / 1.1f); yield return null; nearest = Mathf.Min(nearest, Flat(c, Me.Position)); }
                    fire.Interact(Me);
                    for (float t = 0f; t < 1f; t += Time.deltaTime) { yield return null; nearest = Mathf.Min(nearest, Flat(c, Me.Position)); }
                    Assert.That(nearest, Is.GreaterThan(0.75f), $"Whoever lights the fire at {c:F0} from {way:F0} degrees ends up {nearest:F2} m from its middle, that is among the stones.");
                    // and nobody walks through it
                    for (float t = 0f; t < 1.2f; t += Time.deltaTime) { Push(c - Me.Position); yield return null; nearest = Mathf.Min(nearest, Flat(c, Me.Position)); }
                    LetGo();
                    Assert.That(nearest, Is.GreaterThan(0.55f), $"One can walk into the fire at {c:F0}, up to {nearest:F2} m from its middle.");
                }
            }
            Assert.That(tried, Is.GreaterThan(2), "There is hardly any place to stand beside the campfires.");
        }

        /// <summary>A crank, a brush, an apple, a butterfly: they ask for the hand again and again.</summary>
        [UnityTest]
        public IEnumerator AHandThatIsHeldSomewhereDoesNotTremble([Values(0f, 0.05f, 0.1f, 0.2f)] float every)
        {
            yield return Put(Me.Position, 0f, 1f);
            Vector3 at = Me.Position + Vector3.up + Me.Forward * 0.45f;
            float next = 0f, low = 9f, high = 0f;
            for (float t = 0f; t < 2.6f; t += Time.deltaTime)
            {
                if (t >= next) { next = t + every; Me.Reach(at); }
                yield return null;
                if (t < 1.2f) continue;
                float off = Vector3.Distance(Me.HandR.position, at);
                low = Mathf.Min(low, off);
                high = Mathf.Max(high, off);
            }
            Assert.That(high, Is.LessThan(0.2f), $"The hand is not where it should be, but {high:F2} m away.");
            Assert.That(high - low, Is.LessThan(0.012f), $"Asked every {every:F2} s, the hand trembles by {(high - low) * 100f:F1} cm.");
        }

        [UnityTest]
        public IEnumerator WhoeverLightsAFireFromAfarStepsUpToIt()
        {
            Campfire fire = All<Campfire>().OrderBy(f => Flat(f.transform.position, new Vector3(0f, 0f, 88f))).First();
            int tried = 0;
            for (int i = 0; i < 12 && tried < 3; i++)
            {
                Vector3 from = fire.transform.position + Compass(i * 30f) * 2.05f;
                from = Land(from.x, from.z);
                if (!Inside.Fits(from + Vector3.up * 0.05f) || Mathf.Abs(from.y - fire.transform.position.y) > 0.4f) continue;
                yield return Put(from + Vector3.up * 0.03f, i * 30f + 180f, 0.3f);
                if (Flat(Me.Position, fire.transform.position) < 1.9f) continue; // a log in the way
                tried++;
                for (float t = 0f; t < 1.1f; t += Time.deltaTime) { fire.Holding(Me, t / 1.1f); yield return null; }
                float hand = Mathf.Min(Flat(Me.HandR.position, fire.transform.position), Flat(Me.HandL.position, fire.transform.position));
                Assert.That(hand, Is.LessThan(0.62f), $"The hand strikes the flint {hand:F2} m from the middle of the fire. {Where()}");
            }
            Assert.That(tried, Is.GreaterThan(0), "There is no place to stand two metres from the fire.");
        }

        [UnityTest]
        public IEnumerator AHandGlidesFromOneThingToTheNext()
        {
            yield return Put(Me.Position, 0f, 1f);
            Vector3 right = Vector3.Cross(Vector3.up, Me.Forward), at = Me.Position + Vector3.up + Me.Forward * 0.45f;
            for (float t = 0f; t < 0.8f; t += Time.deltaTime) { Me.Reach(at); yield return null; }
            Vector3 next = at + right * 0.14f, was = Me.HandR.position;
            float most = 0f;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                Me.Reach(next);
                yield return null;
                most = Mathf.Max(most, Vector3.Distance(Me.HandR.position, was));
                was = Me.HandR.position;
            }
            Assert.That(most, Is.LessThan(0.1f), $"The hand jumps {most:F2} m from one picture to the next.");
            Assert.That(Vector3.Dot(was - at, right), Is.GreaterThan(0.08f), "The hand stays with the first of the two.");
        }

        /// <summary>One can see that somebody strikes a flint or knocks, also with the sound off.</summary>
        [UnityTest]
        public IEnumerator TheHandStrikesTheFlintAndKnocksAtTheDoor()
        {
            int Beats(System.Collections.Generic.List<float> way) // how often it goes away and comes back
            {
                int beats = 0;
                float low = way[0], high = way[0];
                bool away = false;
                foreach (float d in way)
                {
                    if (!away) { low = Mathf.Min(low, d); if (d > low + 0.025f) { away = true; high = d; } }
                    else { high = Mathf.Max(high, d); if (d < high - 0.025f) { away = false; low = d; beats++; } }
                }
                return beats;
            }
            var way = new System.Collections.Generic.List<float>();
            Campfire fire = All<Campfire>().OrderBy(f => Flat(f.transform.position, new Vector3(0f, 0f, 88f))).First();
            Vector3 from = fire.transform.position + Compass(60f) * 1.3f;
            yield return Put(Land(from.x, from.z) + Vector3.up * 0.03f, 240f, 0.5f);
            for (float t = 0f; t < 2.2f; t += Time.deltaTime)
            {
                fire.Holding(Me, 0.5f);
                yield return null;
                if (t > 0.8f) way.Add(Mathf.Max(Me.HandR.position.y, Me.HandL.position.y) + Mathf.Min(Me.HandR.position.y, Me.HandL.position.y));
            }
            Assert.That(Beats(way), Is.InRange(3, 6), "At the fire the hand does not strike anything.");

            Door door = Home.Named("home_wren").Door;
            Vector3 stand = door.Focus + Home.Named("home_wren").transform.forward * 0.9f;
            yield return Put(Land(stand.x, stand.z) + Vector3.up * 0.3f, Mathf.Atan2(door.Focus.x - stand.x, door.Focus.z - stand.z) * Mathf.Rad2Deg, 0.6f);
            Assert.That(door.Prompt, Is.EqualTo("Knock"), $"The explorer is not in front of the door. {Where()}");
            door.Interact(Me);
            yield return Until(() => (float)Inside.Get(door, "knock") >= 0f, 2f, "the first knock");
            way.Clear();
            for (float t = 0f; t < 0.55f; t += Time.deltaTime) { yield return null; way.Add(Mathf.Min(Flat(Me.HandR.position, door.Focus), Flat(Me.HandL.position, door.Focus))); }
            Assert.That(Beats(way), Is.InRange(2, 3), "The hand rests on the door while it knocks: " + string.Join(" ", way.Select(d => d.ToString("F2"))));
        }

        PetSpot m_Pet;

        /// <summary>Goes to an animal of this kind until one lets itself be petted: m_Pet.</summary>
        IEnumerator MeetAnimal(string kind)
        {
            var lively = new Progress.State { hour = 11f };
            for (int i = 0; i < 4; i++) lively.woken.Add(i); // the sheep come back with the wind
            Progress.Load(lively);
            Clock.Paused = true;
            yield return Seconds(8f);
            if (kind == "sheep") yield return Put(Land(-138f, -140f) + Vector3.up * 0.05f, 0f, 2f); // far away nobody is there
            PetSpot pet = null;
            PetSpot[] kinds = All<PetSpot>().Where(p => p.name == kind).OrderBy(p => p.transform.position.x).ToArray();
            for (int k = 0; k < 40 && pet == null && kinds.Length > 0; k++) // they walk about, and a sheep first has a look at whoever comes
            {
                PetSpot one = kinds[k / 3 % kinds.Length];
                Vector3 from = one.transform.position + Compass(k * 100f) * 1.0f;
                yield return Put(Land(from.x, from.z) + Vector3.up * 0.03f, k * 100f + 180f, 0.3f + 0.3f * (k % 3));
                if (one.Available && Flat(Me.Position, one.Focus) < one.Range - 0.3f) pet = one;
            }
            Assert.IsNotNull(pet, $"No {kind} of {kinds.Length} lets anybody come near.");
            m_Pet = pet;
        }

        /// <summary>The eyeball was painted over while its dark rim stayed, and a cat that enjoyed itself stared like an owl. Now the rim closes to a line.</summary>
        [UnityTest]
        public IEnumerator WhoeverIsPettedShutsItsEyes([Values("dog", "cat", "sheep")] string kind)
        {
            yield return MeetAnimal(kind);
            var coat = m_Pet.GetComponentInChildren<SkinnedMeshRenderer>();
            var eyes = new System.Collections.Generic.HashSet<int>();
            float Eyeballs()
            {
                Mesh m = coat.sharedMesh;
                Vector3[] v = m.vertices;
                float all = 0f;
                for (int i = 0; i < m.subMeshCount; i++) // painted over they are still there: what was an eye once counts from then on
                    if (coat.sharedMaterials[i].name.StartsWith("iris") || coat.sharedMaterials[i].name.StartsWith("eye")) eyes.Add(i);
                foreach (int i in eyes)
                {
                    int[] t = m.GetTriangles(i);
                    for (int k = 0; k < t.Length; k += 3) all += Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]).magnitude;
                }
                return all;
            }
            float open = 0f, shut = float.MaxValue;
            int closed = 0, pictures = 0;
            for (int i = 0; i < 12; i++) { open = Mathf.Max(open, Eyeballs()); yield return Seconds(0.05f); } // it may just be blinking
            m_Pet.Interact(Me);
            for (float t = 0f; t < 2.1f; t += Time.deltaTime)
            {
                yield return null;
                if (t < 0.9f) continue;
                float now = Eyeballs();
                shut = Mathf.Min(shut, now);
                pictures++;
                if (now < open * 0.4f) closed++;
            }
            Debug.Log($"HandsTests: eyeballs of the {kind}: open {open:0.00000}, shut {shut:0.00000}, shut in {closed} of {pictures} pictures");
            Assert.That(open, Is.GreaterThan(0f), $"The {kind} has no eyes.");
            Assert.That(closed, Is.GreaterThan(pictures * 0.75f), $"The {kind} is petted and shuts its eyes in {closed} of {pictures} pictures only: that is a blink.");
            Me.Teleport(Me.Position + (Me.Position - m_Pet.transform.position).normalized * 5f, 0f);
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) yield return null;
            closed = pictures = 0;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) { yield return null; pictures++; if (Eyeballs() < open * 0.9f) closed++; } // a blink takes less than half of that
            Assert.That(closed, Is.LessThan(pictures * 0.6f), $"The hand has left, and the {kind} goes on enjoying it with its eyes shut.");
        }

        /// <summary>The palm lay up to 13 cm deep in the dog. Measured on the body as it stands at that moment.</summary>
        [UnityTest]
        public IEnumerator TheHandLiesOnTheCoat([Values("dog", "cat", "sheep")] string kind)
        {
            yield return MeetAnimal(kind);
            PetSpot pet = m_Pet;
            pet.Interact(Me);
            object rig = Inside.Get(Inside.Get(Me, "m_Show"), "Rig"), hands = Inside.Get(Me, "m_Hands");
            MethodInfo palm = rig.GetType().GetMethod("Palm");
            var coat = pet.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            var high = new System.Collections.Generic.List<float>();
            yield return Seconds(0.9f);
            for (float t = 0f, next = 0f; t < 2.4f; t += Time.deltaTime)
            {
                yield return null;
                if (t < next) continue;
                next += 0.12f;
                var p = (Vector3)palm.Invoke(rig, new object[] { (int)Inside.Get(hands, "m_Hand") });
                coat.BakeMesh(mesh, true);
                float top = float.MinValue;
                foreach (Vector3 v in mesh.vertices)
                {
                    Vector3 q = coat.transform.localToWorldMatrix.MultiplyPoint3x4(v);
                    if (Flat(q, p) < 0.05f) top = Mathf.Max(top, q.y);
                }
                if (top > p.y - 0.4f) high.Add(p.y - top);
            }
            Object.DestroyImmediate(mesh);
            string all = string.Join(" ", high.Select(h => (h * 100f).ToString("F0")));
            Debug.Log($"HandsTests: palm over the {kind}, cm: {all}");
            Assert.That(high.Count, Is.GreaterThan(9), $"The hand strokes the air beside the {kind}. {Where()}");
            Assert.That(high.Min(), Is.GreaterThan(-0.125f), $"The hand goes into the {kind}, cm over the coat: {all}");
            Assert.That(high.Average(), Is.GreaterThan(-0.05f), $"The hand strokes the bones of the {kind}, cm over the coat: {all}");
            Assert.That(high.Max(), Is.LessThan(0.16f), $"The hand floats above the {kind}, cm over the coat: {all}");
        }

        /// <summary>Whoever begins at the edge of the range takes some steps first. That is no reason to stop, and there is a brush in the hand.</summary>
        [UnityTest]
        public IEnumerator WhoeverBeginsToPaintFromAfarGoesOnPainting()
        {
            PaintingEasel easel = All<PaintingEasel>().OrderBy(e => e.transform.position.x).First();
            int tried = 0;
            foreach (float side in new[] { 0f, 25f, -25f, 45f, -45f, 60f, -60f })
            {
                Vector3 way = Quaternion.Euler(0f, side, 0f) * -Vector3.ProjectOnPlane(easel.transform.forward, Vector3.up).normalized, at = easel.Focus + way * (easel.Range - 0.12f);
                if (!Inside.Fits(Land(at.x, at.z) + Vector3.up * 0.05f)) continue;
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg, 0.8f);
                if (Interactor.Target != easel) continue;
                tried++;
                yield return Press();
                yield return Seconds(2f);
                Assert.That(Inside.Get(easel, "stage").ToString(), Is.EqualTo("Painting"), $"Begun from {side} degrees beside it, the painting has stopped by itself after {Inside.Get(easel, "laid")} strokes. {Where()}");
                Assert.That(Me.Root.root.GetComponentsInChildren<Transform>().Any(t => t.name == "Brush"), "There is no brush in the hand.");
                yield return Put(Land(at.x + way.x * 9f, at.z + way.z * 9f) + Vector3.up * 0.05f, 0f, 0.5f); // away, and the picture waits
            }
            Assert.That(tried, Is.GreaterThan(2), $"The easel is hardly offered from {easel.Range - 0.12f:F1} m. {Where()}");
        }

        /// <summary>The brush hopped into the other hand as it touched the canvas, a butterfly took the hand away from the painter, and when the picture was done one arm
        /// stayed up. The test before this one had seen none of it. carrying: a stone in the right hand, which must not paint along.</summary>
        [UnityTest]
        public IEnumerator WhoeverPaintsKeepsTheBrushOnTheCanvasUntilThePictureIsDone([Values(false, true)] bool carrying)
        {
            float before = Butterflies.InTheHair;
            Butterflies.InTheHair = 0f; // every one of them wants to sit on the hand
            try
            {
                PaintingEasel easel = All<PaintingEasel>().OrderBy(e => Flat(e.transform.position, new Vector3(12.87f, 0f, 78.6f))).First();
                Vector3 way = -Vector3.ProjectOnPlane(easel.transform.forward, Vector3.up).normalized, at = easel.Focus + way * 1f;
                // Not quite straight before it: with empty hands it stands to the left, so the left hand goes there and has to stay; with a stone to the right.
                float yaw = Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg + (carrying ? -25f : 25f);
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, yaw, 0.8f);
                if (carrying)
                {
                    Food apple = Food.Make(Food.Kind.Apple, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
                    yield return Seconds(0.6f);
                    apple.Interact(Me);
                    yield return Until(() => HandItem.Current == apple, 4f, "the apple to be in the hand");
                    yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, yaw, 0.8f);
                }
                Assert.That(Interactor.Target == easel, $"The easel is not offered to somebody right before it. {Where()}");
                object hands = Inside.Get(Me, "m_Hands");
                yield return Press();
                Transform[] boards = (Transform[])Inside.Get(easel, "boards");
                int pictures = 0, off = 0, left = 0, empty = 0, hops = 0, last = -1, both = 0;
                float far = 0f;
                string stage = "";
                for (float t = 0f; t < 40f; t += Time.deltaTime)
                {
                    yield return null;
                    stage = Inside.Get(easel, "stage").ToString();
                    if (stage != "Painting") break;
                    if ((bool)Inside.Get(hands, "Busy"))
                    {
                        int hand = (int)Inside.Get(hands, "m_Hand");
                        if (last >= 0 && hand != last) hops++;
                        last = hand;
                        if (carrying && hand == 1) both++; // the apple is in this one
                    }
                    if (t < 1.4f) continue;
                    pictures++;
                    Transform brush = Me.Root.root.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == "Brush");
                    if (brush == null) { empty++; continue; }
                    Vector3 tip = brush.TransformPoint(Vector3.forward * 0.15f);
                    float gap = boards.Where(b => b.gameObject.activeInHierarchy).Min(b => Mathf.Abs(b.InverseTransformPoint(tip).z * b.lossyScale.z));
                    far = Mathf.Max(far, gap);
                    if (gap > 0.12f) off++;
                    if ((int)Inside.Get(hands, "m_Hand") == 0) left++;
                }
                Debug.Log($"HandsTests: {pictures} pictures of somebody who paints: {empty} without a brush, {off} with it off the canvas (up to {far:F2} m), {left} with it in the left hand; at the end {stage}");
                Assert.That(stage, Is.EqualTo("Done"), $"Nobody steered away, and the picture was not finished. {Where()}");
                Assert.That(pictures, Is.GreaterThan(200), "It was done so soon that this proves nothing.");
                Assert.That(empty, Is.LessThan(5), $"In {empty} of {pictures} pictures there is no brush in the hand of whoever paints.");
                Assert.That(off, Is.LessThan(pictures * 0.04f), $"In {off} of {pictures} pictures the brush is not at the canvas.");
                Assert.That(Mathf.Min(left, pictures - left), Is.LessThan(5), $"The brush goes from hand to hand: {left} of {pictures} pictures left.");
                if (carrying) Assert.That(left, Is.GreaterThan(pictures - 5), $"An apple is in the right hand, and it paints: only {left} of {pictures} pictures left.");
                Assert.That(both, Is.EqualTo(0), $"An apple is in the right hand, and in {both} pictures it reaches for the canvas as well.");
                Assert.That(hops, Is.EqualTo(0), "The brush hops into the other hand as it gets to the canvas.");
                yield return Until(() => Game.Playing, 12f, "the look at the picture to end");
                yield return Seconds(3f); // they cheer first
                Assert.IsFalse(Me.HandBusy, "The picture is done, and one arm still paints.");
                Assert.IsFalse(Me.Root.root.GetComponentsInChildren<Transform>().Any(x => x.name == "Brush"), "The picture is done, and the brush is still in the hand.");
            }
            finally { Butterflies.InTheHair = before; }
        }

        /// <summary>Whoever painted with an apple in the hand and took a bite had the brush at the mouth for a moment, and the picture went on by itself.</summary>
        [UnityTest]
        public IEnumerator WhoeverTakesABitePutsTheBrushAway()
        {
            PaintingEasel easel = All<PaintingEasel>().OrderBy(e => Flat(e.transform.position, new Vector3(12.87f, 0f, 78.6f))).First();
            Vector3 way = -Vector3.ProjectOnPlane(easel.transform.forward, Vector3.up).normalized, at = easel.Focus + way * 0.8f;
            yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg, 0.8f);
            Food apple = Food.Make(Food.Kind.Apple, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
            yield return Seconds(0.6f);
            apple.Interact(Me);
            yield return Until(() => HandItem.Current == apple, 4f, "the apple to be in the hand");
            yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg, 0.8f);
            bool Brush() => Me.Root.root.GetComponentsInChildren<Transform>().Any(x => x.name == "Brush");
            string Stage() => Inside.Get(easel, "stage").ToString();
            easel.Interact(Me);
            yield return Seconds(3f);
            Assert.That(Stage(), Is.EqualTo("Painting"), $"Nobody paints, so this proves nothing. {Where()}");
            Assert.IsTrue(Brush(), "There is no brush in the hand of whoever paints.");
            yield return Press();
            int bites = 0, together = 0, alone = 0, laid = (int)Inside.Get(easel, "laid");
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                if (apple == null || (int)Inside.Get(apple, "bites") == 0) continue;
                bites++;
                if (bites < 6) continue; // the hand has a moment to put it away
                if (Brush()) together++;
                if (Stage() == "Painting") alone++;
            }
            Assert.That(bites, Is.GreaterThan(20), "Nobody has eaten anything, so this proves nothing.");
            Assert.That(together, Is.EqualTo(0), $"In {together} pictures somebody eats an apple with a brush in the hand.");
            Assert.That(alone, Is.EqualTo(0), $"In {alone} pictures the canvas paints itself while the painter eats.");
        }

        /// <summary>The camera kept every ball of snow in mind that had ever been in its way, also those that had long melted.</summary>
        [UnityTest]
        public IEnumerator TheCameraForgetsSnowballsThatAreGone()
        {
            Veil veil = All<Veil>().Single();
            int Known() => new[] { "m_Loose", "m_Compact", "m_Known", "m_Asked", "m_Fading" }.Sum(n => ((IEnumerable)Inside.Get(veil, n)).Cast<object>().Count());
            Vector3 snow = Land(-14f, 252f);
            yield return Put(snow + Vector3.up * 0.05f, 0f, 1f);
            int before = Known(), most = 0;
            for (int i = 0; i < 4; i++)
            {
                Inside.Call("Snowball", "Begin", Me, Me.Position + Me.Forward);
                yield return Seconds(0.3f);
                Snowball ball = All<Snowball>().First(b => b.Ridden);
                Inside.Call("Veil", "Again", ball.transform); // as if it had been before the lens
                most = Mathf.Max(most, Known());
                yield return Press();
                yield return Until(() => Me.State == MoveState.Ground, 3f, "the player to let go of the snowball");
                if (ball != null) Inside.Do(ball, "Gone");
                yield return Seconds(0.3f);
            }
            Assert.That(most, Is.GreaterThan(before), "The camera never knew about a snowball, so this proves nothing.");
            Assert.That(Known(), Is.LessThanOrEqualTo(before), "Four balls of snow are gone, and the camera still keeps them in mind.");
        }

        [UnityTest]
        public IEnumerator TheHandComesBackAfterStroking()
        {
            yield return Put(Me.Position, 0f, 1.5f);
            float tall = Me.Head.position.y - Me.Position.y;
            Vector3 low = Me.Position + Me.Forward * 0.45f + Vector3.up * 0.2f;
            Me.Stroke(() => low, 0.7f);
            yield return Seconds(0.6f);
            Assert.That(Me.Head.position.y - Me.Position.y, Is.LessThan(tall - 0.12f), "The explorer does not bend down to stroke something near the ground.");
            yield return Seconds(1.8f);
            Assert.That(Me.Head.position.y - Me.Position.y, Is.GreaterThan(tall - 0.06f), "The explorer stays bent over with the hand out after stroking something.");
        }

        [UnityTest]
        public IEnumerator BreadIsStillThereAfterSittingDown()
        {
            Seat seat = All<Seat>().Where(x => x.name.Contains("bench")).OrderBy(x => Flat(x.transform.position, Island.Place("plaza"))).FirstOrDefault();
            Assert.IsNotNull(seat, "The village has no bench any more.");
            Vector3 from = seat.transform.position + seat.transform.forward * 1.2f;
            yield return Put(Land(from.x, from.z), seat.transform.eulerAngles.y + 180f, 0.4f);
            Food bread = Food.Make(Food.Kind.Bread, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
            yield return Seconds(0.6f);
            bread.Interact(Me);
            yield return Seconds(1.2f);
            Assert.That(HandItem.Current == bread, "The bread cannot be picked up.");
            seat.Interact(Me);
            yield return Seconds(1.2f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody sits on the bench. {Where()}");
            Assert.That(HandItem.Current == null, "The bread is still in the hand of somebody who needs both hands.");
            Assert.That(bread != null, "The bread is gone for good.");
            Me.Detach();
            yield return Seconds(1f);
            Assert.That(HandItem.Current == bread, "Whoever sits down with bread in the hand gets up without it.");
            HandItem.PutAway();
        }

        [UnityTest]
        public IEnumerator ANewJourneyBeginsWithAnEmptyPack()
        {
            yield return Put(Me.Position, 0f, 0.3f);
            Food apple = Food.Make(Food.Kind.Apple, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
            yield return Seconds(0.6f);
            apple.Interact(Me);
            yield return Seconds(1.2f);
            Assert.That(HandItem.Current == apple, "The apple cannot be picked up.");
            HandItem.PutAway();
            Progress.Clear();
            yield return Seconds(1.5f);
            Assert.That(HandItem.Current == null, $"A new journey begins with {HandItem.Current} in the hand.");
        }

        [UnityTest]
        public IEnumerator PeopleWaveAtAStranger()
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            int seen = 0, waved = 0;
            string quiet = "", askew = "";
            foreach (Villager v in All<Villager>().Where(x => x.isActiveAndEnabled))
            {
                object rig = v.GetType().GetField("Rig", inside)?.GetValue(v) ?? v.GetType().GetProperty("Rig", inside).GetValue(v);
                PropertyInfo gesturing = rig.GetType().GetProperty("Gesturing", inside);
                bool found = false;
                for (int i = 0; i < 6 && !found; i++)
                {
                    Vector3 from = v.transform.position + Compass(i * 60f) * 6f;
                    from = Land(from.x, from.z);
                    if (Mathf.Abs(from.y - v.transform.position.y) > 2f || !Inside.Fits(from + Vector3.up * 0.05f)) continue;
                    found = true;
                    seen++;
                    bool up = false;
                    yield return Put(from, i * 60f + 180f, 0f);
                    for (float t = 0f; t < 2f && !up; t += Time.deltaTime) { yield return null; up = (bool)gesturing.GetValue(rig); }
                    if (up) waved++; else quiet += v.name + " ";
                    if (!up || v.Sits) continue;
                    yield return Seconds(1f);
                    float past = Vector3.Angle(Vector3.ProjectOnPlane(v.transform.forward, Vector3.up), Vector3.ProjectOnPlane(Me.Position - v.transform.position, Vector3.up));
                    if (past > 20f) askew += $"{v.name} by {past:F0} degrees ";
                }
            }
            Assert.That(seen, Is.GreaterThan(3), "Hardly anybody can be visited any more.");
            Assert.That(waved, Is.GreaterThanOrEqualTo(seen - 1), $"Only {waved} of {seen} people greet a stranger. Nobody hears from: {quiet}");
            Assert.That(askew, Is.Empty, "Whoever greets somebody turns to them. Not so: " + askew);
        }

        [UnityTest]
        public IEnumerator NobodySinksIntoTheGroundAtTheHandles()
        {
            foreach (Barrow barrow in All<Barrow>())
            {
                Transform t = barrow.transform;
                bool cart = barrow.Prompt.Contains("cart");
                Vector3 from = t.position + t.forward * (cart ? 2.3f : -1.6f);
                yield return Put(Land(from.x, from.z), t.eulerAngles.y, 0.4f);
                barrow.Interact(Me);
                float deepest = 0f;
                for (float s = 0f; s < 1.4f; s += Time.deltaTime)
                {
                    yield return null;
                    deepest = Mathf.Max(deepest, Island.Height(Me.Position.x, Me.Position.z) - Me.Position.y);
                }
                Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody holds '{barrow.name}' by the handles.");
                Me.Detach();
                yield return Seconds(0.3f);
                Assert.That(deepest, Is.LessThan(0.12f), $"Whoever takes '{barrow.name}' by the handles sinks {deepest:F2} m into the ground.");
            }
        }

        static readonly string[] s_Goers = { "a cart", "a wheelbarrow", "the big wheel", "a rowing boat" };

        /// <summary>The key that walks on by itself did nothing where one has to push longest: thirteen seconds at the big wheel.</summary>
        [UnityTest]
        public IEnumerator OneTapIsEnoughToPush([ValueSource(nameof(s_Goers))] string what)
        {
            bool On() => (bool)Inside.Get(Me, "WalksOn");
            IEnumerator Tap() { GameInput.FakeWalkOn = true; yield return null; GameInput.FakeWalkOn = false; yield return null; }
            var beside = Inside.Class("TouchBot").GetMethod("Beside", BindingFlags.Static | BindingFlags.NonPublic);
            Interactable it = what == "the big wheel" ? All<CapstanBar>().Single() : what == "a rowing boat" ? Nearest<Rowboat>(new Vector3(124.2f, 0f, 38.9f)) : (Interactable)All<Barrow>().First(b => b.Prompt.Contains("cart") == (what == "a cart"));
            if (it is Barrow)
            {
                // onto the level meadow, where nothing is in the way
                yield return Put(Land(261f, 0f), 0f, 0.2f);
                it.transform.SetPositionAndRotation(Land(261f, 3f), Quaternion.identity);
                Tell(it, "Here");
                yield return Seconds(0.3f);
            }
            else
            {
                var spot = new object[] { it, null };
                Assert.IsTrue((bool)beside.Invoke(null, spot), $"There is nowhere to stand near {what}.");
                Vector3 feet = (Vector3)spot[1], to = it.Focus - feet;
                yield return Put(feet, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0.6f);
            }
            it.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 3f, $"the explorer to take hold of {what}");
            if (it is Rowboat) Inside.Set(Cam.Rig, "m_Yaw", it.transform.eulerAngles.y); // where the bow points: turning on the spot takes several strokes
            yield return Seconds(1f);
            Assert.IsFalse(On(), "Nobody has asked for that yet.");
            Vector3 from = Me.Position;
            float turned = it is CapstanBar wheel ? wheel.Progress01 : 0f;
            yield return Tap();
            yield return Seconds(4f);
            Assert.IsTrue(On(), $"At {what} the tap is forgotten.");
            if (it is CapstanBar w)
            {
                Assert.That(w.Progress01 - turned, Is.GreaterThan(0.15f), "The big wheel does not turn by itself after a tap.");
                for (float t = 0f; t < 24f && Me.State == MoveState.Attached; t += Time.deltaTime) yield return null;
                Assert.That(w.Progress01, Is.EqualTo(1f), "The wheel stopped before the gate was up.");
                Assert.That(Me.State, Is.Not.EqualTo(MoveState.Attached), "The wheel never let go.");
                Assert.IsFalse(On(), "The explorer walks on when the wheel lets go.");
            }
            else
            {
                Assert.That(Flat(from, Me.Position), Is.GreaterThan(2f), $"With {what} nobody comes along after a tap. {Where()}");
                yield return Press();
            }
            yield return Until(() => Me.State != MoveState.Attached, 4f, $"the explorer to let go of {what}");
            yield return Seconds(1f);
            Assert.IsFalse(On(), $"Whoever has let go of {what} runs off.");
            Assert.That(Flat(Me.Velocity, Vector3.zero), Is.LessThan(0.3f), $"Whoever has let go of {what} does not stand still. {Where()}");
        }

        [UnityTest]
        public IEnumerator RowingOnKeepsTheCourse()
        {
            Rowboat boat = Nearest<Rowboat>(new Vector3(152f, 0f, -221.5f)); // open sea ahead
            yield return Put(boat.transform.position - boat.transform.right * 1.6f, boat.transform.eulerAngles.y + 90f);
            boat.Interact(Me);
            yield return Seconds(1f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached));
            Vector3 from = boat.transform.position;
            float bow = boat.transform.eulerAngles.y, most = 0f;
            Inside.Set(Cam.Rig, "m_Yaw", bow + 5f);
            Inside.Set(Cam.Rig, "m_Untouched", 0f);
            GameInput.FakeWalkOn = true;
            for (float t = 0f; t < 20f; t += Time.deltaTime)
            {
                yield return null;
                GameInput.FakeWalkOn = false;
                most = Mathf.Max(most, Mathf.Abs(Mathf.DeltaAngle(bow, boat.transform.eulerAngles.y)));
            }
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached));
            Assert.That(Flat(boat.transform.position, from), Is.GreaterThan(30f), "The boat barely moved.");
            Assert.That(most, Is.LessThan(10f), "Left alone, the boat turns in a circle.");
        }

        /// <summary>Up from the stool and onto the table with the teapot, a tester found.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverGetsUpStandsOnTheGround([NUnit.Framework.Range(0, 3)] int part)
        {
            Clock.Paused = true;
            Clock.Hour = 12.2f;
            string high = "";
            int tried = 0;
            bool tea = false;
            bool ByTea(Seat seat) => seat.name.Contains("stool") && Flat(seat.transform.position, new Vector3(-34.6f, 0f, -217f)) < 1.5f;
            foreach (Seat seat in All<Seat>().Where(s => s.Room == null && s.isActiveAndEnabled).OrderBy(s => s.transform.position.x).Where((s, i) => ByTea(s) ? part == 0 : i % 4 == part))
            {
                Transform t = seat.transform;
                Vector3 from = t.position + t.forward * 0.9f;
                yield return Put(from + Vector3.up * 0.3f, t.eulerAngles.y + 180f, 0.3f);
                if (!seat.Available) continue; // somebody sits there
                seat.Interact(Me);
                for (float s = 0f; s < 2f && Me.State != MoveState.Attached; s += Time.deltaTime) yield return null;
                if (Me.State != MoveState.Attached) continue;
                yield return Seconds(1f);
                float low = Me.Position.y; // where the feet of the sitting body are
                tried++;
                tea |= ByTea(seat);
                GameInput.FakeJump = true;
                yield return Seconds(0.1f);
                GameInput.FakeJump = false;
                yield return Seconds(1.2f);
                if (Me.State == MoveState.Attached) high += $"nobody gets up from {seat.name} at {t.position:F0}; ";
                else if (Me.Position.y > Mathf.Max(low, t.position.y) + 0.42f) high += $"from {seat.name} at {t.position:F1} {Me.Position.y - low:F1} m up; "; // the edge of a pier is as high as its planks
            }
            Assert.That(tried, Is.GreaterThan(5), "Hardly any seat can be used.");
            if (part == 0) Assert.IsTrue(tea, "Nobody got up from a stool at the tea table.");
            Assert.That(high, Is.Empty, "Whoever gets up stands on something: " + high);
        }

        /// <summary>A tester read "Knock on wood", pressed, and sat on the stool: they had taken one more step, and the stool was nearer by then.</summary>
        [UnityTest]
        public IEnumerator APressIsForWhatOneHasJustRead()
        {
            Vector3 table = Land(-34.6f, -217f);
            int tried = 0;
            string wrong = "";
            for (int i = 0; i < 16 && tried < 4; i++)
            {
                Vector3 from = table + Compass(i * 22.5f) * 3.2f, side = Compass(i * 22.5f + 90f) * 0.8f;
                if (!Inside.Fits(Land(from.x, from.z) + Vector3.up * 0.05f)) continue;
                yield return Put(Land(from.x, from.z) + Vector3.up * 0.05f, i * 22.5f + 180f, 0.5f);
                Interactable last = null, before = null;
                float since = 0f, until = 0f;
                for (float t = 0f; t < 5f; t += Time.deltaTime)
                {
                    Push(table + side - Me.Position, false);
                    yield return null;
                    if (Interactor.Target == last) continue;
                    if (last != null && Interactor.Target != null && Time.time - since > 0.3f) { before = last; until = Time.time; break; }
                    last = Interactor.Target;
                    since = Time.time;
                }
                if (before == null || !before.Available || before.Mode != InteractMode.Tap) { LetGo(); continue; }
                Interactable now = Interactor.Target;
                GameInput.FakeInteract = true;
                yield return null;
                Interactable used = Interactor.Target;
                LetGo();
                tried++;
                if (used != before) wrong += $"read \"{before.Prompt}\" and got \"{now.Prompt}\"; ";
                yield return Seconds(1.2f);
                if (Me.State == MoveState.Attached) Me.Detach();
                yield return Seconds(0.6f);
            }
            Assert.That(tried, Is.GreaterThan(1), "Round the tea table the name on the button never changes, so this proves nothing.");
            Assert.That(wrong, Is.Empty, "The press went to something else: " + wrong);
        }

        [UnityTest]
        public IEnumerator AHoldOutOfReachLeavesThePressForTheSeat()
        {
            SandCastle castle = All<SandCastle>().First();
            Vector3 way = -castle.transform.forward;
            Vector3 At(float far)
            {
                Vector3 p = castle.Focus + way * far;
                return Land(p.x, p.z) + Vector3.up * 0.03f;
            }
            Seat seat = new GameObject("Seat on the sand").AddComponent<Seat>();
            seat.transform.position = At(castle.Range + 1.3f);
            yield return Put(At(1.2f), castle.transform.eulerAngles.y, 0.8f);
            Assert.That(Interactor.Target, Is.EqualTo(castle));
            Assert.That(castle.Mode, Is.EqualTo(InteractMode.Hold));
            Me.Teleport(At(castle.Range + 0.45f), castle.transform.eulerAngles.y + 180f);
            yield return null;
            Assert.That(Interactor.Target, Is.EqualTo(seat));
            Assert.That(Flat(Me.Position, castle.Focus) - castle.Range, Is.InRange(0.36f, 0.59f));
            GameInput.FakeInteract = true;
            yield return null;
            LetGo();
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), "The castle took a press it could not keep.");
        }

        /// <summary>His words turn the view to the two of them. Said at once they hid the only big fish of the island.</summary>
        [UnityTest]
        public IEnumerator TheBigFishIsSeenBeforeTamSpeaks()
        {
            Clock.Paused = true;
            Clock.Hour = 8.5f;
            Villager tam = All<Villager>().First(v => (Neighbour)Inside.Get(v, "Who") == Neighbour.Tam);
            yield return Put(new Vector3(6.1f, 1.45f, -267.4f), 125f, 1.5f);
            object speech = Inside.Get(tam, "Speech");
            Inside.Set(speech, "<Met>k__BackingField", true);
            var fish = (GameObject)Inside.Get(Inside.Get(tam, "activity"), "fish");
            Assert.IsNotNull(fish, "Tam's fish has no model.");
            bool Showing() => (bool)Inside.Get(speech, "Showing");
            yield return Until(() => Interactor.Target == tam && tam.Mode == InteractMode.Hold, 40f, "a bite");
            GameInput.FakeInteract = true;
            yield return Until(() => fish.activeSelf || Showing(), 6f, "the fish");
            GameInput.FakeInteract = false;
            float seen = 0f, flew = 0f;
            bool early = false;
            for (float t = 0f; t < 3f && fish.activeSelf; t += Time.deltaTime)
            {
                Vector3 v = Camera.main.WorldToViewportPoint(fish.transform.position);
                flew += Time.deltaTime;
                if (v.z > 0f && v.x > 0.03f && v.x < 0.97f && v.y > 0.03f && v.y < 0.97f) seen += Time.deltaTime;
                early |= Showing() && flew < 0.7f;
                yield return null;
            }
            Assert.That(flew, Is.GreaterThan(0.8f), "The fish does not leap.");
            Assert.IsFalse(early, "Tam speaks while the fish is still in the air.");
            Assert.That(seen, Is.GreaterThan(flew * 0.8f), $"The fish leaps for {flew:F1} s and is in the picture for {seen:F1} s.");
            yield return Until(Showing, 1.5f, "Tam to say something to it");
        }

        /// <summary>On the lake it was set on wet pebbles and stayed there. A boat has to float, and to get away.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator APaperBoatGetsAwayFromTheShore([Values(false, true)] bool river, [Values(0, 1)] int box)
        {
            if (river) Progress.Load(new Progress.State { woken = { 0, 1, 2 } });
            BoatBox pile = All<BoatBox>().OrderBy(b => b.transform.position.z).ElementAt(box);
            Vector3 home = pile.transform.position;
            yield return Put(Land(home.x + 1f, home.z), 270f, river ? 3f : 0.5f);
            float Deep(Vector3 p) => WaterSurface.TryGet(p, out float level, out _) ? level - Island.Height(p.x, p.z) : -1f;
            int tried = 0;
            string stranded = "";
            // Only a few directions reach the puddles of the sleeping river. Try the gaps as well.
            for (int i = 0; i < 24 * 8 && (tried < 8 || river && box == 1 && i < 24); i++)
            {
                // from the box to the water, as far as feet stay dry
                int angle = (i * 7 % 24) * 15 + i / 24 * 2;
                Vector3 way = Compass(angle), at = home;
                float far = 0.8f;
                while (far < 9f && Deep(home + way * far) < 0.01f) far += 0.1f;
                at = home + way * (far - 0.15f);
                if (far >= 9f || !Inside.Fits(Land(at.x, at.z) + Vector3.up * 0.05f)) continue;
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, angle, 0.5f);
                object made = Inside.Call("PaperBoat", "Fold", Me.Position + Me.Forward * 0.4f + Vector3.up * 0.8f, Quaternion.identity);
                var boat = (PaperBoat)made;
                boat.Take(Me);
                yield return Seconds(0.8f);
                Assert.That(HandItem.Current == boat, "The boat is not in the hand.");
                if (boat.HeldPrompt.StartsWith("Carry")) { boat.Drop(); Object.Destroy(boat.gameObject); continue; }
                tried++;
                yield return Press();
                yield return Seconds(9f);
                string state = Inside.Get(boat, "way").ToString();
                Vector3 p = boat.transform.position;
                float shallow = 9f;
                for (int k = 0; k < 12; k++) shallow = Mathf.Min(shallow, Deep(p + Compass(k * 30f) * 0.6f));
                bool puddle = Island.RiverFill < 0.3f && Island.WaterLevel(p.x, p.z, out WaterKind kind) > -99f && kind == WaterKind.River; // the river still sleeps: there the boat waits for it
                if (state != "Afloat" || Deep(p) < (puddle ? 0.03f : 0.2f) || Flat(p, Me.Position) < (puddle ? 0.6f : 1f) || !puddle && shallow < 0.02f) stranded += $"set from {Me.Position:F1} toward {angle}: {state}, {Deep(p):F2} m of water under it, {shallow:F2} m beside it, {Flat(p, Me.Position):F1} m away; ";
                Object.Destroy(boat.gameObject);
            }
            Assert.That(tried, Is.GreaterThanOrEqualTo(8), $"Only {tried} launches from {home:F1}.");
            Assert.That(stranded, Is.Empty, "A paper boat does not get away: " + stranded);
        }

        /// <summary>The string came down right through whoever pulled at it.</summary>
        [UnityTest]
        public IEnumerator TheStringOfAKiteGoesPastWhoeverStandsThere()
        {
            Progress.Load(new Progress.State { woken = { 0, 1, 2 } });
            bool reached = false;
            string through = "";
            foreach (KiteLine kite in All<KiteLine>())
            {
                Vector3 post = kite.transform.position;
                yield return Put(Land(post.x + 1.2f, post.z), 270f, 0.5f);
                yield return Until(() => (float)Inside.Get(kite, "fly") > 0.95f, 14f, "the kite to fly");
                foreach (float far in new[] { 0.5f, 0.8f, 1.2f })
                {
                    Vector3[] line = (Vector3[])Inside.Get(kite, "line");
                    Vector3 way = Vector3.ProjectOnPlane(line[2] - line[0], Vector3.up).normalized, at = post + way * far;
                    yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg, 0.4f);
                    yield return Press();
                    yield return Seconds(2f);
                    float nearest = 9f;
                    for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                    {
                        yield return null;
                        for (int i = 0; i < 40; i++)
                        {
                            Vector3 p = Vector3.Lerp(line[0], line[2], i / 39f);
                            float up = p.y - Me.Position.y;
                            if (up > 0.2f && up < 1.35f) { reached = true; nearest = Mathf.Min(nearest, Flat(p, Me.Position)); }
                        }
                    }
                    if (nearest < 0.24f) through += $"{kite.name} at {post:F0} from {far:F1} m: {nearest:F2} m; ";
                }
            }
            Assert.IsTrue(reached, "No string ever came down to body height.");
            Assert.That(through, Is.Empty, "A string runs through the explorer: " + through);
        }

        [UnityTest]
        public IEnumerator TheWheelbarrowStaysOutOfTheSea()
        {
            Vector3 shore = s_Sea;
            for (int i = 0; i < 80 && Deep(shore) > -0.2f; i++) shore += Compass(20f) * 0.5f;
            Assert.That(Deep(shore), Is.LessThanOrEqualTo(-0.2f), $"There is no beach north of {s_Sea} any more. Choose another spot for this test.");
            Barrow barrow = All<Barrow>().FirstOrDefault(b => b.Prompt.Contains("wheelbarrow"));
            Assert.IsNotNull(barrow, "The island has no wheelbarrow any more.");
            Vector3 at = shore + Compass(20f) * 1.5f;
            yield return Put(Land(at.x, at.z) + Compass(20f) * 2f, 200f, 0.2f); // so that the wheelbarrow wakes up
            barrow.transform.SetPositionAndRotation(Land(at.x, at.z), Quaternion.Euler(0f, 200f, 0f));
            Tell(barrow, "Here");
            yield return Seconds(0.3f);
            barrow.Interact(Me);
            yield return Seconds(0.6f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"The player should have the handles. {Where()}");
            float deepest = -1f, way = 0f;
            Vector3 from = barrow.transform.position;
            for (float t = 0f; t < 14f && Me.State == MoveState.Attached; t += Time.deltaTime)
            {
                Push(Compass(200f + 25f * Mathf.Sin(t * 0.9f)), true);
                yield return null;
                Vector3 wheel = barrow.transform.TransformPoint(new Vector3(0f, 0f, 0.7f));
                deepest = Mathf.Max(deepest, Deep(wheel));
                way = Mathf.Max(way, Flat(from, barrow.transform.position));
            }
            LetGo();
            Assert.That(way, Is.GreaterThan(1f), $"The wheelbarrow should have rolled toward the water, it moved {way:F2} m.");
            Assert.That(deepest, Is.LessThan(0.4f), $"The wheelbarrow went into the sea, where the water is {deepest:F2} m deep. {Where()}");
        }

        [UnityTest]
        public IEnumerator ASnowballSurvivesAStepWhileItIsPushed()
        {
            Vector3 spot = Land(-60f, -120f), top = Vector3.zero;
            for (int i = 0; i < 40; i++)
            {
                Vector3 p = Land(-60f + i % 8 * 12f, -120f + i / 8 * 12f);
                if (Deep(p) > -0.5f || Island.Normal(p.x, p.z).y < 0.97f || Physics.CheckSphere(p + Vector3.up * 2.2f, 2f, 1, QueryTriggerInteraction.Ignore)) continue;
                spot = p;
                break;
            }
            var step = GameObject.CreatePrimitive(PrimitiveType.Cube); // half a metre high, open to all sides
            step.transform.localScale = new Vector3(5f, 1f, 5f);
            step.transform.position = spot;
            top = spot + Vector3.up * 0.5f;
            yield return Put(top + Vector3.up * 0.05f + Vector3.back * 1.8f, 0f, 0.4f);
            Inside.Call("Snowball", "Begin", Me, top + Vector3.back * 0.9f);
            yield return Seconds(0.5f);
            Snowball ball = All<Snowball>().FirstOrDefault();
            Assert.IsNotNull(ball, "There should be a snowball in front of the player.");
            float fastest = 0f, high = ball.transform.position.y, lowest = high;
            for (float t = 0f; t < 4f && ball != null && ball.transform.position.z < spot.z + 3.6f; t += Time.deltaTime) // without snow under it a ball melts, so not much further
            {
                Push(Vector3.forward);
                yield return null;
                if (ball == null) break;
                lowest = ball.transform.position.y;
                fastest = Mathf.Max(fastest, (high - lowest) / Time.deltaTime);
                high = lowest;
            }
            LetGo();
            Assert.IsTrue(ball != null, "The snowball burst when it was pushed over a step of half a metre.");
            Assert.That(lowest, Is.LessThan(top.y), $"The snowball should have been pushed off the step, it is at {ball.transform.position}. {Where()}");
            Assert.That(fastest, Is.LessThan(9f), $"The snowball does not go down the step, it jumps: {fastest:F1} m/s.");
            Object.Destroy(step);
        }

        /// <summary>Open snow on a hillside, not too steep, and the way down.</summary>
        static void Slope(out Vector3 from, out Vector3 way)
        {
            from = way = Vector3.zero;
            for (int i = 0; i < 160 * 100 && way == Vector3.zero; i++)
            {
                Vector3 p = Land(-130f + i % 160 * 2f, 100f + i / 160 * 2f), n = Island.Normal(p.x, p.z), d = new Vector3(n.x, 0f, n.z);
                if (d.magnitude < 0.2f || d.magnitude > 0.36f || !(bool)Inside.Call("SnowPatch", "Snowy", p)) continue;
                d.Normalize();
                bool good = true;
                for (float m = -1f; m <= 9f && good; m += 1f)
                {
                    Vector3 q = p + d * m;
                    float up = Island.Normal(q.x, q.z).y;
                    good = up > 0.9f && up < 0.99f && !Physics.CheckSphere(Land(q.x, q.z) + Vector3.up * 1.6f, 1.1f, 1, QueryTriggerInteraction.Ignore);
                }
                if (good) { from = p; way = d; }
            }
            Assert.That(way, Is.Not.EqualTo(Vector3.zero), "The mountain has no open snowy slope any more. Choose other limits for this test.");
        }

        /// <summary>A guest put their snowball down on the mountain and turned round: it had rolled off, and they thought it was gone.</summary>
        [UnityTest]
        public IEnumerator ASnowballPutDownOnAHillsideStaysThere()
        {
            Slope(out Vector3 from, out Vector3 way);
            Vector3 along = new Vector3(way.z, 0f, -way.x), feet = from - along; // across the slope, as on a path
            yield return Put(Land(feet.x, feet.z), Quaternion.LookRotation(along).eulerAngles.y, 0.4f);
            Inside.Call("Snowball", "Begin", Me, from);
            yield return Seconds(1f);
            Snowball ball = All<Snowball>().FirstOrDefault();
            Assert.IsNotNull(ball, "There should be a snowball in front of the player.");
            Vector3 lies = ball.transform.position;
            yield return Press();
            yield return Until(() => Me.State == MoveState.Ground, 2f, "the player to let go of the snowball");
            yield return Seconds(2.5f);
            Assert.IsTrue(ball != null, "The snowball is gone although it was only put down.");
            Assert.That(Flat(ball.transform.position, lies), Is.LessThan(0.35f), $"A snowball that was put down at {from:F0} rolls away by itself.");
        }

        /// <summary>Asks somebody to do something with something. For what is nobody else's business.</summary>
        static object Let(object who, string what, params object[] with) =>
            who.GetType().GetMethod(what, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Invoke(who, with);

        static object Mood(Animal who, string state) =>
            System.Enum.Parse(who.GetType().GetNestedType("State", System.Reflection.BindingFlags.NonPublic), state);

        /// <summary>Petted on a bench, the cat went round somebody's legs up there, in the air, and its place on the bench was never free again.</summary>
        [UnityTest]
        public IEnumerator ACatThatWasPettedOnABenchComesDown()
        {
            yield return MeetAnimal("cat");
            Animal cat = WildlifeSystem.Current.Animals.First(a => a.Kind == "cat" && a.Present);
            Let(cat, "Enter", Mood(cat, "Groom"));
            cat.Feet.StandOn(cat.Position + Vector3.up * 0.42f);
            int perch = Enumerable.Range(0, Perches.Count).First(i => Perches.IsFree(i) && !Perches.IsTree(i));
            Perches.Take(perch);
            Inside.Set(cat, "_perch", perch);
            yield return Seconds(0.2f);
            m_Pet.Interact(Me);
            yield return Seconds(9f); // six of them are bliss
            float over = cat.Position.y - Island.Height(cat.Position.x, cat.Position.z);
            Assert.IsFalse(cat.Feet.Up, $"The cat is still on its bench, {over:F2} m over the grass. {Where()}");
            Assert.That(over, Is.LessThan(0.15f), $"The cat walks on air. {Where()}");
            Assert.That(Flat(cat.Position, Me.Position), Is.LessThan(1.7f), "It goes away instead of round somebody's legs.");
            Assert.IsTrue(Perches.IsFree(perch), "Its place on the bench stays taken for good.");
        }

        /// <summary>A film looks from far away, and whoever is far away goes home: after the whale had woken the dog at one's side was gone.</summary>
        [UnityTest]
        public IEnumerator TheDogWaitsForTheEndOfTheFilm()
        {
            yield return MeetAnimal("dog");
            Animal dog = WildlifeSystem.Current.Animals.First(a => a.Kind == "dog" && a.Present);
            Let(dog, "Enter", Mood(dog, "Follow"));
            Vector3 at = dog.Position;
            // Far from the lens nobody ranks it, and its slow clock ran on: when the film was over it was already late.
            dog.Detail = Detail.Hidden;
            typeof(Animal).GetField("_idle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(dog, 0.6f);
            Game.Enter(GameMode.Film);
            for (int i = 0; i < 12; i++) dog.Tick(0.1f);
            Game.Enter(GameMode.Play);
            dog.Tick(0.15f);
            Assert.That(Flat(dog.Position, at), Is.LessThan(0.5f), "The dog is gone when the film is over.");
            dog.Detail = Detail.Hidden;
            dog.Tick(1f);
            Assert.That(Flat(dog.Position, at), Is.GreaterThan(1f), "The dog never goes home. Then this test proves nothing.");
        }

        /// <summary>A snowball was rolled off the snow and let go on a meadow that falls eight degrees. The grass held it, the game went on waiting for it to roll, and
        /// nobody could ever take hold of it again.</summary>
        [UnityTest]
        public IEnumerator ASnowballThatGrassHoldsCanBeRolledAgain()
        {
            Vector3 at = Vector3.zero, up = Vector3.zero;
            for (int i = 0; i < 200 * 200 && up == Vector3.zero; i++)
            {
                Vector3 p = Land(-200f + i % 200 * 2f, -200f + i / 200 * 2f), d = Lean(p);
                if (p.y < 4f || d.magnitude < 0.130f || d.magnitude > 0.150f || (bool)Inside.Call("SnowPatch", "Snowy", p)) continue;
                Vector3 way = -d.normalized;
                bool good = true;
                for (float m = -3f; m <= 4f && good; m += 0.5f)
                {
                    Vector3 q = p + way * m;
                    float steep = Lean(q).magnitude;
                    good = steep > 0.125f && steep < 0.155f && !Physics.CheckSphere(Land(q.x, q.z) + Vector3.up * 1.6f, 1.2f, 1, QueryTriggerInteraction.Ignore);
                }
                if (good) { at = p; up = way; }
            }
            Assert.That(up, Is.Not.EqualTo(Vector3.zero), "The island has no open meadow of eight degrees any more. Choose other limits for this test.");
            yield return Put(at + Vector3.up * 0.05f, Quaternion.LookRotation(up).eulerAngles.y, 0.6f);
            Vector3 there = at + up * 0.8f;
            Inside.Call("Snowball", "Begin", Me, Land(there.x, there.z));
            yield return Seconds(0.8f);
            Snowball ball = All<Snowball>().Single();
            Push(up);
            yield return Seconds(1.2f);
            yield return Press(); // let go while it is moving
            LetGo();
            Assert.IsTrue((bool)Inside.Get(ball, "free"), "The ball does not roll on by itself, so this proves nothing.");
            yield return Seconds(4f);
            Assert.IsTrue(ball != null, "The snowball is gone.");
            Vector3 lies = ball.transform.position;
            yield return Seconds(1f);
            Assert.That(Flat(ball.transform.position, lies), Is.LessThan(0.05f), "The snowball still rolls after four seconds. Choose another place for this test.");
            Assert.IsTrue(ball.Available, $"A snowball lies still at {lies:F1}, where the meadow leans by {Lean(lies).magnitude:F3}, and nobody can roll it any more.");
        }

        // Which way the land leans, and how much: the sine of its angle.
        static Vector3 Lean(Vector3 p) { Vector3 n = Island.Normal(p.x, p.z); return new Vector3(n.x, 0f, n.z); }

        /// <summary>There could be five balls of snow, those of the snowmen among them. With the third snowman the first one lost its body before everybody's eyes.</summary>
        [UnityTest]
        public IEnumerator ASnowmanOutlivesTheNextOnes()
        {
            yield return Put(Land(31f, 227f) + Vector3.up * 0.05f, 0f, 1f); // level ground on the summit: on a slope a snowball rolls away
            Snowball Mine() => All<Snowball>().Single(b => b.Ridden);
            IEnumerator Free() { yield return Press(); yield return Until(() => Me.State == MoveState.Ground, 3f, "the player to let go of the snowball"); }

            Inside.Call("Snowball", "Begin", Me, Me.Position + Me.Forward);
            yield return Seconds(0.3f);
            Snowball body = Mine();
            Let(body, "Size", 0.6f);
            yield return Free();
            Inside.Call("Snowball", "Begin", Me, Me.Position - Me.Forward);
            yield return Seconds(0.3f);
            Snowball head = Mine();
            Let(head, "Size", 0.42f);
            Assert.IsTrue((bool)Let(head, "Stack", body), "The two balls do not become a snowman, so this proves nothing.");
            yield return Until(() => Me.State == MoveState.Ground, 3f, "the player to let go of the snowball");
            for (int k = 0; k < 14; k++)
            {
                Inside.Call("Snowball", "Begin", Me, Me.Position - Me.Forward);
                yield return Seconds(0.2f);
                Snowball ball = Mine();
                yield return Free();
                if (ball != null) ball.transform.position = Land(24f + k * 1.1f, 230f) + Vector3.up * 0.2f; // out of the way of the next
                yield return Seconds(0.1f);
                Assert.IsTrue(body != null && head != null, $"With {k + 1} more snowballs the snowman has lost its {(body == null ? "body" : "head")}.");
            }
            Assert.That(All<Snowball>().Length, Is.LessThan(16), "Snowballs are never cleared away.");
        }

        /// <summary>Whoever threw a snowball and bent down for the next one at once pulled the first one out of the air.</summary>
        [UnityTest]
        public IEnumerator AThrownSnowballFliesOnWhileTheNextOneIsMade()
        {
            yield return Put(Land(-14f, 252f) + Vector3.up * 0.05f, 0f, 1f);
            Inside.Call("SnowInHand", "Scoop", Me, Me.Position + Vector3.up);
            yield return Seconds(0.5f);
            HandItem first = HandItem.Current;
            GameInput.FakeUse = true;
            yield return Seconds(1f);
            GameInput.FakeUse = false;
            yield return Until(() => HandItem.Current == null, 1f, "the snowball to leave the hand");
            yield return Frames(2);
            Assert.IsTrue((bool)Inside.Get(first, "flying"), "The snowball does not fly, so this proves nothing.");
            Vector3 was = first.transform.position;
            Inside.Call("SnowInHand", "Scoop", Me, Me.Position + Vector3.up);
            Assert.IsNotNull(HandItem.Current, "Nobody can make a second snowball while the first one flies.");
            Assert.That(HandItem.Current, Is.Not.SameAs(first), "The snowball that was thrown is back in the hand.");
            Assert.That(Vector3.Distance(first.transform.position, was), Is.LessThan(0.01f), "The snowball that was thrown jumps through the air.");
            yield return Seconds(8f);
            Assert.That(UnityEngine.Object.FindObjectsByType<SnowInHand>(FindObjectsInactive.Include).Length, Is.EqualTo(1), "Every snowball that was ever thrown stays somewhere.");
        }

        /// <summary>When forty-eight paper lanterns were in the air, the crate still offered another one, the hand reached out for it, and nothing happened. For a minute.</summary>
        [UnityTest]
        public IEnumerator TheLanternCrateAlwaysAnswers()
        {
            Clock.Hour = 21.5f;
            SkyLanterns crate = Nearest<SkyLanterns>(Land(3f, -243f));
            yield return Put(crate.transform.position + Vector3.back * 1.4f + Vector3.up * 0.1f, 0f, 1f);
            object sky = Inside.Call("LanternSky", "Here"), line = Inside.Get(Hud.Screen, "hint");
            int Lit() => ((IEnumerable)Inside.Get(sky, "all")).Cast<object>().Count(l => (bool)Inside.Get(l, "On"));
            int own = 0;
            for (; own < 30; own++)
            {
                Let(line, "Say", null, 0f);
                int had = Lit();
                Inside.Do(crate, "Light");
                if (Lit() == had) break;
                yield return Seconds(1.5f);
            }
            Assert.That(Lit(), Is.EqualTo(48), "The sky does not get full, so this proves nothing.");
            Assert.That(own, Is.GreaterThan(5), "Those who answer leave no room for the player's own lanterns.");
            Assert.IsTrue((bool)Inside.Get(line, "Busy") && ((string)Inside.Get(line, "wish")).StartsWith("The sky is full"), $"After {own} lanterns the crate no longer answers, and nobody says why.");
        }

        /// <summary>Whatever rolled more than forty metres away stopped dead in mid-roll, on the slope, and still sat there when somebody came after it.</summary>
        [UnityTest]
        public IEnumerator WhatRollsAwayRollsToItsEnd()
        {
            Pushable pumpkin = All<Pushable>().Where(p => p.name == "runaway pumpkin").OrderBy(p => p.transform.position.x).First();
            Vector3 lay = pumpkin.transform.position;
            yield return Put(Land(lay.x - 1f, lay.z) + Vector3.up * 0.05f, 90f, 1f);
            var body = pumpkin.GetComponent<Rigidbody>();
            Inside.Do(pumpkin, "Shove");
            yield return Seconds(0.3f);
            Assert.That(body.linearVelocity.magnitude, Is.GreaterThan(0.8f), "The pumpkin does not roll, so this proves nothing.");
            yield return Put(Land(100f, -112f) + Vector3.up * 0.05f, 0f, 0f);
            float last = body.linearVelocity.magnitude, fastest = last;
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                yield return null;
                if (body.isKinematic) { Assert.That(last, Is.LessThan(0.3f), $"The pumpkin stops dead at {last:F1} m/s, only because nobody is near."); break; }
                last = body.linearVelocity.magnitude;
                fastest = Mathf.Max(fastest, last);
            }
            yield return Until(() => body.isKinematic, 70f, "the pumpkin to sleep at last, far away from everybody");
        }

        /// <summary>Ten loops counted only when the kite flew straight on for a while afterwards, a stone only when it sank, a snowball only when it burst.</summary>
        [UnityTest]
        public IEnumerator ARecordIsARecordHoweverItEnds([Values("a stone on the other bank", "a kite taken down", "a kite that falls", "a snowball put down", "a snowball that melts", "a snowball in the menu", "a snowball of an old journey")] string what)
        {
            float Best(string of) => (float)Inside.Call("PersonalBest", "Of", of);
            if (what.StartsWith("a stone"))
            {
                Vector3 bank = Land(52f, -24f);
                yield return Put(bank + Vector3.up * 0.05f, 0f, 0.5f);
                var stone = (SkipStone)Inside.Call("SkipStone", "Make", All<StoneSkipper>().First(), 1);
                Let(stone, "Thrown", bank + Vector3.up, Vector3.forward);
                Inside.Set(stone, "skips", 7);
                Let(stone, "Stay", bank + Vector3.forward * 5f);
                Assert.That(Best("skip"), Is.EqualTo(7f), "A stone that skips seven times and reaches the other bank does not count.");
            }
            else if (what.StartsWith("a kite"))
            {
                SwallowKite kite = Nearest<SwallowKite>(Land(-99f, -167f));
                Vector3 at = kite.transform.position - kite.transform.forward * 1.2f;
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, kite.transform.eulerAngles.y, 1f);
                kite.Interact(Me);
                yield return Until(() => Me.State == MoveState.Attached, 3f, "the player to take the strings");
                yield return Seconds(1f);
                Inside.Set(kite, "loops", 9);
                Inside.Set(kite, "spread", 0f);
                if (what == "a kite taken down") yield return Press(); else Let(kite, "Plop", (Vector3)Inside.Get(kite, "at"), false);
                yield return Seconds(1f);
                Assert.That(Best("loops"), Is.EqualTo(9f), $"Nine loops do not count for {what}.");
            }
            else
            {
                yield return Put(Land(31f, 227f) + Vector3.up * 0.05f, 0f, 1f); // level ground on the summit: on a slope it would roll on
                Inside.Call("Snowball", "Begin", Me, Me.Position + Me.Forward);
                yield return Seconds(0.6f);
                Let(All<Snowball>().Single(), "Size", 0.9f);
                if (what.EndsWith("menu"))
                {
                    Game.Enter(GameMode.Paused);
                    yield return Frames(4); // time comes to a halt within a few pictures
                    Assert.That(Best("snowball"), Is.EqualTo(1.8f).Within(0.05f), "Whoever goes home with the hands on their biggest snowball finds nothing of it on the notice board.");
                    Game.Enter(GameMode.Play);
                    yield break;
                }
                if (what.EndsWith("journey"))
                {
                    Assert.That(Me.State, Is.EqualTo(MoveState.Attached), "Nobody holds the snowball, so this proves nothing.");
                    Progress.Clear();
                    yield return Seconds(0.5f);
                    Assert.That(Best("snowball"), Is.EqualTo(0f), "A new journey begins with the biggest snowball of the old one.");
                    yield break;
                }
                if (what.EndsWith("melts")) Let(All<Snowball>().Single(), "Size", 0.5f);
                yield return Press();
                yield return Until(() => Me.State == MoveState.Ground, 3f, "the player to let go of the snowball");
                yield return Seconds(1f);
                Assert.That(Best("snowball"), Is.EqualTo(1.8f).Within(0.05f), $"The biggest one is not remembered: {what}.");
            }
        }

        /// <summary>The bucket hung at the bottom of the well, and as soon as somebody was nine metres away it hung at the top.</summary>
        [UnityTest]
        public IEnumerator TheBucketComesUpWhenNobodyLooks()
        {
            WellCrank well = All<WellCrank>().Single();
            float Down() => (float)Inside.Get(well, "down");
            Vector3 at = well.transform.position;
            yield return Put(Land(at.x + 12f, at.z) + Vector3.up * 0.05f, 270f, 1.5f);
            Inside.Set(well, "down", (float)Inside.Get(well, "depth"));
            yield return Seconds(1.5f);
            Assert.That(Down(), Is.GreaterThan(1f), "Before somebody's eyes the bucket is suddenly at the top of the well.");
            yield return Put(Land(at.x + 12f, at.z) + Vector3.up * 0.05f, 90f, 1.5f);
            yield return Until(() => Down() == 0f, 3f, "the bucket to be wound up behind somebody's back");
        }

        /// <summary>A guest leaned on the railing of the mountain trail and began to roll a snowball. It appeared behind the railing, and pulled them through it.</summary>
        [UnityTest]
        public IEnumerator ASnowballMadeAtARailingStaysOnThisSide()
        {
            Vector2[] rail = { new Vector2(-18.23f, 263.48f), new Vector2(-17.95f, 265.47f), new Vector2(-17.9f, 267.49f), new Vector2(-17.85f, 269.52f), new Vector2(-17.53f, 271.5f) };
            float Rail(float z) { for (int i = 1; i < rail.Length; i++) if (z < rail[i].y) return Mathf.LerpUnclamped(rail[i - 1].x, rail[i].x, (z - rail[i - 1].y) / (rail[i].y - rail[i - 1].y)); return rail[4].x; }
            Vector3 feet = Land(Rail(267.5f) + 0.42f, 267.5f) + Vector3.up * 0.05f;
            Assert.That(Physics.Raycast(feet + Vector3.up * 0.6f, Vector3.left, out RaycastHit hit, 0.8f, 1) && Mathf.Abs(hit.point.x - Rail(267.5f)) < 0.15f, "The railing beside the snowmen stands somewhere else now.");
            // against the railing, along it one way and the other, and away from it: there whoever pushes has to get between the two
            foreach (var (to, side) in new[] { (270f, 80f), (270f, -80f), (90f, 0f), (90f, 75f), (90f, -75f) })
            {
                yield return Put(feet, 270f, 0.5f);
                Inside.Call("SnowInHand", "Scoop", Me, Me.Position + Vector3.up);
                yield return Seconds(0.7f);
                yield return Press();
                Snowball ball = null;
                float body = 9f, round = 9f, went = 0f;
                int pushed = 0;
                Vector3 last = Vector3.zero;
                for (float t = 0f; t < 6f && Mathf.Abs(Me.Position.z - 267.5f) < 3.5f; t += Time.deltaTime)
                {
                    // From the press on: nobody waits until the hands are on it. Away from the railing first and then along it: there is only room to swing round
                    // the ball when it has rolled a little, and whoever pulls straight back lets go of it.
                    Push(Compass(to + side * (to < 180f ? Mathf.Clamp01(t - 2.2f) : Mathf.Sin(t * 1.6f))));
                    yield return null;
                    if (ball == null)
                    {
                        if (last != Vector3.zero || t > 0.6f) break; // it burst, or it never came
                        ball = All<Snowball>().FirstOrDefault(b => b.Ridden);
                        if (ball == null) continue;
                        last = ball.transform.position;
                    }
                    if (Me.State != MoveState.Attached) break;
                    pushed++;
                    Vector3 p = ball.transform.position;
                    body = Mathf.Min(body, Me.Position.x - Rail(Me.Position.z));
                    round = Mathf.Min(round, p.x - Rail(p.z));
                    went += Flat(p, last);
                    last = p;
                }
                LetGo();
                Assert.That(last, Is.Not.EqualTo(Vector3.zero), $"Somebody who leans on a railing in the snow cannot make a snowball there. {Where()}");
                Debug.Log($"HandsTests: beside the railing, pushing {to:F0} {side:+0;-0;0} degrees, the explorer came as near as {body:F2} m, the middle of the snowball {round:F2} m, and it rolled {went:F1} m in {pushed} pictures");
                Assert.That(pushed, Is.GreaterThan(15), $"The snowball got away at once when it was pushed toward {to:F0}, so this proves nothing. {Where()}");
                if (to < 180f) Assert.That(went, Is.GreaterThan(0.8f), $"The snowball stays where it is although somebody pushes it away from the railing. {Where()}");
                Assert.That(body, Is.GreaterThan(0.05f), $"The explorer was pushed through the railing. {Where()}");
                Assert.That(round, Is.GreaterThan(0f), $"The snowball went through the railing. {Where()}");
                if (ball != null) Object.Destroy(ball.gameObject);
                yield return Seconds(0.3f);
            }
        }

        [UnityTest]
        public IEnumerator ASnowballIsPushedDownhillWithoutHopping()
        {
            Slope(out Vector3 from, out Vector3 way);
            Vector3 feet = from - way;
            yield return Put(Land(feet.x, feet.z), Quaternion.LookRotation(way).eulerAngles.y, 0.4f);
            Inside.Call("Snowball", "Begin", Me, from);
            yield return Seconds(0.6f);
            Snowball ball = All<Snowball>().FirstOrDefault();
            Assert.IsNotNull(ball, "There should be a snowball in front of the player.");
            float worst = 0f, gone = 0f;
            int hops = 0;
            Vector3 last = ball.transform.position;
            for (float t = 0f; t < 3.5f && ball != null && Me.State == MoveState.Attached; t += Time.deltaTime)
            {
                Push(way);
                yield return null;
                if (ball == null) break;
                Vector3 now = ball.transform.position;
                float r = (float)Inside.Get(ball, "r"), ground = Island.Height(now.x, now.z);
                worst = Mathf.Max(worst, Mathf.Abs(now.y - r - ground));
                if (now.y > last.y + 0.02f && ground < Island.Height(last.x, last.z)) hops++;
                gone += Flat(now, last);
                last = now;
            }
            LetGo();
            Assert.IsTrue(ball != null, $"The snowball burst while it was pushed down a slope at {from:F0}.");
            Assert.That(gone, Is.GreaterThan(3f), $"The snowball should have been pushed down the slope at {from:F0}. {Where()}");
            Assert.That(hops, Is.EqualTo(0), $"The snowball hopped on the slope at {from:F0}.");
            Assert.That(worst, Is.LessThan(0.2f), $"The snowball was {worst:F2} m off the ground on the slope at {from:F0}.");
        }

        [UnityTest]
        public IEnumerator ABigSnowballNeedsSolidGround()
        {
            // in the sea
            float level = Island.WaterLevel(s_Sea.x, s_Sea.z, out _);
            yield return Put(new Vector3(s_Sea.x, level - 1.1f, s_Sea.z), 200f, 1f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"In deep water the player has to swim. {Where()}");
            yield return Refuses("swimming in the sea");

            // on something high above the land, as on the back of the whale
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Vector3 spot = Land(-60f, -120f);
            deck.transform.localScale = new Vector3(6f, 1f, 6f);
            deck.transform.position = spot + Vector3.up * 14f;
            yield return Put(deck.transform.position + Vector3.up * 0.55f, 0f, 0.8f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"The player should stand on the deck. {Where()}");
            yield return Refuses("standing 14 m above the land");
            Object.Destroy(deck);
            HandItem.PutAway();

            // and where it is allowed
            yield return Put(spot, 0f, 0.8f);
            Inside.Call("SnowInHand", "Scoop", Me, Me.Position + Vector3.up);
            yield return Seconds(0.7f);
            yield return Press();
            yield return Seconds(0.4f);
            Assert.That(All<Snowball>().Length, Is.EqualTo(1), $"On the ground the button should turn the handful of snow into a ball that rolls. {Where()}");
        }

        IEnumerator Refuses(string where)
        {
            if (HandItem.Current == null) Inside.Call("SnowInHand", "Scoop", Me, Me.Position + Vector3.up);
            yield return Seconds(0.7f);
            Assert.IsNotNull(HandItem.Current, $"The player should hold some snow while {where}.");
            yield return Press();
            yield return Seconds(0.4f);
            Assert.That(All<Snowball>().Length, Is.EqualTo(0), $"A ball of snow began to roll while {where}. {Where()}");
            Assert.IsNotNull(HandItem.Current, $"The snow should still be in the hand while {where}.");
        }
    }
}
