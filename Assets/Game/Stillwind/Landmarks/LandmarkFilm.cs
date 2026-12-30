using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Plans a short film. Every glide is lifted until it clears ground and water, and the camera picks a side from
    /// which hills, houses and trees do not hide the subject.</summary>
    internal sealed class LandmarkFilm
    {
        static readonly float[] s_Sides = { 0f, 24f, -24f, 48f, -48f, 78f, -78f, 112f, -112f, 150f, -150f, 180f };
        readonly List<Shot> shots = new List<Shot>(8);
        List<Vector3> open; // pairs of points between which nothing may grow while the film runs
        public float Seconds { get; private set; }

        /// <summary>From one place to another while the eyes move from one thing to another.</summary>
        public LandmarkFilm Glide(Vector3 from, Vector3 to, Vector3 lookFrom, Vector3 lookTo, float seconds, float fovFrom, float fovTo, string caption = null, float clearance = 1.5f)
        {
            Lift(ref from, ref to, clearance);
            shots.Add(new Shot(from, to, lookFrom, seconds, fovFrom, caption) { LookTo = lookTo, FovTo = fovTo, Tidy = true });
            Seconds += seconds;
            return this;
        }

        /// <summary>Drifts past a subject. side is the compass heading from the subject to the camera; another side is used when that view is blocked.
        /// grace is how close to the subject something may still be in the way, because it is the subject.</summary>
        public LandmarkFilm Around(Vector3 subject, float side, float distance, float height, float seconds, float fov, float sweep = 12f, float push = 0.12f, string caption = null, float grace = 3f)
        {
            float yaw = FreeSide(subject, side, distance, height, grace, sweep, push);
            return Glide(Spot(subject, yaw - sweep * 0.5f, distance, height), Spot(subject, yaw + sweep * 0.5f, distance * (1f - push), height), subject, subject, seconds, fov, fov, caption);
        }

        /// <summary>For something tall in a wood: scattered plants between the shot just planned and it are out of the picture while the film runs.</summary>
        public LandmarkFilm Clear(Vector3 foot, float tall, float wide)
        {
            if (shots.Count == 0) return this;
            open ??= new List<Vector3>(256);
            Shot s = shots[shots.Count - 1];
            for (int i = 0; i <= 4; i++)
            {
                Vector3 eye = Vector3.Lerp(s.From, s.To, i / 4f), across = Vector3.Cross(Vector3.up, foot - eye).normalized * (wide * 0.5f);
                for (int k = 0; k <= 4; k++) { open.Add(eye); open.Add(foot + Vector3.up * (0.5f + tall * k / 4f)); }
                for (int k = 0; k < 4; k++) { open.Add(eye); open.Add(foot + Vector3.up * (tall * (k < 2 ? 0.5f : 0.8f)) + ((k & 1) == 0 ? across : -across)); }
            }
            return this;
        }

        /// <summary>The shot just planned as a still picture, for whoever takes no moving view: from so far along its way, 0 to 1.</summary>
        public LandmarkFilm Rest(float share)
        {
            if (shots.Count == 0) return this;
            Shot s = shots[shots.Count - 1];
            s.Rest = share;
            shots[shots.Count - 1] = s;
            return this;
        }

        /// <summary>The compass heading closest to the wished one from which nothing hides the subject.</summary>
        public static float FreeSide(Vector3 subject, float side, float distance, float height, float grace = 3f, float sweep = 0f, float push = 0f)
        {
            float best = float.MinValue, yaw = side;
            foreach (float turn in s_Sides)
            {
                float score = View(subject, side + turn - sweep * 0.5f, distance, height, grace) + View(subject, side + turn + sweep * 0.5f, distance * (1f - push), height, grace) - Mathf.Abs(turn) * 0.004f;
                if (score > best) { best = score; yaw = side + turn; }
                if (score > 1.99f) break;
            }
            return yaw;
        }

        public void Play(Action done)
        {
            var rig = Cam.Rig;
            if (rig == null || shots.Count == 0) { done?.Invoke(); return; }
            if (open == null) { rig.PlayFilm(shots.ToArray(), done); return; }
            var clearing = FilmClearing.Plan(open, shots[0].From, shots[0].To);
            rig.PlayFilm(shots.ToArray(), () => { clearing.Back(); done?.Invoke(); });
        }

        public static Vector3 Spot(Vector3 subject, float yaw, float distance, float height) => subject + LandmarkMath.FromYaw(yaw) * distance + Vector3.up * height;

        /// <summary>1 when the subject is in plain view from there, less when something stands in between.</summary>
        static float View(Vector3 subject, float yaw, float distance, float height, float grace)
        {
            var eye = Spot(subject, yaw, distance, height);
            float low = Lowest(eye);
            if (eye.y < low + 1.2f) eye.y = low + 1.2f;
            var way = subject - eye;
            float length = way.magnitude;
            if (length < 0.5f) return 0f;
            for (int i = 1; i < 10; i++)
            {
                var p = eye + way * (i / 10f);
                if (length * (1f - i / 10f) > grace && Island.Ready && Island.Height(p.x, p.z) > p.y - 0.2f) return i * 0.05f;
            }
            if (Physics.CheckSphere(eye, 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 0.1f;
            if (Physics.Linecast(eye, subject, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.distance < length - grace) return 0.3f + 0.4f * hit.distance / length;
            return Leaves(eye, eye + way * (1f - Mathf.Min(grace / length, 0.9f))) ? 0.75f : 1f;
        }

        // Trees only bump at the trunk, so their crowns are looked up: is one of them in the way?
        static bool Leaves(Vector3 eye, Vector3 to)
        {
            Vector3 mid = (eye + to) * 0.5f;
            float reach = (to - eye).magnitude * 0.5f + 7f;
            var trees = Scatter.Trees;
            for (int i = 0; i < trees.Count; i++)
            {
                Vector4 t = trees[i];
                float x = t.x - mid.x, z = t.z - mid.z;
                if (x * x + z * z > reach * reach) continue;
                if (Meets(eye, to, new Vector3(t.x, t.y + t.w * 0.62f, t.z), new Vector3(t.w * 0.32f, t.w * 0.38f, t.w * 0.32f))) return true;
            }
            return false;
        }

        /// <summary>Does the line touch an egg with this middle and these half sizes?</summary>
        public static bool Meets(Vector3 from, Vector3 to, Vector3 middle, Vector3 half)
        {
            Vector3 a = from - middle, d = to - from;
            a = new Vector3(a.x / half.x, a.y / half.y, a.z / half.z);
            d = new Vector3(d.x / half.x, d.y / half.y, d.z / half.z);
            return (a + d * Mathf.Clamp01(-Vector3.Dot(a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f))).sqrMagnitude < 1f;
        }

        /// <summary>Lowest place for a camera: just over the ground or the water.</summary>
        static float Lowest(Vector3 p)
        {
            if (!Island.Ready) return -1000f;
            return Mathf.Max(Island.Height(p.x, p.z), Island.WaterLevel(p.x, p.z, out _));
        }

        static void Lift(ref Vector3 from, ref Vector3 to, float clearance)
        {
            from.y = Mathf.Max(from.y, Lowest(from) + clearance);
            to.y = Mathf.Max(to.y, Lowest(to) + clearance);
            float need = 0f;
            for (int i = 1; i < 16; i++)
            {
                var p = Vector3.Lerp(from, to, i / 16f);
                need = Mathf.Max(need, Lowest(p) + clearance - p.y);
            }
            from.y += need;
            to.y += need;
        }

#if UNITY_EDITOR
        /// <summary>For pictures: wakes a landmark with its film, as if the player had done it. A bell that is awake is struck again.</summary>
        internal static string Wake(Landmark which)
        {
            var site = LandmarkSite.Of(which);
            if (site == null) return "no " + which;
            if (site.IsAwake && site is SummitBell bell) bell.Struck(1f);
            else site.WakeUp();
            return $"{which} awake {site.IsAwake}, {Game.Mode}";
        }
#endif
    }

    /// <summary>Takes plants out of the picture for the length of a film. They go in the frame of the first cut and are back in the frame in which
    /// the player's own view returns: the first behind the curtain, the second too, unless the film ends softly.</summary>
    [DefaultExecutionOrder(60), DisallowMultipleComponent, AddComponentMenu("")]
    internal sealed class FilmClearing : MonoBehaviour
    {
        readonly List<GameObject> away = new List<GameObject>(64);
        List<Vector3> lines;
        Vector3 first, still;
        float waited;
        bool gone;

        /// <summary>lines: pairs of points. first, still: where the camera of the film stands at its first cut, and where it does when the film is a row of still pictures.</summary>
        public static FilmClearing Plan(List<Vector3> lines, Vector3 first, Vector3 still)
        {
            var c = new GameObject("Clearing for a film") { hideFlags = HideFlags.DontSave }.AddComponent<FilmClearing>();
            c.lines = lines;
            c.first = first;
            c.still = still;
            return c;
        }

        void LateUpdate() // after the camera
        {
            var rig = Cam.Rig;
            bool film = rig != null && rig.InFilm;
            if (gone) { if (!film) Back(); return; }
            waited += Time.unscaledDeltaTime;
            if (film && rig.Camera != null && (Near(first) || Near(still))) Hide();
            else if (!film && waited > 1f) Back();
        }

        static bool Near(Vector3 at) => (Cam.Rig.Camera.transform.position - at).sqrMagnitude < 9f;

        void Hide()
        {
            gone = true;
            var scatter = FindAnyObjectByType<Scatter>();
            if (scatter == null || scatter.transform.childCount == 0) return;
            Vector3 low = lines[0], high = lines[0];
            foreach (var p in lines) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
            var all = scatter.transform.GetChild(0);
            for (int i = 0; i < all.childCount; i++)
            {
                var plant = all.GetChild(i);
                Vector3 at = plant.position;
                if (at.x < low.x - 7f || at.x > high.x + 7f || at.z < low.z - 7f || at.z > high.z + 7f || !plant.gameObject.activeSelf) continue;
                string kind = plant.name;
                if (!kind.StartsWith("tree_", StringComparison.Ordinal) && !kind.StartsWith("bush_", StringComparison.Ordinal) && !kind.StartsWith("fern_", StringComparison.Ordinal)) continue;
                var r = plant.GetComponentInChildren<MeshRenderer>();
                if (r != null && InTheWay(r.bounds)) away.Add(plant.gameObject);
            }
            foreach (var g in away) g.SetActive(false);
        }

        bool InTheWay(Bounds b)
        {
            Vector3 half = Vector3.Max(b.extents, Vector3.one * 0.2f);
            for (int i = 0; i < lines.Count; i += 2) if (LandmarkFilm.Meets(lines[i], lines[i + 1], b.center, half)) return true;
            return false;
        }

        public void Back()
        {
            Return();
            if (this != null) Destroy(gameObject);
        }

        void Return()
        {
            foreach (var g in away) if (g != null) g.SetActive(true);
            away.Clear();
        }

        void OnDestroy() => Return();
    }
}
