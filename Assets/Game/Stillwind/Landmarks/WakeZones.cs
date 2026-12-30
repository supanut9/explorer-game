using UnityEngine;

namespace Stillwind
{
    /// <summary>The awake part of the island. Around every woken landmark a circle grows until colour, wind and flowers have rolled
    /// across the land. Shaders read it as _SwWake, and the wave of flowers from the singing stones as _SwBloom.
    /// Also raises the wind, a step for each landmark.</summary>
    [DefaultExecutionOrder(-160)]
    public sealed class WakeZones : MonoBehaviour
    {
        const float GrowSeconds = 12f, BloomSeconds = 11.5f, BloomSize = 150f, AsleepWind = 0.22f, WindStep = 0.13f;
        static readonly int Wake_ = Shader.PropertyToID("_SwWake"), Bloom_ = Shader.PropertyToID("_SwBloom");
        static readonly string[] s_Places = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit" };
        static readonly float[] s_Size = { 130f, 130f, 120f, 130f, 110f, 170f };
        static WakeZones s_Here;

        readonly Vector4[] zones = new Vector4[6];
        readonly float[] age = new float[6]; // seconds since it woke, below 0 while it sleeps
        float wind = AsleepWind, bloomAge = -1f;
        Vector3 bloomAt;
        bool changed = true;

        /// <summary>The island's own wind without storms: 0.22 asleep, 1 with all six landmarks awake.</summary>
        public static float Breeze => s_Here != null ? s_Here.wind : AsleepWind;
        /// <summary>Added on top while the whale passes close by. The weather adds its own share.</summary>
        public static float Gale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Here = null; Gale = 0f; }

        /// <summary>The landmarks call this, so nobody has to put it in the scene.</summary>
        public static void Ensure()
        {
            if (s_Here != null) return;
            s_Here = FindAnyObjectByType<WakeZones>();
            if (s_Here == null) s_Here = new GameObject("Wake zones").AddComponent<WakeZones>();
        }

        /// <summary>How far the awake circle of a landmark reaches right now, in metres.</summary>
        public static float Radius(Landmark l) => s_Here != null ? s_Here.zones[(int)l].z : 0f;

        /// <summary>Sends a wave of opening flowers outward. They stay open behind it.</summary>
        public static void Bloom(Vector3 centre)
        {
            Ensure();
            s_Here.bloomAt = centre;
            s_Here.bloomAge = 0f;
        }

        /// <summary>How far the wave of flowers has come some seconds after it started, in metres.</summary>
        internal static float BloomAt(float seconds)
        {
            float t = Mathf.Clamp01(seconds / BloomSeconds);
            return BloomSize * (0.35f * t + 0.65f * LandmarkMath.Smooth(t));
        }

        void Awake() { if (s_Here == null) s_Here = this; }

        void OnEnable()
        {
            Progress.LandmarkWoken += Grow;
            Progress.Reset += Restore;
            Restore();
        }

        void OnDisable()
        {
            Progress.LandmarkWoken -= Grow;
            Progress.Reset -= Restore;
        }

        void Restore()
        {
            for (int i = 0; i < 6; i++) age[i] = Progress.IsAwake((Landmark)i) ? 1000f : -1f;
            wind = Goal;
            bool open = Progress.IsAwake(Landmark.Stones);
            bloomAge = open ? 1000f : -1f;
            if (open && Island.Ready) bloomAt = Island.Place("stones");
            changed = true;
        }

        void Grow(Landmark l)
        {
            if (age[(int)l] < 0f) age[(int)l] = 0f;
        }

        static float Goal => AsleepWind + WindStep * Mathf.Min(Progress.WokenCount, 6);

        void Update()
        {
            float dt = Time.deltaTime;
            wind = LandmarkMath.Damp(wind, Goal, 0.32f, dt);
            Wind.Strength = wind + WeatherDirector.Storm + Gale;

            for (int i = 0; i < 6; i++)
            {
                if (age[i] < 0f && zones[i].w <= 0f && !changed) continue;
                if (age[i] > GrowSeconds + 1f && !changed) continue;
                if (age[i] >= 0f) age[i] += dt;
                Vector3 at = Island.Ready ? Island.Place(s_Places[i]) : Vector3.zero;
                float grown = age[i] < 0f ? 0f : LandmarkMath.Smooth(age[i] / GrowSeconds);
                zones[i] = new Vector4(at.x, at.z, s_Size[i] * grown, age[i] < 0f ? 0f : LandmarkMath.Smooth(age[i] / 0.8f));
            }
            Shader.SetGlobalVectorArray(Wake_, zones);

            if (changed && Island.Ready && bloomAge > 500f) bloomAt = Island.Place("stones"); // an old journey, loaded before the island was there
            var bloom = Vector4.zero;
            if (bloomAge >= 0f)
            {
                bloomAge += dt;
                bloom = new Vector4(bloomAt.x, bloomAt.z, BloomAt(bloomAge), 1f);
            }
            Shader.SetGlobalVector(Bloom_, bloom);
            changed = !Island.Ready; // try again until the island is there
        }
    }
}
