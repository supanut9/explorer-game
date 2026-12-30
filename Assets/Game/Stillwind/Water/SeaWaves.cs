using UnityEngine;

namespace Stillwind
{
    /// <summary>The shape of the sea. Every number lives here: the GPU gets them as globals and does the same sums in SwSea.hlsl,
    /// so boats, buoys and swimmers ride exactly the waves you see. Change both together.</summary>
    public static class SeaWaves
    {
        public const int Count = 5;

        readonly struct Wave
        {
            public readonly float Length, Calm, Lively, Push, Turn;
            public Wave(float length, float calm, float lively, float push, float turn) { Length = length; Calm = calm; Lively = lively; Push = push; Turn = turn; }
        }

        // metres long, metres high asleep, metres high awake, sideways push (sharper crests), degrees off the wind
        static readonly Wave[] s_Waves =
        {
            new Wave(58f, 0.170f, 0.36f, 1.3f, -12f),
            new Wave(37f, 0.090f, 0.26f, 1.5f, 17f),
            new Wave(23f, 0.030f, 0.17f, 1.7f, -38f),
            new Wave(13.5f, 0.012f, 0.105f, 1.8f, 44f),
            new Wave(7.9f, 0.004f, 0.055f, 1.8f, 8f),
        };

        const float Crowding = 0.8f; // how breakers bunch up as they near the land
        static readonly Vector2 s_Shelter = new Vector2(96f, 74f); // metres around the harbour that stay calm

        static readonly Vector4[] s_A = new Vector4[Count], s_B = new Vector4[Count];
        static readonly float[] s_Phase = new float[Count];
        static Vector4 s_Shore, s_ShoreTime, s_Bay;
        static float s_Breakers, s_Wind = -1f, s_Heading, s_LakeA, s_LakeB, s_LakeHigh;

        static byte[] s_Coast;
        static int s_CoastRes;

        static readonly int WaveA = Shader.PropertyToID("_SwWaveA"), WaveB = Shader.PropertyToID("_SwWaveB"), ShoreId = Shader.PropertyToID("_SwShore"),
            ShoreTimeId = Shader.PropertyToID("_SwShoreTime"), BayId = Shader.PropertyToID("_SwBay"), LakeId = Shader.PropertyToID("_SwLakeBob");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            System.Array.Clear(s_Phase, 0, Count);
            s_Breakers = s_LakeA = s_LakeB = 0f;
            s_Wind = -1f; // take the wind of the new session at once, not slowly from the old one
        }

        /// <summary>0 while the island sleeps, 1 once its wind is back.</summary>
        public static float Lively => s_ShoreTime.y;

