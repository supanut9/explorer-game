using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The air that climbs the cliffs. It sleeps until the summit bell has rung; then columns of rising wind stand in front of the
    /// high walls of the island and carry a glider up. The columns are Updraft components, which the glider already knows.</summary>
    public static class Updrafts
    {
        const int Most = 18;
        const float Apart = 62f, Step = 15f, Feel = 13f;

        static readonly List<Updraft> s_Columns = new List<Updraft>();
        static bool s_Awake;

        /// <summary>The summit bell switches them on.</summary>
        public static bool Awake
        {
            get => s_Awake;
            set { s_Awake = value; foreach (var u in s_Columns) if (u != null) u.active = value; }
        }

        /// <summary>The columns at the cliffs.</summary>
        public static IReadOnlyList<Updraft> Columns => s_Columns;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Awake = false; s_Columns.Clear(); }

        struct Wall { public Vector3 Foot; public float Top, Worth; }

        /// <summary>Looks for the highest walls of the island and puts a sleeping column in front of each. Once, on load.</summary>
        internal static void Place(Transform parent)
        {
            s_Columns.RemoveAll(u => u == null);
            if (!Island.Ready || s_Columns.Count > 0) return;
            var walls = new List<Wall>();
            float edge = Island.Data.size * 0.5f - 20f;
            for (float x = -edge; x <= edge; x += Step)
            for (float z = -edge; z <= edge; z += Step)
            {
                float low = float.MaxValue, high = float.MinValue;
                Vector3 way = Vector3.zero;
                for (int k = 0; k < 8; k++)
                {
                    var d = LandmarkMath.FromYaw(45f * k);
                    float h = Land(new Vector3(x, 0f, z) + d * Feel);
                    if (h < low) { low = h; way = d; }
                    high = Mathf.Max(high, h);
                }
                if (high - low < 21f) continue;
                var foot = Room(new Vector3(x, 0f, z) + way * 8f);
                float top = foot.y;
                for (float back = 10f; back < 43f; back += 8f) top = Mathf.Max(top, Land(foot - way * back));
                float tall = top - foot.y;
                if (tall > 18f) walls.Add(new Wall { Foot = foot, Top = top, Worth = tall < 60f ? tall : 78f - 0.3f * tall });
            }
            walls.Sort((a, b) => b.Worth.CompareTo(a.Worth));
            foreach (var w in walls)
            {
                if (s_Columns.Count >= Most) break;
                bool free = true;
                foreach (var u in s_Columns) free &= LandmarkMath.FlatDistance(u.transform.position, w.Foot) > Apart;
                if (!free) continue;
                var go = new GameObject("Rising air");
                go.SetActive(false);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(w.Foot, Quaternion.identity);
                var column = go.AddComponent<Updraft>();
                column.radius = 10f;
                column.height = Mathf.Clamp(w.Top - w.Foot.y + 26f, 45f, 110f);
                column.strength = 7.5f;
                column.active = s_Awake;
                go.SetActive(true);
                s_Columns.Add(column);
            }
        }

        /// <summary>Away from the wall until a wing that goes round and round there does not touch it.</summary>
        static Vector3 Room(Vector3 foot)
        {
            Vector3 best = foot;
            float least = float.MaxValue;
            for (int step = 0; step < 10; step++)
            {
                foot.y = Land(foot);
                float high = float.MinValue;
                Vector3 wall = Vector3.zero;
                for (int k = 0; k < 16; k++)
                {
                    var d = LandmarkMath.FromYaw(22.5f * k);
                    float h = Land(foot + d * 9.5f);
                    if (h > high) { high = h; wall = d; }
                }
                if (high - foot.y < least) { least = high - foot.y; best = foot; }
                if (least < 5f) break;
                foot -= wall * 2.5f;
            }
            return best;
        }

        static float Land(Vector3 p) => Mathf.Max(Island.Height(p.x, p.z), 0f);
    }

    /// <summary>Thin bright threads in the column nearest to the player, so the rising air can be seen from the cliff.</summary>
    internal sealed class RisingAir
    {
        readonly LandmarkMotes threads;
        Vector3 goal;
        float next, ridden;
        bool found;

        public RisingAir(Transform parent)
        {
            threads = new LandmarkMotes("Threads of air", parent, parent.position, 54, MoteShape.Drop, new Vector3(8f, 13f, 8f), true, 26f)
                .Paint(new Color(0.94f, 1f, 1f, 0.42f), new Color(0.80f, 0.95f, 1f, 0.26f), 0.45f).Live(2.6f, 0.028f, 0.055f, 1.3f, 34f, 130f)
                .Move(new Vector3(0f, 8f, 0f), 0.5f, 0f, 0f, 0.15f).Drift(0.8f, 1.6f);
        }

        public void Quiet() { found = false; threads.Amount = ridden = 0f; }

        public void Tick(float dt)
        {
            if (!Updrafts.Awake || !Player.Exists) { Fade(0f, dt); return; }
            var player = Player.Current;
            Vector3 me = player.Position;
            if (Time.time > next)
            {
                next = Time.time + 0.4f;
                Updraft best = null;
                float least = 95f;
                var all = Updrafts.Columns;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] == null) continue;
                    float far = LandmarkMath.FlatDistance(all[i].transform.position, me);
                    if (far >= least) continue;
                    least = far;
                    best = all[i];
                }
                found = best != null;
                if (found)
                {
                    var foot = best.transform.position; // at the height of the eyes, in steps so it does not hop about
                    float high = Mathf.Clamp(Mathf.Round((me.y - foot.y) / 14f) * 14f, 12f, Mathf.Max(best.height - 14f, 12f));
                    goal = foot + Vector3.up * high;
                }
            }
            bool there = found && (threads.Transform.position - goal).sqrMagnitude < 0.01f;
            Fade(there ? 1f : 0f, dt);
            if (found && !there && threads.Amount <= 0f) threads.Transform.position = goal;

            bool riding = player.State == MoveState.Glide && player.Velocity.y > 1f && Updraft.At(me, out _) > 2f;
            ridden = riding ? ridden + dt : 0f;
            if (ridden > 0.7f) Progress.Discover("updraft");
        }

        void Fade(float to, float dt) { if (threads.Amount != to) threads.Amount = Mathf.MoveTowards(threads.Amount, to, dt * 1.3f); }

        public void Dispose() => threads.Dispose();
    }
}
