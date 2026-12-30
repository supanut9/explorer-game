using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>One material per slot name used by the model scripts. Colours come from the PALETTE tables in tools/art/blender,
    /// so models, previews and the game always agree.</summary>
    public static class MaterialLibrary
    {
        public const string Folder = "Assets/Art/Materials";
        const string Tools = "tools/art/blender";

        sealed class Spec
        {
            public string tex = "stone_smooth", group = "Materials";
            public float tile = 1f, strength = 0.8f, bump = 0.8f, smooth = 0.25f, metal, vary = 0.5f, edge = 0.3f, moss, through, wrap = 0.12f, sway, outdoors = 1f, clothSway;
            public bool swap, twoSided;
            public Color glow = Color.clear;
        }

        static readonly Dictionary<string, (string tex, Color low, Color high, Color alt)> s_Leaves = new Dictionary<string, (string, Color, Color, Color)>
        {
            ["leaf_oak"] = ("leaves_oak", C(0.070f, 0.185f, 0.050f), C(0.34f, 0.50f, 0.100f), C(0.55f, 0.52f, 0.11f)),
            ["leaf_birch"] = ("leaves_birch", C(0.150f, 0.270f, 0.060f), C(0.54f, 0.64f, 0.150f), C(0.80f, 0.64f, 0.14f)),
            ["leaf_maple"] = ("leaves_maple", C(0.340f, 0.075f, 0.050f), C(0.86f, 0.30f, 0.080f), C(0.93f, 0.54f, 0.10f)),
            ["leaf_cherry"] = ("leaves_cherry", C(0.600f, 0.270f, 0.390f), C(0.98f, 0.66f, 0.760f), C(1.00f, 0.85f, 0.89f)),
            ["leaf_apple"] = ("leaves_oak", C(0.070f, 0.190f, 0.050f), C(0.32f, 0.52f, 0.120f), C(0.42f, 0.56f, 0.13f)),
            ["leaf_bush"] = ("leaves_bush", C(0.060f, 0.165f, 0.050f), C(0.28f, 0.44f, 0.110f), C(0.44f, 0.48f, 0.12f)),
            ["leaf_pine"] = ("needles_pine", C(0.018f, 0.062f, 0.036f), C(0.085f, 0.205f, 0.075f), C(0.16f, 0.27f, 0.08f)),
            ["leaf_palm"] = ("palm_frond", C(0.080f, 0.190f, 0.055f), C(0.42f, 0.56f, 0.140f), C(0.56f, 0.58f, 0.18f)),
            ["leaf_fern"] = ("fern", C(0.050f, 0.150f, 0.040f), C(0.30f, 0.50f, 0.110f), C(0.44f, 0.54f, 0.13f)),
            ["leaf_giant"] = ("leaves_giant", C(0.100f, 0.280f, 0.110f), C(0.48f, 0.76f, 0.240f), C(0.74f, 0.84f, 0.32f)),
            ["leaf_flower"] = ("leaves_bush", C(0.250f, 0.110f, 0.330f), C(0.74f, 0.44f, 0.840f), C(0.92f, 0.60f, 0.78f)),
            ["leaf_ivy"] = ("ivy", C(0.050f, 0.150f, 0.050f), C(0.27f, 0.46f, 0.130f), C(0.50f, 0.52f, 0.14f)),
        };

        static Color C(float r, float g, float b) => new Color(r, g, b, 1f).gamma; // written here as light, stored by Unity as sRGB

        static Spec For(string slot)
        {
            var s = new Spec();
            switch (slot)
            {
                case "wood": case "log": Set(s, "wood_grain", 0.9f, 0.26f, edge: 0.45f, vary: 0.6f); break;
                case "wood_dark": Set(s, "wood_grain", 0.8f, 0.24f, edge: 0.45f, vary: 0.55f, moss: 0.10f); break;
                case "plank": Set(s, "wood_weathered", 0.7f, 0.20f, edge: 0.40f, vary: 0.75f); break;
                case "plank_white": Set(s, "wood_weathered", 0.7f, 0.24f, edge: 0.15f, vary: 0.5f); break;
                case "paint_teal": case "paint_coral": case "paint_sky": Set(s, "wood_weathered", 0.7f, 0.32f, edge: 0.55f, vary: 0.35f); break;
                case "plaster": Set(s, "plaster", 0.45f, 0.08f, edge: 0.10f, vary: 0.25f, moss: 0.06f); break;
                case "stone": Set(s, "stone_hewn", 0.55f, 0.20f, edge: 0.45f, vary: 0.7f, moss: 0.34f); break;
                case "stone_dark": Set(s, "stone_hewn", 0.50f, 0.22f, edge: 0.45f, vary: 0.6f, moss: 0.30f); break;
                case "cobble": Set(s, "stone_smooth", 0.8f, 0.28f, edge: 0.35f, vary: 0.8f, moss: 0.12f); break;
                case "roof_red": case "roof_teal": Set(s, "stone_smooth", 1.1f, 0.22f, edge: 0.40f, vary: 0.95f, moss: 0.16f); break;
                case "roof_straw": case "straw": Set(s, "thatch", 0.9f, 0.10f, edge: 0.25f, vary: 0.6f); s.wrap = 0.3f; break;
                case "clay": Set(s, "stone_smooth", 1.4f, 0.24f, edge: 0.35f, vary: 0.5f); break;
                case "rope": Set(s, "rope_twist", 7f, 0.10f, edge: 0.1f, vary: 0.3f); s.wrap = 0.3f; break;
                case "metal_brass": Set(s, "stone_smooth", 0.9f, 0.66f, edge: 0.40f, vary: 0.25f, metal: 0.72f, strength: 0.45f); break; // rubbed smooth and warm: hammered cells looked like snake skin, and all metal turned green under a blue sky
                case "metal_iron": Set(s, "metal_hammered", 1.3f, 0.48f, edge: 0.5f, vary: 0.3f, metal: 0.8f); break;
                case "paper": Set(s, "paper_fibre", 1.6f, 0.08f, edge: 0.05f, vary: 0.3f); s.through = 0.45f; s.wrap = 0.35f; break;
                case "glass_warm": Set(s, "stone_smooth", 1f, 0.88f, strength: 0.15f); s.glow = new Color(1f, 0.62f, 0.25f, 0.9f); break;
                case "glass_clear": case "lens": Set(s, "stone_smooth", 1f, 0.94f, strength: 0.1f); s.through = 0.5f; break;
                case "lamp_glow": Set(s, "stone_smooth", 1f, 0.5f, strength: 0f); s.glow = new Color(1f, 0.70f, 0.32f, 1.6f); break;
                case "rune_glow": Set(s, "stone_smooth", 1f, 0.5f, strength: 0f); s.glow = new Color(0.30f, 1f, 0.86f, 0.5f); break;
                case "leaf_prop": Set(s, "leaf_mass", 1.8f, 0.24f, edge: 0.1f, vary: 0.8f); s.through = 0.55f; s.wrap = 0.4f; s.twoSided = true; s.sway = 0.10f; break;
                case "moss": Set(s, "moss_cushion", 0.75f, 0.10f, edge: 0f, vary: 0.4f, strength: 1f); s.wrap = 0.45f; s.through = 0.10f; break;
                case "nest_floor": Set(s, "forest_floor", 0.42f, 0.10f, edge: 0f, vary: 0.1f, strength: 1f, group: "Terrain"); s.wrap = 0.25f; break; // the balcony of the Heart Tree
                case "nest_moss": Set(s, "moss_cushion", 0.60f, 0.10f, edge: 0f, vary: 0.35f, strength: 1f); s.wrap = 0.45f; s.through = 0.12f; break;
                case "bark": Set(s, "bark_oak", 0.7f, 0.12f, vary: 0.4f, moss: 0.25f); s.bump = 1.1f; s.swap = true; break; // the models lay U along the wood, the picture has its furrows along V
                case "bark_pale": Set(s, "bark_birch", 0.7f, 0.18f, vary: 0.3f); break;
                case "bark_oak": Set(s, "bark_oak", 0.55f, 0.10f, vary: 0.2f, moss: 0.42f); s.bump = 1.3f; s.sway = 0.45f; break;
                case "bark_birch": Set(s, "bark_birch", 0.6f, 0.18f, vary: 0.2f, moss: 0.10f); s.sway = 0.45f; break;
                case "bark_pine": Set(s, "bark_pine", 0.6f, 0.10f, vary: 0.2f, moss: 0.22f); s.bump = 1.2f; s.sway = 0.45f; break;
                case "bark_cherry": Set(s, "bark_cherry", 0.7f, 0.22f, vary: 0.2f, moss: 0.18f); s.sway = 0.45f; break;
                case "bark_palm": Set(s, "bark_pine", 0.7f, 0.12f, vary: 0.2f); s.sway = 0.45f; break;
                case "mushroom_cap": Set(s, "stone_smooth", 1.2f, 0.42f, vary: 0.4f, strength: 0.45f); s.through = 0.30f; s.wrap = 0.35f; break;
                case "mushroom_spot": case "mushroom_stem": Set(s, "paper_fibre", 1.6f, 0.18f, vary: 0.2f, strength: 0.6f); s.through = 0.35f; s.wrap = 0.4f; break;
                case "crystal": Set(s, "stone_smooth", 0.8f, 0.94f, vary: 0.6f, strength: 0.3f); s.through = 0.9f; s.glow = new Color(0.30f, 0.78f, 1f, 0.07f); break;
                case "shell": Set(s, "stone_smooth", 3f, 0.62f, vary: 0.4f, strength: 0.5f); s.through = 0.2f; break;
                case "sand": Set(s, "sand_beach", 0.35f, 0.10f, vary: 0.2f, group: "Terrain"); break;
                case "snow": Set(s, "snow_fresh", 0.35f, 0.30f, vary: 0.1f, edge: 0f, group: "Terrain"); s.wrap = 0.35f; s.through = 0.10f; break;
                case "dirt": Set(s, "dirt_path", 0.35f, 0.08f, vary: 0.2f, group: "Terrain"); break;
                case "fruit_red": case "fruit_orange": case "coconut": Set(s, "stone_smooth", 2f, 0.58f, vary: 0.5f, strength: 0.35f); s.through = 0.12f; break;
                case "whale_back": Set(s, "whale_skin", 0.10f, 0.50f, vary: 0.2f, edge: 0.15f, moss: 0.35f); s.bump = 1.1f; break;
                case "whale_belly": Set(s, "whale_skin", 0.12f, 0.46f, vary: 0.2f, edge: 0.1f); s.wrap = 0.3f; break;
                case "whale_rune": Set(s, "whale_skin", 0.10f, 0.50f); break; // light under that skin
                case "hoof": case "horn": case "beak": case "nose_dark": Set(s, "stone_smooth", 3f, 0.5f, vary: 0.1f, strength: 0.4f); break;
                case "leather_tan": case "leather_dark": case "sole": Set(s, "stone_smooth", 2.5f, 0.36f, vary: 0.3f, edge: 0.5f, strength: 0.6f); break;
                // what is only found in houses
                case "drawings_kid": Set(s, "drawings_kid", 1f, 0.10f, edge: 0f, vary: 0.05f, strength: 1f); s.wrap = 0.25f; s.outdoors = 0f; break;
                case "paintings_ines": Set(s, "paintings_ines", 1f, 0.42f, edge: 0f, vary: 0f, strength: 1f); s.wrap = 0.2f; s.outdoors = 0f; break;
                case "bread": Set(s, "stone_smooth", 2.4f, 0.22f, edge: 0.35f, vary: 0.5f, strength: 0.6f); s.wrap = 0.3f; s.through = 0.10f; s.outdoors = 0f; break;
                case "dough": Set(s, "stone_smooth", 2f, 0.30f, edge: 0.05f, vary: 0.2f, strength: 0.25f); s.wrap = 0.45f; s.through = 0.22f; s.outdoors = 0f; break;
                case "flour": Set(s, "sand_beach", 0.6f, 0.05f, edge: 0f, vary: 0.2f, strength: 0.4f, group: "Terrain"); s.wrap = 0.4f; s.outdoors = 0f; break;
                case "glass_colour": Set(s, "paintings_ines", 1f, 0.92f, vary: 0f, strength: 1f); s.through = 0.85f; s.glow = new Color(0.60f, 0.70f, 0.65f, 0.06f); s.outdoors = 0f; break;
                case "tongue": case "mouth_line": case "mouth_dark": case "tooth": Set(s, "stone_smooth", 3f, 0.5f, vary: 0f, strength: 0.1f); s.outdoors = 0f; break;
                default:
                    if (slot.StartsWith("cloth_")) { Set(s, "cloth_weave", 1.7f, 0.10f, edge: 0.12f, vary: 0.25f); s.through = 0.32f; s.wrap = 0.32f; s.clothSway = 0.42f; s.twoSided = true; }
                    else if (slot.StartsWith("fur_") || slot == "fleece" || slot == "inner_ear") { Set(s, "fur_soft", 2.4f, 0.16f, edge: 0.05f, vary: 0.2f); s.through = 0.16f; s.wrap = 0.42f; s.outdoors = 0.4f; }
                    else if (slot.StartsWith("feather_")) { Set(s, "fur_soft", 3f, 0.24f, edge: 0.05f, vary: 0.35f); s.through = 0.22f; s.wrap = 0.36f; s.outdoors = 0.4f; }
                    else if (slot.StartsWith("hair_")) { Set(s, "fur_soft", 2f, 0.38f, edge: 0.1f, vary: 0.35f); s.wrap = 0.35f; s.through = 0.12f; s.outdoors = 0.4f; }
                    else if (slot.StartsWith("skin_") || slot.StartsWith("blush_")) { Set(s, "paper_fibre", 2f, 0.26f, edge: 0f, vary: 0f, strength: 0.15f); s.wrap = 0.42f; s.through = 0.22f; s.outdoors = 0.2f; }
                    else if (slot.StartsWith("eye_") || slot.StartsWith("iris_")) { Set(s, "stone_smooth", 1f, 0.94f, vary: 0f, edge: 0f, strength: 0f); s.outdoors = 0f; }
                    else if (slot.StartsWith("dolphin_")) { Set(s, "stone_smooth", 1f, 0.62f, edge: 0.05f, vary: 0f, strength: 0.10f); s.wrap = 0.32f; s.through = 0.08f; s.outdoors = 0.2f; } // wet and smooth
                    else if (slot.StartsWith("petal_")) { Set(s, "paper_fibre", 2f, 0.16f, vary: 0.5f, strength: 0.4f); s.through = 0.6f; s.wrap = 0.42f; s.twoSided = true; s.sway = 0.08f; }
                    break;
            }
            return s;
        }

        static void Set(Spec s, string tex, float tile, float smooth, float edge = 0.3f, float vary = 0.5f, float moss = 0f, float metal = 0f, float strength = 0.85f, string group = "Materials")
        { s.tex = tex; s.tile = tile; s.smooth = smooth; s.edge = edge; s.vary = vary; s.moss = moss; s.metal = metal; s.strength = strength; s.group = group; }

        static Dictionary<string, Color> Palette()
        {
            var d = new Dictionary<string, Color>();
            foreach (var f in Directory.GetFiles(Tools, "*.py"))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"([a-z_0-9]+)\": *\"(#[0-9A-Fa-f]{6})\""))
                    if (ColorUtility.TryParseHtmlString(m.Groups[2].Value, out var c) && !d.ContainsKey(m.Groups[1].Value)) d[m.Groups[1].Value] = c;
            return d;
        }

        /// <summary>Average colour of a picture in linear light, read from the file so the texture itself need not be readable.</summary>
        static Color Average(string path)
        {
            if (!File.Exists(path)) return Color.white;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(path));
            var px = t.GetPixels32();
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int i = 0; i < px.Length; i += 37, n++) { Color c = ((Color)px[i]).linear; sum += new Vector3(c.r, c.g, c.b); }
            Object.DestroyImmediate(t);
            return new Color(sum.x / n, sum.y / n, sum.z / n, 1f);
        }

        /// <summary>Creates or refreshes the material of every slot found in the models. Returns slot name to material.</summary>
        public static Dictionary<string, Material> Build(ICollection<string> slots)
        {
            Directory.CreateDirectory(Folder);
            var palette = Palette();
            var averages = new Dictionary<string, Color>();
            var made = new Dictionary<string, Material>();
            var prop = Shader.Find("Stillwind/Prop");
            var foliage = Shader.Find("Stillwind/Foliage");
            var glass = Shader.Find("Stillwind/Glass");
            var lid = Shader.Find("Stillwind/WaterLid"); // keeps the water out of the boats
            var outside = Shader.Find("Stillwind/Pane"); // what is seen through the windows from inside
            var port = Shader.Find("Stillwind/Port"); // the small round one in a door is too thick to see more than colours
            var room = Shader.Find("Stillwind/Window"); // and the other way round
            var all = new SortedSet<string>(slots);
            foreach (var extra in new[] { "cloth_coral", "cloth_mustard", "cloth_teal", "rope", "rune_glow", "lamp_glow", "leaf_ivy" }) all.Add(extra); // used by code
            foreach (string slot in all)
            {
                string path = $"{Folder}/{slot}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool leaf = s_Leaves.TryGetValue(slot, out var l);
                bool pane = slot == "glass_clear";
                bool cover = slot == "water_lid", window = slot == "window_sky", inhabited = slot == "glass_warm_room", round = slot == "glass_port";
                var shader = leaf ? foliage : pane ? glass : cover ? lid : window ? outside : round ? port : inhabited ? room : prop;
                bool fresh = m == null;
                if (fresh) m = new Material(shader);
                m.shader = shader;
                m.enableInstancing = true;
                if (cover) m.renderQueue = -1;
                else if (window || round) m.renderQueue = -1;
                else if (inhabited) { m.renderQueue = -1; m.SetColor("_Glow", For("glass_warm").glow); }
                else if (pane) { if (palette.TryGetValue(slot, out var c)) m.SetColor("_Tint", c); }
                else if (leaf)
                {
                    m.SetTexture("_BaseMap", Load("Foliage", l.tex + "_a"));
                    m.SetColor("_TintLow", l.low); m.SetColor("_TintHigh", l.high); m.SetColor("_TintAlt", l.alt);
                    m.SetFloat("_Turn", slot == "leaf_pine" || slot == "leaf_palm" || slot == "leaf_fern" ? 0f : 0.72f);
                    m.SetFloat("_Snowy", slot == "leaf_pine" ? 1f : 0f);
                    m.SetFloat("_SwaySize", slot == "leaf_fern" ? 0.16f : slot == "leaf_bush" || slot == "leaf_flower" ? 0.22f : 0.45f);
                    m.SetFloat("_Flutter", slot == "leaf_pine" ? 0.03f : 0.07f);
                    m.SetFloat("_AltAmount", slot == "leaf_maple" || slot == "leaf_birch" ? 0.6f : 0.35f);
                }
                else
                {
                    var s = For(slot);
                    if (!palette.TryGetValue(slot, out var want)) { want = Color.grey; Debug.LogWarning($"No colour for material slot '{slot}'."); }
                    string file = $"Assets/Art/Textures/{s.group}/{s.tex}_a.png";
                    if (!averages.TryGetValue(file, out var avg)) averages[file] = avg = Average(file);
                    Color lin = want.linear;
                    if (slot == "drawings_kid" || slot == "paintings_ines" || slot == "glass_colour") lin = avg; // pictures keep their own colours
                    Color tint = new Color(Fix(lin.r, avg.r, s.strength), Fix(lin.g, avg.g, s.strength), Fix(lin.b, avg.b, s.strength), 1f);
                    m.SetColor("_Tint", tint.gamma);
                    m.SetTexture("_BaseMap", Load(s.group, s.tex + "_a")); m.SetTexture("_NormalMap", Load(s.group, s.tex + "_n"));
                    m.SetFloat("_Tiling", s.tile); m.SetFloat("_TexGain", 1f); m.SetFloat("_TexStrength", s.strength); m.SetFloat("_NormalStrength", s.bump * Mathf.Clamp01(s.strength * 1.3f));
                    m.SetFloat("_Smooth", s.smooth); m.SetFloat("_Metal", s.metal); m.SetFloat("_Vary", s.vary); m.SetFloat("_Edge", s.edge); m.SetFloat("_Moss", s.moss);
                    m.SetColor("_Glow", s.glow); m.SetFloat("_Through", s.through); m.SetFloat("_Wrap", s.wrap); m.SetFloat("_Outdoors", s.outdoors); m.SetFloat("_Frost", slot == "moss" ? 1f : 0f);
                    m.SetFloat("_SwaySize", s.clothSway > 0f ? s.clothSway : s.sway); m.SetFloat("_SwayMode", s.clothSway > 0f ? 1f : 0f);
                    m.SetFloat("_SwapUV", s.swap ? 1f : 0f); m.SetFloat("_Cull", s.twoSided ? 0f : 2f);
                    // apples hang among leaves that thin out, and a trunk must not stand between the eye and the player either
                    if (slot == "fruit_red" || slot.StartsWith("bark_")) m.EnableKeyword("_UNVEIL"); else m.DisableKeyword("_UNVEIL");
                }
                Wild(m, slot);
                if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
                made[slot] = m;
            }
            AssetDatabase.SaveAssets();
            return made;
        }

        // Wild stone wears the same picture as the cliffs of the ground, and fir trunks sway and fade together with their crowns.
        static void Wild(Material m, string slot)
        {
            if (slot == "bark_pine") m.shader = Shader.Find("Stillwind/Bark");
            if (slot == "whale_rune") m.shader = Shader.Find("Stillwind/Landmarks/WhaleRune");
            if (slot != "rock" && slot != "cliff" && slot != "cliff_dark") return;
            m.shader = Shader.Find("Stillwind/Rock");
            m.SetTexture("_LayerA", TerrainBuilder.Layers("_a", false)); m.SetTexture("_LayerN", TerrainBuilder.Layers("_n", true));
            m.SetColor("_Tint", slot == "cliff_dark" ? C(0.70f, 0.74f, 0.80f) : Color.white);
            m.SetFloat("_Tiling", slot == "rock" ? 0.30f : 0.14f); // cliffs as large as on the ground behind them
        }

        // The tint that makes texture times tint come out as the wanted colour on average.
        static float Fix(float want, float average, float strength) => Mathf.Min(want / Mathf.Max(Mathf.Lerp(1f, average, strength), 0.05f), 1.6f);

        static Texture Load(string group, string file) => AssetDatabase.LoadAssetAtPath<Texture>($"Assets/Art/Textures/{group}/{file}.png");

        /// <summary>Points the material slots of every imported model at the library. Only models whose links changed are imported again.</summary>
        public static int Link(IEnumerable<string> models, Dictionary<string, Material> library)
        {
            int changed = 0;
            foreach (string path in models)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;
                var map = importer.GetExternalObjectMap();
                bool dirty = false;
                foreach (string slot in Slots(path))
                {
                    if (!library.TryGetValue(slot, out var m)) continue;
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
                    if (map.TryGetValue(id, out var now) && now == m) continue;
                    importer.AddRemap(id, m);
                    dirty = true;
                }
                if (!dirty) continue;
                AssetDatabase.WriteImportSettingsIfDirty(path);
                AssetDatabase.ImportAsset(path);
                changed++;
            }
            return changed;
        }

        /// <summary>Slot names of a model: the materials inside the file plus the ones already pointed elsewhere.</summary>
        public static IEnumerable<string> Slots(string path)
        {
            var found = new HashSet<string>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Material m) found.Add(m.name);
            if (AssetImporter.GetAtPath(path) is ModelImporter i) foreach (var kv in i.GetExternalObjectMap()) if (kv.Key.type == typeof(Material)) found.Add(kv.Key.name);
            return found;
        }
    }
}
