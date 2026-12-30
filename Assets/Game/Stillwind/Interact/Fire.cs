using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What one burning thing looks like: layered flame cards, a soft glow and its share of the real lights.</summary>
    public sealed class Fire
    {
        readonly Transform holder, cards, glow;
        readonly Flame flame;
        readonly Vector3 at;
        readonly float size, glowSize;
        float level = -1f;

        /// <summary>at is in the holder's own space, size is the height of the flames in metres.</summary>
        public Fire(Transform holder, Vector3 at, float size, int layers, float bright, float range, float glowSize)
        {
            this.holder = holder;
            this.at = at;
            this.size = size;
            this.glowSize = glowSize;
            flame = new Flame { Bright = bright, Range = range };
            if (flame.Big) flame.Colour = new Color(1f, 0.45f, 0.17f); // so close to it, a lamp's yellow would turn faces to lemons
            cards = Add("Flames", ThingShapes.Cards(layers, layers > 2 ? 0.5f : 0f), ThingShapes.CardKind.Flame);
            glow = Add("Glow", ThingShapes.Cards(1, 0f), ThingShapes.CardKind.Glow);
            Level = 0f;
        }

        Transform Add(string name, Mesh mesh, ThingShapes.CardKind kind)
        {
            var t = ThingShapes.Draw(name, mesh, ThingShapes.Card(kind), holder, false).transform;
            t.localPosition = at;
            return t;
        }

        /// <summary>0 out, 1 burning well. A little above 1 is a flare.</summary>
        public float Level
        {
            get => level;
            set
            {
                value = Mathf.Max(0f, value);
                if (Mathf.Approximately(value, level)) return;
                bool was = level > 0.01f, on = value > 0.01f;
                level = value;
                float scale = 1f / Mathf.Max(0.01f, holder.lossyScale.y);
                cards.localScale = Vector3.one * (size * (0.25f + 0.75f * value) * scale);
                glow.localScale = Vector3.one * (glowSize * Mathf.Sqrt(value) * scale);
                flame.Power = value;
                if (was == on && cards.gameObject.activeSelf == on) return;
                cards.gameObject.SetActive(on);
                glow.gameObject.SetActive(on);
                if (on) { Follow(); FireLights.Add(flame); } else FireLights.Remove(flame);
            }
        }

        /// <summary>Call while the holder moves, so the light swings along. That of a big fire shines from the tips of the flames: lower, it would only burn a white spot into the ground.</summary>
        public void Follow() => flame.At = holder.TransformPoint(at) + Away + Vector3.up * (size * (flame.Big ? 1.1f : 0.45f));
        /// <summary>Moves the light off the flame, when something stands so close that it would be bleached.</summary>
        public Vector3 Away;
        public Vector3 Where => holder.TransformPoint(at);

        public void Forget() => FireLights.Remove(flame);
    }

    /// <summary>Turns the glowing parts of one model up and down. The shared materials stay as they are: each renderer gets its
    /// own _Glow through a property block, black when the flame is out.</summary>
    public sealed class GlowSwitch
    {
        struct Slot { public Renderer on; public int index; public Vector4 glow; }

        static readonly int Glow_ = Shader.PropertyToID("_Glow");
        static readonly Color s_Warm = new Color(1.9f, 1.15f, 0.48f, 1f);
        static MaterialPropertyBlock s_Block;
        readonly List<Slot> slots = new List<Slot>();
        float level = -1f;

        public bool Any => slots.Count > 0;
        /// <summary>The glowing part, in the axes of the model it was made for.</summary>
        public Bounds Where { get; }

        /// <summary>only: the one slot to look for, lamp_glow or glass_warm. Null: both.</summary>
        public GlowSwitch(Transform model, string only = null)
        {
            var box = new Bounds();
            bool any = false;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    bool lamp = m.name.StartsWith("lamp_glow", System.StringComparison.Ordinal), glass = m.name.StartsWith("glass_warm", System.StringComparison.Ordinal);
                    if (only == null ? !lamp && !glass : !m.name.StartsWith(only, System.StringComparison.Ordinal)) continue;
                    Color g = m.HasProperty(Glow_) ? m.GetColor(Glow_) : Color.clear;
                    if (g.maxColorComponent * g.a < 0.05f) g = s_Warm;
                    slots.Add(new Slot { on = r, index = i, glow = new Vector4(g.r * g.a, g.g * g.a, g.b * g.a, 1f) });
                    var f = r.GetComponent<MeshFilter>();
                    if (f == null || f.sharedMesh == null || i >= f.sharedMesh.subMeshCount) continue;
                    Bounds b = f.sharedMesh.GetSubMesh(i).bounds;
                    Matrix4x4 to = model.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    var part = new Bounds(to.MultiplyPoint3x4(b.center), Vector3.zero);
                    Vector3 e = to.MultiplyVector(b.extents);
                    part.extents = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
                    if (any) box.Encapsulate(part); else { box = part; any = true; }
                }
            }
            Where = box;
        }

        /// <summary>The middle of every single lamp, in the world. Glowing parts closer together than apart count as one.</summary>
        public void Middles(List<Vector3> into, float apart = 0.45f)
        {
            var found = new List<Bounds>();
            foreach (var s in slots)
            {
                var f = s.on.GetComponent<MeshFilter>();
                var mesh = f != null ? f.sharedMesh : null;
                if (mesh == null || !mesh.isReadable || s.index >= mesh.subMeshCount) continue;
                var v = mesh.vertices;
                foreach (int i in mesh.GetIndices(s.index))
                {
                    Vector3 p = f.transform.TransformPoint(v[i]);
                    int k = 0;
                    while (k < found.Count && (found[k].center - p).sqrMagnitude > apart * apart) k++;
                    if (k == found.Count) { found.Add(new Bounds(p, Vector3.zero)); continue; }
                    var b = found[k];
                    b.Encapsulate(p);
                    found[k] = b;
                }
            }
            into.Clear();
            foreach (var b in found) into.Add(b.center);
        }

        /// <summary>0 black, 1 as bright as the material was painted.</summary>
        public float Level
        {
            get => Mathf.Max(0f, level);
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, level)) return;
                level = value;
                s_Block ??= new MaterialPropertyBlock();
                foreach (var s in slots)
                {
                    if (s.on == null) continue;
                    s_Block.Clear();
                    // As a vector: a block would treat a colour as sRGB, but an HDR property already is linear light.
                    s_Block.SetVector(Glow_, new Vector4(s.glow.x * value, s.glow.y * value, s.glow.z * value, 1f));
                    s.on.SetPropertyBlock(s_Block, s.index);
                }
            }
        }
    }
}
