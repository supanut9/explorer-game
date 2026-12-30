using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>What floats through the air: rain, snow, pollen, seeds, petals, leaves, fireflies, powder snow, lines of wind, sunbeams, and dust in the light of a window.
    /// This class only decides how much of each there is right here and now. SwAir.shader works out every single one of them.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class AirParticles : MonoBehaviour
    {
        enum Kind { Rain, Splash, Snow, Mote, Fluff, Petal, Leaf, Firefly, Powder, Breeze, StrayLeaf, StrayPetal, Shaft, Dust }

        sealed class Layer
        {
            public string Word, Picture;      // shader keyword, texture in the bank or null
            public int Most, Corners = 6;     // how many at full density, vertices of one
            public Vector3 Box;               // metres
            public float Fall, Carried;       // metres per second downward, and along the wind at strength 1
            public float Light = 1f, Ease = 0.4f; // brightness (speed for the wind lines), how much of the density may change per second
            public int From;                  // lowest picture quality that shows it
            public bool Indoors;              // only between the walls of the room that is open
            public Material Mat;
            public Vector3 Drift;
            public float Amount, Goal;
        }

        static readonly int Tex_ = Shader.PropertyToID("_AirTex"), Box_ = Shader.PropertyToID("_AirBox"), Drift_ = Shader.PropertyToID("_AirDrift"), Flow_ = Shader.PropertyToID("_AirFlow"), Many_ = Shader.PropertyToID("_AirMany"),
            Order_ = Shader.PropertyToID("_AirOrder"), Now_ = Shader.PropertyToID("_AirNow");
        static readonly float[] s_Quality = { 0.55f, 1f, 1.35f };

        readonly Layer[] m_Layers =
        {
            new Layer { Word = "AIR_RAIN", Most = 4800, Box = new Vector3(22f, 14f, 22f), Fall = 9f, Carried = 2.6f, Ease = 1f },
            new Layer { Word = "AIR_SPLASH", Most = 1300, Box = new Vector3(20f, 10f, 20f), Ease = 1f },
            new Layer { Word = "AIR_SNOW", Picture = "snowflake_atlas", Most = 4800, Box = new Vector3(19f, 11f, 19f), Fall = 1.1f, Carried = 1.5f },
            new Layer { Word = "AIR_MOTE", Most = 800, Box = new Vector3(15f, 8f, 15f), Fall = 0.02f, Carried = 0.5f, Ease = 0.3f },
            new Layer { Word = "AIR_FLUFF", Picture = "seed_fluff", Most = 200, Box = new Vector3(26f, 10f, 26f), Fall = 0.06f, Carried = 1.6f, Ease = 0.2f },
            new Layer { Word = "AIR_PETAL", Picture = "petal_atlas", Most = 700, Box = new Vector3(20f, 9f, 20f), Fall = 0.55f, Carried = 1.3f, Ease = 0.2f },
            new Layer { Word = "AIR_LEAF", Picture = "leaf_fall_atlas", Most = 380, Box = new Vector3(22f, 10f, 22f), Fall = 0.75f, Carried = 1.2f, Ease = 0.2f },
            new Layer { Word = "AIR_FIREFLY", Most = 320, Box = new Vector3(42f, 7f, 42f), Light = 2.2f, Ease = 0.15f },
            new Layer { Word = "AIR_POWDER", Most = 550, Box = new Vector3(40f, 10f, 40f), Fall = 0.15f, Carried = 5f, Ease = 0.3f },
            new Layer { Word = "AIR_BREEZE", Most = 34, Corners = 264, Box = new Vector3(70f, 20f, 70f), Light = 9f, Ease = 0.2f },
            new Layer { Word = "AIR_STRAY", Picture = "leaf_fall_atlas", Most = 170, Box = new Vector3(24f, 10f, 24f), Light = 1f, Ease = 0.2f, From = 1 }, // light: how big
            new Layer { Word = "AIR_STRAY", Picture = "petal_atlas", Most = 260, Box = new Vector3(20f, 10f, 20f), Light = 0.62f, Ease = 0.2f, From = 1 },
            new Layer { Word = "AIR_SHAFT", Most = 44, Box = new Vector3(34f, 10f, 34f), Light = 0.085f, Ease = 0.12f, From = 1 },
            new Layer { Word = "AIR_MOTE", Most = 2600, Box = new Vector3(8f, 3.6f, 8f), Fall = 0.012f, Light = 3f, Ease = 0.6f, Indoors = true },
        };

        float m_Seconds, m_Roof, m_RoofGoal, m_Wait, m_Glowing;
        double m_LastDraw;
        MaterialPropertyBlock m_Order;
        int m_Number;
        int m_Warm = 4; // the first frames draw one invisible thing of every kind, so no shader has to be prepared in the middle of a walk

        void OnEnable()
        {
            m_Order ??= new MaterialPropertyBlock();
            RenderPipelineManager.beginCameraRendering += Draw;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            foreach (Layer l in m_Layers) { SkySystem.Kill(l.Mat); l.Mat = null; }
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            Breathe(SkySystem.View(), Time.deltaTime, Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            // when they are clearly all around you
            m_Glowing = Game.Playing && m_Layers[(int)Kind.Firefly].Amount > 0.5f ? m_Glowing + Time.deltaTime : 0f;
            if (m_Glowing > 4f) { m_Glowing = 0f; Progress.Discover("fireflies"); }
        }

        // real: seconds on the player's own watch. In photo mode time nearly stands still, but the night still brings its fireflies.
        void Breathe(Vector3 eye, float dt, float real)
        {
            m_Wait -= real;
            if (m_Wait <= 0f || !Application.isPlaying) { m_Wait = 0.25f; Look(eye); }
            m_Seconds = Mathf.Repeat(m_Seconds + dt, 7200f);
            m_Roof = Mathf.MoveTowards(m_Roof, m_RoofGoal, real * 1.6f);
            Vector3 wind = Wind.Direction * Wind.Strength;
            foreach (Layer l in m_Layers)
            {
                l.Amount = Application.isPlaying ? Mathf.MoveTowards(l.Amount, l.Goal, real * l.Ease) : l.Goal;
                // everything repeats after eight boxes, so the numbers stay small and nothing ever jumps
                Vector3 d = l.Drift + (wind * l.Carried + Vector3.down * l.Fall) * dt, b = l.Box * 8f;
                l.Drift = new Vector3(Mathf.Repeat(d.x, b.x), Mathf.Repeat(d.y, b.y), Mathf.Repeat(d.z, b.z));
            }
        }

        // ------------------------------------------------------------------ how much of what
        void Look(Vector3 eye)
        {
            SkySystem sky = SkySystem.Current;
            float night = sky != null ? sky.Night : 0f, sun = sky != null ? SkyMath.Smooth(1f, 9f, sky.SunHeight) * (1f - 0.85f * sky.Overcast) : 1f;
            float dry = 1f - SkyMath.Smooth(0f, 0.22f, Weather.Rain + Weather.Snowfall), breeze = Mathf.Clamp01(Wind.Strength);
            float ground = 0f, meadow = 0f, forest = 0f, cherry = 0f, lake = 0f, summit = 0f;
            bool under = false;
            if (Island.Ready)
            {
                ground = Mathf.Max(Island.Height(eye.x, eye.z), 0f);
                Biome here = Island.BiomeAt(eye);
                meadow = here == Biome.Meadow || here == Biome.Windmill ? 1f : here == Biome.Village || here == Biome.Cherry || here == Biome.Cliffs || here == Biome.Forest ? 0.35f : 0f;
                forest = Near("giant_tree", eye, 80f, 122f);
                cherry = Near("cherry", eye, 38f, 72f);
                lake = Near("lake_centre", eye, 82f, 112f);
                summit = Near("summit", eye, 110f, 170f) * SkyMath.Smooth(82f, 102f, eye.y);
                under = WaterSurface.Depth(eye) > 0.05f;
            }
            float above = eye.y - ground, low = 1f - SkyMath.Smooth(14f, 42f, above), green = SkyMath.Smooth(1.2f, 3.5f, ground) * SkyMath.Smooth(92f, 62f, ground);
            m_RoofGoal = Weather.Rain + Weather.Snowfall > 0.02f && Physics.Raycast(eye + Vector3.up * 0.2f, Vector3.up, 16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? 1f : 0f;

            Want(Kind.Rain, Weather.Rain);
            Want(Kind.Splash, Weather.Rain * SkyMath.Smooth(16f, 7f, above));
            Want(Kind.Snow, Weather.Snowfall);
            Want(Kind.Mote, sun * dry * low * green * Mathf.Lerp(0.55f, 1f, Mathf.Max(forest, Clock.Golden)));
            Want(Kind.Fluff, meadow * dry * low * green * (1f - 0.75f * night) * Mathf.Lerp(0.35f, 1f, breeze));
            Want(Kind.Petal, cherry * low * (0.35f + 0.65f * dry) * Mathf.Lerp(0.45f, 1f, breeze));
            Want(Kind.Leaf, forest * low * (0.35f + 0.65f * dry) * Mathf.Lerp(0.30f, 1f, breeze));
            Want(Kind.Firefly, SkyMath.Smooth(0.45f, 0.85f, night) * Mathf.Max(forest, lake) * dry * SkyMath.Smooth(30f, 12f, above));
            Want(Kind.Powder, summit * (0.45f + 0.55f * breeze) * SkyMath.Smooth(40f, 14f, above));
            Want(Kind.Breeze, SkyMath.Smooth(0.32f, 0.95f, Wind.Strength) * (1f - 0.7f * Weather.Rain) * Mathf.Lerp(1f, 0.5f, night) * SkyMath.Smooth(110f, 45f, above));
            float still = low * dry * SkyMath.Smooth(0.3f, 0.7f, Wind.Strength);
            Want(Kind.StrayLeaf, Mathf.Max(forest, 0.35f * green * (1f - cherry)) * still);
            Want(Kind.StrayPetal, cherry * still);
            // sunbeams need trees, a low sun and a little mist left from the night
            float hour = Clock.Hour, early = SkyMath.Smooth(6.0f, 7.2f, hour) * SkyMath.Smooth(11.5f, 9.4f, hour), late = 0.6f * SkyMath.Smooth(16.2f, 17.4f, hour) * SkyMath.Smooth(19.2f, 18.4f, hour);
            Want(Kind.Shaft, forest * sun * dry * SkyMath.Smooth(12f, 5f, above) * Mathf.Max(early, late) * Mathf.Lerp(0.8f, 1f, Weather.Fog));
            Want(Kind.Dust, Home.Now != null ? sun : 0f); // it dances where the sun falls through a window
            if (under) foreach (Layer l in m_Layers) l.Goal = l.Amount = 0f;
        }

        void Want(Kind k, float amount) => m_Layers[(int)k].Goal = Mathf.Clamp01(amount);

        static float Near(string place, Vector3 p, float all, float none) => Island.HasPlace(place) ? SkyMath.Smooth(none, all, Island.FlatDistance(place, p)) : 0f;

        // ------------------------------------------------------------------ drawing
        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView || (cam.cullingMask & (1 << gameObject.layer)) == 0) return;
            Vector3 eye = cam.transform.position;
            if (!Application.isPlaying)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                float dt = Mathf.Clamp((float)(now - m_LastDraw), 0f, 0.1f);
                Breathe(eye, dt, dt);
                m_LastDraw = now;
            }
            else if (m_Warm <= 0 && WaterSurface.Depth(eye) > 0.05f) return; // any lens under water, not only the player's
            // Photos and the title film render the same camera twice in one frame, and Unity may still hold the orders of the first time.
            // Every order carries its number, and the shader leaves out those that are not from right now.
            m_Number = (m_Number + 1) & 0xffff;
            m_Order.SetFloat(Order_, m_Number);
            Shader.SetGlobalFloat(Now_, m_Number);
            float quality = s_Quality[Mathf.Clamp(Settings.Quality, 0, 2)];
            Vector3 wind = Wind.Direction * Wind.Strength;
            bool warm = m_Warm > 0;
            if (warm) m_Warm--;
            foreach (Layer l in m_Layers)
            {
                float many = l.Most * l.Amount * quality;
                if ((many < 0.3f || Settings.Quality < l.From) && !warm || !Ready(l)) continue;
                l.Mat.SetVector(Drift_, new Vector4(l.Drift.x, l.Drift.y, l.Drift.z, m_Seconds));
                Vector3 v = wind * l.Carried + Vector3.down * l.Fall;
                l.Mat.SetVector(Flow_, new Vector4(v.x, v.y, v.z, l.Light));
                l.Mat.SetVector(Many_, new Vector4(many, 1f / (1f + 0.12f * many), m_Roof, l.Indoors ? 1f : 0f));
                var p = new RenderParams(l.Mat)
                {
                    camera = cam, matProps = m_Order, layer = gameObject.layer, worldBounds = new Bounds(eye, Vector3.one * 200f), shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
                Graphics.RenderPrimitives(p, MeshTopology.Triangles, l.Corners, Mathf.Max(1, Mathf.CeilToInt(many)));
            }
        }

        static bool Ready(Layer l)
        {
            if (l.Mat != null) return true;
            Shader shader = Bank.Shader("Stillwind/Air");
            if (shader == null) return false;
            l.Mat = new Material(shader) { name = l.Word, hideFlags = HideFlags.HideAndDontSave };
            l.Mat.EnableKeyword(l.Word);
            Texture picture = l.Picture != null ? Bank.Texture(l.Picture) : null;
            if (picture != null) l.Mat.SetTexture(Tex_, picture);
            l.Mat.SetVector(Box_, new Vector4(l.Box.x, l.Box.y, l.Box.z, picture != null ? 1f : 0f));
            return true;
        }
    }
}
