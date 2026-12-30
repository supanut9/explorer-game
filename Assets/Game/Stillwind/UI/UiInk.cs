using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Pen strokes for generateVisualContent: lines that wobble a little, never two the same.</summary>
    static class UiInk
    {
        public static void Pen(Painter2D p, Color c, float width)
        {
            p.strokeColor = c;
            p.lineWidth = width;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
        }

        /// <summary>Adds a hand-drawn line to the open path, up to the given part of its length.</summary>
        public static void Line(Painter2D p, Vector2 a, Vector2 b, float wobble, int seed, float part = 1f)
        {
            Vector2 along = b - a;
            float length = along.magnitude;
            if (length < 0.5f || part <= 0f) return;
            Vector2 side = new Vector2(-along.y, along.x) / length;
            int n = Mathf.Clamp(Mathf.CeilToInt(length / 46f), 2, 24);
            p.MoveTo(a);
            Vector2 last = a;
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                if (t > part) t = part;
                float off = i == n ? 0f : (UiEase.Rand(seed + i * 7) - 0.5f) * 2f * wobble;
                Vector2 q = a + along * t + side * off, mid = (last + q) * 0.5f + side * ((UiEase.Rand(seed + i * 13) - 0.5f) * wobble);
                p.QuadraticCurveTo(mid, q);
                last = q;
                if (t >= part) break;
            }
        }

        /// <summary>A circle that does not quite close, the way a pen draws one. part 0..1 draws only the beginning.</summary>
        public static void Ring(Painter2D p, Vector2 c, float radius, float wobble, int seed, float part = 1f)
        {
            if (part <= 0f) return;
            const int n = 40;
            float start = UiEase.Rand(seed) * 360f, sweep = 372f * Mathf.Min(part, 1f);
            int steps = Mathf.Max(2, Mathf.CeilToInt(n * part));
            for (int i = 0; i <= steps; i++)
            {
                float a = (start + sweep * i / steps) * Mathf.Deg2Rad;
                float r = radius + wobble * (Mathf.Sin(a * 2f + seed) * 0.6f + Mathf.Sin(a * 3f + seed * 1.7f) * 0.4f) + wobble * 0.5f * i / steps;
                var q = new Vector2(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r);
                if (i == 0) p.MoveTo(q); else p.LineTo(q);
            }
        }

        /// <summary>A sheet with clipped corners: the outline of every paper tag.</summary>
        public static void Tag(Painter2D p, Rect r, float cut, float nick, Vector2 shift)
        {
            float l = r.xMin + shift.x, t = r.yMin + shift.y, e = r.xMax + shift.x, b = r.yMax + shift.y;
            p.BeginPath();
            p.MoveTo(new Vector2(l + cut, t));
            p.LineTo(new Vector2(e - cut, t));
            p.LineTo(new Vector2(e, t + cut));
            p.LineTo(new Vector2(e, b - nick));
            p.LineTo(new Vector2(e - nick, b));
            p.LineTo(new Vector2(l + nick, b));
            p.LineTo(new Vector2(l, b - nick));
            p.LineTo(new Vector2(l, t + cut));
            p.ClosePath();
        }

        public static void Rounded(Painter2D p, Rect r, float radius, Vector2 shift)
        {
            radius = Mathf.Min(radius, Mathf.Min(r.width, r.height) * 0.5f);
            float l = r.xMin + shift.x, t = r.yMin + shift.y, e = r.xMax + shift.x, b = r.yMax + shift.y;
            p.BeginPath();
            p.MoveTo(new Vector2(l + radius, t));
            p.LineTo(new Vector2(e - radius, t));
            p.ArcTo(new Vector2(e, t), new Vector2(e, t + radius), radius);
            p.LineTo(new Vector2(e, b - radius));
            p.ArcTo(new Vector2(e, b), new Vector2(e - radius, b), radius);
            p.LineTo(new Vector2(l + radius, b));
            p.ArcTo(new Vector2(l, b), new Vector2(l, b - radius), radius);
            p.LineTo(new Vector2(l, t + radius));
            p.ArcTo(new Vector2(l, t), new Vector2(l + radius, t), radius);
            p.ClosePath();
        }

        public static void Dot(Painter2D p, Vector2 c, float radius)
        {
            p.BeginPath();
            p.Arc(c, radius, 0f, 360f);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A fat, slightly uneven swipe of a highlighter pen across a rectangle.</summary>
        public static void Marker(Painter2D p, Rect r, Color c, float part, int seed)
        {
            if (part <= 0.01f) return;
            float h = r.height, end = Mathf.Lerp(r.xMin, r.xMax, part), lean = h * 0.10f;
            float a = (UiEase.Rand(seed) - 0.5f) * h * 0.10f, b = (UiEase.Rand(seed + 1) - 0.5f) * h * 0.10f;
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + lean, r.yMin + a));
            p.BezierCurveTo(new Vector2(Mathf.Lerp(r.xMin, end, 0.3f), r.yMin - h * 0.05f + a), new Vector2(Mathf.Lerp(r.xMin, end, 0.7f), r.yMin + h * 0.06f + b), new Vector2(end, r.yMin + b));
            p.QuadraticCurveTo(new Vector2(end + lean * 1.4f, r.yMin + h * 0.45f), new Vector2(end - lean, r.yMax + a * 0.5f));
            p.BezierCurveTo(new Vector2(Mathf.Lerp(r.xMin, end, 0.7f), r.yMax + h * 0.05f + a), new Vector2(Mathf.Lerp(r.xMin, end, 0.3f), r.yMax - h * 0.05f + b), new Vector2(r.xMin, r.yMax + b * 0.5f));
            p.QuadraticCurveTo(new Vector2(r.xMin - lean, r.yMin + h * 0.5f), new Vector2(r.xMin + lean, r.yMin + a));
            p.ClosePath();
            p.Fill();
        }
    }

    /// <summary>An element that only draws. Give it what to draw; call MarkDirtyRepaint when something changed.</summary>
    class UiDrawing : VisualElement
    {
        readonly Action<Painter2D, Rect> draw;

        public UiDrawing(Action<Painter2D, Rect> draw)
        {
            this.draw = draw;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
        }

        void Paint(MeshGenerationContext c)
        {
            Rect r = contentRect;
            if (r.width >= 1f && r.height >= 1f) draw(c.painter2D, r);
        }
    }
}
