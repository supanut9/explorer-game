using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Every tree on the island can be shaken, but there is only one of these: it stands at the tree nearest to the
    /// player. The world builder either fills the static lists at run time, or puts this component in the scene with the same
    /// numbers in trees and kinds.</summary>
    [DisallowMultipleComponent]
    public sealed class ShakeTree : Thing
    {
        /// <summary>One entry per tree: x y z of the foot of the trunk, and its height.</summary>
        public static List<Vector4> Trees = new List<Vector4>();
        /// <summary>0 leafy, 1 apple, 2 cherry, 3 pine, 4 palm. Same order as Trees.</summary>
        public static List<int> Kinds = new List<int>();
        /// <summary>A tree was shaken: crown position and kind. Birds should mind.</summary>
        public static event Action<Vector3, int> Shaken;

        [Tooltip("Trees known when the scene was built. Added to the static list at start.")] public Vector4[] trees;
        public int[] kinds;

        struct Drop { public float at; public Vector3 from; public Food.Kind kind; }
        readonly List<Drop> drops = new List<Drop>(8);
        readonly Dictionary<int, Vector2> picked = new Dictionary<int, Vector2>(); // per tree: how many are left, and since when
        static ShakeTree s_One;
        int tree = -1;
        float look, rain, again, struck;
        Vector4 here;
        int kind;
        Action shake;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Trees = new List<Vector4>(); Kinds = new List<int>(); Shaken = null; s_One = null; }

        void Awake()
        {
            s_One = this;
            if (trees == null) return;
            for (int i = 0; i < trees.Length; i++) { Trees.Add(trees[i]); Kinds.Add(kinds != null && i < kinds.Length ? kinds[i] : 0); }
        }

        protected internal override bool Roams => true;
        public override string Prompt => "Shake the tree";
        public override bool Available => base.Available && tree >= 0 && Time.time > again;
        public override float Range => 1.75f;
        /// <summary>What falls comes down all round the explorer. When the view turned to the trunk each time, whoever ran on ran somewhere else.</summary>
        public override bool Regarded => false;
        public override Vector3 Focus => new Vector3(here.x, here.y + 1.35f, here.z);

        public override void Interact(IPlayer player)
        {
            Vector3 trunk = Focus, to = Flat(player.Position - trunk);
            again = Time.time + 0.55f;
            Touch(player, trunk + to.normalized * 0.25f, shake ??= Shake);
        }

        void Shake()
        {
            if (tree < 0) return;
            Vector3 foot = here, crown = foot + Vector3.up * (here.w * 0.72f);
            float wide = Mathf.Clamp(here.w * 0.28f, 0.8f, 3f);
            Fx.Shake(foot, Mathf.Max(2.5f, wide));
            Sfx.Play("leaves_shake", foot + Vector3.up * 2f, 1f, (kind == 3 ? 0.85f : 1f) * Vary(), 32f);
            rain = 1.1f;
            Shed(crown, wide, 1.6f);
            if (UnityEngine.Random.value < 0.3f)
            {
                Fx.Play(FxKind.Feathers, crown, Vector3.up, 0.8f); // somebody was asleep up there
                Sfx.Play("wing_burst", crown, 0.6f, Vary(), 35f);
            }
            if (kind == 1 || kind == 4) Pick(crown, wide);
            Shaken?.Invoke(crown, kind);
        }

        // Apples and coconuts let go one after another, and a tree needs a minute or two to forget about it.
        void Pick(Vector3 crown, float wide, int most = 3)
        {
            int full = kind == 1 ? 5 : 2;
            picked.TryGetValue(tree, out Vector2 left);
            if (left.y == 0f) left.x = full;
            else left.x = Mathf.Min(full, left.x + (Time.time - left.y) / 40f);
            int n = Mathf.Min((int)left.x, kind == 1 ? UnityEngine.Random.Range(1, most + 1) : 1);
            left.x -= n;
            left.y = Time.time;
            picked[tree] = left;
            for (int i = 0; i < n; i++)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(0.6f, 0.95f) * wide;
                Vector3 from = crown + new Vector3(r.x, kind == 1 ? -here.w * 0.18f : here.w * 0.05f, r.y);
                drops.Add(new Drop { at = Time.time + 0.15f + i * 0.28f, from = from, kind = kind == 1 ? Food.Kind.Apple : Food.Kind.Coconut });
            }
            if (n == 0 && most > 1) Hud.Screen?.Hint(kind == 1 ? "No apples left. Wait a minute." : "No coconuts left. Wait a minute.", 2.5f);
        }

        void Shed(Vector3 crown, float wide, float scale)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * wide * 0.7f;
            Vector3 p = crown + new Vector3(r.x, 0f, r.y);
            switch (kind)
            {
                case 2: Fx.Play(FxKind.Petals, p, Vector3.down, scale * 1.4f); break;
                case 3:
                    bool snow = Weather.SnowCover > 0.25f || Island.Ready && Island.BiomeAt(here) == Biome.Snow;
                    if (snow) Fx.Play(FxKind.Snow, p, Vector3.down, scale * 1.5f);
                    else Fx.Play(FxKind.Leaves, p, Vector3.down, scale * 0.6f, new Color(0.32f, 0.47f, 0.33f));
                    break;
                case 4: Fx.Play(FxKind.Leaves, p, Vector3.down, scale * 0.5f, new Color(0.62f, 0.7f, 0.35f)); break;
                default: Fx.Play(FxKind.Leaves, p, Vector3.down, scale, kind == 1 ? new Color(0.62f, 0.75f, 0.38f) : new Color(0.55f, 0.72f, 0.35f)); break;
            }
        }

        protected override void Tick(float dt)
        {
            if (rain > 0f)
            {
                float was = rain;
                rain -= dt;
                if ((int)(was / 0.22f) != (int)(rain / 0.22f)) Shed(new Vector3(here.x, here.y + here.w * 0.72f, here.z), Mathf.Clamp(here.w * 0.28f, 0.8f, 3f), 0.5f);
            }
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                if (Time.time < drops[i].at) continue;
                Food.Make(drops[i].kind, drops[i].from, new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0f, UnityEngine.Random.Range(-0.5f, 0.5f)));
                drops.RemoveAt(i);
            }
            if ((look -= dt) > 0f || !Player.Exists) return;
            look = 0.12f;
            if (rain > 0f) return; // stay with the tree that is still shedding
            Vector3 p = Player.Current.Position + Player.Current.Forward * 0.4f;
            int best = Nearest(p, 3.2f, 2.5f);
            if (best < 0) { tree = -1; return; }
            Take(best);
            transform.position = here;
        }

        // Nobody told us about any trees: ask whoever planted them.
        static List<Vector4> Planted => Trees.Count > 0 ? Trees : Scatter.Trees;

        int Nearest(Vector3 p, float within, float high)
        {
            var all = Planted;
            int best = -1;
            float bestAt = within * within;
            for (int i = 0; i < all.Count; i++)
            {
                Vector4 t = all[i];
                float x = t.x - p.x, z = t.z - p.z, d = x * x + z * z;
                if (d < bestAt && Mathf.Abs(t.y - p.y) < high) { bestAt = d; best = i; }
            }
            return best;
        }

        void Take(int which)
        {
            var kinds = Trees.Count > 0 ? Kinds : Scatter.TreeKinds;
            tree = which;
            here = Planted[which];
            kind = which < kinds.Count ? kinds[which] : 0;
        }

        /// <summary>A stone or a snowball against the trunk works too, and a good throw brings down whatever is ripe.</summary>
        public static void Hit(Vector3 at, float speed = 4f)
        {
            if (s_One == null || speed < 2f || Time.time < s_One.struck) return;
            int hit = s_One.Nearest(at, 1.2f, 6f);
            if (hit < 0) return;
            s_One.struck = Time.time + 0.4f;
            s_One.Struck(hit, speed);
        }

        void Struck(int which, float speed)
        {
            // The rest of this class works for the tree the player stands at, so that one steps aside for a moment.
            var (wasTree, wasHere, wasKind) = (tree, here, kind);
            Take(which);
            float wide = Mathf.Clamp(here.w * 0.28f, 0.8f, 3f), hard = Mathf.InverseLerp(2f, 14f, speed);
            Vector3 foot = here, crown = foot + Vector3.up * (here.w * 0.72f);
            Fx.Shake(foot, 2.5f);
            Sfx.Play("leaves_shake", foot + Vector3.up * 2f, 0.35f + 0.5f * hard, (kind == 3 ? 0.9f : 1.1f) * Vary(), 28f);
            Shed(crown, wide, 0.5f + 0.9f * hard);
            if (hard > 0.35f && (kind == 1 || kind == 4)) Pick(crown, wide, 1);
            if (hard > 0.35f) Shaken?.Invoke(crown, kind);
            (tree, here, kind) = (wasTree, wasHere, wasKind);
        }

        protected internal override void StartOver() { drops.Clear(); picked.Clear(); rain = 0f; }
    }
}
