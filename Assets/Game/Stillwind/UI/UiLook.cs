using UnityEngine;
using UnityEngine.UIElements;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;
using GlyphRenderMode = UnityEngine.TextCore.LowLevel.GlyphRenderMode;

namespace Stillwind
{
    /// <summary>The paint box of the interface: paper, ink, pencil and a few washes. Flat colours live in Stillwind.uss as well,
    /// these are for everything that is drawn by code.</summary>
    static class UiColor
    {
        public static readonly Color Paper = Hex(0xF3E9D3), Card = Hex(0xFBF6EA), Tag = Hex(0xF6ECD6), TagDim = Hex(0xEADCC0), TagEdge = Hex(0xB9A27C);
        public static readonly Color Ink = Hex(0x4A3728), InkSoft = Hex(0x57463A), Hint = Hex(0x665444), Pencil = Hex(0x8C7D6E), PencilFaint = Hex(0xBFB19E);
        public static readonly Color Cream = Hex(0xFFF8E8), Coral = Hex(0xC9583B), Mustard = Hex(0xE3A93B), Marker = Hex(0xF4D98F), Dusk = Hex(0x1D1410), Shade = Hex(0x14233C); // the last: behind bright words on the open sky

        public static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        public static Color Fade(Color c, float a) { c.a *= a; return c; }

        /// <summary>The project blends in linear light, where a thin dark veil looks paler than on paper. This gives the strength
        /// that looks like alpha a painted with real ink.</summary>
        public static Color Veil(Color c, float a) { c.a = 1f - Mathf.Pow(1f - Mathf.Clamp01(a), 1.9f); return c; }
    }