        /// <summary>Moves every wave on by dt. waves: how many of the five to use.</summary>
        public static void Step(float dt, float wind, int waves)
        {
            s_Wind = s_Wind < 0f ? wind : Mathf.Lerp(s_Wind, wind, 1f - Mathf.Exp(-dt * 0.5f)); // the sea answers the wind slowly
            float lively = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 1f, s_Wind));
            float storm = 1f + Mathf.Max(0f, s_Wind - 1f) * 0.9f;
            float tempo = Mathf.Lerp(0.62f, 0.92f, lively);
            for (int i = 0; i < Count; i++)
            {
                Wave w = s_Waves[i];
                float k = 2f * Mathf.PI / w.Length;
                s_Phase[i] = Mathf.Repeat(s_Phase[i] + Mathf.Sqrt(9.81f * k) * tempo * dt, 2f * Mathf.PI);
                float a = i < waves ? Mathf.Lerp(w.Calm, w.Lively, lively) * storm : 0f;
                float turn = s_Heading + w.Turn * Mathf.Deg2Rad;
                float x = Mathf.Cos(turn), z = Mathf.Sin(turn);
                s_A[i] = new Vector4(x * k, z * k, s_Phase[i], a);
                s_B[i] = new Vector4(x * w.Push * a, z * w.Push * a, k, w.Length);
            }
            float seconds = Mathf.Lerp(6.6f, 4.9f, lively);
            s_Breakers = Mathf.Repeat(s_Breakers + dt / seconds, 1024f);
            s_Shore = new Vector4(s_Breakers, Crowding, Mathf.Lerp(0.17f, 0.42f, lively) * storm, Mathf.Lerp(0.16f, 0.30f, lively) * storm);
            s_ShoreTime = new Vector4(seconds, lively, Mathf.InverseLerp(0.92f, 1.35f, s_Wind), 0f);
            s_LakeA = Mathf.Repeat(s_LakeA + dt * 1.15f, 2f * Mathf.PI);
            s_LakeB = Mathf.Repeat(s_LakeB + dt * 1.47f, 2f * Mathf.PI);
            s_LakeHigh = Mathf.Lerp(0.006f, 0.022f, lively) * storm;
        }

        /// <summary>Hands everything to the shaders. gate: how hard the open sluice draws the lake's water, 0..1.</summary>
        public static void Push(float gate)
        {
            Shader.SetGlobalVectorArray(WaveA, s_A);
            Shader.SetGlobalVectorArray(WaveB, s_B);
            Shader.SetGlobalVector(ShoreId, s_Shore);
            Shader.SetGlobalVector(ShoreTimeId, s_ShoreTime);
            Shader.SetGlobalVector(BayId, s_Bay);
            Shader.SetGlobalVector(LakeId, new Vector4(s_LakeA, s_LakeB, s_LakeHigh, gate));
        }

        /// <summary>How far waves lift the sea above its resting level at a spot.</summary>
        public static float Height(float x, float z)
        {
            float ax = x, az = z, y = 0f, ground = 0f;
            for (int k = 0; k < 3; k++) // waves also push sideways: look for the water that ends up here
            {
                ground = Island.Height(ax, az);
                Swell(ax, az, SwellSize(ax, az, ground), out float dx, out y, out float dz);
                ax = x - dx;
                az = z - dz;
            }
            return y + ShoreHeight(ax, az, ground);
        }

        /// <summary>The lake barely moves, but a boat on it should.</summary>
        public static float LakeHeight(float x, float z) =>
            s_LakeHigh * (Mathf.Sin(x * 0.55f + z * 0.31f - s_LakeA) + 0.7f * Mathf.Sin(x * -0.38f + z * 0.62f - s_LakeB));

        // ---------------------------------------------------------------- the same functions as in SwSea.hlsl
        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static float OpenSea(float x, float z)
        {
            float qx = (x - s_Bay.x) * s_Bay.z, qz = (z - s_Bay.y) * s_Bay.w;
            return Mathf.Lerp(0.20f, 1f, Smooth(0.70f, 1.30f, Mathf.Sqrt(qx * qx + qz * qz)));
        }

        static float SwellSize(float x, float z, float ground) => Smooth(0.3f, 7.5f, -ground) * OpenSea(x, z);

        static void Swell(float x, float z, float size, out float dx, out float y, out float dz)
        {
            dx = y = dz = 0f;
            for (int i = 0; i < Count; i++)
            {
                float a = s_A[i].x * x + s_A[i].y * z - s_A[i].z, c = Mathf.Cos(a) * size;
                dx += s_B[i].x * c;
                dz += s_B[i].y * c;
                y += s_A[i].w * Mathf.Sin(a) * size;
            }
        }

        static float Shift(float x, float z) =>
            0.34f * Mathf.Sin(x * 0.043f + z * 0.031f) + 0.21f * Mathf.Sin(x * -0.029f + z * 0.071f + 1.7f) + 0.10f * Mathf.Sin(x * 0.151f + z * 0.117f + 4.1f);

        static float Breaker(float f)
        {
            float back = Mathf.Clamp01(1f - f * 1.55f), face = Mathf.Clamp01((f - 0.80f) * 5f);
            return Mathf.Max(back * back, face * face * (3f - 2f * face));
        }

        static float Size(float n) => 0.66f + 0.34f * Mathf.Repeat(n * 0.6180340f, 1f);

        static float RunUp(float f)
        {
            float up = 1f - Mathf.Clamp01(f / 0.34f), down = Mathf.Clamp01((f - 0.34f) / 0.66f);
            return f < 0.34f ? 1f - up * up : 1f - down * down;
        }

        static float ShoreHeight(float x, float z, float ground)
        {
            float s = Offshore(x, z);
            if (s >= 44f) return 0f; // open sea: swell only
            float open = OpenSea(x, z), shift = Shift(x, z) + s_Shore.x;
            float u = shift + s_Shore.y * Mathf.Sqrt(Mathf.Max(s, 0f) + 4f), n = Mathf.Floor(u);
            float u0 = shift + s_Shore.y * 2f, n0 = Mathf.Floor(u0);
            float grow = Smooth(44f, 9f, s), tired = Mathf.Lerp(0.40f, 1f, Smooth(0f, 8f, s)) * Smooth(-4f, 0f, s);
            float high = s_Shore.z * grow * tired * Size(n) * open;
            high = Mathf.Min(high, Mathf.Max(-ground, 0f) * 0.5f + 0.05f);
            float wash = s_Shore.w * Size(n0) * open * RunUp(u0 - n0) * (1f - Smooth(0f, 9f, s));
            return high * Breaker(u - n) + wash;
        }

        /// <summary>Learns the island: which way its wind blows, where the harbour lies and how far away the coast is.</summary>
        public static void Bind(IslandData data)
        {
            s_Heading = Mathf.Atan2(Wind.Direction.z, Wind.Direction.x);
            Vector3 harbour = Island.Place("arrival");
            s_Bay = new Vector4(harbour.x, harbour.z, 1f / s_Shelter.x, 1f / s_Shelter.y);
            s_Coast = null;
            Texture2D map = data.extra;
            if (map == null || !map.isReadable) return; // without it boats still feel the swell, just not the breakers
            var pixels = map.GetPixels32();
            var coast = new byte[pixels.Length];
            for (int i = 0; i < coast.Length; i++) coast[i] = pixels[i].r;
            s_CoastRes = map.width;
            s_Coast = coast;
        }

        /// <summary>Metres from the coast, positive out at sea, 48 at most.</summary>
        static float Offshore(float x, float z)
        {
            if (s_Coast == null) return 48f;
            float size = Island.Data.size, u = (x / size + 0.5f) * s_CoastRes - 0.5f, v = (z / size + 0.5f) * s_CoastRes - 0.5f;
            int iu = Mathf.FloorToInt(u), iv = Mathf.FloorToInt(v), last = s_CoastRes - 1;
            float fu = u - iu, fv = v - iv;
            int x0 = Mathf.Clamp(iu, 0, last), x1 = Mathf.Clamp(iu + 1, 0, last), z0 = Mathf.Clamp(iv, 0, last) * s_CoastRes, z1 = Mathf.Clamp(iv + 1, 0, last) * s_CoastRes;
            float lo = s_Coast[z0 + x0] + (s_Coast[z0 + x1] - s_Coast[z0 + x0]) * fu, hi = s_Coast[z1 + x0] + (s_Coast[z1 + x1] - s_Coast[z1 + x0]) * fu;
            return 48f - (lo + (hi - lo) * fv) / 255f * 96f;
        }
    }
}
