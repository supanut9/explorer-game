using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What the dressing script has put on the island, looked at as boxes: nothing stands inside of something else.</summary>
    public sealed class LayoutTests
    {
        IslandData previous;

        [SetUp]
        public void Bind()
        {
            previous = Island.Data;
            Assert.IsTrue(Bank.Asset != null && Bank.Asset.island != null, "Build the Bank with the island first.");
            Island.Bind(Bank.Asset.island);
        }

        [TearDown] public void Restore() { Island.Bind(previous); if (previous == null) Wind.Bind(null); }

        // Others stand on these, in them or under their roofs, and a box knows nothing of floors and porches.
        static readonly string[] s_Hosts = { "pier_", "bridge_", "stairs_", "house_", "home_", "windmill", "watermill", "lighthouse", "hot_spring", "heart_", "gazebo", "ruin_", "floating_rock", "market_stall", "sluice", "sea_", "bunting", "tent" };
        // Pieces of one long thing, made to overlap at their ends.
        static readonly string[] s_Pieces = { "fence", "stone_wall", "stepping_stone" };

        // What belongs inside: a snowman's nose.
        static readonly string[] s_Pairs = { "snowball carrot_tuft" };

        sealed class Box
        {
            public Dressing.Item Item;
            public Vector3 Middle, Half, Right, Ahead;
            public float Thin => 2f * Mathf.Min(Half.x, Mathf.Min(Half.y, Half.z));
        }

        static Box Measure(Dressing.Item p, Dictionary<string, Bounds> sizes)
        {
            if (!sizes.TryGetValue(p.n, out Bounds b))
            {
                GameObject model = Bank.Model(p.n);
                if (model == null) return null; // NameTests has more to say about that
                bool any = false;
                foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh == null) continue;
                    Matrix4x4 to = model.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    Bounds m = f.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 c = to.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                        if (any) b.Encapsulate(c); else { b = new Bounds(c, Vector3.zero); any = true; }
                    }
                }
                sizes[p.n] = b;
            }
            Quaternion turn = Quaternion.Euler(0f, p.r, 0f);
            float y = p.abs ? p.y : Island.Height(p.x, p.z) + p.y;
            return new Box { Item = p, Middle = new Vector3(p.x, y, p.z) + turn * (b.center * p.s), Half = b.extents * p.s, Right = turn * Vector3.right, Ahead = turn * Vector3.forward };
        }

        /// <summary>How many metres one box is inside the other.</summary>
        static float Depth(Box a, Box b)
        {
            float least = Mathf.Min(a.Middle.y + a.Half.y, b.Middle.y + b.Half.y) - Mathf.Max(a.Middle.y - a.Half.y, b.Middle.y - b.Half.y);
            Vector3 way = b.Middle - a.Middle;
            foreach (Vector3 axis in new[] { a.Right, a.Ahead, b.Right, b.Ahead })
            {
                float Reach(Box q) => q.Half.x * Mathf.Abs(Vector3.Dot(q.Right, axis)) + q.Half.z * Mathf.Abs(Vector3.Dot(q.Ahead, axis));
                least = Mathf.Min(least, Reach(a) + Reach(b) - Mathf.Abs(Vector3.Dot(way, axis)));
            }
            return least;
        }

        [Test]
        public void NothingStandsInsideOfSomethingElse()
        {
            var sizes = new Dictionary<string, Bounds>();
            Box[] all = Dressing.Read().props.Where(p => !string.IsNullOrEmpty(p.n) && !s_Hosts.Any(p.n.StartsWith)).Select(p => Measure(p, sizes)).Where(b => b != null).ToArray();
            Assert.That(all.Length, Is.GreaterThan(150), "Hardly any props are left to compare. Look at the list of hosts in this test.");
            var bad = new List<string>();
            for (int i = 0; i < all.Length; i++)
            for (int k = i + 1; k < all.Length; k++)
            {
                Box a = all[i], b = all[k];
                if ((a.Middle - b.Middle).sqrMagnitude > 225f || s_Pieces.Any(p => a.Item.n.StartsWith(p) && b.Item.n.StartsWith(p))) continue;
                if (s_Pairs.Contains(a.Item.n + " " + b.Item.n) || s_Pairs.Contains(b.Item.n + " " + a.Item.n)) continue;
                float deep = Depth(a, b);
                // leaning against each other is fine
                if (deep > 0.15f && deep > 0.4f * Mathf.Min(a.Thin, b.Thin))
                    bad.Add($"'{a.Item.id}' ({a.Item.n}) at ({a.Item.x}, {a.Item.z}) and '{b.Item.id}' ({b.Item.n}) at ({b.Item.x}, {b.Item.z}), {deep:F1} m deep");
            }
            Assert.That(bad, Is.Empty, "Move one of each pair in tools/world/dress_island.py:\n" + string.Join("\n", bad));
        }

        [Test]
        public void NothingStandsTwiceInTheSamePlace()
        {
            Dressing d = Dressing.Read();
            string[] twice = d.props.Concat(d.plants).Where(p => !string.IsNullOrEmpty(p.n))
                .GroupBy(p => (p.n, Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.y * 20f), Mathf.RoundToInt(p.z * 20f))).Where(g => g.Count() > 1)
                .Select(g => $"{g.Count()} times {g.Key.n} at ({g.First().x}, {g.First().z})").ToArray();
            Assert.That(twice, Is.Empty, "The same model lies in the same place more than once and flickers:\n" + string.Join("\n", twice));
        }
    }
}
