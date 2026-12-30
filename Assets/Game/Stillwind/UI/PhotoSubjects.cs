using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What a photograph can be of. Anything on the island may add itself; the picture then goes on its journal page.</summary>
    public static class PhotoSubjects
    {
        sealed class Subject
        {
            public string Id;
            public Func<Vector3> Where;
            public Func<Camera, bool> When;
            public float Radius, Reach, Weight = 2f;
        }

        static readonly List<Subject> s_All = new List<Subject>();
        static bool s_Own;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_All.Clear(); s_Seen.Clear(); s_Own = false; s_Look = null; }

        /// <summary>Adds a subject: a journal id, where its middle is right now, how large it is, and from how far it still counts.
        /// Several subjects may share an id. Return Nowhere from the function while it cannot be seen.</summary>
        public static void Register(string id, Func<Vector3> where, float radius, float reach = 0f)
        {
            if (where != null) s_All.Add(new Subject { Id = id, Where = where, Radius = radius, Reach = reach > 0f ? reach : Mathf.Clamp(radius * 14f, 12f, 160f) });
        }

        /// <summary>Adds something that has no place, like the stars: it counts when the function says so for the camera.</summary>
        public static void RegisterView(string id, Func<Camera, bool> inView)
        {
            if (inView != null) s_All.Add(new Subject { Id = id, When = inView });
        }

        public static void Unregister(string id, Func<Vector3> where) => s_All.RemoveAll(s => s.Id == id && s.Where == where);

        public static readonly Vector3 Nowhere = new Vector3(float.NaN, 0f, 0f);

        // ---- what the interface knows by itself
        // Animals and things are found by the name of their model or their name in the scene, whoever put them there.
        static readonly Dictionary<string, (string id, float radius)> s_Models = new Dictionary<string, (string, float)>
        {
            { "fox", ("fox", 0.4f) }, { "deer", ("deer", 0.8f) }, { "stag", ("deer", 0.9f) }, { "rabbit", ("rabbit", 0.25f) }, { "sheep", ("sheep", 0.6f) },
            { "cat", ("cat", 0.3f) }, { "duck", ("ducks", 0.3f) }, { "owl", ("owl", 0.3f) }, { "turtle", ("turtle", 0.6f) }, { "crab", ("crab", 0.2f) },
            { "frog", ("frog", 0.18f) }, { "butterfly", ("butterfly", 0.15f) }, { "fish_a", ("fish", 0.25f) }, { "fish_b", ("fish", 0.25f) }, { "fish_c", ("fish", 0.25f) },
            { "whale", ("whale", 22f) }, { "mushroom_bounce", ("mushroom", 1f) }, { "snowball", ("snowball", 0.6f) }, { "swing", ("swing", 1.4f) }, { "boat", ("boat", 1.6f) },
            { "Rowboat", ("boat", 1.6f) }, { "chest", ("chest", 0.5f) }, { "campfire", ("campfire", 0.7f) }, { "Campfire", ("campfire", 0.7f) }, { "Beach Fire", ("campfire", 0.7f) },
            { "dolphin", ("dolphins", 1.2f) }, { "Swing", ("swing", 1.4f) }, { "Handpan", ("music", 0.4f) }, { "Marimba", ("music", 0.6f) }
        };
        static readonly RaycastHit[] s_Hits = new RaycastHit[12];
        static List<(Renderer body, string id, float radius)> s_Seen = new List<(Renderer, string, float)>(), s_Coming = new List<(Renderer, string, float)>();

        static void Own()
        {
            if (s_Own || !Island.Ready) return;
            s_Own = true;
            // id, place, height of its middle, size, weight: a cat on the plaza is a picture of the cat
            Place("windmill", "windmill", 8f, 9f, 1.2f);
            Place("stones", "stones", 2f, 6f, 1.2f);
            Place("sluice", "sluice", 2f, 5f, 1.2f);
            Place("giant_tree", "giant_tree", 14f, 14f, 1.1f);
            Place("lighthouse", "lighthouse", 11f, 11f, 1.2f);
            Place("summit", "summit", 3f, 5f, 1.2f);
            Place("village", "plaza", 4f, 20f, 0.4f);
            Place("forest", "forest_gate", 6f, 16f, 0.4f);
            Place("cherry", "cherry", 5f, 22f, 0.5f);
            Place("hot_spring", "hot_spring", 0.6f, 4f, 0.9f);
            Place("waterfall", "waterfall", 5f, 8f, 1f);
            Place("ruins", "ruins", 4f, 12f, 0.7f);
            Place("viewpoint", "viewpoint", 1f, 14f, 0.4f);
            Place("islet", "islet", 2f, 14f, 0.8f);
            Place("swing", "swing", 1.5f, 2.5f, 1f);
            Register("home", () => Home.Named("home_yours") is Home h ? h.transform.position + Vector3.up * 1.6f : Nowhere, 2.6f, 26f);
            Register("scarf", () => SkyWhale.Current != null && SkyWhale.Current.Scarf is Vector3 knot ? knot : Nowhere, 12f, 260f);
            s_All[s_All.Count - 1].Weight = 6f; // the whale is much larger, but whoever aims at the knot means the scarf
            // The rarer one first: of two that count the same, the first is taken.
            Register("updraft", () => Player.Exists && Player.Current.State == MoveState.Glide && Player.Current.Velocity.y > 1f ? Player.Current.Position + Vector3.up : Nowhere, 1f, 40f);
            Register("glide", () => Player.Exists && Player.Current.State == MoveState.Glide ? Player.Current.Position + Vector3.up : Nowhere, 1f, 40f);
            Register("sky_back", () => Player.Exists && Player.Current.Position.y > 60f && Player.Current.Position.y - Island.Height(Player.Current.Position) > 35f ? Player.Current.Position + Vector3.up : Nowhere, 1f, 40f);
            RegisterView("aurora", c => Weather.Aurora > 0.3f && c.transform.forward.y > 0.08f);
            RegisterView("stargazing", c => Clock.IsNight && Weather.Clouds < 0.6f && c.transform.forward.y > 0.30f);
            RegisterView("sunrise", c => Clock.Hour > 5.2f && Clock.Hour < 7.4f && c.transform.forward.x > 0.55f && Mathf.Abs(c.transform.forward.y) < 0.35f);
            RegisterView("rainbow", c => Weather.Rainbow > 0.35f && c.transform.forward.y > -0.1f && SkySystem.Current != null && Vector3.Dot(c.transform.forward, SkySystem.Current.SunDirection) < -0.3f); // it stands opposite the sun
            RegisterView("fireflies", c => Clock.IsNight && Weather.Rain < 0.2f && Island.BiomeAt(c.transform.position) == Biome.Forest && c.transform.forward.y < 0.3f);
        }

        static void Place(string id, string place, float up, float radius, float weight)
        {
            if (!Island.HasPlace(place)) return;
            Vector3 p = Island.Place(place) + Vector3.up * up;
            Register(id, () => p, radius);
            s_All[s_All.Count - 1].Weight = weight;
        }

        /// <summary>Walks through the scene once and remembers everything whose model has a page. Slow, so call it when the camera comes out.</summary>
        public static void Gather()
        {
            Own();
            All();
            Look(int.MaxValue);
        }

        /// <summary>Looks again every twelve seconds, a small part in each picture, so that nobody notices. Call it all the time while the camera is out.</summary>
        public static void GatherOn()
        {
            if (s_Look != null) Look(250);
            else if (Time.unscaledTime > s_Again) All();
        }

        static void All()
        {
            var wild = UnityEngine.Object.FindAnyObjectByType<Scatter>(); // twelve thousand plants and stones, and none of them has a page
            s_Forest = wild != null ? wild.transform : null;
            s_Look = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            s_At = 0;
            s_Coming.Clear();
        }

        static void Look(int most)
        {
            for (; s_At < s_Look.Length && most > 0; s_At++, most--)
            {
                Renderer r = s_Look[s_At];
                if (r == null || s_Forest != null && r.transform.IsChildOf(s_Forest)) continue;
                for (Transform t = r.transform; t != null; t = t.parent)
                {
                    if (!s_Models.TryGetValue(t.name, out var m) || t.parent != null && t.parent.name == "spine") continue; // a body has a chest too, with a backpack on it
                    s_Coming.Add((r, m.id, m.radius));
                    break;
                }
            }
            if (s_At < s_Look.Length) return;
            (s_Seen, s_Coming) = (s_Coming, s_Seen);
            s_Look = null;
            s_Again = Time.unscaledTime + 12f;
        }
        static Renderer[] s_Look; // all there is, while it is being looked through
        static Transform s_Forest;
        static int s_At;
        static float s_Again;

        /// <summary>The journal page this view belongs to, or null. The largest thing near the middle wins.</summary>
        public static string InView(Camera cam)
        {
            if (cam == null) return null;
            Own();
            string best = null, view = null;
            float most = 0f;
            foreach (Subject s in s_All)
            {
                if (s.When != null) { if (view == null && Home.Now == null && s.When(cam)) view = s.Id; continue; } // a ceiling is no sky
                Weigh(cam, s.Id, s.Where(), s.Radius, s.Reach, s.Weight, ref best, ref most);
            }
            for (int i = 0; i < s_Seen.Count; i++)
            {
                (Renderer body, string id, float radius) = s_Seen[i];
                if (body == null || !body.enabled || !body.isVisible) continue;
                Weigh(cam, id, body.bounds.center, radius, Mathf.Clamp(radius * 30f, 7f, 400f), 3f, ref best, ref most);
            }
            return best ?? view;
        }

        static void Weigh(Camera cam, string id, Vector3 at, float radius, float reach, float weight, ref string best, ref float most)
        {
            if (float.IsNaN(at.x)) return;
            Vector3 eye = cam.transform.position, to = at - eye;
            float distance = to.magnitude;
            if (distance > reach + radius || distance < 0.05f) return;
            Vector3 v = cam.WorldToViewportPoint(at);
            if (v.z <= 0f || v.x < 0.04f || v.x > 0.96f || v.y < 0.02f || v.y > 0.98f) return;
            // share of the picture height it fills, more when it is near the middle
            float size = radius / (distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            float off = new Vector2(v.x - 0.5f, v.y - 0.5f).magnitude;
            float score = weight * Mathf.Min(size, 0.8f) * (1.25f - off);
            if (size < 0.045f || score <= most || Hidden(eye, to, distance, radius)) return;
            most = score;
            best = id;
        }

        static bool Hidden(Vector3 eye, Vector3 to, float distance, float radius)
        {
            int n = Physics.RaycastNonAlloc(eye, to / distance, s_Hits, Mathf.Max(distance - radius * 1.3f, 0.01f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform self = Player.Exists ? Player.Current.Root : null;
            for (int i = 0; i < n; i++) if (self == null || !s_Hits[i].transform.IsChildOf(self)) return true;
            return false;
        }
    }
}
