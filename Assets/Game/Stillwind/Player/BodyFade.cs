using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Two want something of the same renderer: a fade hides it, and a room with the sun in it wants no shadow of its walls. Each kept what it had found and
    /// put it back, and once that was what the other had set: a front door stayed invisible. Now each only says what it wants.</summary>
    static class Shadows
    {
        struct Wish { public ShadowCastingMode Usual; public bool Hidden, Silent; }
        static readonly Dictionary<Renderer, Wish> s_Wishes = new Dictionary<Renderer, Wish>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_Wishes.Clear();

        /// <summary>Not drawn any more, only its shadow.</summary>
        public static void Hide(Renderer r, bool on) { Wish w = Of(r); w.Hidden = on; Set(r, w, w.Silent); }
        /// <summary>Throws no shadow.</summary>
        public static void Silence(Renderer r, bool on) { Wish w = Of(r); bool wall = on || w.Silent; w.Silent = on; Set(r, w, wall); }

        static Wish Of(Renderer r) => s_Wishes.TryGetValue(r, out Wish w) ? w : new Wish { Usual = r.shadowCastingMode };

        static void Set(Renderer r, Wish w, bool wall)
        {
            if (w.Hidden || w.Silent) s_Wishes[r] = w; else s_Wishes.Remove(r);
            r.shadowCastingMode = w.Hidden ? ShadowCastingMode.ShadowsOnly : w.Silent ? ShadowCastingMode.Off : w.Usual;
            if (wall) r.forceRenderingOff = w.Hidden && w.Silent; // an open door before the lens, in a room with the sun in it: neither the leaf nor its shadow
        }
    }

    /// <summary>When the lens comes too close, for example with a wall behind it, the explorer dissolves instead of filling the picture. Only the shadow stays. The
    /// shader does the thinning (SwThin). A material that can do it costs more to draw, so it is worn only as long as it is needed.</summary>
    sealed class BodyFade
    {
        const float Gone = 0.12f, Whole = 0.96f;
        static readonly int s_From = Shader.PropertyToID("_UnveilFrom"), s_Near = Shader.PropertyToID("_UnveilNear");
        static readonly List<Material> s_Paint = new List<Material>();
        readonly Renderer[] look;
        readonly Dictionary<Material, Material> thin = new Dictionary<Material, Material>(), plain = new Dictionary<Material, Material>();
        bool worn, hidden;
        float left = 1f;

        /// <summary>How much of the explorer is drawn, for tests and robots.</summary>
        public float Left => hidden ? 0f : left;

        public BodyFade(Renderer[] look) => this.look = look;

        public bool Has(Renderer r) => System.Array.IndexOf(look, r) >= 0;

        /// <summary>1 at a polite distance, 0 when the lens is inside the explorer.</summary>
        public void Show(float amount)
        {
            float to = Mathf.Clamp01((amount - Gone) / (Whole - Gone));
            if (to < 1f != worn) Wear(to < 1f);
            if (worn && Mathf.Abs(to - left) > 0.004f) foreach (Material m in thin.Values) m.SetFloat(s_Near, to);
            left = to;
            bool hide = hidden ? to < 0.17f : to < 0.12f; // the last few dots right before the lens are a veil over everything behind them
            if (hide == hidden) return;
            hidden = hide;
            foreach (Renderer r in look) if (r != null) Shadows.Hide(r, hide);
        }

        // Somebody may have painted a part anew in the meantime (the lantern lights itself), so only what was put on is taken off.
        void Wear(bool on)
        {
            worn = on;
            left = -1f; // the new clothes do not know yet how thin they are
            foreach (Renderer r in look)
            {
                if (r == null) continue;
                r.GetSharedMaterials(s_Paint);
                for (int i = 0; i < s_Paint.Count; i++)
                {
                    Material m = s_Paint[i];
                    if (m == null) continue;
                    if (!on) { if (plain.TryGetValue(m, out Material was) && was != null) s_Paint[i] = was; continue; }
                    if (m.shader.name != "Stillwind/Prop" || m.IsKeywordEnabled("_UNVEIL")) continue;
                    if (!thin.TryGetValue(m, out Material can) || can == null)
                    {
                        thin[m] = can = new Material(m) { name = m.name + " fading", hideFlags = HideFlags.DontSave };
                        plain[can] = m;
                    }
                    else can.CopyPropertiesFromMaterial(m);
                    can.EnableKeyword("_UNVEIL");
                    can.SetFloat(s_From, 10000f); // tells the shader that s_Near is not a distance but how much is left
                    s_Paint[i] = can;
                }
                r.SetSharedMaterials(s_Paint);
            }
        }

        public void Forget()
        {
            foreach (Material m in thin.Values) if (m != null) Object.Destroy(m);
            thin.Clear();
            plain.Clear();
        }
    }
}
