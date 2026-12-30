using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A calm bit of shore where flat stones lie about, and keep turning up again. Put markers at the water's edge;
    /// without any, a few good spots are found by themselves.</summary>
    [DisallowMultipleComponent]
    public sealed class StoneSkipper : Thing
    {
        [Tooltip("How many stones lie here at a time.")] public int count = 4;
        [Tooltip("How far around the marker they lie, in metres.")] public float spread = 4f;

        readonly List<SkipStone> stones = new List<SkipStone>(6);
        float wait;

        public override string Prompt => null;
        public override bool Available => false; // the stones are the things to pick up, not the shore
        public override void Interact(IPlayer player) { }
        protected internal override float WakeRadius => 55f;

        /// <summary>Marks a few calm shores when the builder has not.</summary>
        internal static void FindShores(Transform parent)
        {
            if (!Island.Ready || FindAnyObjectByType<StoneSkipper>() != null) return;
            foreach (var place in new[] { "lake_dock", "lake_centre", "beach", "plaza" })
            {
                if (!Island.HasPlace(place)) continue;
                Vector3 c = Island.Place(place);
                bool done = false;
                for (float r = 6f; r < 95f && !done; r += 4f)
                for (int i = 0; i < 16 && !done; i++)
                {
                    float a = (i + r * 0.1f) * Mathf.PI / 8f;
                    var p = new Vector3(c.x + Mathf.Cos(a) * r, 0f, c.z + Mathf.Sin(a) * r);
                    if (!Shore(ref p)) continue;
                    var g = new GameObject("Stone shore " + place);
                    g.transform.SetParent(parent, false);
                    g.transform.position = p;
                    g.AddComponent<StoneSkipper>();
                    done = true;
                }
            }
        }

        // Dry, gentle ground with a good stretch of lake or sea in front of it.
        static bool Shore(ref Vector3 p)
        {
            if (!Island.Walkable(p.x, p.z)) return false;
            p.y = Island.Height(p.x, p.z);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f, x = Mathf.Cos(a), z = Mathf.Sin(a);
                float near = Island.WaterLevel(p.x + x * 4f, p.z + z * 4f, out var kind);
                if (kind != WaterKind.Lake && kind != WaterKind.Sea) continue;
                if (p.y < near + 0.08f || p.y > near + 0.9f) continue;
                Island.WaterLevel(p.x + x * 28f, p.z + z * 28f, out var far);
                if (far == kind) return true;
            }
            return false;
        }

        protected internal override void WokeUp()
        {
            for (int i = stones.Count; i < count; i++) stones.Add(SkipStone.Make(this, i + Mathf.Abs(Mathf.RoundToInt(transform.position.x))));
            foreach (var s in stones) if (s != null && !s.Carried && (s.Lost || !s.gameObject.activeSelf || Far(s))) Place(s, false);
            wait = 4f;
        }

        bool Far(SkipStone s) => (s.transform.position - transform.position).sqrMagnitude > (spread + 8f) * (spread + 8f);

        protected override void Tick(float dt)
        {
            if ((wait -= dt) > 0f) return;
            wait = 4f;
            foreach (var s in stones)
            {
                if (s == null || !s.Lost) continue;
                Place(s, true);
                break; // the water brings them back one at a time
            }
        }

        void Place(SkipStone s, bool slowly)
        {
            Vector3 c = transform.position;
            for (int i = 0; i < 14; i++)
            {
                Vector2 r = Random.insideUnitCircle * spread;
                Vector3 p = c + new Vector3(r.x, 0f, r.y);
                if (!Stand(p, out Vector3 at, null, 1.2f, 2f) || Wet(at, 0.02f)) continue;
                if (slowly && Player.Exists && (Player.Current.Position - at).sqrMagnitude < 1.4f) continue;
                s.Lie(at, slowly);
                return;
            }
            if (!slowly) s.Lie(Island.Ready ? Island.Ground(c) : c, false);
        }

        protected internal override void StartOver()
        {
            foreach (var s in stones) if (s != null) { s.Remove(); if (IsAwake) Place(s, false); }
        }

        void OnDestroy() { foreach (var s in stones) if (s != null) Destroy(s.gameObject); }
    }
}
