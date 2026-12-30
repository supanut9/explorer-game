using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>The light in one room. It tells the shaders where the windows are and how far the door stands open (SwRoom.hlsl does the rest),
    /// lights the lamps when it gets dark, and lets the sun in: while somebody is inside, walls and roof throw no shadow, only what stands in the room does.</summary>
    public sealed class RoomLight
    {
        const int Most = 6, Glasses = 5;
        /// <summary>How strongly the windows light the room, how much of the light outside is simply there, and how much of the sun on the floor comes back from it.</summary>
        public static float Day = 9.0f, Rest = 0.80f, Back = 0.70f;
        /// <summary>Nothing in a room gets brighter than this from lamps and fires alone.</summary>
        public static float Glare = 0.75f;
        /// <summary>How strong the spots of coloured glass are.</summary>
        public static float Colour = 4f;
        static readonly int Room_ = Shader.PropertyToID("_SwRoom"), To_ = Shader.PropertyToID("_SwRoomTo"), Half_ = Shader.PropertyToID("_SwRoomHalf"),
            WinA_ = Shader.PropertyToID("_SwRoomWinA"), WinB_ = Shader.PropertyToID("_SwRoomWinB"), Sky_ = Shader.PropertyToID("_SwRoomSky"), Lamp_ = Shader.PropertyToID("_SwRoomLamp"),
            DropAt_ = Shader.PropertyToID("_SwRoomDropAt"), DropTint_ = Shader.PropertyToID("_SwRoomDropTint"), DropWay_ = Shader.PropertyToID("_SwRoomDropWay");
        static readonly Color s_Warm = new Color(1f, 0.70f, 0.42f), s_Shade = new Color(1f, 0.74f, 0.47f);
        static RoomLight s_Known; // whose room the shaders know about

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Known = null; Shader.SetGlobalVector(Room_, Vector4.zero); }

        readonly Home home;
        readonly Vector4[] winA = new Vector4[Most], winB = new Vector4[Most], dropAt = new Vector4[Glasses], dropTint = new Vector4[Glasses];
        readonly List<Flame> flames = new List<Flame>();
        readonly GlowSwitch glow;
        readonly List<Renderer> walls = new List<Renderer>();
        readonly Matrix4x4 to;
        readonly int windows;
        readonly bool door;
        float lamps, inside, hearth;
        int drops;
        bool letIn;

        /// <summary>0 all lamps out, 1 burning. Somebody who wants to sleep turns it down.</summary>
        public float Dim = 1f;
        /// <summary>How brightly a fire in this room burns, 0..1.</summary>
        public float Hearth;
        public float Lamps => lamps;
        /// <summary>The way to the light that falls through the coloured glass, in the axes of the room.</summary>
        public Vector3 GlassWay { get; private set; } = Vector3.up;

        public RoomLight(Home owner)
        {
            home = owner;
            // The room of the shaders: metres, upright, its origin in the middle of the floor.
            to = Matrix4x4.TRS(home.transform.TransformPoint(home.Floor), home.transform.rotation, Vector3.one).inverse;
            foreach (var s in HomeSpots.Of(home.Id))
            {
                if (s.Name.StartsWith("window_", System.StringComparison.Ordinal) && windows < Most - 1)
                    Opening(windows++, s.At - home.Floor, s.Facing, s.Get(0, 0.9f) * 0.5f, s.Get(1, 1f) * 0.5f, 1f);
                else if (s.Name.StartsWith("lamp_", System.StringComparison.Ordinal))
                    flames.Add(new Flame { At = home.World(s), Bright = 3.6f, Range = 5.2f, Colour = s_Shade });
            }
            if (HomeSpots.Find(home.Id, "door", out var d))
            {
                door = true;
                Opening(windows, d.At - home.Floor + Vector3.up * 1f, d.Facing, -0.46f, 0.98f, 0f);
            }
            glow = new GlowSwitch(home.transform, "lamp_glow");
            lamps = Dark ? 1f : 0f;
            glow.Level = lamps;
        }

        void Opening(int i, Vector3 at, Vector3 facing, float wide, float high, float bright)
        {
            winA[i] = new Vector4(at.x, at.y, at.z, wide);
            winB[i] = new Vector4(facing.x, facing.z, high, bright);
        }

        static bool Dark => Clock.Hour > 17.9f || Clock.Hour < 6.7f || Weather.Rain > 0.4f && Weather.Clouds > 0.8f;

        /// <summary>One piece of coloured glass that throws its light into the room. at: in the world.</summary>
        public void Glass(int i, Vector3 at, float radius, Color tint)
        {
            if (i >= Glasses) return;
            Vector3 p = to.MultiplyPoint3x4(at);
            dropAt[i] = new Vector4(p.x, p.y, p.z, radius);
            dropTint[i] = new Vector4(tint.r, tint.g, tint.b, 0f);
            drops = Mathf.Max(drops, i + 1);
        }

        /// <summary>Which way the coloured light flies: with the sun while it stands before that window, else softly down into the room.</summary>
        public float GlassLight(Vector3 facing)
        {
            Vector3 sun = to.MultiplyVector(SkySystem.Current != null ? Clock.Daylight > 0.05f ? SkySystem.Current.SunDirection : SkySystem.Current.MoonDirection : Vector3.up);
            facing = to.MultiplyVector(home.transform.TransformDirection(facing));
            float straight = Mathf.InverseLerp(0.10f, 0.45f, -Vector3.Dot(sun, facing)) * Mathf.InverseLerp(0.03f, 0.18f, sun.y);
            Vector3 soft = (-facing + Vector3.up * 0.62f).normalized;
            GlassWay = Vector3.Slerp(soft, sun, straight).normalized;
            float clear = 1f - 0.6f * Weather.Clouds;
            return Colour * Mathf.Lerp(0.03f, Mathf.Lerp(0.34f, 1.35f, straight) * clear, Clock.Daylight);
        }

        public void Show(bool on)
        {
            foreach (var f in flames) if (on) FireLights.Add(f); else FireLights.Remove(f);
            if (on) return;
            LetSunIn(false);
            inside = 0f;
            if (s_Known != this) return;
            s_Known = null;
            Shader.SetGlobalVector(Room_, Vector4.zero);
        }

        public void Dispose() => Show(false);

        void LetSunIn(bool yes)
        {
            if (letIn == yes) return;
            letIn = yes;
            if (yes && walls.Count == 0 && home.Door != null)
                walls.AddRange(home.Door.GetComponentsInChildren<MeshRenderer>(true));
            foreach (Renderer r in walls) if (r != null) Shadows.Silence(r, yes);
        }

        public void Tick(Home _, float dt)
        {
            bool here = Home.Now == home;
            LetSunIn(here);
            inside = here ? Mathf.MoveTowards(inside, 1f, dt * 1.7f) : 0f;
            lamps = Mathf.MoveTowards(lamps, Dark ? Dim : 0f, dt * 0.9f);
            float level = lamps * lamps * (3f - 2f * lamps);
            glow.Level = level;
            foreach (var f in flames) { f.Power = lamps; if (lamps > 0f) FireLights.Add(f); }
            hearth += (Hearth - hearth) * Mathf.Min(1f, dt * 3f);

            // Two doors may stand open at once. The shaders know one room: the one somebody is in, else the nearer one.
            if (s_Known != null && s_Known != this && !here) { if (Home.Now == s_Known.home || Farther(s_Known.home)) return; }
            s_Known = this;
            int openings = windows;
            float ajar = home.Door != null ? home.Door.Ajar : 0f;
            if (door) { winB[windows].w = ajar * 0.9f; if (ajar > 0.02f) openings++; }

            // What the patches of sun give back to the walls.
            Vector3 sun = to.MultiplyVector(SkySystem.Current != null ? SkySystem.Current.SunDirection : Vector3.up);
            float caught = 0f, area = home.Half.x * home.Half.z * 4f;
            for (int i = 0; i < openings; i++)
                caught += winB[i].w * Mathf.Abs(winA[i].w) * winB[i].z * 4f * Mathf.Max(0f, -(winB[i].x * sun.x + winB[i].y * sun.z)) * Mathf.InverseLerp(0f, 0.12f, sun.y);
            Color warm = s_Warm * (level * (0.055f + 0.030f * Mathf.Min(flames.Count, 3)) + hearth * 0.05f);

            Shader.SetGlobalMatrix(To_, to);
            Shader.SetGlobalVector(Half_, new Vector4(home.Half.x, home.Half.y, home.Half.z, 0.17f));
            Shader.SetGlobalVectorArray(WinA_, winA);
            Shader.SetGlobalVectorArray(WinB_, winB);
            Shader.SetGlobalVector(Sky_, new Vector4(Day, inside * Back * caught / Mathf.Max(area, 1f), Rest, inside));
            Shader.SetGlobalVector(Lamp_, new Vector4(warm.r, warm.g, warm.b, 1f / (Glare * Glare)));
            Shader.SetGlobalVectorArray(DropAt_, dropAt);
            Shader.SetGlobalVectorArray(DropTint_, dropTint);
            Shader.SetGlobalVector(DropWay_, new Vector4(GlassWay.x, GlassWay.y, GlassWay.z, drops));
            Shader.SetGlobalVector(Room_, new Vector4(1f, here ? 1f : 0f, home.Round ? 1f : 0f, openings));
        }

        bool Farther(Home than)
        {
            if (!Player.Exists) return true;
            Vector3 p = Player.Current.Position;
            return (home.transform.position - p).sqrMagnitude > (than.transform.position - p).sqrMagnitude;
        }
    }
}
