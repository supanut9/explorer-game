using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    public sealed class IslandTests
    {
        IslandData previous, data;
        float fill;

        [SetUp]
        public void BindIsland()
        {
            previous = Island.Data;
            fill = Island.RiverFill;
            Assert.IsNotNull(Bank.Asset, "Build Resources/Stillwind/Bank before testing island data.");
            data = Bank.Asset.island;
            Assert.IsNotNull(data, "Assign the imported Island.asset to Bank.island.");
            Assert.That(data.heights, Has.Length.EqualTo(IslandData.Res * IslandData.Res), "Reimport height.bytes.");
            Assert.That(data.places, Is.Not.Null.And.Not.Empty, "Bake named places into Island.asset.");
            Assert.IsTrue(data.places.All(p => !string.IsNullOrWhiteSpace(p.name)), "Give every island place a name.");
            Island.Bind(data);
            Island.RiverFill = 1f;
        }

        [TearDown]
        public void RestoreIsland()
        {
            Island.Bind(previous);
            if (previous == null) Wind.Bind(null);
            Island.RiverFill = fill;
        }

        // The grass was gone from the whole island once, because the disk was full while this file was written. Nothing had complained.
        [Test]
        public void ThePicturesForTheShadersTellTheSameAsTheHeights()
        {
            const int n = IslandData.Res;
            var heights = data.heightTex.GetPixelData<ushort>(0);
            Assert.That(heights.Length, Is.EqualTo(n * n), "Bake the island again: WorldBuilder.Assets.");
            for (int i = 0; i < n * n; i += 37)
                if (heights[i] != data.heights[i]) Assert.Fail($"The height picture says {heights[i]} at {i}, the heights say {data.heights[i]}. Bake the island again: WorldBuilder.Assets.");
            var slopes = data.normalTex.GetPixelData<ushort>(0);
            int size = data.normalTex.width, wrong = 0, seen = 0;
            for (int z = 4; z < size - 4; z += 13)
            for (int x = 4; x < size - 4; x += 13)
            {
                int i = (z * size + x) * 2;
                var told = new Vector2(slopes[i] / 65535f * 2f - 1f, slopes[i + 1] / 65535f * 2f - 1f);
                Vector3 real = Island.Normal(((x + 0.5f) / size - 0.5f) * data.size, ((z + 0.5f) / size - 0.5f) * data.size);
                seen++;
                if ((told - new Vector2(real.x, real.z)).magnitude > 0.3f) wrong++;
            }
            Assert.That(wrong, Is.LessThan(seen / 50), $"The picture of the slopes is wrong at {wrong} of {seen} places. Bake the island again: WorldBuilder.Assets.");
        }

        /// <summary>The red arrow points round the cliffs and over the bridges. Whoever only follows it must arrive, wherever they start.</summary>
        [Test]
        public void EveryArrowLeadsToItsPlace([Values(false, true)] bool riverFull)
        {
            string[] places = Ways.Names;
            Island.RiverFill = riverFull ? 1f : 0f;
            Ways.Forget();
            const int side = 768, fine = side * 4;
            float Far(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
            int Spot(Vector3 q) => Mathf.Clamp((int)((q.z + side / 2) * 4f), 0, fine - 1) * fine + Mathf.Clamp((int)((q.x + side / 2) * 4f), 0, fine - 1);
            var trail = new List<int>();
            for (int p = 0; p < places.Length; p++)
            {
                Vector3 goal = Island.Place(places[p]);
                float near = places[p] == "wren_door" ? 7f : 28f; // so far the arrow is shown: among the houses until one stands before the door
                var good = new bool[fine * fine]; // whoever comes to a quarter of a metre from which one arrives, arrives as well
                var lost = new List<string>();
                int tried = 0, never = 0;
                for (int start = 0; start < side * side; start++)
                {
                    var from = new Vector3(start % side + 0.5f - side / 2, 0f, start / side + 0.5f - side / 2);
                    if (Island.Height(from) < 0.3f) continue;
                    tried++;
                    trail.Clear();
                    Vector3 at = from;
                    for (int steps = 0; Far(at, goal) > near && !good[Spot(at)]; steps++)
                    {
                        trail.Add(Spot(at));
                        if (Ways.Next(p, at, out Vector3 to) && Far(at, to) > 0.3f && steps < 1500) { at = Vector3.MoveTowards(at, new Vector3(to.x, 0f, to.z), 2f); continue; }
                        if (never++ % 40 == 0 && lost.Count < 6) lost.Add($"from {from:F0} one ends at {at:F0}");
                        trail.Clear();
                        break;
                    }
                    foreach (int q in trail) good[q] = true;
                }
                Assert.That(tried, Is.GreaterThan(5000), "Too little of the island lies above the water.");
                Assert.That(never, Is.EqualTo(0), $"On the way to {places[p]} the arrows lead nowhere, for example {string.Join(", ", lost)}. Bake them again, see Ways.cs.");
            }
            Ways.Forget();
        }

        /// <summary>The arrow goes round a cart on the side that is shorter, and asks both sides how far it still is. It gave up counting after sixty stretches, but from the
        /// village to the summit there are almost a hundred: neither side had a length, and the arrow stayed on the cart.</summary>
        [Test]
        public void TheWayToEveryPlaceHasALength([Values(false, true)] bool riverFull)
        {
            string[] places = Ways.Names;
            Island.RiverFill = riverFull ? 1f : 0f;
            Ways.Forget();
            for (int p = 0; p < places.Length; p++)
            {
                Vector3 goal = Island.Place(places[p]);
                int land = 0, endless = 0;
                float most = 0f;
                for (float z = -382f; z < 384f; z += 4f)
                    for (float x = -382f; x < 384f; x += 4f)
                    {
                        var from = new Vector3(x, 0f, z);
                        if (Island.Height(from) < 0.3f) continue;
                        land++;
                        float left = Ways.Left(p, from, goal);
                        if (float.IsInfinity(left)) endless++; else most = Mathf.Max(most, left);
                    }
                Assert.That(land, Is.GreaterThan(5000), "Too little of the island lies above the water.");
                Assert.That(endless, Is.EqualTo(0), $"From {endless} of {land} squares nobody knows how far it is to {places[p]}. The longest known way is {most:F0} m.");
            }
            Ways.Forget();
        }

        /// <summary>In the ways every square of the island remembers where to go from there. Some pointed at a spot inside themselves, and the arrow turned round and round.</summary>
        [Test]
        public void NoSquareOfTheWaysPointsAtItsOwnFeet([Values(false, true)] bool riverFull)
        {
            string[] places = Ways.Names;
            Island.RiverFill = riverFull ? 1f : 0f;
            Ways.Forget();
            var bad = new List<string>();
            for (int p = 0; p < places.Length; p++)
            {
                Vector3 goal = Island.Place(places[p]);
                int tried = 0;
                for (float x = -382f; x < 384f; x += 4f)
                for (float z = -382f; z < 384f; z += 4f)
                {
                    Vector3 at = Ways.Middle(new Vector3(x, 0f, z));
                    if (Island.Height(at) < 0.3f || new Vector2(at.x - goal.x, at.z - goal.z).magnitude < 14f || !Ways.Next(p, at, out Vector3 to)) continue;
                    tried++;
                    if (Mathf.Abs(to.x - at.x) <= 2f && Mathf.Abs(to.z - at.z) <= 2f) bad.Add($"{places[p]} from ({at.x:F0}, {at.z:F0})");
                }
                Assert.That(tried, Is.GreaterThan(5000), $"Too few squares know a way to {places[p]}.");
            }
            Ways.Forget();
            Assert.That(bad, Is.Empty, "The arrow points at the spot one stands on. Bake the ways again, see Ways.cs.");
        }

        /// <summary>The mountain had thousands of single points that stood out of a slope like the teeth of a saw. Feet and stones hung on them.</summary>
        [Test]
        public void TheLandHasNoSawTeethWhereOneWalks()
        {
            const int n = IslandData.Res, far = 4;
            float cell = data.size / (n - 1);
            float H(int x, int z) => data.baseY + data.heights[z * n + x] * (data.heightRange / 65535f);
            int walked = 0, teeth = 0;
            float worst = 0f;
            Vector2 where = default;
            for (int z = far + 1; z < n - far - 1; z++)
            for (int x = far + 1; x < n - far - 1; x++)
            {
                float h = H(x, z);
                if (h < 1f) continue;
                float slope = new Vector2(H(x + far, z) - H(x - far, z), H(x, z + far) - H(x, z - far)).magnitude / (2f * far * cell);
                if (slope > 1.1f) continue; // nobody walks there
                walked++;
                float around = 0f;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) around += H(x + i, z + j);
                float tooth = Mathf.Abs(h - around / 9f);
                if (tooth > 0.3f) teeth++;
                if (tooth > worst) (worst, where) = (tooth, new Vector2(x * cell - data.size * 0.5f, z * cell - data.size * 0.5f));
            }
            Debug.Log($"IslandTests: {teeth} teeth among {walked} points, the largest {worst:F2} m at {where}");
            Assert.That(walked, Is.GreaterThan(100000), "Where is the island?");
            Assert.That(teeth, Is.LessThan(800), "The land is rough again. build_island.py smooths it with soften().");
        }

        [Test]
        public void NoFileOfTheGameHasAHoleInIt() => Assert.That(EditorTools.Whole.Broken("Assets"), Is.Empty, "These files are not complete. Was the disk full?");

        [Test]
        public void HeightMatchesDecodedGridAndBilinearSamplesWithSeaAtEveryEdge()
        {
            const int n = IslandData.Res;
            Assert.IsTrue(data.size > 0 && data.heightRange > 0 && data.baseY < 0 && data.baseY + data.heightRange > 0,
                "Check island size and height range. Sea level must be inside the range.");
            float cell = data.size / (n - 1);
            float Decode(int i) => data.baseY + data.heights[i] * (data.heightRange / 65535f);
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float h = Decode(i);
                float wx = x * cell - data.size / 2, wz = z * cell - data.size / 2;
                float actual = Island.Height(wx, wz);
                if (!(actual >= data.baseY && actual <= data.baseY + data.heightRange && Mathf.Abs(actual - h) < 0.01f))
                    Assert.Fail($"Check height decoding at [{x},{z}]. Expected {h}, got {actual}.");
                if ((x == 0 || z == 0 || x == n - 1 || z == n - 1) && actual >= 0)
                    Assert.Fail($"Lower the island edge below sea level at [{x},{z}], currently {actual} m.");
                if (x % 17 != 0 || z % 17 != 0 || x + 1 == n || z + 1 == n) continue;
                float expected = (3 * h + Decode(i + 1) + 9 * Decode(i + n) + 3 * Decode(i + n + 1)) / 16f;
                actual = Island.Height(wx + cell * 0.25f, wz + cell * 0.75f);
                if (!(Mathf.Abs(actual - expected) < 0.002f))
                    Assert.Fail($"Check bilinear sampling inside [{x},{z}] at (0.25,0.75). Expected {expected}, got {actual}.");
            }
        }

        [Test]
        public void NamedPlacesHaveDryGroundExceptWaterSites()
        {
            var water = new HashSet<string> { "arrival", "beach", "lake_centre", "hot_spring", "sluice", "waterfall", "beach_bridge", "mill_bridge" };
            var names = new HashSet<string>();
            foreach (string id in water.Concat(new[] { "plaza", "cherry", "mill", "camp", "pasture", "ruins",
                "lake_dock", "wheat", "lavender", "picnic", "islet", "swing", "forest_gate" }))
                Assert.IsTrue(Island.HasPlace(id), $"Restore '{id}' in the generated place list.");
            foreach (var p in data.places)
            {
                Assert.IsTrue(names.Add(p.name), $"Remove duplicate island place '{p.name}'.");
                Assert.IsTrue(Mathf.Abs(p.x) < data.size / 2 && Mathf.Abs(p.z) < data.size / 2 && p.y >= data.baseY
                    && p.y <= data.baseY + data.heightRange, $"Move '{p.name}' inside the island bounds.");
                float h = Island.Height(p.x, p.z);
                float level = Island.WaterLevel(p.x, p.z, out var kind);
                if (water.Contains(p.name))
                {
                    Assert.AreNotEqual(WaterKind.None, kind, $"Check the water site '{p.name}' at ({p.x},{p.z}).");
                    continue;
                }
                Assert.Greater(Mathf.Min(h, p.y), Mathf.Max(0f, level), $"Move '{p.name}' onto dry ground at ({p.x},{p.z}), currently over {kind}.");
            }
        }

        [Test]
        public void WalkMaskConnectsPierToLandmarksAndViewpoint()
        {
            const int n = 512;
            Assert.That(data.walk, Has.Length.EqualTo(n * n), "Rebuild the 512 by 512 walk mask.");
            float step = data.size / n;
            float Centre(int i) => (i + 0.5f - n / 2) * step;
            var seen = new bool[n * n];
            var queue = new Queue<int>();
            // The shore end of the first four-metre pier section.
            var landing = new Vector2(6f, -245.4f);
            int seed = -1;
            float best = 5f;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = Centre(i), z = Centre(j);
                if (Mathf.Abs(x - landing.x) > best || Mathf.Abs(z - landing.y) > best) continue;
                float distance = Vector2.Distance(landing, new Vector2(x, z));
                if (distance >= best || !Island.Walkable(x, z)) continue;
                best = distance;
                seed = j * n + i;
            }
            Assert.GreaterOrEqual(seed, 0, $"Restore walkable ground within 5 m of the harbour pier at {landing}.");
            var targets = new List<Vector3>();
            var missing = new List<string>();
            foreach (string name in new[] { "windmill", "stones", "sluice", "giant_tree", "summit", "lighthouse", "viewpoint" })
            {
                Assert.IsTrue(Island.HasPlace(name), $"Restore '{name}' to island places.");
                targets.Add(Island.Place(name));
                missing.Add(name);
            }
            Visit(seed % n, seed / n);
            while (queue.Count > 0 && missing.Count > 0)
            {
                int k = queue.Dequeue(), i = k % n, j = k / n;
                for (int t = targets.Count - 1; t >= 0; t--)
                {
                    float dx = Centre(i) - targets[t].x, dz = Centre(j) - targets[t].z;
                    if (dx * dx + dz * dz > 144f) continue;
                    targets.RemoveAt(t);
                    missing.RemoveAt(t);
                }
                Visit(i - 1, j); Visit(i + 1, j); Visit(i, j - 1); Visit(i, j + 1);
            }
            Assert.IsEmpty(missing, "Connect the pier walk mask to within 12 m of " + string.Join(", ", missing));

            // The mask knows the ground, not the two bridges, which both run east to west.
            bool OnBridge(float x, float z)
            {
                foreach (string id in new[] { "mill_bridge", "beach_bridge" })
                {
                    Vector3 b = Island.Place(id);
                    if (Mathf.Abs(x - b.x) < 9f && Mathf.Abs(z - b.z) < 1.6f) return true;
                }
                return false;
            }

            void Visit(int i, int j)
            {
                if (i < 0 || j < 0 || i >= n || j >= n || seen[j * n + i]) return;
                seen[j * n + i] = true;
                if (Island.Walkable(Centre(i), Centre(j)) || OnBridge(Centre(i), Centre(j))) queue.Enqueue(j * n + i);
            }
        }

        [Test]
        public void PathsStayAboveWaterAndWithinThirtyFourDegrees()
        {
            Assert.That(data.paths, Is.Not.Null.And.Not.Empty, "Bake the island paths.");
            var errors = new List<string>();
            foreach (var path in data.paths)
            {
                Assert.That(path.points, Has.Count.GreaterThan(1), $"Bake two or more points for {path.name}.");
                for (int i = 0; i < path.points.Count; i++)
                {
                    var p = path.points[i];
                    var pos = new Vector3(p.x, p.y, p.z);
                    float level = Island.WaterLevel(p.x, p.z, out var kind);
                    if (p.y < Mathf.Max(level, 0f) && !AtBridge("mill_bridge") && !AtBridge("beach_bridge"))
                        errors.Add($"Raise {path.name}[{i}] {pos} above {kind} at {level} m.");
                    bool AtBridge(string id) => Island.HasPlace(id) && Island.FlatDistance(id, pos) <= 8f;
                    if (i == 0) continue;
                    var q = path.points[i - 1];
                    if (AtBridge("mill_bridge") || AtBridge("beach_bridge")) continue; // the bank below the deck
                    float slope = Mathf.Atan2(Mathf.Abs(p.y - q.y), new Vector2(p.x - q.x, p.z - q.z).magnitude) * Mathf.Rad2Deg;
                    if (!(slope <= 34f)) errors.Add($"Flatten {path.name}[{i - 1}..{i}] at {pos}, slope {slope:F2} degrees exceeds 34.");
                }
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [Test]
        public void RiverDescendsToSea()
        {
            Assert.That(data.river, Has.Length.GreaterThan(1), "Bake a river from the dam to the sea.");
            var errors = new List<string>();
            for (int i = 1; i < data.river.Length; i++)
            {
                var a = data.river[i - 1];
                var b = data.river[i];
                if (!(b.y <= a.y)) errors.Add($"Lower river[{i}] at ({b.x},{b.z}). Level goes from {a.y} to {b.y} m.");
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }
    }
}
