using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Stillwind
{
    /// <summary>What whoever plays has before their eyes: the explorer, and not a wall, a wheel or the back of somebody's head. All of this was wrong once,
    /// and no test had noticed.</summary>
    public sealed class ViewTests : PlayTest
    {
        /// <summary>Looks after everything has moved and the lens stands where it stands in the picture.</summary>
        [DefaultExecutionOrder(20000)]
        sealed class Watch : MonoBehaviour
        {
            public Action Look;
            void LateUpdate() => Look?.Invoke();
        }
        static Watch Looking(Action look)
        {
            var w = new GameObject("Watch").AddComponent<Watch>();
            w.Look = look;
            return w;
        }

        /// <summary>What one really sees of a thing, as a wall for rays. The solid shapes are simpler than the picture, and the lens only knows those.</summary>
        static GameObject Picture(Transform thing, params string[] stuff)
        {
            var all = new GameObject("Picture");
            foreach (var f in thing.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null || f.name.StartsWith("col_") || !f.TryGetComponent(out MeshRenderer r) || !r.enabled) continue;
                var tris = Enumerable.Range(0, Mathf.Min(f.sharedMesh.subMeshCount, r.sharedMaterials.Length)).Where(i => r.sharedMaterials[i] != null && stuff.Any(r.sharedMaterials[i].name.StartsWith)).SelectMany(i => f.sharedMesh.GetTriangles(i)).ToArray();
                if (tris.Length == 0) continue;
                var g = new GameObject(f.name) { layer = Seen };
                g.transform.SetParent(all.transform);
                g.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                g.transform.localScale = f.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = f.sharedMesh.vertices, triangles = tris };
            }
            Assert.That(all.transform.childCount, Is.GreaterThan(0), $"Nothing of {thing.name} is made of {string.Join(" or ", stuff)}.");
            Physics.SyncTransforms();
            return all;
        }
        const int Seen = 31;

        /// <summary>At least two of head, chest and hips lie behind it.</summary>
        static bool Covered()
        {
            Vector3 eye = Cam.Rig.Camera.transform.position;
            return new[] { Me.Head.position, Me.Position + Vector3.up, Me.Position + Vector3.up * 0.6f }.Count(p => Physics.Linecast(eye, p, 1 << Seen)) >= 2;
        }

        static float Yaw(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;

        /// <summary>The outer stair of the lighthouse: 0 at the foot, 1 at the gallery.</summary>
        static Vector3 Stair(Transform tower, float k)
        {
            float a = (-90f + 690f * k) * Mathf.Deg2Rad, r = 3.25f + Mathf.Pow(Mathf.Max(1f - k, 0f), 1.25f);
            return tower.TransformPoint(-r * Mathf.Cos(a), 20f * k, -r * Mathf.Sin(a));
        }

        /// <summary>A guest gave up on this stair: the view turned while they climbed, and one button led them against the wall.</summary>
        [UnityTest]
        public IEnumerator OneButtonIsEnoughForTheStairOfTheLighthouse([Values(false, true)] bool calm)
        {
            bool before = Comfort.CalmCamera;
            Comfort.CalmCamera = calm; // round and round goes the view with the climber, and some get dizzy
            try { yield return Climb(calm); }
            finally { Comfort.CalmCamera = before; }
        }

        static IEnumerator Climb(bool calm)
        {
            Transform tower = LandmarkSite.Of(Landmark.Lighthouse).transform;
            Vector3 foot = Stair(tower, 0.04f);
            yield return Put(foot + Vector3.up * 0.25f, Yaw(Stair(tower, 0.05f) - foot), 1f);
            float hidden = 0f, t = 0f, fastest = 0f, swung = 0f;
            int cuts = 0;
            Vector3 was = Cam.Rig.Camera.transform.forward;
            GameObject wall = Picture(tower, "plaster", "stone", "paint_coral", "wood");
            Watch eye = Looking(() =>
            {
                if (LensCheck.Unseen() != null || Covered()) hidden += Time.deltaTime;
                if (t > 1f) fastest = Mathf.Max(fastest, Flat(Me.Velocity, Vector3.zero));
                float by = Vector3.Angle(was, was = Cam.Rig.Camera.transform.forward);
                if (by > 9f) cuts++; else if (by > 0.1f) swung += by;
            });
            for (; t < 40f && Me.Position.y - tower.position.y < 19.4f; t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; yield return null; }
            LetGo();
            Object.Destroy(eye.gameObject);
            Object.Destroy(wall);
            Debug.Log($"ViewTests: hidden {hidden:F2} of {t:F1} s on the stair, at most {fastest:F1} m/s, turned {swung:F0} degrees and cut {cuts} times{(calm ? " with less camera movement" : "")}");
            Assert.That(Me.Position.y - tower.position.y, Is.GreaterThan(19.3f), $"Holding one button for {t:F0} s does not lead up the stair. {Where()}");
            Assert.That(hidden, Is.LessThan(1f), $"On the {t:F0} s up the stair the explorer cannot be seen for {hidden:F1} s.");
            Assert.That(fastest, calm ? Is.LessThan(2.7f) : Is.GreaterThan(3f), $"Up the stair at {fastest:F1} m/s {(calm ? "with" : "without")} less camera movement.");
            if (calm) Assert.That(swung < 45f && cuts < 14, $"With less camera movement the view turns {swung:F0} degrees by itself on the way up, and cuts {cuts} times.");
        }

        [UnityTest]
        public IEnumerator WhoeverLeapsFromTheGalleryLooksWhereTheyFly()
        {
            Transform tower = LandmarkSite.Of(Landmark.Lighthouse).transform;
            Vector3 at = Stair(tower, 1f);
            float outward = Yaw(at - tower.position), most = 0f;
            yield return Put(at + Vector3.up * 0.1f, outward, 1f);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; yield return null; }
            GameInput.FakeJump = true;
            yield return Frames(3);
            GameInput.FakeJump = false;
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                GameInput.FakeMove = Vector2.up;
                yield return null;
                most = Mathf.Max(most, Mathf.Abs(Mathf.DeltaAngle(outward, Cam.Rig.Yaw)));
            }
            LetGo();
            Assert.That(Flat(Me.Position, tower.position), Is.GreaterThan(5f), $"Nobody gets over the railing of the gallery. {Where()}");
            Assert.That(most, Is.LessThan(40f), $"In the leap the view swings round by {most:F0} degrees. {Where()}");
        }

        [UnityTest]
        public IEnumerator WhoeverIsThrownUpByAToadstoolStaysInThePicture()
        {
            var caps = All<BounceMushroom>().OrderBy(m => Flat(m.Top, Island.Place("giant_tree"))).Take(3).ToArray();
            foreach (BounceMushroom cap in caps)
                for (int yaw = 0; yaw < 360; yaw += 120)
                {
                    int all = 0, gone = 0, cut = 0;
                    float highest = 0f;
                    string first = "", way = "";
                    yield return Put(cap.Top + new Vector3(0.05f, 2.5f, 0f), yaw, 0f); // whoever drops onto it is thrown three times, each time higher
                    Watch eye = Looking(() =>
                    {
                        all++;
                        float middle = Cam.Rig.Camera.WorldToViewportPoint(Me.Position + Vector3.up * 0.75f).y, head = Cam.Rig.Camera.WorldToViewportPoint(Me.Position + Vector3.up * 1.5f).y;
                        if (gone < 9 && all % 2 == 0) way += $"{all / 30f:F2} s {Me.State} {(Me.Position - cap.Top).ToString("F1")} {Me.Velocity.ToString("F1")} reach {Inside.Get(Cam.Rig, "m_Reach"):F1}; ";
                        if ((middle < 0f || middle > 1f) && gone++ == 0) first = $"First {all / 30f:F1} s after the start, at {middle:F2} of its height, at {Me.Velocity.y:F1} m/s. {LensCheck.Moment()}";
                        if (head > 1.02f) cut++;
                        highest = Mathf.Max(highest, Me.Position.y - cap.Top.y);
                    });
                    yield return Seconds(7f);
                    Object.Destroy(eye.gameObject);
                    Debug.Log($"ViewTests: toadstool {cap.Top}, looking {yaw}: up {highest:F1} m, gone {gone}, head cut {cut} of {all}");
                    Assert.That(highest, Is.GreaterThan(8f), $"The toadstool at {cap.Top} throws nobody up as high as it should.");
                    Assert.That(gone, Is.Zero, $"On the toadstool at {cap.Top}, looking {yaw}, the explorer is out of the picture {gone} of {all} times. {first} The way there: {way}");
                    Assert.That(cut, Is.LessThan(all / 10), $"On the toadstool at {cap.Top}, looking {yaw}, the head is cut off {cut} of {all} times.");
                }
        }

        /// <summary>The view turned aside to show the hands in the snow, and whoever wanted to throw the ball at something had to look for it again.</summary>
        [UnityTest]
        public IEnumerator WhoeverMakesASnowballStillLooksWhereTheyLooked()
        {
            yield return Put(Land(35f, 212f), 90f);
            yield return Until(() => Interactor.Target is SnowPatch, 3f, "a snowball to be offered");
            float before = Cam.Rig.Yaw;
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
            yield return Until(() => HandItem.Current is SnowInHand, 3f, "the snowball in the hand");
            yield return Seconds(1.5f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before, Cam.Rig.Yaw)), Is.LessThan(5f), "The view has turned away while a snowball was made.");
        }

        /// <summary>The solid trunk was wider open than the bark, so one stood half inside the wood and the lens looked right through it.</summary>
        [UnityTest]
        public IEnumerator InTheHollowOfTheOldTreeOneSeesTheExplorer()
        {
            GameObject bark = Picture(LandmarkSite.Of(Landmark.GiantTree).transform, "bark", "wood");
            // The seed is tested separately below and only has a collider in this copy if it uses wood or bark.
            Transform husk = bark.transform.Find("heart");
            if (husk != null) Object.DestroyImmediate(husk.gameObject);
            Assert.That(bark.transform.childCount, Is.Positive, "No bark remains to test in the hollow.");
            for (int turn = 0; turn < 360; turn += 45)
            {
                yield return Put(new Vector3(-213.4f, 28.78f, 39.55f), turn, 1f);
                Assert.IsNull(LensCheck.Unseen(), $"In the hollow, looking {turn}: {LensCheck.Unseen()}. {LensCheck.Moment()}");
                Assert.IsFalse(Covered(), $"In the hollow, looking {turn}, the bark hides the explorer. {LensCheck.Moment()}");
            }
            // a hand on the seed turns the view to the nearest lost light, past the bark
            yield return Put(new Vector3(-213.15f, 28.78f, 39.47f), 286f, 1f);
            HeartSeed seed = All<HeartSeed>().Single();
            Assert.IsTrue(seed.Available, "The seed does not wait for a hand.");
            float hidden = 0f, before = Cam.Rig.Yaw, torn = 0f, faced = 0f, high = 0f;
            MonoBehaviour fade = All<MonoBehaviour>().Single(m => m.GetType().Name == "SeedFade");
            var tree = (GiantTree)LandmarkSite.Of(Landmark.GiantTree);
            float[] rest = tree.Wisps.Select(w => ((Vector3)Inside.Get(w, "At")).y).ToArray();
            var heart = new GameObject("Heart").AddComponent<MeshCollider>();
            heart.gameObject.layer = 2;
            MeshFilter look = fade.GetComponentsInChildren<MeshFilter>().OrderByDescending(f => f.sharedMesh.vertexCount).First();
            heart.sharedMesh = look.sharedMesh;
            bool Before(Vector3 lens, Vector3 p) => heart.Raycast(new Ray(lens, p - lens), out _, (p - lens).magnitude);
            Watch eye = Looking(() =>
            {
                if (LensCheck.Unseen() != null || Covered()) hidden += Time.deltaTime;
                heart.transform.SetPositionAndRotation(look.transform.position, look.transform.rotation);
                heart.transform.localScale = look.transform.lossyScale;
                Physics.SyncTransforms();
                Vector3 lens = Cam.Rig.Camera.transform.position;
                float left = (float)Inside.Get(fade, "Left");
                bool shown = (bool)Inside.Get(Cam.Rig, "Shows") && ((Vector3)Inside.Get(Cam.Rig, "Shown") - look.transform.position).sqrMagnitude < 1f;
                if (shown && left < 0.95f && (lens - look.transform.position).magnitude > 1.2f) torn += Time.deltaTime;
                if (!shown && left > 0.5f && Before(lens, Me.Head.position) && Before(lens, Me.Position + Vector3.up)) faced += Time.deltaTime;
                for (int i = 0; i < rest.Length; i++) high = Mathf.Max(high, ((Vector3)Inside.Get(tree.Wisps[i], "At")).y - rest[i]);
            });
            yield return Until(() => Interactor.Target == (Interactable)seed, 5f, "the hand on the seed to be offered");
            GameInput.FakeInteract = true;
            yield return Frames(3);
            GameInput.FakeInteract = false;
            yield return Seconds(1f);
            Inside.Do(tree, "Stir"); // now and then the tree stirs in its sleep, and its lights leapt low instead of high
            // somebody impatient touches the seed again and again. Each time the lights began to wait anew, and none ever leapt
            for (float t = 0f; t < 5.5f; t += Time.deltaTime) { GameInput.FakeInteract = t < 4f && Mathf.Repeat(t, 0.8f) < 0.1f; yield return null; }
            GameInput.FakeInteract = false;
            Object.Destroy(eye.gameObject);
            Object.Destroy(heart.gameObject);
            Object.Destroy(bark);
            Debug.Log($"ViewTests: hidden {hidden:F2} s while the view turned to the light; the seed torn for {torn:F2} s, before the face for {faced:F2} s, the light {high:F1} m high");
            Assert.That(high, Is.GreaterThan(14f), $"No light leaps over the crowns when the seed is touched, only {high:F1} m. From the hollow nobody sees that.");
            Assert.That(torn, Is.LessThan(0.2f), $"While it is looked at, the seed has holes for {torn:F2} s.");
            Assert.That(faced, Is.LessThan(0.35f), $"The seed hides the explorer for {faced:F2} s.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before, Cam.Rig.Yaw)), Is.GreaterThan(60f), $"The view does not turn to a light that waits behind. {Where()}");
            Assert.That(hidden, Is.LessThan(0.1f), $"While the view turns, the explorer is hidden for {hidden:F2} s.");
        }

        [UnityTest]
        public IEnumerator TheViewTurnsToSomethingFarBehindUntilItIsTouched()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Vector3 behind = Me.Position + Compass(170f) * 60f;
            Cam.Rig.Toward(behind, 2.5f);
            yield return Seconds(2.6f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(Cam.Rig.Yaw, 170f)), Is.LessThan(25f), $"What lies behind does not come into the picture. {Where()}");
            Cam.Rig.Toward(Me.Position + Compass(-10f) * 60f, 2.5f);
            yield return Seconds(0.4f);
            GameInput.FakeLook = new Vector2(1f, 0f);
            yield return Seconds(0.2f);
            GameInput.FakeLook = null;
            yield return Seconds(0.3f);
            float left = Cam.Rig.Yaw;
            yield return Seconds(1.5f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(left, Cam.Rig.Yaw)), Is.LessThan(6f), $"The view goes on turning although somebody has taken hold of it. {Where()}");
        }

        /// <summary>People stop neither the explorer nor the lens, so a bald head filled the picture.</summary>
        [UnityTest]
        public IEnumerator SomebodyRightBeforeTheLensFadesAway()
        {
            Type fade = Inside.Class("PersonFade");
            float Left(Villager v) => (float)Inside.Get(v.GetComponentInChildren(fade), "Left");
            int seen = 0;
            foreach (Villager v in All<Villager>().OrderBy(x => x.name))
                for (int k = 0; k < 8 && seen < 6; k++)
                {
                    Vector3 way = Compass(k * 45f), feet = v.transform.position + way * 4.5f;
                    feet.y = Island.Height(feet) + 0.05f;
                    if (Boards(new Vector3(feet.x, v.transform.position.y, feet.z), out float floor)) feet.y = floor + 0.05f;
                    if (Mathf.Abs(feet.y - v.transform.position.y) > 0.4f || !Inside.Fits(feet) || WaterSurface.Depth(feet) > 0.3f) continue;
                    yield return Put(feet, k * 45f, 0.1f);
                    Inside.Set(Cam.Rig, "m_Pitch", -7f);
                    yield return Seconds(0.6f);
                    Vector3 lens = Cam.Rig.Camera.transform.position - v.transform.position;
                    if (new Vector2(lens.x, lens.z).magnitude > 0.4f || lens.y < 0.3f || lens.y > 1.4f) continue;
                    seen++;
                    Assert.That(Left(v), Is.LessThan(0.4f), $"{v.name} stands in the lens and is still drawn. {LensCheck.Moment()}");
                    yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1.2f);
                    Assert.That(Left(v), Is.EqualTo(1f).Within(0.01f), $"{v.name} does not come back after the lens has gone.");
                }
            Assert.That(seen, Is.GreaterThan(1), "The lens never came close to anybody, so this proves nothing.");
        }

        /// <summary>A telescope lends its view to the camera for one picture at a time. Robots had photographed the explorer from outside instead, in the black circle, and nobody
        /// knew whether a player would see that as well. So this looks where the camera stands at the moment at which a picture is really drawn.</summary>
        [UnityTest]
        public IEnumerator ThroughATelescopeOneSeesFarAway()
        {
            Clock.Paused = true;
            Telescope scope = All<Telescope>().OrderBy(s => Flat(s.transform.position, new Vector3(-5.4f, 0f, 93.8f))).First();
            Vector3 behind = scope.transform.position - scope.transform.forward * 1.1f;
            yield return Put(Land(behind.x, behind.z) + Vector3.up * 0.05f, scope.transform.eulerAngles.y, 1f);
            Camera eye = Camera.main;
            var paper = new RenderTexture(320, 200, 24);
            var small = new RenderTexture(32, 32, 24);
            Camera other = new GameObject("Before the telescope").AddComponent<Camera>();
            other.enabled = false;
            other.cullingMask = 0;
            other.targetTexture = small;
            Watch early = Looking(other.Render); // a separate context after the telescope has borrowed the view
            RenderTexture usual = eye.targetTexture;
            int drawn = 0, outside = 0, before = -1, missed = 0;
            void Finished(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
            {
                if (cameras.Contains(other) && !cameras.Contains(eye)) before = Time.frameCount;
            }
            float last = 180f;
            string first = null;
            void See(ScriptableRenderContext context, Camera c)
            {
                if (c != eye || !(bool)Inside.Get(scope, "looking")) return;
                drawn++;
                if (before != Time.frameCount) missed++;
                float off = (c.transform.position - scope.transform.position).magnitude;
                last = c.fieldOfView; // it begins wide and draws together
                if (off < 2f) return;
                outside++;
                first ??= $"in picture {drawn} the lens stands {off:0.0} m away";
            }
            RenderPipelineManager.endContextRendering += Finished;
            RenderPipelineManager.beginCameraRendering += See;
            eye.targetTexture = paper; // so that it draws in every frame, as in a window
            try
            {
                scope.Interact(Me);
                yield return Until(() => (bool)Inside.Get(scope, "looking"), 6f, "somebody to look through the telescope");
                yield return Seconds(1.5f);
                Debug.Log($"telescope: {drawn} pictures, {outside} of them from outside{(first != null ? ", " + first : "")}");
                Assert.That(drawn, Is.GreaterThan(20), "Too few pictures were drawn, so this test looks at nothing.");
                Assert.That(missed, Is.Zero, "The small camera did not finish before every picture.");
                Assert.That(outside, Is.EqualTo(0), $"Through the telescope one sees the explorer from outside: {first}.");
                Assert.That(last, Is.LessThan(20f), "The telescope does not bring anything closer.");
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= See;
                RenderPipelineManager.endContextRendering -= Finished;
                early.enabled = false;
                Object.Destroy(early.gameObject);
                eye.targetTexture = usual;
                other.targetTexture = null;
                Object.Destroy(other.gameObject);
                Object.Destroy(small);
                Object.Destroy(paper);
            }
        }

        /// <summary>The roughness on the edges of the clouds is measured from two resting points, which take turns to follow the lens every 18 seconds. After a cut to a
        /// far place they were left behind, and until then every cloud looked as if somebody had combed it.</summary>
        [UnityTest]
        public IEnumerator AfterACutTheCloudsKeepTheirEdges()
        {
            Clock.Paused = true;
            yield return Put(Land(6f, -240f), 0f, 1.5f);
            yield return Put(Land(24f, 216f), 0f, 0.4f);
            Vector4 painted = Shader.GetGlobalVector("_SwCloudEyeB");
            Assert.That(painted.w, Is.GreaterThan(0.5f), "No clouds are painted at all, so this test looks at nothing.");
            foreach (string point in new[] { "_SwCloudGrainA", "_SwCloudGrainB" })
            {
                Vector4 rest = Shader.GetGlobalVector(point);
                float off = new Vector2(rest.x - painted.x, rest.z - painted.z).magnitude;
                Debug.Log($"clouds after a cut: {point} rests {off:0} m away");
                Assert.That(off, Is.LessThan(60f), $"{point} still rests at the place before the cut: the clouds look combed.");
            }
        }

        /// <summary>In the first frame after a cut Unity drew every shape as rough as it had been from the old place, and small things not at all. When the whale's
        /// film was over, the bell hung in the air for a moment, without its house.</summary>
        [UnityTest]
        public IEnumerator TheFirstPictureAfterACutIsWhole()
        {
            EveryPoint(true);
            Clock.Paused = true;
            yield return Put(Land(24f, 216f), 0f, 1f);
            Camera eye = Camera.main;
            Vector3 far = new Vector3(-150f, 60f, -330f), near = new Vector3(24.5f, 124.5f, 210.5f);
            bool there = false;
            Watch w = Looking(() => eye.transform.SetPositionAndRotation(there ? near : far, Quaternion.LookRotation(there ? new Vector3(30f, 123.5f, 222f) - near : new Vector3(20f, 60f, 100f) - far)));
            var paper = new RenderTexture(320, 200, 24);
            var copy = new Texture2D(320, 200, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                RenderTexture before = RenderTexture.active;
                RenderTexture.active = paper;
                copy.ReadPixels(new Rect(0f, 0f, 320f, 200f), 0, 0);
                RenderTexture.active = before;
                return copy.GetPixels32();
            }
            static float Differ(Color32[] a, Color32[] b) => Enumerable.Range(0, a.Length).Count(i => Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 90) / (float)a.Length;
            eye.targetTexture = paper;
            yield return Seconds(1.5f);
            Color32[] old = Read();
            there = true;
            yield return null;
            Color32[] first = Read();
            yield return Seconds(0.6f);
            Color32[] later = Read();
            eye.targetTexture = null;
            UnityEngine.Object.Destroy(w.gameObject);
            UnityEngine.Object.Destroy(paper);
            Debug.Log($"ViewTests: the first picture after a cut differs from the later one in {Differ(first, later):P1} of its points, the one before the cut in {Differ(old, later):P1}");
            Assert.That(Differ(old, later), Is.GreaterThan(0.3f), "Nothing was drawn, or the lens did not jump.");
            Assert.That(Differ(first, later), Is.LessThan(0.03f), "Something is missing in the first picture after a cut.");
        }

        /// <summary>On a fine screen the game draws fewer points than there are, and Apple's method enlarges the picture. For two days black tiles came out of that, and nobody
        /// knew: every picture my robots took had all its points, or no smooth edges.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator FewerPointsShowTheSamePicture()
        {
            const int W = 1152, H = 720, Tile = 16;
            Clock.Paused = true;
            Clock.Hour = 10f;
            yield return Stay(Land(-13f, -222f), 40f, 1f);
            Camera eye = Camera.main;
            var copy = new Texture2D(W, H, TextureFormat.RGB24, false);
            float[] Take(float scale) // the middle brightness of every tile
            {
                var pipe = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                float before = pipe.renderScale;
                RenderTexture paper = ScreenLike.Make(W, H), stood = eye.targetTexture;
                try
                {
                    pipe.renderScale = scale;
                    eye.targetTexture = paper;
                    eye.Render();
                    ScreenLike.Read(paper, copy);
                }
                finally { pipe.renderScale = before; eye.targetTexture = stood; Object.Destroy(paper); }
                Color32[] all = copy.GetPixels32();
                var tiles = new float[W / Tile * (H / Tile)];
                for (int i = 0; i < all.Length; i++) tiles[i / W / Tile * (W / Tile) + i % W / Tile] += (all[i].r + all[i].g + all[i].b) / (3f * 255f * Tile * Tile);
                return tiles;
            }
            for (int quality = 0; quality < 3; quality++)
            {
                Settings.Quality = quality;
                Settings.Notify();
                yield return Frames(3);
                float[] full = Take(1f);
                Assert.That(full.Average(), Is.InRange(0.15f, 0.9f), "The camera drew nothing.");
                foreach (float scale in new[] { 0.35f, 0.5f, 0.64f, 0.8f })
                {
                    float[] fewer = Take(scale);
                    float away = full.Zip(fewer, (a, b) => Mathf.Abs(a - b)).Average(), most = full.Zip(fewer, (a, b) => Mathf.Abs(a - b)).Max();
                    Debug.Log($"ViewTests: quality {quality}, {scale:P0} of the width: tiles are {away:P1} away from the whole picture, one of them {most:P0}");
                    Assert.That(away, Is.LessThan(0.03f), $"With {scale:P0} of the width the picture of quality {quality} is another one.");
                }
            }
        }

        static LODGroup[] Trees() => ((Transform)Inside.Get(All<Scatter>().Single(), "m_Root")).GetComponentsInChildren<LODGroup>();

        /// <summary>The engine draws together what stands still. Whoever changes with time is drawn alone, and for two days that was every tree of the island: a millisecond for every
        /// picture. Only those that are about to change may have the time.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator HardlyAnyTreeIsDrawnAlone()
        {
            foreach (var (x, z, yaw) in new[] { (-13f, -222f, 40f), (-4f, -92f, 0f), (-164f, 12f, 290f), (26f, 215f, 180f) })
            {
                yield return Stay(Land(x, z), yaw, 2f);
                var (alone, all) = ((int, int))Inside.Get("Levels", "Count");
                Debug.Log($"ViewTests: at ({x}, {z}) {alone} of {all} things have the time to change");
                Assert.That(all, Is.GreaterThan(5000), "The list has lost its trees.");
                Assert.That(alone, Is.LessThan(all / 5), $"At ({x}, {z}) too many things are drawn alone."); // in the thick forest it is one in six, most of them small ferns nearby
            }
        }

        /// <summary>But whoever does change must have the time already, or it jumps from one shape into the other. The lens starts from rest and flies as fast as the glider, low over
        /// the trees and between them.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NoTreeJumpsIntoAnotherShape()
        {
            LODGroup[] trees = Trees();
            float[][] steps = trees.Select(t => t.GetLODs().Select(l => l.screenRelativeTransitionHeight).ToArray()).ToArray();
            float[] size = trees.Select(t => t.size * Mathf.Max(t.transform.lossyScale.x, Mathf.Max(t.transform.lossyScale.y, t.transform.lossyScale.z))).ToArray();
            Vector3[] stands = trees.Select(t => t.transform.TransformPoint(t.localReferencePoint)).ToArray();
            Camera eye = Camera.main;
            void Which(int[] shape)
            {
                Vector3 from = eye.transform.position;
                float reach = QualitySettings.lodBias * 0.5f / Mathf.Tan(eye.fieldOfView * 0.5f * Mathf.Deg2Rad);
                for (int i = 0; i < trees.Length; i++)
                {
                    float high = size[i] * reach / Mathf.Max(Vector3.Distance(stands[i], from), 0.01f);
                    int k = 0;
                    while (k < steps[i].Length && high < steps[i][k]) k++;
                    shape[i] = k;
                }
            }
            int changes = 0, jumps = 0;
            string first = "";
            foreach (var (a, b, over) in new[] { (new Vector2(-60f, -40f), new Vector2(-215f, 30f), 2f), (new Vector2(30f, 150f), new Vector2(10f, -60f), 14f), (new Vector2(-150f, 190f), new Vector2(60f, 140f), 3f) })
            {
                yield return Put(Land(a.x, a.y), 0f, 0.3f);
                Vector3 way = new Vector3(b.x - a.x, 0f, b.y - a.y).normalized;
                float gone = 0f, pace = 0f, fast = 0f;
                Watch w = Looking(() =>
                {
                    pace = Mathf.MoveTowards(pace, fast, Time.deltaTime * 25f); // from rest to running in a third of a second
                    gone += pace * Time.deltaTime;
                    Vector3 at = new Vector3(a.x, 0f, a.y) + way * gone;
                    at.y = Mathf.Max(Island.Height(at.x, at.z), 0f) + over;
                    eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
                });
                yield return Seconds(2.5f);
                fast = 15f;
                int[] before = new int[trees.Length], now = new int[trees.Length];
                Which(before);
                while (gone < Vector2.Distance(a, b))
                {
                    yield return null;
                    Which(now);
                    for (int i = 0; i < now.Length; i++)
                    {
                        if (now[i] == before[i]) continue;
                        changes++;
                        if (trees[i].animateCrossFading) continue;
                        if (jumps++ < 6) first += $"\n{trees[i].name} at {stands[i]:F0}, {Vector3.Distance(stands[i], eye.transform.position):F1} m away, from shape {before[i]} to {now[i]}";
                    }
                    (before, now) = (now, before);
                }
                Object.Destroy(w.gameObject);
                yield return null;
            }
            Debug.Log($"ViewTests: {changes} times a tree or a stone took another shape, {jumps} of them in a jump");
            Assert.That(changes, Is.GreaterThan(300), "Hardly anything changed, so this proves nothing.");
            Assert.That(jumps, Is.Zero, first);
        }

        /// <summary>A guest saw a cloud of yellow dots on the summit: the big bell, of which the lens had cut away a part. And of a signpost one board stayed in the air.
        /// Small things are there or they are not.</summary>
        [UnityTest]
        public IEnumerator WhatStandsBeforeTheLensGoesAsAWhole()
        {
            Transform bell = LandmarkSite.Of(Landmark.SummitBell).transform.Find("bell");
            Assert.IsNotNull(bell, "The bell house has no part called bell any more.");
            Transform post = All<MeshRenderer>().Select(r => r.transform).Where(t => t.parent != null && t.parent.parent == null).OrderBy(t => new Vector2(t.position.x - 14.4f, t.position.z + 113.7f).sqrMagnitude).First();
            Assert.That(Flat(post.position, new Vector3(14.4f, 0f, -113.7f)), Is.LessThan(0.5f), "The signpost before the mill road stands somewhere else now.");
            Transform man = All<Transform>().Single(t => t.name == "snowman with a hat"); // five models, and once only the two lower balls went
            Assert.That(man.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThan(4), "The snowman has lost something.");
            static bool Gone(Renderer r) => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            (Vector3, float) Before(float away, float turn) => (Land(man.position.x + Compass(turn).x * away, man.position.z + Compass(turn).z * away) + Vector3.up * 0.05f, turn); // the lens hangs behind the back, and there he stands
            foreach (var (what, places) in new[]
            {
                (man, new[] { (Land(man.position.x - 1.42f, man.position.z + 0.5f) + Vector3.up * 0.05f, 289f), Before(1.3f, 200f), Before(2.4f, 235f), Before(3.4f, 270f), Before(4.2f, 300f) }),
                (bell, new[] { (new Vector3(28f, 121.68f, 218.6f), 200f), (new Vector3(27f, 121.68f, 223.4f), 290f) }),
                (post, new[] { (Land(14.42f, -111.97f) + Vector3.up * 0.03f, 0f) })
            })
            {
                var parts = what.GetComponentsInChildren<MeshRenderer>();
                bool[] casts = parts.Select(Gone).ToArray();
                int went = 0, tried = 0;
                foreach (var (feet, yaw) in places)
                {
                    if (!Inside.Fits(feet)) continue;
                    tried++;
                    yield return Put(feet, yaw, 1.5f);
                    var left = parts.Where((r, i) => !casts[i] && !Gone(r)).ToArray();
                    if (left.Length == 0) { went++; continue; }
                    Assert.That(left.Length, Is.EqualTo(casts.Count(c => !c)), $"Of {what.name} only a part has gone, {left[0].name} is still there. {LensCheck.Moment()}");
                    Vector3 eye = Cam.Rig.Camera.transform.position;
                    Assert.IsFalse(left.Any(r => r.bounds.SqrDistance(eye) < 0.25f || InTheWay(r, eye)), $"{what.name} still stands before the lens. {LensCheck.Moment()}");
                }
                Debug.Log($"ViewTests: {what.name} went as a whole in {went} of {tried} places");
                Assert.That(went, Is.GreaterThan(0), $"{what.name} stood in nobody's way, so this proves nothing.");
                yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1.2f);
                for (int i = 0; i < parts.Length; i++)
                    Assert.That(Gone(parts[i]) == casts[i] && parts[i].sharedMaterials.All(m => m == null || !m.name.EndsWith("fading")), $"{parts[i].name} of {what.name} does not come back after the lens has gone.");
            }
        }

        /// <summary>Do at least two of head, chest and hips lie behind the box of this thing?</summary>
        static bool InTheWay(Renderer r, Vector3 eye)
        {
            Transform t = r.transform;
            Bounds box = r.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 from = t.InverseTransformPoint(eye);
            return new[] { 1.32f, 0.95f, 0.6f }.Count(high =>
            {
                Vector3 to = t.InverseTransformPoint(Me.Position + Vector3.up * high) - from;
                return box.IntersectRay(new Ray(from, to), out float at) && at < to.magnitude;
            }) >= 2;
        }

        float Drawn => (float)Inside.Get(Me, "Drawn");

        /// <summary>Stands there with the view straight behind the back. Otherwise it looks for more room by itself after a moment.</summary>
        IEnumerator Stay(Vector3 feet, float yaw, float rest)
        {
            Me.Teleport(feet, yaw);
            Cam.Rig.Snap();
            Inside.Set(Cam.Rig, "m_GiveWait", 100f);
            yield return Seconds(rest);
        }

        /// <summary>Leaves the explorer with the back to a wall. The lens has no room there, and comes so near that they are left out of the picture.</summary>
        IEnumerator BackToAWall()
        {
            foreach (Vector3 house in new[] { new Vector3(-14f, 0f, -176f), new Vector3(10f, 0f, -174f), new Vector3(33f, 0f, -186f), new Vector3(-38f, 0f, -186f), new Vector3(46f, 0f, -211f) })
                for (int side = 0; side < 8; side++)
                {
                    Vector3 way = Compass(side * 45f + 5f), from = Land(house.x + way.x * 9f, house.z + way.z * 9f) + Vector3.up;
                    if (!Physics.SphereCast(from, 0.2f, -way, out RaycastHit hit, 8.5f, 1, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > 0.1f) continue;
                    Vector3 feet = Land(hit.point.x + hit.normal.x * 0.36f, hit.point.z + hit.normal.z * 0.36f) + Vector3.up * 0.05f;
                    if (!Inside.Fits(feet)) continue;
                    yield return Stay(feet, Yaw(hit.normal), 1f);
                    if (Drawn < 0.05f && Me.State == MoveState.Ground) yield break;
                }
            Assert.Fail("With the back to a wall the explorer stays in the picture everywhere. This test needs a place where they do not.");
        }

        /// <summary>The photo key, and then seconds of the photographer's own time: the world stands almost still.</summary>
        IEnumerator TakeOutTheCamera()
        {
            Inside.Do(All<UiRoot>().Single(), "ToPhoto");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera does not come out.");
            Time.captureDeltaTime = 0f;
            yield return Real(0.3f);
        }

        /// <summary>Whoever pressed the photo key with a wall behind them was missing from every picture, wherever the photographer went.</summary>
        [UnityTest]
        public IEnumerator NobodyIsMissingFromAPhotograph()
        {
            yield return BackToAWall();
            yield return TakeOutTheCamera();
            Vector3 to = Me.Position + Vector3.up * 1.4f + Me.Forward * 2.2f;
            Inside.Set(Inside.Get(All<UiRoot>().Single(), "photo"), "at", to); // round to the front
            yield return Real(0.9f);
            float drawn = Drawn, far = Vector3.Distance(Cam.Rig.Camera.transform.position, to);
            Game.Enter(GameMode.Play);
            Assert.That(far, Is.LessThan(0.4f), $"The photographer did not get to {to:F1}. {Where()}");
            Assert.That(drawn, Is.GreaterThan(0.95f), $"From two metres before them, {drawn:P0} of the explorer is in the photograph.");
        }

        /// <summary>Whoever paused in the quarter of a second in which the explorer comes back into the picture saw a cloud of dots for as long as the game rested.</summary>
        [UnityTest]
        public IEnumerator BehindThePausePageNobodyIsHalfThere()
        {
            yield return Put(Land(0f, -208f) + Vector3.up * 0.05f, 0f, 1f);
            var looks = All<MonoBehaviour>().Single(m => m.GetType().Name == "PlayerPresenter");
            Time.captureDeltaTime = 0f;
            Inside.Do(All<UiRoot>().Single(), "ToPause");
            yield return Real(0.4f);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "Time goes on, so this proves nothing.");
            Inside.Set(looks, "m_Left", 0.5f);
            yield return Real(0.8f);
            float left = (float)Inside.Get(looks, "m_Left");
            Game.Enter(GameMode.Play);
            Assert.That(left, Is.GreaterThan(0.99f), $"Behind the pause page only {left:P0} of the explorer are there.");
        }

        /// <summary>Somebody who had just stepped aside for the lens stayed away as long as time stood still.</summary>
        [UnityTest]
        public IEnumerator WhoeverStoodBeforeTheLensComesBackForThePhotograph([Values("villager", "seed")] string what)
        {
            bool seed = what == "seed"; // the one that floats in the hollow of the old tree
            yield return seed ? Put(new Vector3(-213.15f, 28.78f, 39.47f), 286f, 1f) : Put(Land(0f, -208f) + Vector3.up * 0.05f, 0f, 1f);
            string kept = seed ? "left" : "m_Left";
            Component one = seed ? All<MonoBehaviour>().Single(m => m.GetType().Name == "SeedFade") : All<Villager>().Select(v => v.GetComponentInChildren(Inside.Class("PersonFade"))).Where(f => f != null && Flat(f.transform.position, Cam.Rig.Camera.transform.position) > 3f)
                .OrderBy(f => Flat(f.transform.position, Me.Position)).First();
            Inside.Set(one, kept, 0f);
            yield return TakeOutTheCamera();
            object world = Inside.Get(Inside.Get(All<UiRoot>().Single(), "photo"), "world");
            world.GetType().GetMethod("Show").Invoke(world, new object[] { 1 }); // the photographer can choose that nothing moves any more
            yield return Real(0.3f);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "Time goes on, so this proves nothing.");
            var looks = one.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            var usual = looks.Select(r => (r.shadowCastingMode, r.sharedMaterials)).ToArray();
            int Changed() => looks.Where((r, i) => r.shadowCastingMode != usual[i].shadowCastingMode || !r.sharedMaterials.SequenceEqual(usual[i].sharedMaterials)).Count();
            Assert.That(looks.Length, Is.GreaterThan(0), $"{one.name} has no looks.");
            Inside.Set(one, kept, 0f);
            yield return null; // now they step aside, as they would for the lens
            yield return null;
            int away = Changed();
            yield return Real(1f);
            float left = (float)Inside.Get(one, kept);
            int still = Changed();
            Game.Enter(GameMode.Play);
            Assert.That(away, Is.GreaterThan(0), $"{one.name} was there all the time, so this proves nothing.");
            Assert.That(left, Is.GreaterThan(0.95f), $"{one.name} does not come back while time stands still for a photograph.");
            Assert.That(still, Is.EqualTo(0), $"{one.name} should be back for the photograph, but {still} of {looks.Length} parts are not drawn as before.");
        }

        /// <summary>With the explorer left out, the apple in their hand hung in the air.</summary>
        [UnityTest]
        public IEnumerator WhatTheHandHoldsGoesWithTheExplorer()
        {
            yield return BackToAWall();
            Food apple = Food.Make(Food.Kind.Apple, Me.Position + Me.Forward * 0.4f + Vector3.up * 0.3f);
            yield return Seconds(0.6f);
            apple.Interact(Me);
            yield return Until(() => HandItem.Current == apple, 4f, "the apple to be in the hand");
            yield return Seconds(1f);
            var looks = apple.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
            Assert.That(looks.Length, Is.GreaterThan(0), "The apple has no looks.");
            Assert.That(Drawn, Is.LessThan(0.05f), $"With an apple in the hand the lens stays away from the explorer, so this proves nothing. {Where()}");
            foreach (var r in looks) Assert.That(r.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly), $"Nobody is there, and {r.name} hangs in the air.");
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1.2f);
            Assert.That(HandItem.Current == apple && Drawn > 0.99f, $"The explorer should be back, with the apple in the hand. {Where()}");
            foreach (var r in looks) Assert.That(r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly && r.sharedMaterials.All(m => m == null || !m.name.EndsWith("fading")), $"The explorer is back, and {r.name} is not.");
            HandItem.PutAway();
        }

        /// <summary>A film begins in the dark, but until it is dark one still looks through the player's own lens. Somebody left out of that picture was suddenly in it.</summary>
        [UnityTest]
        public IEnumerator NobodyPopsUpAsAFilmBegins()
        {
            yield return BackToAWall();
            yield return Real(0.6f); // right after a jump of the view a film begins without its dark moment
            Vector3 was = Cam.Rig.Camera.transform.position, feet = Me.Position;
            float most = 0f;
            int pictures = 0;
            Watch eye = Looking(() => { if (Vector3.Distance(Cam.Rig.Camera.transform.position, was) < 0.2f) { most = Mathf.Max(most, Drawn); pictures++; } });
            Cam.Rig.PlayFilm(new[] { new Shot(feet + new Vector3(12f, 14f, 12f), feet + new Vector3(10f, 14f, 12f), feet, 1.5f) }, null);
            yield return Seconds(1f);
            Object.Destroy(eye.gameObject);
            Assert.That(pictures, Is.GreaterThan(2), "The film begins with a cut, so this proves nothing.");
            Assert.That(most, Is.LessThan(0.3f), $"As the film begins, {most:P0} of the explorer is suddenly right before the lens.");
            yield return Until(() => Game.Playing, 8f, "the film to end");
        }

        static bool Faded(Renderer r) => r.forceRenderingOff || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || r.sharedMaterials.Any(m => m != null && m.name.EndsWith("fading"));

        /// <summary>One step during Tam's story, and the view hung behind the straw hat for more than three seconds.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AfterAStepInATalkBothCanStillBeSeen([Values("fisher", "elder", "miller")] string model)
        {
            Clock.Paused = true;
            Clock.Hour = 10f;
            yield return Seconds(1.2f);
            Villager who = All<Villager>().Single(v => v.name.Contains(model));
            var bad = new System.Collections.Generic.List<string>();
            int talks = 0, steps = 0;
            for (int side = 0; side < 12; side++)
            {
                if (!Faces.Room(who, side * 30f, out Vector3 feet, out float yaw)) continue;
                yield return Put(feet, yaw, 0.7f);
                yield return Until(() => who.Mode == InteractMode.Tap, 10f, "the fish to let go of the hook");
                if (Interactor.Target != who) continue;
                GameInput.FakeInteract = true;
                yield return Frames(3);
                GameInput.FakeInteract = false;
                yield return Seconds(2.2f);
                if (!VillagerSystem.Talking) { Debug.Log($"ViewTests: {model} from {side * 30} degrees had little to say"); continue; }
                talks++;
                string at = $"from {side * 30} degrees", first = Faces.Hidden(who);
                if (first != null) bad.Add($"{at}: {first}");
                Vector3 before = Me.Position;
                GameInput.FakeMove = Faces.ForwardStep(model);
                yield return Seconds(0.5f);
                LetGo();
                yield return Seconds(2.2f);
                if (model == "fisher" && Me.State != MoveState.Ground) bad.Add($"{at}: left the pier. {Where()}");
                bool moved = Flat(before, Me.Position) > 0.1f;
                if (VillagerSystem.Talking && moved) steps++;
                string then = VillagerSystem.Talking ? Faces.Hidden(who) : null;
                if (then != null) bad.Add($"{at}, 2 s after a step: {then}");
                Debug.Log($"ViewTests: {model} {at}: {first ?? "both seen"}; after {Flat(before, Me.Position):F1} m {(VillagerSystem.Talking ? then ?? "both seen" : "it was over")}");
                yield return Until(() => !VillagerSystem.Talking, 60f, "the words to be gone");
            }
            Assert.That(talks, Is.GreaterThan(2), $"The {model} could be asked from {talks} sides only: this proves next to nothing.");
            Assert.That(steps, Is.GreaterThan(2), $"Only {steps} forward steps could be judged in {talks} talks with the {model}.");
            Assert.IsEmpty(bad, $"{bad.Count} bad pictures in {talks} talks with the {model}:\n{string.Join("\n", bad)}");
        }

        /// <summary>A touched stone was gone for a moment. Its light had been counted as a part of it, and that is several metres wide: the lens seemed to be inside the stone.</summary>
        [UnityTest]
        public IEnumerator AStoneThatIsTouchedIsStillThere()
        {
            Progress.Load(new Progress.State { woken = { 0, 1 } });
            Vector3 centre = LandmarkSite.Of(Landmark.Stones).transform.position;
            string gone = "";
            int lit = 0;
            foreach (SingingStone stone in All<SingingStone>().OrderBy(s => s.Tone))
            {
                Vector3 inward = Vector3.ProjectOnPlane(centre - stone.transform.position, Vector3.up).normalized, at = stone.transform.position + inward * 1.75f;
                foreach (float side in new[] { 60f, -60f, 100f })
                {
                    yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Yaw(-inward), 0.1f);
                    Inside.Set(Cam.Rig, "m_Yaw", Yaw(-inward) + side);
                    Inside.Set(Cam.Rig, "m_GiveWait", 100f);
                    yield return Seconds(0.8f);
                    MeshRenderer[] all = stone.GetComponentsInChildren<MeshRenderer>(true), body = all.Where(r => r.sharedMaterials.Any(m => m != null && m.renderQueue <= 2500)).ToArray();
                    Assert.That(body, Is.Not.Empty, $"{stone.name} has no body.");
                    stone.Interact(Me);
                    float lost = 0f;
                    bool light = false;
                    for (float t = 0f; t < 2.2f; t += Time.deltaTime)
                    {
                        yield return null;
                        Vector3 eye = Camera.main.transform.position;
                        light |= all.Length > body.Length && all.Any(r => !body.Contains(r) && r.enabled && r.gameObject.activeInHierarchy);
                        if (body.Any(Faded) && !body.Any(r => InTheWay(r, eye) || r.bounds.SqrDistance(eye) < 0.6f)) lost += Time.deltaTime;
                    }
                    if (light) lit++;
                    if (lost > 0.1f) gone += $"{stone.name} at {side:F0} degrees for {lost:F1} s; ";
                }
            }
            Assert.That(lit, Is.GreaterThan(8), "Hardly any stone lights up when it is touched, so this proves nothing.");
            Assert.That(gone, Is.Empty, "A stone vanishes although it hides nobody: " + gone);
        }

        /// <summary>The front door of the mill never opens, and behind it there is nothing. When it gave way to the lens there was a hole in the house.</summary>
        [UnityTest]
        public IEnumerator TheDoorOfTheMillStaysInItsWall()
        {
            Vector3 front = new Vector3(100.3f, 0f, -122.4f);
            MeshRenderer door = All<MeshRenderer>().Where(r => r.name == "door").OrderBy(r => Flat(r.transform.position, front)).First();
            Assert.That(Flat(door.transform.position, front), Is.LessThan(1.5f), "The mill has no door any more.");
            Vector3 way = Vector3.ProjectOnPlane(door.transform.parent.forward, Vector3.up).normalized, middle = door.bounds.center;
            float nearest = 9f;
            foreach (float far in new[] { 0.7f, 1.1f, 1.5f, 2f, 2.6f })
                foreach (float turn in new[] { 0f, 35f, -35f })
                {
                    Vector3 at = middle + way * far;
                    if (!Physics.Raycast(at + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 4f, 1, QueryTriggerInteraction.Ignore) || !Inside.Fits(hit.point + Vector3.up * 0.05f)) continue;
                    yield return Put(hit.point + Vector3.up * 0.05f, Yaw(way) + turn, 0.7f);
                    nearest = Mathf.Min(nearest, Mathf.Sqrt(door.bounds.SqrDistance(Cam.Rig.Camera.transform.position)));
                    Assert.IsFalse(Faded(door), $"{far:F1} m before the door of the mill, looking away from it, there is a hole in the wall. {LensCheck.Moment()}");
                }
            Assert.That(nearest, Is.LessThan(0.8f), $"The lens never came nearer to the door than {nearest:F1} m, so this proves nothing.");
        }

        /// <summary>Whoever looked up from the rock that hangs in the air stood on nothing.</summary>
        [UnityTest]
        public IEnumerator NobodyStandsOnNothing()
        {
            Vector3 rock = new Vector3(118f, 0f, 206f);
            Assert.That(Physics.SphereCast(new Vector3(rock.x, 130f, rock.z), 0.3f, Vector3.down, out RaycastHit top, 60f, 1, QueryTriggerInteraction.Ignore) && !(top.collider is TerrainCollider), "The rock hangs somewhere else now.");
            var looks = top.collider.transform.parent.GetComponentsInChildren<MeshRenderer>();
            Assert.That(looks.Length, Is.GreaterThan(0), "The rock has no looks.");
            int rims = 0;
            for (int turn = 0; turn < 360; turn += 90)
            {
                yield return LookUp(top.point, turn, "In the middle");
                // At the very rim the middle of the body already hangs over the edge. The lens is then below it, in the air.
                for (float far = 2.8f; far > 0.5f; far -= 0.05f)
                {
                    Vector3 feet = top.point + Compass(turn) * far;
                    if (!Physics.SphereCast(feet + Vector3.up * 1.4f, 0.19f, Vector3.down, out RaycastHit h, 2.6f, 1, QueryTriggerInteraction.Ignore) || h.collider != top.collider || h.normal.y < 0.7f) continue;
                    feet.y = h.point.y;
                    yield return Stay(feet + Vector3.up * 0.03f, turn, 0.5f);
                    if (Me.State != MoveState.Ground || Flat(Me.Position, feet) > 0.06f) continue;
                    rims++;
                    yield return LookUp(feet, turn, "At the rim");
                    yield return LookUp(feet, turn + 180f, "At the rim");
                    break;
                }
            }
            Assert.That(rims, Is.GreaterThan(1), "Nobody could stand at the rim, so half of this proves nothing.");

            IEnumerator LookUp(Vector3 feet, float yaw, string where)
            {
                foreach (float pitch in new[] { -30f, -42f, -50f })
                {
                    yield return Stay(feet + Vector3.up * 0.03f, yaw, 0.2f);
                    Inside.Set(Cam.Rig, "m_Pitch", pitch);
                    yield return Seconds(0.7f);
                    Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"{where} of the rock nobody can stand. {Where()}");
                    foreach (var r in looks) Assert.IsFalse(Faded(r), $"{where}, looking {yaw} degrees round and {-pitch} up, the rock under the feet is gone. {LensCheck.Moment()}");
                }
            }
        }

        /// <summary>The photographer may go right up to things. Then the cart was gone under whoever stood on it, and the hammock under whoever lay in it.</summary>
        [UnityTest]
        public IEnumerator WhatCarriesTheExplorerStaysInAPhotograph([Values("cart", "hammock")] string what)
        {
            Mount thing = what == "cart" ? Nearest<Barrow>(new Vector3(22.5f, 0f, -190.5f)) : Nearest<LieSpot>(new Vector3(-13.8f, 0f, 88.6f));
            var looks = thing.GetComponentsInChildren<MeshRenderer>();
            Bounds all = looks[0].bounds;
            foreach (var r in looks) all.Encapsulate(r.bounds);
            if (what == "cart")
            {
                Assert.That(Physics.SphereCast(new Vector3(all.center.x, all.max.y + 1f, all.center.z), 0.19f, Vector3.down, out RaycastHit top, 4f, 1, QueryTriggerInteraction.Ignore) && top.collider.transform.IsChildOf(thing.transform), "There is no place to stand on the cart.");
                yield return Stay(new Vector3(all.center.x, top.point.y + 0.03f, all.center.z), 0f, 1f);
                Assert.That(Me.State == MoveState.Ground && Me.Position.y > all.min.y + 0.3f, $"Nobody can stand on the cart. {Where()}");
            }
            else
            {
                yield return Put(Land(all.center.x, all.center.z - 1.6f) + Vector3.up * 0.05f);
                thing.Interact(Me);
                yield return Seconds(1.5f);
                Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody lies in the hammock. {Where()}");
            }
            yield return TakeOutTheCamera();
            object photo = Inside.Get(All<UiRoot>().Single(), "photo");
            int near = 0;
            foreach (float high in new[] { 0.35f, 0.7f })
                for (int turn = 0; turn < 360; turn += 45)
                {
                    Vector3 way = Compass(turn), from = new Vector3(all.center.x, Mathf.Lerp(all.min.y, all.max.y, high), all.center.z) + way * 4f;
                    if (!Physics.SphereCast(from, 0.21f, -way, out RaycastHit side, 4f, 1, QueryTriggerInteraction.Ignore) || !side.collider.transform.IsChildOf(thing.transform)) continue;
                    Inside.Set(photo, "at", from - way * (side.distance - 0.01f));
                    yield return Real(0.5f);
                    if (!Physics.OverlapSphere(Cam.Rig.Camera.transform.position, 0.25f, 1, QueryTriggerInteraction.Ignore).Any(c => c.transform.IsChildOf(thing.transform))) continue;
                    near++;
                    foreach (var r in looks) Assert.IsFalse(Faded(r), $"With the lens at its side, looking from {turn} degrees, {r.name} of the {what} is gone. {LensCheck.Moment()}");
                }
            Game.Enter(GameMode.Play);
            Assert.That(near, Is.GreaterThan(1), $"The lens never got close to the {what}, so this proves nothing.");
        }

        /// <summary>Somebody who had stepped aside because they hid the explorer stood before them again behind the pause page, and again as a film began.</summary>
        [UnityTest]
        public IEnumerator WhoeverHasSteppedAsideStaysThereBehindThePausePage()
        {
            Type fade = Inside.Class("PersonFade");
            float Left(Villager v) => (float)Inside.Get(v.GetComponentInChildren(fade), "Left");
            Villager who = null;
            foreach (Villager v in All<Villager>().OrderBy(x => x.name))
            {
                for (int k = 0; k < 8 && who == null; k++)
                {
                    Vector3 way = Compass(k * 45f), stood = v.transform.position, feet = stood + way * 3f;
                    feet.y = Island.Height(feet) + 0.05f;
                    if (Boards(new Vector3(feet.x, stood.y, feet.z), out float floor)) feet.y = floor + 0.05f;
                    if (Mathf.Abs(feet.y - stood.y) > 0.3f || !Inside.Fits(feet) || WaterSurface.Depth(feet) > 0.3f) continue;
                    yield return Stay(feet, k * 45f, 0.1f);
                    Inside.Set(Cam.Rig, "m_Pitch", -7f);
                    yield return Seconds(0.8f);
                    float apart = Vector3.ProjectOnPlane(Cam.Rig.Camera.transform.position - v.transform.position, Vector3.up).magnitude;
                    if (apart > 1.05f && apart < 1.85f && Left(v) < 0.02f && Flat(v.transform.position, stood) < 0.05f) who = v;
                }
                if (who != null) break;
            }
            Assert.IsNotNull(who, "Nobody ever stood between the lens and the explorer, so this proves nothing.");
            Time.captureDeltaTime = 0f;
            Game.Enter(GameMode.Paused);
            yield return Real(0.7f);
            float paused = Left(who);
            bool still = Game.Mode == GameMode.Paused;
            Game.Enter(GameMode.Play);
            Time.captureDeltaTime = Step;
            Assert.IsTrue(still, "The pause page does not stay, so this proves nothing.");
            Assert.That(paused, Is.LessThan(0.05f), $"Behind the pause page {paused:P0} of {who.name} stands before the explorer again.");
            yield return Seconds(0.3f);
            Vector3 was = Cam.Rig.Camera.transform.position, me = Me.Position;
            float most = 0f;
            int pictures = 0;
            Watch eye = Looking(() => { if (Vector3.Distance(Cam.Rig.Camera.transform.position, was) < 0.2f) { most = Mathf.Max(most, Left(who)); pictures++; } });
            Cam.Rig.PlayFilm(new[] { new Shot(me + new Vector3(12f, 14f, 12f), me + new Vector3(10f, 14f, 12f), me, 1.5f) }, null);
            yield return Seconds(1f);
            float later = Left(who);
            Object.Destroy(eye.gameObject);
            Assert.That(pictures, Is.GreaterThan(2), "The film begins with a cut, so this proves nothing.");
            Assert.That(most, Is.LessThan(0.05f), $"As the film begins, {most:P0} of {who.name} is suddenly before the explorer.");
            Assert.That(later, Is.GreaterThan(0.99f), $"In the film {who.name} is still missing.");
            yield return Until(() => Game.Playing, 8f, "the film to end");
        }

        /// <summary>A gate that stands all alone on a meadow has nothing behind it that must not be seen, but it did not give way.</summary>
        [UnityTest]
        public IEnumerator WhoeverStandsBehindAGateIsSeen()
        {
            Door gate = All<Door>().OrderBy(d => Flat(d.transform.position, new Vector3(-41f, 0f, -46.5f))).First();
            MeshRenderer leaf = gate.GetComponentsInChildren<MeshRenderer>().First(r => r.GetComponent<MeshFilter>().sharedMesh.name == "gate");
            Vector3 way = Vector3.ProjectOnPlane(gate.transform.forward, Vector3.up).normalized;
            int gave = 0;
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 at = leaf.bounds.center + way * (side * 1.15f);
                yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, Yaw(way * side), 0.2f);
                Inside.Set(Cam.Rig, "m_Pitch", -9f);
                yield return Seconds(0.9f);
                Vector3 eye = Cam.Rig.Camera.transform.position;
                Assert.That(Vector3.Dot(eye - leaf.bounds.center, way * side), Is.LessThan(0f), $"The gate is not between the lens and the explorer, so this proves nothing. {LensCheck.Moment()}");
                Assert.IsTrue(Faded(leaf) || !InTheWay(leaf, eye), $"The gate stays before the explorer. {LensCheck.Moment()}");
                if (Faded(leaf)) gave++;
            }
            Assert.That(gave, Is.GreaterThan(0), "The gate has hidden nobody from either side, so this proves nothing.");
        }

        /// <summary>Whoever turns the view past a post, a crank or a snowman shall not see it come and go.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NothingFlickersWhileOneLooksRound()
        {
            Veil veil = All<Veil>().Single();
            var gone = new System.Collections.Generic.HashSet<object>();
            var back = new System.Collections.Generic.Dictionary<object, (float at, float most)>();
            float now = 0f;
            int times = 0, places = 0;
            string quick = "";
            Watch eye = Looking(() =>
            {
                now += Time.deltaTime;
                foreach (object it in ((System.Collections.IDictionary)Inside.Get(veil, "m_Compact")).Values)
                {
                    if (it == null) continue;
                    float left = (float)Inside.Get(it, "Left");
                    if (left > 0.15f)
                    {
                        if (gone.Remove(it)) back[it] = (now, left);
                        else if (back.TryGetValue(it, out var b) && left > b.most) back[it] = (b.at, left);
                    }
                    else if (gone.Add(it))
                    {
                        times++;
                        if (back.TryGetValue(it, out var b) && b.most > 0.4f && now - b.at < 0.6f) quick += $"\n{((Transform)Inside.Get(it, "of")).name} came back for {now - b.at:F2} s only, up to {b.most:F2}. {Where()}";
                    }
                }
            });
            foreach (Vector3 thing in new[] { new Vector3(-16f, 0f, -198.5f), new Vector3(41.5f, 0f, -192.5f), new Vector3(-13.5f, 0f, 262.3f), new Vector3(-113.5f, 0f, -160f), new Vector3(14.4f, 0f, -113.7f) })
                for (int side = 0; side < 6; side++)
                {
                    Vector3 way = Compass(side * 60f + 10f), at = thing + way * (side % 2 == 0 ? 1.7f : 2.3f), feet = Land(at.x, at.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(feet)) continue;
                    yield return Put(feet, Yaw(-way), 0.5f);
                    back.Clear(); // the jump to another place is no looking round
                    places++;
                    float turned = 0f, last = Cam.Rig.Yaw;
                    for (float t = 0f; t < 9f && turned < 360f; t += Time.deltaTime)
                    {
                        GameInput.FakeLook = new Vector2(0.45f, Mathf.Clamp(((float)Inside.Get(Cam.Rig, "HandPitch") - 12f) * 0.03f, -0.4f, 0.4f));
                        yield return null;
                        turned += Mathf.Abs(Mathf.DeltaAngle(last, Cam.Rig.Yaw));
                        last = Cam.Rig.Yaw;
                    }
                    GameInput.FakeLook = null;
                }
            Object.Destroy(eye.gameObject);
            Debug.Log($"ViewTests: {times} times something small faded while the view turned round in {places} places");
            Assert.That(times, Is.GreaterThan(5), "Hardly anything faded, so this proves nothing.");
            Assert.IsEmpty(quick, quick);
        }

        /// <summary>The kite lay in tall grass with its tail in the ground, and whoever pulled the string saw nothing of what it did.</summary>
        [UnityTest]
        public IEnumerator WhoeverPullsTheStringSeesTheKite()
        {
            var line = Interactable.All.OfType<KiteLine>().OrderBy(k => Flat(k.transform.position, new Vector3(-104.9f, 0f, -185.7f))).First();
            yield return Put(Land(-104.2f, -186.2f) + Vector3.up * 0.05f, 330f);
            yield return Seconds(3f);
            var kite = (Transform)Inside.Get(line, "kite");
            foreach (var f in kite.GetComponentsInChildren<MeshFilter>())
            {
                var points = f.sharedMesh.vertices;
                float deepest = f.sharedMesh.triangles.Distinct().Min(k => { Vector3 p = f.transform.TransformPoint(points[k]); return p.y - Island.Height(p.x, p.z); });
                Assert.That(deepest, Is.GreaterThan(-0.12f), $"A kite that rests is stuck in the ground with its {f.name}.");
            }
            GameInput.FakeInteract = true;
            yield return Frames(3);
            GameInput.FakeInteract = false;
            float seen = 0f, highest = 0f;
            for (float t = 0f; t < 2.6f; t += Time.deltaTime)
            {
                yield return null;
                Vector3 v = Camera.main.WorldToViewportPoint(kite.position);
                highest = Mathf.Max(highest, kite.position.y - Island.Height(kite.position.x, kite.position.z));
                if (v.z > 0f && v.x > 0.02f && v.x < 0.98f && v.y > 0.02f && v.y < 0.98f) seen += Time.deltaTime;
            }
            Debug.Log($"ViewTests: the kite hops {highest:F1} m high and is in the picture for {seen:F1} of 2.6 s");
            Assert.That(highest, Is.GreaterThan(1f), "Whoever pulls the string of a resting kite should see it hop.");
            Assert.That(seen, Is.GreaterThan(1.4f), $"Somebody pulls the string, and the kite is in the picture for only {seen:F1} s.");
        }

        /// <summary>The arrow to the next place lay right over what somebody had just found in a chest.</summary>
        [UnityTest]
        public IEnumerator TheArrowStaysAwayWhileAFindIsShown()
        {
            object needle = Inside.Get(Hud.Screen, "needle");
            float Shown() => (float)Inside.Get(Inside.Get(needle, "seen"), "Now");
            Chest chest = All<Chest>().OrderBy(c => Flat(c.transform.position, new Vector3(187.4f, 0f, -191.6f))).First();
            Vector3 from = chest.transform.position + chest.transform.forward * 1.1f;
            yield return Put(Land(from.x, from.z) + Vector3.up * 0.05f, Yaw(chest.transform.position - from), 1f);
            Inside.Set(needle, "on", true);
            Inside.Set(needle, "left", 60f);
            Inside.Set(needle, "wait", 0f);
            Inside.Set(needle, "goal", (int)Landmark.Windmill);
            yield return Until(() => Shown() > 0.5f, 8f, "the arrow to the windmill");
            Assert.IsTrue(chest.Available, "The chest cannot be opened.");
            GameInput.FakeInteract = true;
            yield return Frames(3);
            GameInput.FakeInteract = false;
            yield return Until(() => (bool)Inside.Get(Cam.Rig, "Shows"), 6f, "the view to turn to the chest");
            yield return Real(1.3f); // the interface has its own clock
            Assert.That(Shown(), Is.LessThan(0.05f), "The arrow lies over what has just been found.");
            yield return Seconds(6f);
            yield return Until(() => Shown() > 0.3f, 12f, "the arrow to come back after the find");
        }

        /// <summary>One light flies in the open, one hides in a log. The arrow went out seven metres before either, and the one in the log was looked for in vain.</summary>
        [UnityTest]
        public IEnumerator TheArrowLeadsRightUpToTheLogWithTheLight()
        {
            object needle = Inside.Get(Hud.Screen, "needle");
            float Shown() => (float)Inside.Get(Inside.Get(needle, "seen"), "Now");
            var tree = (GiantTree)LandmarkSite.Of(Landmark.GiantTree);
            Clock.Paused = true;
            foreach (var (light, away, shown) in new[] { (0, 5f, false), (1, 5f, true), (1, 2f, false) })
            {
                // Measure from the clearing or the log opening: the first light circles and the second retreats over a metre while the arrow fades.
                Vector3 at = ((Vector3[])Inside.Get(tree.Wisps[light], "places"))[0], from = Vector3.zero;
                Vector3 hole = light == 1 ? (Vector3)Inside.Get(tree.Wisps[1], "facing") : Vector3.forward;
                bool found = false;
                for (int turn = 0; turn < 180 && !found; turn = turn > 0 ? -turn : 15 - turn)
                {
                    from = Land(at.x + (Quaternion.Euler(0f, turn, 0f) * hole).x * away, at.z + (Quaternion.Euler(0f, turn, 0f) * hole).z * away) + Vector3.up * 0.05f;
                    found = Inside.Fits(from);
                }
                Assert.IsTrue(found, $"There is no place to stand {away} m before light {light}.");
                yield return Put(from, Yaw(at - from), 0.5f);
                Inside.Set(needle, "goal", (int)Landmark.GiantTree);
                Inside.Set(needle, "seeks", true);
                Inside.Set(needle, "on", true);
                Inside.Set(needle, "left", 60f);
                Inside.Set(needle, "wait", 0f);
                yield return Real(1.6f); // the interface has its own clock
                Assert.That(Shown() > 0.3f, Is.EqualTo(shown), $"{away} m from light {light} the arrow is {(shown ? "gone" : "still there")}. {Where()}");
            }
        }

        [UnityTest]
        public IEnumerator AfterTheOpeningTheAirIsAsUsual()
        {
            float Haze() => (float)Inside.Get("SkySystem", "Haze");
            Inside.NewJourney(0);
            yield return Until(() => Cam.Rig.InFilm, 5f, "the opening film");
            yield return Seconds(1f);
            Assert.That(Haze(), Is.LessThan(0.9f), "From far out at sea the island lies behind a white veil.");
            yield return Until(() => !Cam.Rig.InFilm, 40f, "the end of the opening");
            yield return Seconds(1f);
            Assert.That(Haze(), Is.EqualTo(1f), "The air stays too clear after the opening.");
        }

        /// <summary>Whoever ran against the round side of a log stopped dead at every knot of the bark.</summary>
        [UnityTest]
        public IEnumerator NobodyIsStoppedRunningAlongAFallenLog()
        {
            var logs = ((Transform)Inside.Get(All<Scatter>().Single(), "m_Root")).GetComponentsInChildren<CapsuleCollider>().Where(c => c.direction == 0 && Mathf.Abs(c.radius - 0.39f) < 0.01f).OrderBy(c => c.transform.position.x).ToArray();
            Assert.That(logs.Length, Is.GreaterThan(6), "Where are the fallen logs?");
            int ran = 0;
            foreach (CapsuleCollider log in logs)
                foreach (float side in new[] { -0.75f, 0.75f })
                {
                    Vector3 from = log.transform.TransformPoint(-2.4f, 0f, side), way = log.transform.right;
                    if (Mathf.Abs(Island.Height(from) - log.transform.position.y) > 0.9f) continue;
                    from = Land(from.x, from.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(from)) continue;
                    yield return Put(from, Yaw(way), 0.2f);
                    from = Me.Position;
                    yield return Go(way, 1f);
                    ran++;
                    float far = Vector3.Dot(Me.Position - from, new Vector3(way.x, 0f, way.z).normalized);
                    Assert.That(far, Is.GreaterThan(3f), $"Beside the log at {log.transform.position:F1} one gets only {far:F1} m far in a second. {Where()}");
                }
            Assert.That(ran, Is.GreaterThan(8), "Hardly any log has room beside it.");
        }

        /// <summary>The solid shape of a thing is simpler than what one sees. Where it is slimmer, people stand in the masonry, with a wall for a view.
        /// Things that one is meant to stand in or that swing and turn are left out.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NobodyStandsInsideWhatLooksSolid()
        {
            Type probe = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Stillwind.EditorTools.GhostProbe")).FirstOrDefault(t => t != null);
            if (probe == null) Assert.Ignore("The probe only exists in the Editor.");
            yield return Seconds(1f);
            LogAssert.ignoreFailingMessages = true; // PhysX complains about the thinnest of the visible meshes
            string said = (string)probe.GetMethod("Run", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { "*", 9, 200 });
            yield return null;
            LogAssert.ignoreFailingMessages = false;
            string[] open = { "whale", "boat", "chime", "pinwheel", "swing", "kite", "soap", "well", "heart tree" };
            var bad = Regex.Matches(said, @"^  (.+?) at (\(.*?\)): (\d+) of (\d+) places, e\.g\. (.*)$", RegexOptions.Multiline).Cast<Match>().ToArray();
            Assert.That(Regex.Match(said, @"^(\d+) kinds").Groups[1].Value.Length, Is.GreaterThan(2), "The probe did not look at a hundred kinds of things: " + said.Split('\n')[0]);
            Assert.That(bad.Length, Is.GreaterThan(3), "The probe finds nothing any more, not even the boats.");
            var worst = bad.Where(m => int.Parse(m.Groups[3].Value) > 35 && !open.Any(o => m.Groups[1].Value.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0)).Select(m => m.Value.Trim()).ToArray();
            Assert.That(worst, Is.Empty, "One can walk into these. Give their models a solid shape that fits (col_ parts), then look at them with GhostProbe.Stand.");
            // The old tree has places inside its trunk. Nobody may get there.
            Vector3 tree = Island.Place("giant_tree");
            int ran = 0;
            for (int k = 0; k < 24; k++)
            {
                Vector3 out_ = Compass(k * 15f), from = tree + out_ * 7.5f;
                from = Land(from.x, from.z) + Vector3.up * 0.05f;
                if (!Inside.Fits(from)) continue;
                yield return Put(from, k * 15f + 180f, 0.1f);
                yield return Go(-out_, 1.7f, true);
                ran++;
                Assert.That(Flat(Me.Position, tree), Is.GreaterThan(2.3f), $"From {k * 15} degrees one runs right into the old tree. {Where()}");
            }
            Assert.That(ran, Is.GreaterThan(8), "There is no room around the old tree.");
        }

        /// <summary>A tag that made room for the explorer's back took its thread along, and that pointed into thin air: "smell the flowers" hung from Wren's blouse.</summary>
        [UnityTest]
        public IEnumerator TheThreadOfATagIsTiedToItsThing()
        {
            object tag = Inside.Get(Hud.Screen, "prompt");
            var anchor = (UnityEngine.UIElements.VisualElement)Inside.Get(tag, "anchor");
            var layer = (UnityEngine.UIElements.VisualElement)Inside.Get(tag, "layer");
            int asked = 0, beside = 0;
            var plaza = new Vector3(0f, 0f, -208f);
            foreach (Curio it in All<Curio>().Where(c => Flat(c.transform.position, plaza) < 45f).OrderBy(c => c.name).ThenBy(c => c.transform.position.x))
            {
                if (asked >= 14) break;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 from = it.Focus + Compass(k * 90f) * 1.15f;
                    from = Land(from.x, from.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(from)) continue;
                    yield return Put(from, k * 90f + 180f, 0.6f);
                    yield return Real(0.45f); // the interface has its own clock
                    if (Interactor.Target != it) continue;
                    Vector3 at = Cam.Rig.Camera.WorldToViewportPoint((Vector3)Inside.Get(tag, "goal"));
                    float wide = layer.layout.width, x = at.x * wide, tied = anchor.style.translate.value.x.value;
                    if (at.z < 0.3f || x < 60f || x > wide - 60f) continue;
                    asked++;
                    Assert.That(tied, Is.EqualTo(x).Within(10f), $"The thread of \"{it.Prompt}\" ({it.name} at {it.Focus:F1}) ends {tied - x:F0} of {wide:F0} points beside the thing. {Where()}");
                    if (Mathf.Abs((float)Inside.Get(tag, "slid")) > 10f) beside++;
                    break;
                }
            }
            Assert.That(asked, Is.GreaterThan(7), "Hardly anything on the square can be used.");
            Assert.That(beside, Is.GreaterThan(1), "No tag made room for the explorer: this test has looked at nothing that matters.");
        }

        /// <summary>A guest saw a dark patch with a ruler-straight edge in the sea. The whale had two shadows: a shader works out both sides of an "and", so a place in the
        /// air was put in where the right one was known.</summary>
        [UnityTest]
        public IEnumerator TheWhaleThrowsOneShadow()
        {
            foreach (Landmark l in Enum.GetValues(typeof(Landmark))) if (!Progress.IsAwake(l)) Progress.Now.woken.Add((int)l);
            Progress.Now.whaleAwake = true;
            Progress.Load(Progress.Now);
            Clock.Paused = true;
            Clock.Hour = 10f;
            yield return Seconds(1f);
            Transform body = SkyWhale.Current.Body;
            object shadow = Inside.Get(SkyWhale.Current, "shadow");
            MethodInfo tick = shadow.GetType().GetMethod("Tick");
            const int W = 480, H = 300;
            const float high = 230f;
            EveryPoint(true);
            Camera eye = Camera.main;
            var paper = new RenderTexture(W, H, 24);
            var copy = new Texture2D(W, H, TextureFormat.RGB24, false);
            Color32[] Take(float strength)
            {
                tick.Invoke(shadow, new object[] { body, strength });
                RenderTexture before = eye.targetTexture;
                eye.targetTexture = paper;
                eye.Render();
                eye.targetTexture = before;
                before = RenderTexture.active;
                RenderTexture.active = paper;
                copy.ReadPixels(new Rect(0f, 0f, W, H), 0, 0);
                RenderTexture.active = before;
                return copy.GetPixels32();
            }
            foreach (var (at, yaw) in new[] { (new Vector3(-70f, 92f, -330f), 100f), (new Vector3(0f, 92f, -120f), 80f), (new Vector3(60f, 80f, -250f), 200f) })
            {
                Vector3 sun = Shader.GetGlobalVector("_SwSunDir"), foot = at;
                for (int i = 0; i < 30; i++) foot = at - sun * ((at.y - Mathf.Max(Island.Height(foot.x, foot.z), 0f)) / sun.y);
                body.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                Vector3 stood = eye.transform.position; Quaternion looked = eye.transform.rotation; float wide = eye.fieldOfView;
                eye.transform.SetPositionAndRotation(foot + Vector3.up * high, Quaternion.LookRotation(Vector3.down, Vector3.forward));
                eye.fieldOfView = 60f;
                Color32[] none = Take(0f), one = Take(0.9f), again = Take(0f);
                eye.transform.SetPositionAndRotation(stood, looked);
                eye.fieldOfView = wide;
                int dark = 0, far = 0;
                float metre = H * 0.5f / (Mathf.Tan(30f * Mathf.Deg2Rad) * high);
                // On a hill the shadow lies elsewhere than on the sea. So from every darkened place back along the light, up to where the whale is.
                bool Under(Vector2 pixel)
                {
                    Vector3 lens = foot + Vector3.up * high, way = new Vector3(pixel.x / (metre * high), -1f, pixel.y / (metre * high)), p = lens + way * high;
                    for (int k = 0; k < 12; k++) p = lens + way * (lens.y - Mathf.Max(Island.Height(p.x, p.z), 0f));
                    Vector3 off = p + sun * ((at.y - p.y) / sun.y) - at;
                    return off.x * off.x + off.z * off.z < 95f * 95f; // half its length, and its height once more, for the light comes from the side
                }
                // Even two unshadowed renders differ after moving the camera, so a shadow must darken the pixel against both.
                static int Light(Color32 c) => c.r + c.g + c.b;
                for (int i = 0; i < one.Length; i++)
                {
                    if (Mathf.Min(Light(none[i]), Light(again[i])) - Light(one[i]) < 24) continue;
                    dark++;
                    if (!Under(new Vector2(i % W - W * 0.5f, i / W - H * 0.5f))) far++;
                }
                Debug.Log($"ViewTests: the whale over {at:F0} darkens {dark} points, {far} of them where it is not between them and the sun");
                Assert.That(dark, Is.GreaterThan(1500), $"The whale over {at:F0} throws no shadow.");
                Assert.That(far, Is.LessThan(dark * 0.03f), $"The whale over {at:F0} throws more than one shadow.");
                yield return null;
            }
            Object.Destroy(paper);
            Object.Destroy(copy);
        }
    }
}