    /// <summary>Shapes of motion. Nothing in the interface moves in a straight line.</summary>
    static class UiEase
    {
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        public static float Out(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }
        public static float In(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        /// <summary>Goes a touch too far and settles back, like a card laid on a table.</summary>
        public static float Settle(float t) { t = Mathf.Clamp01(t) - 1f; return 1f + t * t * (2.2f * t + 1.2f); }
        public static float Span(float x, float a, float b) => Mathf.Clamp01((x - a) / (b - a));
        /// <summary>Closes half of the remaining distance every 'half' seconds, at any frame rate.</summary>
        public static float Toward(float now, float goal, float half, float dt) => goal + (now - goal) * Mathf.Exp(-0.6931472f * dt / half);
        public static Vector3 Toward(Vector3 now, Vector3 goal, float half, float dt) => goal + (now - goal) * Mathf.Exp(-0.6931472f * dt / half);
        /// <summary>A repeatable random number, 0..1, for hand-made unevenness.</summary>
        public static float Rand(int n)
        {
            uint h = (uint)n * 374761393u + 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>A number on its way to another number.</summary>
    struct UiMove
    {
        public float Now;
        float from, to, age, length;
        public bool Moving => age < length;
        public float Goal => to;

        public void Set(float v) { Now = from = to = v; age = length = 0f; }

        public void Go(float goal, float seconds)
        {
            if (Mathf.Approximately(goal, to)) return;
            from = Now; to = goal; age = 0f; length = Mathf.Max(seconds, 0.0001f);
        }

        /// <summary>Moves on. True while the number still changes, so callers touch the screen only when they must.</summary>
        public bool Step(float dt)
        {
            if (age >= length) return false;
            age += dt;
            Now = age >= length ? to : Mathf.LerpUnclamped(from, to, UiEase.Smooth(age / length));
            return true;
        }
    }

    /// <summary>A damped spring for things that hang or bounce.</summary>
    struct UiSpring
    {
        public float X, V;
        public void Step(float goal, float stiff, float damp, float dt)
        {
            dt = Mathf.Min(dt, 0.033f);
            V += ((goal - X) * stiff - V * damp) * dt;
            X += V * dt;
        }
    }

    /// <summary>Line is for whole sentences that are gone again after some seconds: the italic in English, but in Thai the upright book face, which is read faster than a brush.</summary>
    enum UiFont { Serif, Italic, Hand, Line }

    /// <summary>Everything the game ever writes.</summary>
    public static class UiLetters
    {
        public const string All = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~\u00A0\u00B0\u00B7\u00D7\u00E9\u2013\u2014\u2018\u2019\u201C\u201D\u2022\u2026";
        /// <summary>The same for the Thai faces, which carry Latin letters as well.</summary>
        public const string Thai = "\u0E01\u0E02\u0E03\u0E04\u0E05\u0E06\u0E07\u0E08\u0E09\u0E0A\u0E0B\u0E0C\u0E0D\u0E0E\u0E0F\u0E10\u0E11\u0E12\u0E13\u0E14\u0E15\u0E16\u0E17\u0E18\u0E19\u0E1A\u0E1B\u0E1C\u0E1D\u0E1E\u0E1F"
            + "\u0E20\u0E21\u0E22\u0E23\u0E24\u0E25\u0E26\u0E27\u0E28\u0E29\u0E2A\u0E2B\u0E2C\u0E2D\u0E2E\u0E2F\u0E30\u0E31\u0E32\u0E33\u0E34\u0E35\u0E36\u0E37\u0E38\u0E39\u0E40\u0E41\u0E42\u0E43\u0E44\u0E45\u0E46\u0E47\u0E48\u0E49\u0E4A\u0E4B\u0E4C\u0E4D";
    }

    /// <summary>A book face, its italic and a handwriting, and the same three once more for Thai.</summary>
    static class UiFonts
    {
        const int Faces = 3;
        static readonly string[][] s_Wanted =
        {
            new[] { "Baskerville", "Regular", "Hoefler Text", "Regular", "Palatino Linotype", "Regular", "Constantia", "Regular", "Palatino", "Regular", "Georgia", "Regular", "Noto Serif", "Regular", "DejaVu Serif", "Book" },
            new[] { "Baskerville", "Italic", "Hoefler Text", "Italic", "Palatino Linotype", "Italic", "Constantia", "Italic", "Palatino", "Italic", "Georgia", "Italic", "Noto Serif", "Italic", "DejaVu Serif", "Italic" },
            new[] { "Bradley Hand", "Bold", "Segoe Print", "Regular", "Ink Free", "Regular", "Noteworthy", "Light", "Chalkboard", "Regular", "Comic Neue", "Regular" }
        };
        static readonly string[] s_WantedThai = { "Thonburi", "Regular", "Leelawadee UI", "Regular", "Tahoma", "Regular", "Noto Sans Thai", "Regular" };
        static readonly FontAsset[] s_Fonts = new FontAsset[2 * Faces];
        static readonly bool[] s_Looked = new bool[2 * Faces];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { for (int i = 0; i < s_Fonts.Length; i++) { s_Fonts[i] = null; s_Looked[i] = false; } }

        // First choice: faces of our own with an open licence (Crimson Text, Sorts Mill Goudy, Kalam, and Taviraj, Charm, Mali), each in a file of its own. The computer's
        // faces are only for a copy without them: two faces of one family live in one file there, and now and then the engine mixed them up.
        static readonly string[] s_Own = { "Stillwind/Fonts/Serif", "Stillwind/Fonts/Italic", "Stillwind/Fonts/Hand", "Stillwind/Fonts/ThaiSerif", "Stillwind/Fonts/ThaiItalic", "Stillwind/Fonts/ThaiHand" };

        static FontAsset Get(UiFont font, bool thai)
        {
            if (font == UiFont.Line) font = thai ? UiFont.Serif : UiFont.Italic;
            int first = thai ? Faces : 0, k = first + (int)font;
            if (!s_Looked[k]) for (int i = 0; i < Faces; i++) Load(first + i); // all of them at once, before anything is written
            return s_Fonts[k];
        }

        static string Letters(int k) => k < Faces ? UiLetters.All : UiLetters.All + UiLetters.Thai;

        static void Load(int k)
        {
            s_Looked[k] = true;
            var own = Resources.Load<Font>(s_Own[k]);
            FontAsset a = own != null ? FontAsset.CreateFontAsset(own, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, UnityEngine.TextCore.Text.AtlasPopulationMode.Dynamic, true) : null;
            string[] w = k < Faces ? s_Wanted[k] : s_WantedThai;
            for (int i = 0; i < w.Length && a == null; i += 2) a = FontAsset.CreateFontAsset(w[i], w[i + 1], 90, 9, GlyphRenderMode.SDFAA);
            if (a == null) return;
            string all = Letters(k);
            a.name = "Stillwind " + (k < Faces ? "" : "Thai ") + (UiFont)(k % Faces);
            a.TryAddCharacters(all, out string _); // all at once, so that no word has to wait for its letters
            s_Fonts[k] = a;
            s_Wide[k] = new float[all.Length];
            for (int i = 0; i < s_Wide[k].Length; i++) s_Wide[k][i] = a.characterLookupTable.TryGetValue(all[i], out var l) && l.glyph != null ? l.glyph.metrics.horizontalAdvance : -1f;
        }

        /// <summary>For tests: is every letter there, with ink on its place, and still as wide as on the first day? Says what is wrong, or that all is good.</summary>
        public static string Check()
        {
            var s = new System.Text.StringBuilder();
            for (int k = 0; k < s_Fonts.Length; k++)
            {
                FontAsset a = Get((UiFont)(k % Faces), k >= Faces);
                string who = (k < Faces ? "" : "Thai ") + (UiFont)(k % Faces), all = Letters(k);
                if (a == null) { s.Append($"{who}: WRONG, no face; "); continue; }
                string gone = "", empty = "", other = "";
                for (int i = 0; i < all.Length; i++)
                {
                    char c = all[i];
                    if (!a.characterLookupTable.TryGetValue(c, out var l) || l.glyph == null) { gone += c; continue; }
                    if (Mathf.Abs(l.glyph.metrics.horizontalAdvance - s_Wide[k][i]) > 0.01f) other += c;
                    if (l.glyph.glyphRect.width > 0 && !Ink(a, l.glyph)) empty += c;
                }
                bool good = gone.Length + empty.Length + other.Length == 0;
                s.Append($"{who}: {a.faceInfo.familyName} {a.faceInfo.styleName}, {a.atlasTextureCount} sheet, " + (good ? "good; " : $"WRONG, gone '{gone}' empty '{empty}' other size '{other}'; "));
            }
            return s.ToString();
        }

        static readonly float[][] s_Wide = new float[2 * Faces][];

        static bool Ink(FontAsset a, UnityEngine.TextCore.Glyph g)
        {
            Texture2D t = a.atlasTextures[g.atlasIndex];
            if (t == null) return false;
            if (!t.isReadable) return true;
            var r = g.glyphRect;
            for (int y = r.y; y < r.y + r.height; y++)
                for (int x = r.x; x < r.x + r.width; x++)
                    if (t.GetPixel(x, y).a > 0.5f) return true; // the edge of a stroke is at one half
            return false;
        }

        public static void Apply(TextElement t, UiFont font, bool thai)
        {
            // Only the advanced one puts a tone mark on top of a vowel, and only it reads which letters of a face move together: the plain one left a hole behind every
            // slanted W, V, T and Y. The upright English stays with the plain one, with every line where it was.
            t.style.unityTextGenerator = thai || font == UiFont.Italic || font == UiFont.Line ? TextGeneratorType.Advanced : TextGeneratorType.Standard;
            FontAsset a = Get(font, thai);
            if (a == null && font == UiFont.Hand) a = Get(font = UiFont.Italic, thai);
            if (a != null) t.style.unityFontDefinition = FontDefinition.FromSDFFont(a);
            else if (font == UiFont.Italic || font == UiFont.Line) t.style.unityFontStyleAndWeight = FontStyle.Italic;
        }
    }

    /// <summary>Short ways to build and move elements.</summary>
    static class Ui
    {
        static readonly char[] s_Space = { ' ' };

        public static T Dress<T>(T e, string classes, VisualElement parent = null) where T : VisualElement
        {
            if (!string.IsNullOrEmpty(classes)) foreach (string c in classes.Split(s_Space)) if (c.Length > 0) e.AddToClassList(c);
            parent?.Add(e);
            return e;
        }

        /// <summary>A plain box that the pointer looks through.</summary>
        public static VisualElement Box(string classes, VisualElement parent = null) => Dress(new VisualElement { pickingMode = PickingMode.Ignore }, classes, parent);

        public static Phrase Text(string text, string classes, UiFont font, VisualElement parent = null)
        {
            return Dress(new Phrase(text, font), classes, parent);
        }

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        public static void Move(VisualElement e, float x, float y) => e.style.translate = new Translate(x, y);
        public static void Turn(VisualElement e, float degrees) => e.style.rotate = new Rotate(degrees);
        public static void Size(VisualElement e, float scale) => e.style.scale = new Vector2(scale, scale);

        public static void Place(VisualElement e, float left, float top, float width, float height)
        {
            e.style.position = Position.Absolute;
            e.style.left = left;
            e.style.top = top;
            e.style.width = width;
            e.style.height = height;
        }

        /// <summary>Moves often: the renderer then only updates a matrix.</summary>
        public static T Loose<T>(T e) where T : VisualElement { e.usageHints = UsageHints.DynamicTransform; return e; }

        /// <summary>A soft shadow just below a sheet of paper. Add it before the sheet's own content.</summary>
        public static VisualElement Shadow(VisualElement parent, float grow, float drop, float strength)
        {
            var s = Box("shadow", parent);
            s.style.left = s.style.right = -grow;
            s.style.top = -grow + drop;
            s.style.bottom = -grow - drop;
            s.style.backgroundImage = UiPaper.Shadow;
            s.style.unitySliceScale = grow / 20f; // the soft edge grows with the shadow
            s.style.unityBackgroundImageTintColor = UiColor.Veil(new Color(0.16f, 0.09f, 0.05f), strength);
            return s;
        }

        /// <summary>The camera that shows the world, whoever owns it right now.</summary>
        public static Camera Eye
        {
            get
            {
                ICameraRig rig = Cam.Rig;
                Camera c = rig != null ? rig.Camera : null;
                if (c != null) { s_Eye = c; return c; }
                if (s_Eye == null || !s_Eye.isActiveAndEnabled) s_Eye = Camera.main;
                return s_Eye;
            }
        }
        static Camera s_Eye;
    }
}
