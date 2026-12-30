using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A few plain colours for small things made on the spot: tea, chalk, wet paint. They wear the shader of all other props.</summary>
    static class RoomPaint
    {
        static readonly Dictionary<string, Material> s_All = new Dictionary<string, Material>();
        static readonly int Tint_ = Shader.PropertyToID("_Tint"), Smooth_ = Shader.PropertyToID("_Smooth"), Vary_ = Shader.PropertyToID("_Vary"), Edge_ = Shader.PropertyToID("_Edge"),
            Strength_ = Shader.PropertyToID("_TexStrength"), Outdoors_ = Shader.PropertyToID("_Outdoors"), Sway_ = Shader.PropertyToID("_SwaySize"), Through_ = Shader.PropertyToID("_Through");

        public static Material Of(string name, Color colour, float smooth = 0.3f, float through = 0f)
        {
            if (s_All.TryGetValue(name, out var m) && m != null) return m;
            var like = ThingShapes.Paint("paper");
            if (like == null) return null;
            m = new Material(like) { name = name, hideFlags = HideFlags.DontSave };
            m.SetColor(Tint_, colour);
            m.SetFloat(Smooth_, smooth);
            m.SetFloat(Vary_, 0f);
            m.SetFloat(Edge_, 0f);
            m.SetFloat(Strength_, 0.12f);
            m.SetFloat(Outdoors_, 0f);
            m.SetFloat(Sway_, 0f);
            m.SetFloat(Through_, through);
            return s_All[name] = m;
        }

        /// <summary>A flat round disc, seen from above, radius 1.</summary>
        public static Mesh Disc => PlayMesh.Get("Room disc", m => m.Lathe(20, new Vector2(1f, 0f), new Vector2(0.55f, 0f), new Vector2(0f, 0f)));

        /// <summary>A square that looks toward +Z, one metre wide, its picture the right way round for whoever looks at it.</summary>
        public static Mesh Card
        {
            get
            {
                if (s_Card != null) return s_Card;
                s_Card = new Mesh { name = "Room card", hideFlags = HideFlags.DontSave };
                s_Card.vertices = new[] { new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                s_Card.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                s_Card.colors = new[] { new Color(1f, 0.5f, 0f, 0f), new Color(1f, 0.5f, 0f, 0f), new Color(1f, 0.5f, 0f, 0f), new Color(1f, 0.5f, 0f, 0f) };
                s_Card.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                s_Card.RecalculateNormals();
                s_Card.RecalculateTangents();
                return s_Card;
            }
        }
        static Mesh s_Card;
    }
}
