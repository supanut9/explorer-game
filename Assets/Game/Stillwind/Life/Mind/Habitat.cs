using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Which ground an animal may use.</summary>
    public enum Domain { Land, LandAndWater, Water }

    /// <summary>Where animals can be: walkable ground, trunks, houses and fences to go around, water deep enough to swim in.
    /// Also holds the native copy of the height map that the rig and crowd jobs read.</summary>
    public static unsafe class Habitat
    {
        const int Cells = 96;           // trunk grid, 8 m per cell
        const int Fine = 1536;          // grid of solid things, half a metre per cell
        static NativeArray<ushort> s_Heights;
        static int[] s_First, s_Next;
        static Vector3[] s_Trunks;      // x, z, radius
        static byte[] s_Solid;          // 0 never asked, else when it was felt out (1..127) and 128 for solid
        static readonly Collider[] s_Touch = new Collider[12];
        static float s_Half, s_ToCell, s_ToFine;

        public static GroundMap Map { get; private set; }

        public static void Prepare()
        {
            Release();
            var data = Island.Data;
            if (data == null) return;
            s_Heights = new NativeArray<ushort>(data.heights, Allocator.Persistent);
            s_Half = data.size * 0.5f;
            Map = new GroundMap
            {
                Heights = (ushort*)s_Heights.GetUnsafeReadOnlyPtr(), Half = s_Half, ToTexel = (IslandData.Res - 1) / data.size,
                Range = data.heightRange / 65535f, Base = data.baseY, LakeLevel = data.lakeLevel
            };

            s_ToFine = Fine / data.size;
            s_Solid = new byte[Fine * Fine];

            // Trunks go into a grid of linked lists, so asking about a spot looks at two or three trees only.
            var trees = Scatter.Trees;
            s_ToCell = Cells / data.size;
            s_First = new int[Cells * Cells];
            for (int i = 0; i < s_First.Length; i++) s_First[i] = -1;
            s_Next = new int[trees.Count];
            s_Trunks = new Vector3[trees.Count];
            for (int i = 0; i < trees.Count; i++)
            {
                Vector4 t = trees[i];
                int kind = i < Scatter.TreeKinds.Count ? Scatter.TreeKinds[i] : 0;
                s_Trunks[i] = new Vector3(t.x, t.z, kind == 3 ? 0.35f : kind == 4 ? 0.28f : Mathf.Clamp(t.w * 0.05f, 0.22f, 0.8f));
                int c = Cell(t.x, t.z);
                s_Next[i] = s_First[c];
                s_First[c] = i;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Release()
        {
            if (s_Heights.IsCreated) s_Heights.Dispose();
            Map = default;
            s_First = null;
            s_Solid = null;
        }

        /// <summary>True where a house, a fence or a rock stands. The walk map does not know about them, so the place is felt out
        /// the first time anybody wants to go there, and again after a while in case something was built or opened.</summary>
        public static bool Solid(float x, float z)
        {
            int ix = (int)((x + s_Half) * s_ToFine), iz = (int)((z + s_Half) * s_ToFine);
            if (s_Solid == null || (uint)ix >= Fine || (uint)iz >= Fine) return false;
            int k = iz * Fine + ix, now = 1 + (int)(Senses.Now * 0.125f) % 127, known = s_Solid[k];
            if (known != 0)
            {
                int age = now - (known & 127);
                if (age < 0) age += 127;
                if (age < (known > 127 ? 4 : 12)) return known > 127;
            }
            bool solid = Touches((ix + 0.5f) / s_ToFine - s_Half, (iz + 0.5f) / s_ToFine - s_Half);
            s_Solid[k] = (byte)(solid ? now | 128 : now);
            return solid;
        }

        static bool Touches(float x, float z)
        {
            float ground = Island.Height(x, z);
            int n = Physics.OverlapSphereNonAlloc(new Vector3(x, ground + 0.44f, z), 0.3f, s_Touch, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Stands(s_Touch[i])) return true;
            // Inside a house nothing touches, but there is a roof. Open roofs, a porch or a market stall, keep the rain off and are welcome.
            // From above the tallest tower: a ray that starts inside of one never meets its walls.
            float top = Tallest;
            RaycastHit roof = default;
            bool found = false;
            for (int i = 0; i < 3 && !found && top > 0.7f; i++)
            {
                if (!Physics.Raycast(new Vector3(x, ground + top, z), Vector3.down, out roof, top - 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                found = Stands(roof.collider);
                top = roof.point.y - ground - 0.05f;        // a sail or a kite: look below it
            }
            if (!found) return false;
            if (roof.point.y - ground < 1.7f) return true;
            int walls = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 side = i == 0 ? Vector3.right : i == 1 ? Vector3.left : i == 2 ? Vector3.forward : Vector3.back;
                if (Physics.Raycast(new Vector3(x, ground + 0.5f, z) + side * 9f, -side, out var wall, 8.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Stands(wall.collider)) walls++;
            }
            return walls > 2;
        }

        const float Tallest = 46f;

        // Things that roll, swing or walk about have a body of their own. They are felt with rays instead.
        internal static bool Stands(Collider c)
            => !(c is TerrainCollider) && !(c is CharacterController) && c.attachedRigidbody == null && (Senses.Body == null || !c.transform.IsChildOf(Senses.Body));

        static int Cell(float x, float z)
            => Mathf.Clamp((int)((z + s_Half) * s_ToCell), 0, Cells - 1) * Cells + Mathf.Clamp((int)((x + s_Half) * s_ToCell), 0, Cells - 1);

        /// <summary>True when no trunk stands within the radius.</summary>
        public static bool ClearOfTrunks(float x, float z, float radius)
        {
            if (s_First == null) return true;
            float size = 1f / s_ToCell;
            int c = Cell(x, z), ix = c % Cells, iz = c / Cells;
            float fx = (x + s_Half) * s_ToCell - ix, fz = (z + s_Half) * s_ToCell - iz, near = (radius + 0.8f) / size;
            for (int dz = fz < near ? -1 : 0; dz <= (fz > 1f - near ? 1 : 0); dz++)
                for (int dx = fx < near ? -1 : 0; dx <= (fx > 1f - near ? 1 : 0); dx++)
                {
                    int cx = ix + dx, cz = iz + dz;
                    if (cx < 0 || cz < 0 || cx >= Cells || cz >= Cells) continue;
                    for (int i = s_First[cz * Cells + cx]; i >= 0; i = s_Next[i])
                    {
                        Vector3 t = s_Trunks[i];
                        float ex = x - t.x, ez = z - t.y, r = t.z + radius;
                        if (ex * ex + ez * ez < r * r) return false;
                    }
                }
            return true;
        }

        /// <summary>A spot where water meets land, found by walking from the water outward. The ground there is just dry.</summary>
        public static bool TryShore(Vector3 water, float reach, float up, ref Unity.Mathematics.Random rng, out Vector3 shore, out Vector3 toWater)
        {
            shore = water; toWater = Vector3.forward;
            for (int i = 0; i < 10; i++)
            {
                float2 d = rng.NextFloat2Direction();
                bool wet = false;
                for (float r = 0f; r < reach; r += 1.2f)
                {
                    float x = water.x + d.x * r, z = water.z + d.y * r;
                    if (Depth(x, z, out float level) > 0.02f) { wet = true; continue; }
                    if (!wet) continue;
                    // Walk back in small steps to the very edge, then a little up the bank.
                    float fine = r;
                    for (int k = 0; k < 8 && Depth(water.x + d.x * (fine - 0.15f), water.z + d.y * (fine - 0.15f), out _) <= 0f; k++) fine -= 0.15f;
                    x = water.x + d.x * (fine + up); z = water.z + d.y * (fine + up);
                    if (Depth(x, z, out _) > 0f || Island.Normal(x, z).y < 0.8f || !ClearOfTrunks(x, z, 0.4f) || Solid(x, z)) break;
                    shore = new Vector3(x, Island.Height(x, z), z);
                    toWater = new Vector3(-d.x, 0f, -d.y);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The nearest place to drink: the very edge of a lake or river, with nothing solid on the straight way there.</summary>
        public static bool TryDrink(Vector3 from, float reach, float radius, ref Unity.Mathematics.Random rng, out Vector3 edge)
        {
            const int Ways = 12;
            edge = from;
            float start = rng.NextFloat(6.2831853f);
            System.Span<float> wet = stackalloc float[Ways];
            for (int i = 0; i < Ways; i++)
            {
                float a = start + i * (6.2831853f / Ways), s = Mathf.Sin(a), c = Mathf.Cos(a);
                wet[i] = 999f;
                for (float r = 1f; r < reach; r += 1f) if (Depth(from.x + s * r, from.z + c * r, out _) > 0.03f) { wet[i] = r; break; }
            }
            // Looking is cheap, walking there in thought is not: only the nearest few are tried.
            for (int t = 0; t < 4; t++)
            {
                int k = 0;
                for (int i = 1; i < Ways; i++) if (wet[i] < wet[k]) k = i;
                float r = wet[k];
                if (r >= reach) return false;
                wet[k] = 999f;
                float a = start + k * (6.2831853f / Ways), s = Mathf.Sin(a), c = Mathf.Cos(a), fine = r;
                while (fine > r - 1f && Depth(from.x + s * (fine - 0.12f), from.z + c * (fine - 0.12f), out _) > 0.03f) fine -= 0.12f;
                float x = from.x + s * fine, z = from.z + c * fine;
                if (Depth(x, z, out float level) > 0.25f || level < 1f) continue;      // too steep, or the sea
                if (Room(from, new Vector3(s, 0f, c), fine - 0.3f, radius, Domain.LandAndWater) < fine - 1f) continue;
                edge = new Vector3(x, Island.Height(x, z), z);
                return true;
            }
            return false;
        }

        /// <summary>Depth of water at a spot, 0 on land.</summary>
        public static float Depth(float x, float z, out float level)
        {
            level = Island.WaterLevel(x, z, out _);
            return level < -900f ? 0f : Mathf.Max(0f, level - Island.Height(x, z));
        }

        public static bool Free(float x, float z, float radius, Domain domain)
        {
            if (domain != Domain.Water && Island.Walkable(x, z)) return ClearOfTrunks(x, z, radius) && !Solid(x, z);
            if (domain == Domain.Land) return false;
            float depth = Depth(x, z, out _);
            if (depth <= 0f) return domain == Domain.LandAndWater && Bank(x, z);
            return (domain == Domain.Water ? depth > 0.22f : depth < 7f) && !Solid(x, z);
        }

        // The walk map keeps a strip along lakes and rivers free. Animals that swim have to cross it, but not through a mill or a jetty.
        static bool Bank(float x, float z) => Island.Height(x, z) > -0.3f && Island.Normal(x, z).y > 0.72f && ClearOfTrunks(x, z, 0.2f) && !Solid(x, z);

        /// <summary>The nearest free ground for somebody who stands where nobody can: something was built or closed around it.</summary>
        public static bool TryOut(Vector3 from, float radius, Domain domain, out Vector3 spot)
        {
            for (float r = 0.4f; r < 9f; r += r < 3f ? 0.4f : 0.8f)
            {
                int n = Mathf.Min(6 + (int)(r * 3f), 18);
                for (int i = 0; i < n; i++)
                {
                    float a = (i + r) * Mathf.PI * 2f / n, x = from.x + Mathf.Sin(a) * r, z = from.z + Mathf.Cos(a) * r;
                    if (!Free(x, z, radius, domain)) continue;
                    spot = new Vector3(x, Level(x, z, domain), z);
                    return true;
                }
            }
            spot = from;
            return false;
        }

        /// <summary>A free spot around a centre, at least so far from the player. False when there is none.</summary>
        public static bool TrySpot(Vector3 centre, float min, float max, float radius, Domain domain, ref Unity.Mathematics.Random rng, out Vector3 spot)
        {
            for (int i = 0; i < 14; i++)
            {
                float2 d = rng.NextFloat2Direction() * math.lerp(min, max, math.sqrt(rng.NextFloat()));
                float x = centre.x + d.x, z = centre.z + d.y;
                if (!Free(x, z, radius, domain)) continue;
                spot = new Vector3(x, Level(x, z, domain), z);
                return true;
            }
            spot = centre;
            return false;
        }

        /// <summary>How far one can walk straight on before something is in the way.</summary>
        public static float Room(Vector3 from, Vector3 way, float far, float radius, Domain domain)
        {
            for (float r = 0.5f; r < far; r += 0.5f) if (!Free(from.x + way.x * r, from.z + way.z * r, radius, domain)) return r - 0.5f;
            return Free(from.x + way.x * far, from.z + way.z * far, radius, domain) ? far : Mathf.Max(far - 0.5f, 0f);
        }

        /// <summary>Like TrySpot, but for somebody who has to walk there: nothing solid lies in between. When every way is blocked
        /// it leads as far as one gets.</summary>
        public static bool TryWalk(Vector3 from, Vector3 centre, float min, float max, float radius, Domain domain, ref Unity.Mathematics.Random rng, out Vector3 spot)
        {
            float best = 0f;
            spot = from;
            for (int i = 0; i < 10; i++)
            {
                float2 d = rng.NextFloat2Direction() * math.lerp(min, max, math.sqrt(rng.NextFloat()));
                float x = centre.x + d.x, z = centre.z + d.y;
                if (!Free(x, z, radius, domain)) continue;
                Vector3 way = new Vector3(x - from.x, 0f, z - from.z);
                float far = way.magnitude;
                if (far < 0.2f) continue;
                way /= far;
                float room = Room(from, way, far, radius, domain);
                if (room >= far - 0.01f) { spot = new Vector3(x, Level(x, z, domain), z); return true; }
                if (room < 1f || room / far < best) continue;
                best = room / far;
                spot = from + way * (room - 0.4f);
            }
            if (best <= 0f) return false;
            spot.y = Level(spot.x, spot.z, domain);
            return true;
        }

        /// <summary>Where to run: roughly that way, with as much open ground ahead as there is.</summary>
        public static Vector3 Escape(Vector3 from, Vector3 way, float far, float radius, Domain domain, ref Unity.Mathematics.Random rng)
        {
            float best = float.MinValue, side = rng.NextBool() ? 1f : -1f;
            Vector3 to = from + way;
            for (int i = 0; i < 11; i++)
            {
                float a = (i + 1) / 2 * 0.36f * ((i & 1) == 0 ? side : -side) + rng.NextFloat(-0.12f, 0.12f), s = Mathf.Sin(a), c = Mathf.Cos(a);
                Vector3 d = new Vector3(way.x * c + way.z * s, 0f, way.z * c - way.x * s);
                float room = Room(from, d, far, radius, domain), score = room * (0.4f + 0.6f * c);
                if (score <= best) continue;
                best = score;
                to = from + d * Mathf.Max(room - 0.3f, 0.4f);
                if (room >= far) break;
            }
            to.y = Level(to.x, to.z, domain);
            return to;
        }

        /// <summary>Height to stand on, or the water surface for swimmers.</summary>
        public static float Level(float x, float z, Domain domain)
        {
            float ground = Island.Height(x, z);
            if (domain == Domain.Land) return ground;
            float level = Island.WaterLevel(x, z, out _);
            return Mathf.Max(ground, level);
        }

        /// <summary>Nearest of the island's bushes to hide in, or false when none is within reach.</summary>
        public static bool NearestBush(Vector3 from, Vector3 awayFrom, float reach, out Vector3 bush)
        {
            bush = from;
            float best = reach * reach;
            bool found = false;
            var all = Scatter.Bushes;
            for (int i = 0; i < all.Count; i++)
            {
                float dx = all[i].x - from.x, dz = all[i].z - from.z, d = dx * dx + dz * dz;
                if (d > best) continue;
                // Not past the danger: the bush must not be nearer to it than the animal is.
                float ax = all[i].x - awayFrom.x, az = all[i].z - awayFrom.z, bx = from.x - awayFrom.x, bz = from.z - awayFrom.z;
                if (ax * ax + az * az < (bx * bx + bz * bz) * 0.8f || !Free(all[i].x, all[i].z, 0.1f, Domain.Land)) continue;
                best = d; bush = all[i]; found = true;
            }
            return found;
        }

        /// <summary>Feels for a wall, a fence or a cart in the way. The player does not count, nor does rising ground.</summary>
        public static bool Wall(Vector3 from, Vector3 way, float reach, out Vector3 normal)
        {
            normal = default;
            if (!Physics.Raycast(from, way, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y > 0.6f) return false;
            if (hit.collider is TerrainCollider || (Senses.Body != null && hit.transform.IsChildOf(Senses.Body))) return false;
            normal = new Vector3(hit.normal.x, 0f, hit.normal.z);
            if (normal.sqrMagnitude < 1e-3f) return false;
            normal.Normalize();
            return true;
        }

        /// <summary>A dry spot beside the nearest big tree.</summary>
        public static bool NearestTree(Vector3 from, float reach, float room, out Vector3 spot)
        {
            spot = from;
            float best = reach * reach;
            var trees = Scatter.Trees;
            int found = -1;
            for (int i = 0; i < trees.Count; i++)
            {
                float dx = trees[i].x - from.x, dz = trees[i].z - from.z, d = dx * dx + dz * dz;
                if (d < best && trees[i].w > 4f) { best = d; found = i; }
            }
            if (found < 0) return false;
            Vector4 t = trees[found];
            float start = Mathf.Atan2(from.x - t.x, from.z - t.z);
            for (int i = 0; i < 8; i++)
            {
                float a = start + (i + 1) / 2 * ((i & 1) == 0 ? 0.7f : -0.7f), r = room + Mathf.Clamp(t.w * 0.05f, 0.25f, 0.8f) + 0.15f;
                float x = t.x + Mathf.Sin(a) * r, z = t.z + Mathf.Cos(a) * r;
                if (!Free(x, z, room * 0.8f, Domain.Land)) continue;
                spot = new Vector3(x, Island.Height(x, z), z);
                return true;
            }
            return false;
        }

        /// <summary>True when the sun reaches the spot.</summary>
        public static bool Sunny(Vector3 at)
        {
            var sun = RenderSettings.sun;
            if (sun == null || Senses.Night > 0.3f || Senses.Rain > 0.2f) return false;
            Vector3 to = -sun.transform.forward;
            return to.y > 0.1f && !Physics.Raycast(at + Vector3.up * 0.25f, to, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>True when something solid is overhead, so rain does not reach the ground.</summary>
        public static bool Roofed(Vector3 at) => Physics.Raycast(at + Vector3.up * 0.4f, Vector3.up, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }
}
