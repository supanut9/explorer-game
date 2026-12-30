using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind.EditorTools
{
    /// <summary>The sheet the interface is drawn on. It is never smaller than 1600 x 1000 of its own units, whatever the window.</summary>
    public static class UiSetup
    {
        const string Folder = "Assets/UI/Resources/Stillwind/";

        public static void Build()
        {
            if (!File.Exists(Folder + "Stillwind.uss")) return;
            string theme = Folder + "Theme.tss";
            if (!File.Exists(theme)) { File.WriteAllText(theme, "@import url(\"unity-theme://default\");\n"); AssetDatabase.ImportAsset(theme); }
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(Folder + "Panel.asset");
            bool fresh = panel == null;
            if (fresh) panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(theme);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            panel.referenceResolution = new Vector2Int(1600, 1000);
            panel.targetTexture = null;
            panel.clearColor = false; // Shots.UiOn sets both for its pictures. Saved like that, the interface would wipe the island from the screen
            if (fresh) AssetDatabase.CreateAsset(panel, Folder + "Panel.asset"); else EditorUtility.SetDirty(panel);
            AssetDatabase.SaveAssetIfDirty(panel);
        }

        /// <summary>For pictures with the interface: gives the player's camera the shape of the picture. The hidden Editor's own window is 4 to 3, and
        /// without this everything that is pinned to the world sits too far from the middle.</summary>
        public static string Shape(int width = 1280, int height = 800)
        {
            var eye = Camera.main;
            if (eye == null) return "no camera";
            string was = eye.aspect.ToString("0.00");
            eye.aspect = width / (float)height;
            return $"the camera was {was}, now {eye.aspect:0.00}";
        }

        /// <summary>Says now what somebody hears who has found nothing for a while.</summary>
        public static string Lost()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object hud = Hud.Screen, needle = hud?.GetType().GetField("needle", any)?.GetValue(hud);
            if (needle == null) return "no needle";
            needle.GetType().GetMethod("Tell", any).Invoke(needle, new object[] { true });
            return (string)needle.GetType().GetField("said", any).GetValue(needle);
        }

        /// <summary>Opens the journal on one of its double pages, 0 is the map. -1 closes it.</summary>
        public static string Book(int pages = 0)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var root = Object.FindAnyObjectByType<UiRoot>();
            if (root == null) return "no interface";
            if (pages < 0) { Game.Enter(GameMode.Play); return "closed"; }
            typeof(UiRoot).GetMethod("ToJournal", any).Invoke(root, null);
            object journal = typeof(UiRoot).GetField("journal", any).GetValue(root);
            journal.GetType().GetMethod("TurnTo", any).Invoke(journal, new object[] { pages });
            return "the journal, double page " + pages;
        }

        /// <summary>Words that do not fit, leave the screen or lie on each other, right now.</summary>
        public static string Crowded() { var bad = WordCheck.Look(); return bad.Count == 0 ? "every word has its place" : string.Join("\n", bad); }

        /// <summary>A journey in which these places are awake already, without their films. woken: numbers of Landmark, for example 0,1,2,3,4. taught: the lessons are over.
        /// found: pages of the journal, or "all" of them but these: "all -scarf -sky_back".</summary>
        public static string Late(string woken = "0,1,2,3,4", bool whale = false, string found = "-", bool taught = true, float hour = 12f)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            var state = new Progress.State { hour = hour, playSeconds = 4000f, whaleAwake = whale };
            foreach (string w in woken.Split(',')) if (int.TryParse(w, out int n)) state.woken.Add(n);
            if (found.StartsWith("all")) foreach (Discovery d in Journal.All) { if (System.Array.IndexOf(found.Split(' '), "-" + d.Id) < 0) state.found.Add(d.Id); }
            else foreach (string f in found.Split(',')) if (f.Length > 1) state.found.Add(f);
            if (taught) foreach (string f in new[] { "move", "look", "sprint", "jump", "glide", "journal", "photo", "off", "soft", "throw", "rise", "on", "fast" }) state.flags.Add("hint_" + f);
            Vector3 me = Player.Current.Position;
            Progress.Load(state);
            Clock.Hour = hour;
            Player.Current.Teleport(me, 0f);
            return $"{state.woken.Count} places awake, {state.found.Count} pages, whale {whale}";
        }

        /// <summary>What the player can read on the screen now, one piece per line, from top to bottom.</summary>
        public static string Words()
        {
            var root = Object.FindAnyObjectByType<UiRoot>();
            var doc = root != null ? root.GetComponentInChildren<UnityEngine.UIElements.UIDocument>() : null;
            if (doc == null) return "no interface";
            var all = new System.Collections.Generic.List<(float, string)>();
            void Walk(UnityEngine.UIElements.VisualElement e, float seen)
            {
                if (e.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None || !e.visible) return;
                seen *= e.resolvedStyle.opacity;
                if (seen < 0.2f) return;
                if (e is UnityEngine.UIElements.TextElement t && !string.IsNullOrWhiteSpace(t.text)) all.Add((t.worldBound.y, t.text.Replace("\u200b", "").Replace("\n", " / ")));
                foreach (var c in e.Children()) Walk(c, seen);
            }
            Walk(doc.rootVisualElement, 1f);
            all.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            return all.Count == 0 ? "nothing" : string.Join("\n", all.ConvertAll(x => $"{x.Item1,5:F0}  {x.Item2}"));
        }

        /// <summary>Shows a caption or a hint now, for pictures of several words at once. Kind: caption, hint.</summary>
        public static string Speak(string kind, string words, float seconds = 6f)
        {
            if (Hud.Screen == null) return "no screen";
            if (kind == "caption") Hud.Screen.Caption(words, seconds); else Hud.Screen.Hint(words, seconds);
            return kind;
        }

        /// <summary>Switches the bigger letters of the settings on or off, for pictures.</summary>
        public static string Bigger(bool on) { Comfort.LargeText = on; Settings.Notify(); return on ? "bigger text" : "usual text"; }

        /// <summary>For pictures of labels: puts the player in front of the nth thing of a kind, counted from the nearest, and looks at it. side: degrees around the thing.</summary>
        public static string Beside(string kind, int nth = 0, float away = 1.5f, float side = 0f)
        {
            if (!Application.isPlaying || !Player.Exists) return "no player";
            Vector3 me = Player.Current.Position;
            var all = Interactable.All.Where(i => i != null && i.Available && i.GetType().Name == kind).OrderBy(i => (i.Focus - me).sqrMagnitude).ToList();
            if (nth >= all.Count) return $"only {all.Count} of {kind}";
            Vector3 it = all[nth].Focus, d = me - it;
            d.y = 0f;
            if (d.sqrMagnitude < 0.01f) d = Vector3.back;
            Vector3 at = it + Quaternion.Euler(0f, side, 0f) * d.normalized * away;
            if (Physics.Raycast(new Vector3(at.x, it.y + 1.2f, at.z), Vector3.down, out RaycastHit hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.03f;
            else at.y = Island.Height(at.x, at.z) + 0.03f;
            Player.Current.Teleport(at, Mathf.Atan2(it.x - at.x, it.z - at.z) * Mathf.Rad2Deg);
            Cam.Rig?.Snap();
            return $"beside {all[nth].name} \"{all[nth].Prompt}\" at ({it.x:F1}, {it.y:F1}, {it.z:F1})";
        }
    }
}
