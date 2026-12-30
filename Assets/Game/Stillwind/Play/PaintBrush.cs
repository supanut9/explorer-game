using UnityEngine;

namespace Stillwind
{
    /// <summary>A thin brush in somebody's hand, held a little behind its middle. It lies from the palm to the spot that is being painted.</summary>
    sealed class PaintBrush
    {
        /// <summary>Metres from the palm to the tip.</summary>
        const float Ahead = 0.15f;
        public static readonly int Tint = Shader.PropertyToID("_Tint");
        /// <summary>For pictures that take their colours from the world.</summary>
        public static readonly Color Coral = new Color(0.86f, 0.36f, 0.25f);

        readonly Transform brush;
        readonly Renderer hair;
        readonly MaterialPropertyBlock wet = new MaterialPropertyBlock();
        float size;

        public PaintBrush(Transform owner)
        {
            brush = new GameObject("Brush").transform;
            brush.SetParent(owner, false);
            Renderer Part(string name, Material look, float at, float half, float thick)
            {
                var r = ThingShapes.Draw(name, ThingShapes.Lump(0f, 1), look, brush).GetComponent<Renderer>();
                r.transform.localPosition = Vector3.forward * at;
                r.transform.localScale = new Vector3(thick, thick, half);
                return r;
            }
            Part("handle", Bank.Material("wood"), -0.02f, 0.12f, 0.0065f);
            Part("ring", Bank.Material("metal_brass"), 0.098f, 0.022f, 0.0075f);
            hair = Part("hair", RoomPaint.Of("oil paint", Color.white, 0.42f), Ahead - 0.026f, 0.026f, 0.0085f);
            brush.gameObject.SetActive(false);
        }

        /// <summary>Where the palm has to be for the tip to get there. away: out of the picture, toward whoever paints it.</summary>
        public static Vector3 Palm(Vector3 tip, Vector3 away) => tip + (away + Vector3.down * 0.4f).normalized * Ahead;

        public void Hold(bool on, Vector3 palm, Vector3 tip, Color paint, float dt)
        {
            size = Mathf.MoveTowards(size, on ? 1f : 0f, dt * 8f);
            if (brush.gameObject.activeSelf != size > 0f) brush.gameObject.SetActive(size > 0f);
            if (size <= 0f) return;
            brush.localScale = Vector3.one * size;
            if ((tip - palm).sqrMagnitude > 1e-4f) brush.SetPositionAndRotation(palm, Quaternion.LookRotation(tip - palm));
            wet.SetColor(Tint, paint);
            hair.SetPropertyBlock(wet);
        }
    }
}
