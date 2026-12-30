using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Looks at every figure in turn through a small camera of its own and reports whoever is taller than a person can be. Broken skinning
    /// throws corners of the face high into the sky, now and then and only in the finished game, so somebody has to keep watch.</summary>
    [DefaultExecutionOrder(20001)]
    public sealed class SkinWatch : MonoBehaviour
    {
        const int Wide = 160, High = 320, Layer = 31;
        const float Low = -1f, Top = 9f, Tallest = 3.2f;

        /// <summary>Pictures looked at, and those with something wrong.</summary>
        public int Looked { get; private set; }
        public int Bad { get; private set; }
        public readonly Dictionary<string, int> Who = new Dictionary<string, int>();
        public string Folder;
        readonly HashSet<string> seen = new HashSet<string>();

        readonly List<SkinnedMeshRenderer> faces = new List<SkinnedMeshRenderer>();
        Camera eye;
        RenderTexture picture, screen;
        Texture2D copy;
        SkinnedMeshRenderer now;
        Color32 empty;
        int next, warm, saved;
        /// <summary>For so many frames it closes its eye, so nobody but the player's camera asks for the figures.</summary>
        public int Blink;
        float again;

        public static SkinWatch Begin(string folder)
        {
            var g = new GameObject("Skin watch");
            DontDestroyOnLoad(g);
            var w = g.AddComponent<SkinWatch>();
            w.Folder = folder;
            return w;
        }

        void Awake()
        {
            picture = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32) { name = "Skin watch" };
            copy = new Texture2D(Wide, High, TextureFormat.RGBA32, false);
            eye = gameObject.AddComponent<Camera>();
            eye.orthographic = true;
            eye.orthographicSize = (Top - Low) * 0.5f;
            eye.nearClipPlane = 0.1f;
            eye.farClipPlane = 12f;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color(1f, 0f, 1f, 1f);
            eye.cullingMask = 1 << Layer;
            eye.allowHDR = eye.allowMSAA = false;
            eye.depth = -50;
            eye.targetTexture = picture;
        }

        void OnDestroy() { eye.targetTexture = null; Destroy(picture); Destroy(copy); if (screen != null) Destroy(screen); }

        void Update()
        {
            if ((again -= Time.unscaledDeltaTime) <= 0f) { again = 0.25f; Gather(); }
        }

        void Gather()
        {
            faces.Clear();
            foreach (var s in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
            {
                if (s.sharedMesh == null || s.sharedMesh.blendShapeCount == 0 || !s.enabled) continue;
                faces.Add(s);
                Transform figure = s.transform.parent != null ? s.transform.parent : s.transform;
                if (s.gameObject.layer != Layer) foreach (var r in figure.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = Layer;
            }
        }

        void LateUpdate()
        {
            Aim();
            eye.enabled = Blink <= 0;
            if (Blink > 0) { Blink--; now = null; }
            if (!Application.isBatchMode) { if (eye.enabled) StartCoroutine(Later()); return; }
            // without a window nobody asks the cameras for a picture
            Camera main = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (main != null)
            {
                if (screen == null) screen = new RenderTexture(720, 450, 24, RenderTextureFormat.ARGB32) { name = "Instead of a screen" };
                main.targetTexture = screen;
                main.Render();
            }
            if (!eye.enabled) return;
            eye.Render();
            Ask();
        }

        IEnumerator Later() { yield return new WaitForEndOfFrame(); Ask(); }

        void Aim()
        {
            now = null;
            if (warm < 5) { transform.SetPositionAndRotation(new Vector3(0f, 900f, 0f), Quaternion.identity); return; }
            for (int i = 0; i < faces.Count && now == null; i++) now = faces[next = (next + 1) % faces.Count];
            if (now == null) return;
            Transform figure = now.transform.parent != null ? now.transform.parent : now.transform;
            transform.SetPositionAndRotation(figure.position + new Vector3(0f, (Low + Top) * 0.5f, -6f), Quaternion.identity);
        }

        // The answer comes some frames later, and the graphics chip never has to wait for it: faults of timing would hide from a watch that stops everything.
        void Ask()
        {
            if (warm >= 5 && now == null) return;
            string name = now == null ? null : now.transform.parent != null ? now.transform.parent.name : now.name;
            AsyncGPUReadback.Request(picture, 0, TextureFormat.RGBA32, r => { if (!r.hasError && this != null) Judge(r.GetData<Color32>(), name); });
        }

        void Judge(Unity.Collections.NativeArray<Color32> p, string name)
        {
            if (name == null) { empty = p[p.Length / 2]; warm++; return; }
            Looked++;
            int from = Mathf.CeilToInt((Tallest - Low) / (Top - Low) * High), high = 0;
            for (int i = from * Wide; i < p.Length; i++)
                if (Mathf.Abs(p[i].r - empty.r) + Mathf.Abs(p[i].g - empty.g) + Mathf.Abs(p[i].b - empty.b) > 40) high++;
            if (seen.Add(name)) Save(p, "seen_" + name); // one picture of everybody, to see that the watch really sees them
            if (high < 3) return;
            Bad++;
            Who[name] = Who.TryGetValue(name, out int n) ? n + 1 : 1;
            if (saved < 12) Save(p, $"bad_{saved++:00}_{name}_{Looked}");
        }

        void Save(Unity.Collections.NativeArray<Color32> p, string name)
        {
            if (string.IsNullOrEmpty(Folder)) return;
            copy.LoadRawTextureData(p);
            copy.Apply();
            File.WriteAllBytes(Path.Combine(Folder, name + ".png"), copy.EncodeToPNG());
        }

        public string Report()
        {
            string s = $"looked at figures {Looked} times ({faces.Count} there now), {Bad} times something was wrong";
            foreach (var kv in Who) s += $"; {kv.Key} {kv.Value}";
            return s + $"; empty picture {empty}";
        }
    }

    /// <summary>Lets explorers come and go in the village, the way the choice at the beginning does, while the skin watch looks at everybody.</summary>
    public sealed class SkinBot : Robot
    {
        float seconds;
        static readonly string[] s_Names = { "explorer_f", "explorer_m", "villager_kid", "villager_elder", "villager_fisher", "villager_keeper", "villager_miller", "villager_musician", "villager_painter" };

        /// <summary>what: for how many seconds.</summary>
        public static SkinBot Begin(string what)
        {
            var b = Make<SkinBot>();
            b.seconds = float.TryParse(what, out float s) ? s : 40f;
            b.StartCoroutine(b.Play());
            return b;
        }

        IEnumerator Play()
        {
            while (!Player.Exists || !Island.Ready) yield return null;
            yield return Rest(1f);
            Vector3 at = Island.Place("plaza");
            Me.Teleport(Island.Ground(at + Vector3.back * 9f), 0f);
            yield return Rest(1.5f);
            var watch = FindAnyObjectByType<SkinWatch>();
            int rounds = 0, fresh = 0;
            Vector3 far = Island.Place("pasture");
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < seconds; rounds++)
            {
                var rigs = new List<HumanRig>();
                var bodies = new List<GameObject>();
                var copies = new List<Mesh>();
                for (int i = 0; i < 5; i++)
                {
                    Vector3 p = Island.Ground(at + new Vector3(1.6f * i - 3.2f, 0f, -5f));
                    var body = Bank.Spawn(i < 2 ? s_Names[i] : s_Names[2 + (rounds * 3 + i) % (s_Names.Length - 2)], p, Quaternion.Euler(0f, 180f, 0f));
                    var rig = new HumanRig { Seed = rounds * 1.7f + i, Smile = 0.6f };
                    if (body == null) { Complain("no figure"); continue; }
                    rig.Ground = (Vector3 near, out Vector3 point, out Vector3 normal) => { point = new Vector3(near.x, p.y, near.z); normal = Vector3.up; return true; };
                    // a copy of its shape for each, so that its bones and faces are sent to the graphics chip for the first time every time
                    foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var copy = Instantiate(skin.sharedMesh);
                        copies.Add(copy);
                        skin.sharedMesh = copy;
                    }
                    rig.Bind(body.transform);
                    rigs.Add(rig);
                    fresh++;
                    bodies.Add(body);
                }
                int frames = 14 + rounds % 3 * 8;
                for (int f = 0; f < frames; f++) { foreach (var r in rigs) r.Tick(Time.deltaTime); yield return null; }
                foreach (var b in bodies) Destroy(b);
                foreach (var c in copies) Destroy(c);
                for (int f = 0; f < 2 + rounds % 3; f++) yield return null;
                if (rounds % 4 != 3) continue;
                // nobody sees the village for a while, then everybody at once
                if (watch != null) watch.Blink = 30 + rounds * 7 % 90;
                Me.Teleport(Island.Ground(far), 180f);
                for (int f = 0; f < 20 + rounds * 5 % 60; f++) yield return null;
                Me.Teleport(Island.Ground(at + Vector3.back * 9f), 0f);
                yield return null;
            }
            Note($"{rounds} rounds, {fresh} new figures came and went, {Time.frameCount} frames");
            if (watch != null) { Note(watch.Report()); if (watch.Bad > 0) Complain("broken figures"); }
            Done = true;
        }
    }
}
