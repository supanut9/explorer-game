using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The script of the awakening. Everything is written down against one clock that starts with the film: how the body feels,
    /// where it flies and where the camera stands. Skipping the film changes nothing up there.</summary>
    public static class SkyWhaleFilm
    {
        /// <summary>When it leaves its place, when the film is over, and when it is back on its round.</summary>
        public const float Leaves = 15f, Ends = 41.6f, Home = 44f;
        /// <summary>Where on the round the dance ends.</summary>
        public const float HomeAt = 3.95f;
        /// <summary>When its eye finds the one who looks.</summary>
        public const float Finds = 12.75f;

        internal static readonly Vector2[] // the lid trembles, opens a crack, sinks again, and then slowly lets the morning in
            Shut = { V(9.7f, 1f), V(10.15f, 0.90f), V(10.45f, 0.96f), V(11.25f, 0.58f), V(11.6f, 0.66f), V(12.9f, 0.06f), V(13.95f, 0f), V(14.09f, 1f), V(14.40f, 0.02f), V(15f, 0f) },
            Fold = { V(13.6f, 1f), V(18.6f, 0f) },
            Arch = { V(12.6f, 0f), V(16.4f, 0.9f), V(19.6f, 0f), V(24f, -0.25f), V(27.2f, -0.2f), V(29.6f, 0.65f), V(33f, 0f) },
            Stroke = { V(15.2f, 0f), V(18f, 0.7f), V(20.5f, 1f), V(23.5f, 0.75f), V(25.6f, 0.12f), V(29.4f, 0.15f), V(31f, 1f), V(38f, 1f), V(42f, 0.6f) },
            Beat = { V(15f, 0.12f), V(20f, 0.17f), V(29.4f, 0.16f), V(31.5f, 0.24f), V(37f, 0.2f), V(43f, 0.12f) },
            Mouth = { V(14.6f, 0f), V(15.8f, 0.8f), V(19f, 0.6f), V(21.4f, 0f), V(33f, 0f), V(34.2f, 0.7f), V(37.5f, 0.5f), V(39f, 0f) },
            Look = { V(9.5f, 0f), V(12.5f, -7f), V(15.2f, -7f), V(18f, 0f) },
            Gale = { V(24.8f, 0f), V(27.4f, 0.55f), V(29.6f, 0.75f), V(34f, 0f) };

        static Vector2 V(float time, float value) => new Vector2(time, value);

        /// <summary>The value at a moment: soft steps from one note to the next.</summary>
        public static float Read(Vector2[] line, float t)
        {
            if (t <= line[0].x) return line[0].y;
            for (int i = 1; i < line.Length; i++)
                if (t < line[i].x) return Mathf.Lerp(line[i - 1].y, line[i].y, LandmarkMath.Smooth((t - line[i - 1].x) / (line[i].x - line[i - 1].x)));
            return line[line.Length - 1].y;
        }

        /// <summary>From its bed around to the meadow, down over the singing stones, up past the windmill and out to the west coast.
        /// The numbers come from a search for the calmest curve that keeps the whole body clear of the island.</summary>
        public static List<SkyWhaleFlight.Leg> Dance(Vector3 bed, float facing)
        {
            Vector3 home = SkyWhaleRoute.At(HomeAt), on = SkyWhaleRoute.Slope(HomeAt).normalized * 16f;
            float[] when = { Leaves, 21f, 25.4f, 29.2f, 34f, Home };
            Vector3[] at = { bed, new Vector3(51.2f, 96.6f, 69.9f), new Vector3(8.1f, 63.3f, 31.1f), new Vector3(-2.3f, 53.2f, -46.9f), new Vector3(-43.4f, 84.8f, -160.6f), home };
            Vector3[] way = { LandmarkMath.FromYaw(facing) + Vector3.up * 0.4f, new Vector3(-11.9f, -7.3f, -2.1f), new Vector3(-6.3f, -7.5f, -15.7f), new Vector3(-0.8f, 2.6f, -24f), new Vector3(-16.4f, 6.9f, -21.1f), on };
            var legs = new List<SkyWhaleFlight.Leg>(5);
            for (int i = 1; i < at.Length; i++) legs.Add(new SkyWhaleFlight.Leg(at[i - 1], way[i - 1], at[i], way[i], when[i] - when[i - 1]));
            return legs;
        }

        /// <summary>Seven looks at it. Most of them are tied to the body, so they stay right when something small changes.</summary>
        internal static Shot[] Shots(Transform whale, Transform eyeAt)
        {
            Vector3 eye = SkyWhaleBody.Eye, gaze = SkyWhaleBody.Gaze;
            Vector3 stones = Stand(-7f, -80f, 1.7f), meadow = Stand(-44f, -41f, 1.5f);
            return new[]
            {
                // the rock over the stones, and something is different about it
                On(whale, stones, stones + new Vector3(1.6f, 0.5f, 4f), new Vector3(0f, -46f, 0f), new Vector3(0f, -24f, 0f), 4.7f, 56f, 48f, "The rock in the sky takes a breath."),
                // the shell comes off
                Beside(whale, new Vector3(-60f, -5f, 36f), new Vector3(-51f, -11f, 0f), new Vector3(-8f, -8f, 20f), new Vector3(-8f, -9f, -6f), 4.8f, 50f, 54f),
                // an eye as tall as a door
                Beside(eyeAt, eye + gaze * 17f + Vector3.up * 0.8f, eye + gaze * 11.2f + Vector3.up * 0.1f, eye + new Vector3(0f, 0.1f, 1.2f), eye + new Vector3(0f, 0.1f, 0.3f), 5.2f, 40f, 34f, "It was listening all along."),
                // it stretches, for the first time in a thousand years
                On(whale, new Vector3(4f, 86f, 20f), new Vector3(-2f, 80f, 14f), new Vector3(0f, -7f, 14f), new Vector3(0f, -6f, 6f), 5.7f, 54f, 60f),
                // down the meadow and past, in one look
                On(whale, meadow, meadow + new Vector3(-0.5f, 0.1f, 1.2f), new Vector3(0f, -9f, 12f), new Vector3(0f, -5f, -22f), 10.4f, 58f, 64f),
                // along its back into the open sky
                Beside(whale, new Vector3(-30f, 11f, -30f), new Vector3(-19f, 7f, -8f), new Vector3(2f, 1f, 46f), new Vector3(0f, 3f, 62f), 4.4f, 60f, 64f),
                // the island, awake
                On(whale, new Vector3(-150f, 56f, -430f), new Vector3(-186f, 70f, -446f), new Vector3(30f, -34f, 60f), new Vector3(60f, -26f, 90f), 6.4f, 44f, 47f, "Six songs woke the wind. The wind woke the whale."),
            };
        }

        static Vector3 Stand(float x, float z, float high) => new Vector3(x, (Island.Ready ? Mathf.Max(Island.Height(x, z), 0f) : 16f) + high, z);

        static Shot On(Transform whale, Vector3 from, Vector3 to, Vector3 look, Vector3 lookTo, float seconds, float fov, float fovTo, string caption = null) =>
            new Shot { From = from, To = to, LookFrom = look, LookTo = lookTo, Seconds = seconds, FovFrom = fov, FovTo = fovTo, Caption = caption, Track = whale };

        static Shot Beside(Transform whale, Vector3 from, Vector3 to, Vector3 look, Vector3 lookTo, float seconds, float fov, float fovTo, string caption = null)
        {
            var s = On(whale, from, to, look, lookTo, seconds, fov, fovTo, caption);
            s.Rides = true;
            return s;
        }
    }
}
