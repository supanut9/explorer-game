using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The slow flight behind the title: six paths over the island, each at its own hour of the day. The last picture of
    /// one path melts into the first of the next.</summary>
    sealed class TitleFlight
    {
        readonly struct Knot
        {
            public readonly string Place;
            public readonly float X, Up, Z;
            public Knot(string place, float x, float up, float z) { Place = place; X = x; Up = up; Z = z; }
        }

        sealed class Path { public float Hour, FovFrom, FovTo, Seconds; public Knot[] Eye, Aim; }

        // Up is measured from the ground or the water at that spot.
        static readonly Path[] s_Paths =
        {
            new Path // in from the sea, over the pier and the roofs
            {
                Hour = 7.2f, FovFrom = 46f, FovTo = 42f, Seconds = 21f,
                Eye = new[] { new Knot("arrival", -30f, 3f, -62f), new Knot("arrival", -16f, 5f, -34f), new Knot("arrival", -9f, 11f, 0f), new Knot("plaza", -14f, 20f, -40f), new Knot("plaza", -26f, 27f, -6f) },
                Aim = new[] { new Knot("arrival", 4f, 4f, 20f), new Knot("plaza", 0f, 8f, -10f), new Knot("plaza", 4f, 10f, 20f), new Knot("stones", 0f, 12f, 60f), new Knot("summit", 0f, 10f, 0f) }
            },
            new Path // through the wheat to the windmill in the evening sun
            {
                Hour = 17.8f, FovFrom = 44f, FovTo = 40f, Seconds = 18f,
                Eye = new[] { new Knot("wheat", 34f, 5f, 26f), new Knot("wheat", 6f, 5f, 10f), new Knot("wheat", -18f, 9f, -8f), new Knot("windmill", 30f, 10f, -20f), new Knot("windmill", 14f, 14f, -34f) },
                Aim = new[] { new Knot("windmill", 0f, 12f, 0f), new Knot("windmill", 0f, 12f, 0f), new Knot("windmill", 0f, 11f, 0f), new Knot("windmill", 0f, 9f, 0f), new Knot("windmill", -4f, 6f, 10f) }
            },
            new Path // over the treetops to the Heart Tree
            {
                Hour = 10f, FovFrom = 50f, FovTo = 44f, Seconds = 20f,
                Eye = new[] { new Knot("stones", -62f, 12f, 26f), new Knot("forest_gate", 26f, 16f, -6f), new Knot("forest_gate", -20f, 24f, 14f), new Knot("giant_tree", 44f, 26f, -34f), new Knot("giant_tree", 30f, 30f, -46f) },
                Aim = new[] { new Knot("forest_gate", 0f, 8f, 0f), new Knot("giant_tree", 0f, 18f, 0f), new Knot("giant_tree", 0f, 20f, 0f), new Knot("giant_tree", 0f, 18f, 0f), new Knot("ruins", 0f, 14f, 0f) }
            },
            new Path // low over the lake, eyes on the mountain
            {
                Hour = 8.4f, FovFrom = 50f, FovTo = 44f, Seconds = 18f,
                Eye = new[] { new Knot("lake_centre", 52f, 7f, -34f), new Knot("lake_centre", 36f, 5f, -26f), new Knot("lake_centre", 12f, 6f, -16f), new Knot("lake_centre", -14f, 9f, 0f), new Knot("lake_centre", -36f, 15f, 16f) },
                Aim = new[] { new Knot("summit", 70f, -62f, -60f), new Knot("summit", 40f, -46f, -30f), new Knot("summit", 10f, -30f, 0f), new Knot("summit", 0f, -18f, 0f), new Knot("summit", 0f, -10f, 0f) }
            },
            new Path // round the dark lighthouse at dusk
            {
                Hour = 18.9f, FovFrom = 48f, FovTo = 42f, Seconds = 19f,
                Eye = new[] { new Knot("lighthouse", 62f, 4f, -64f), new Knot("lighthouse", 60f, 7f, -34f), new Knot("lighthouse", 50f, 16f, 0f), new Knot("lighthouse", 30f, 18f, 30f), new Knot("lighthouse", -6f, 24f, 40f) },
                Aim = new[] { new Knot("lighthouse", 0f, 12f, 0f), new Knot("lighthouse", 0f, 12f, 0f), new Knot("lighthouse", -6f, 10f, 0f), new Knot("beach", 10f, 8f, 0f), new Knot("plaza", 30f, 4f, 0f) }
            },
            new Path // out of the cherry trees and up the mountain at first light
            {
                Hour = 6.6f, FovFrom = 48f, FovTo = 40f, Seconds = 22f,
                Eye = new[] { new Knot("cherry", -34f, 10f, -30f), new Knot("cherry", -4f, 13f, -14f), new Knot("cherry", 30f, 20f, -30f), new Knot("summit", -84f, 46f, -108f), new Knot("summit", -30f, 56f, -124f) },
                Aim = new[] { new Knot("cherry", 30f, 6f, 26f), new Knot("summit", -10f, -20f, 0f), new Knot("summit", 0f, -12f, 0f), new Knot("summit", 0f, -8f, 0f), new Knot("summit", 0f, -6f, 0f) }
            }
        };

        const float MeltTime = 1.9f, Clearance = 2.4f;

        readonly VisualElement still;
        readonly Vector3[] eye = new Vector3[5], aim = new Vector3[5];
        RenderTexture picture;
        UiMove melt;
        int path = -1;
        float age, lift, pace = 1f;
        bool ready, rests;

        public TitleFlight(VisualElement layer)
        {
            still = Ui.Box("screen still", layer);
            Ui.Show(still, false);
        }

        /// <summary>Somebody reads a page before it: the flight comes to rest softly, and goes on as softly afterwards. Whoever gets dizzy looks for the switch
        /// against that on just this page.</summary>
        public bool Holds { private get; set; }

        /// <summary>Starts with the harbour, or with the next path when it has flown before.</summary>
        public void Begin()
        {
            path = path < 0 ? s_Paths.Length - 1 : path;
            Next();
        }

        void Next()
        {
            ready = false;
            age = 0f;
            lift = 0f;
            if (!Island.Ready) return;
            for (int tries = 0; tries < s_Paths.Length && !ready; tries++)
            {
                path = (path + 1) % s_Paths.Length;
                ready = Lay(s_Paths[path].Eye, eye) && Lay(s_Paths[path].Aim, aim);
            }
            if (ready) Clock.Hour = s_Paths[path].Hour;
        }

        static bool Lay(Knot[] knots, Vector3[] into)
        {
            for (int i = 0; i < knots.Length; i++)
            {
                if (!Island.HasPlace(knots[i].Place)) return false;
                Vector3 p = Island.Place(knots[i].Place);
                p.x += knots[i].X;
                p.z += knots[i].Z;
                p.y = Floor(p.x, p.z) + knots[i].Up;
                into[i] = p;
            }
            return true;
        }

        /// <summary>Ground or water, whichever is higher.</summary>
        public static float Floor(float x, float z) => Mathf.Max(Mathf.Max(Island.Height(x, z), Island.WaterLevel(x, z, out _)), 0f);

        /// <summary>Puts the camera where it belongs this frame. Call after everything else has moved.</summary>
        public void Tick(Camera cam, float dt)
        {
            Fade(dt);
            if (cam == null) return;
            if (!ready)
            {
                if (Island.Ready) Next();
                if (!ready) return;
            }
            Path p = s_Paths[path];
            pace = Mathf.MoveTowards(pace, Holds ? 0f : 1f, dt / 0.9f);
            dt *= UiEase.Smooth(pace);
            age += dt;
            bool calm = Comfort.CalmCamera; // then the island passes by in pictures, each from the middle of its path
            if (calm != rests) { rests = calm; Melt(cam); }
            float u = calm ? 0.5f : UiEase.Smooth(age / p.Seconds);
            Vector3 at = Along(eye, u), look = Along(aim, u);
            // never under the ground, and lifted early enough that it does not look like a jump
            float need = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 ahead = Along(eye, Mathf.Min(u + i * 0.02f, 1f));
                need = Mathf.Max(need, Floor(ahead.x, ahead.z) + Clearance - ahead.y);
            }
            lift = calm ? need : UiEase.Toward(lift, need, 0.35f, dt);
            at.y = Mathf.Max(at.y + lift, Floor(at.x, at.z) + Clearance * 0.5f);
            if (!calm) look += new Vector3(Mathf.Sin(age * 0.37f), Mathf.Sin(age * 0.53f + 1f) * 0.6f, Mathf.Sin(age * 0.29f + 2f)) * ((look - at).magnitude * 0.004f);
            cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at, Vector3.up));
            cam.fieldOfView = Mathf.Lerp(p.FovFrom, p.FovTo, u);
            if (age >= p.Seconds)
            {
                Melt(cam);
                Next();
            }
        }

        static Vector3 Along(Vector3[] p, float u)
        {
            int n = p.Length - 1;
            float f = Mathf.Clamp01(u) * n;
            int i = Mathf.Min((int)f, n - 1);
            float t = f - i;
            Vector3 a = p[Mathf.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Mathf.Min(i + 2, n)];
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
        }

        /// <summary>Keeps the present view as a picture on top and lets it fade while the camera is somewhere else already.</summary>
        public void Melt(Camera cam)
        {
            if (cam == null || Screen.width < 8 || Screen.height < 8) return;
            int w = Mathf.Min(Screen.width, 2560), h = Mathf.RoundToInt(w * (float)Screen.height / Screen.width);
            if (picture == null || picture.width != w || picture.height != h)
            {
                Release();
                // a format without alpha, so the picture covers whatever the shaders left in that channel
                var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.Default;
                picture = new RenderTexture(w, h, 24, format) { name = "Stillwind Still", hideFlags = HideFlags.DontSave };
            }
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = picture };
            if (!RenderPipeline.SupportsRenderRequest(cam, request)) return;
            RenderPipeline.SubmitRenderRequest(cam, request);
            still.style.backgroundImage = Background.FromRenderTexture(picture);
            melt.Set(1f);
            melt.Go(0f, MeltTime);
            still.style.opacity = 1f;
            Ui.Show(still, true);
        }

        void Fade(float dt)
        {
            if (!melt.Step(dt)) return;
            still.style.opacity = melt.Now;
            if (melt.Now <= 0f) Ui.Show(still, false);
        }

        /// <summary>Gives the memory back when the title closes.</summary>
        public void Release()
        {
            melt.Set(0f);
            Ui.Show(still, false);
            if (picture == null) return;
            still.style.backgroundImage = StyleKeyword.None;
            picture.Release();
            Object.Destroy(picture);
            picture = null;
        }
    }
}
