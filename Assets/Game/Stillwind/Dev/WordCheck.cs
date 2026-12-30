using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Looks at every word on the screen: does it fit its place, is it inside the screen, and does no other word lie on top of it?
    /// Other languages need more room than English, and nobody reads every page in every size.</summary>
    public static class WordCheck
    {
        /// <summary>One line for each word that has a problem.</summary>
        public static List<string> Look()
        {
            var bad = new List<string>();
            foreach (UIDocument page in Object.FindObjectsByType<UIDocument>())
            {
                VisualElement root = page.rootVisualElement;
                if (root == null || root.panel == null) continue;
                Rect screen = root.panel.visualTree.worldBound;
                var seen = new List<(TextElement t, Rect at)>();
                foreach (TextElement t in root.Query<TextElement>().ToList())
                {
                    if (string.IsNullOrWhiteSpace(t.text) || Strength(t) < 0.35f || t.resolvedStyle.color.a < 0.2f) continue;
                    Rect box = t.contentRect;
                    if (float.IsNaN(box.width) || box.width < 1f) continue;
                    bool wraps = t.resolvedStyle.whiteSpace == WhiteSpace.Normal || t.resolvedStyle.whiteSpace == WhiteSpace.PreWrap;
                    Vector2 need = t.MeasureTextSize(t.text, wraps ? box.width : 0f, wraps ? VisualElement.MeasureMode.Exactly : VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    if (wraps) need.x = Mathf.Min(need.x, box.width);
                    int place = (int)t.resolvedStyle.unityTextAlign; // three rows of left, middle, right
                    var at = new Rect(box.x + (box.width - need.x) * (place % 3) * 0.5f, box.y + (box.height - need.y) * (place / 3) * 0.5f, need.x, need.y);
                    if (need.x > box.width + 3f) bad.Add($"\"{Short(t)}\" needs {need.x:F0} and has {box.width:F0} ({Name(t)})");
                    // the letters themselves are lower than their line
                    at = new Rect(at.x, at.y + need.y * 0.18f, at.width, need.y * 0.64f);
                    at = t.LocalToWorld(at);
                    for (VisualElement e = t; e != null; e = e.parent) // a note that still slides in or out counts as if it lay in its place
                        if (e.ClassListContains("toast")) { Vector3 by = e.resolvedStyle.translate; at.position -= new Vector2(by.x, by.y); break; }
                    if (at.xMin < screen.xMin - 2f || at.xMax > screen.xMax + 2f || at.yMin < screen.yMin - 2f || at.yMax > screen.yMax + 2f) { bad.Add($"\"{Short(t)}\" leaves the screen ({Name(t)})"); continue; }
                    foreach (var (other, there) in seen)
                    {
                        float x = Mathf.Min(at.xMax, there.xMax) - Mathf.Max(at.xMin, there.xMin), y = Mathf.Min(at.yMax, there.yMax) - Mathf.Max(at.yMin, there.yMin);
                        if (x <= 6f || y <= 3f || other.text == t.text) continue;
                        if (Covered(other, t, new Rect(Mathf.Max(at.xMin, there.xMin), Mathf.Max(at.yMin, there.yMin), x, y))) continue;
                        bad.Add($"\"{Short(t)}\" lies on \"{Short(other)}\", {x:F0} wide and {y:F0} high ({Name(t)} on {Name(other)})");
                    }
                    seen.Add((t, at));
                }
            }
            return bad;
        }

        /// <summary>Does a sheet of paper lie between the two words? Then the lower one is hidden, as it should be.</summary>
        static bool Covered(VisualElement below, VisualElement above, Rect part)
        {
            for (VisualElement e = above; e != null && !e.Contains(below); e = e.parent)
            {
                if (Sheet(e, part)) return true;
                foreach (VisualElement c in e.Children()) if (Sheet(c, part)) return true;
            }
            return false;
        }

        static bool Sheet(VisualElement e, Rect part)
        {
            Background b = e.resolvedStyle.backgroundImage;
            if (e.resolvedStyle.backgroundColor.a < 0.6f && b.texture == null && b.renderTexture == null && b.sprite == null && b.vectorImage == null) return false;
            Rect r = e.worldBound;
            return r.Contains(part.min) && r.Contains(part.max);
        }

        static string Short(TextElement t) { string s = t.text.Replace("\u200B", "").Replace('\n', ' '); return s.Length > 40 ? s.Substring(0, 40) + "\u2026" : s; }

        static string Name(VisualElement e) => string.Join(".", e.GetClasses());

        /// <summary>How well it can be seen, 0 when it or anything around it is hidden.</summary>
        static float Strength(VisualElement e)
        {
            float a = 1f;
            for (; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) return 0f;
                a *= e.resolvedStyle.opacity;
            }
            return a;
        }
    }
}
