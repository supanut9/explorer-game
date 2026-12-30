using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Stillwind
{
    /// <summary>Levels of detail: how things change into their simpler shapes, and out of sight, without a jump.</summary>
    public static class Levels
    {
        const float Change = 0.35f, Cut = 0.0001f;
        const float Near = 90f; // metres around the lens in which everything must be right in the very first frame after a cut
        static Vector3 s_Eye, s_Drawn;
        static Last s_Last;
        /// <summary>For cameras that only take a picture now and then. A change that takes a moment would never end for them, and one by distance leaves a tree that is made
        /// of dots, which no player ever sees. So for them every shape changes at once. While the states of the graphics chip are recorded the dots have to be drawn, too.</summary>
        internal static bool Single
        {
            get => s_Single;
            set { s_Single = value; for (int i = 0; i < s_Count; i++) Harden(s_Things[i]); }
        }
        static bool s_Single;
        static void Harden(in Thing t) { if (t.Soft && t.It != null) t.It.fadeMode = s_Single && !StateList.Recording ? LODFadeMode.None : LODFadeMode.CrossFade; }
        // The engine has a fast lane for all that stands still (the GPU Resident Drawer), and whoever changes with time is not let in. So a thing only gets the
        // time while it is about to change. All others change by distance, and for them that means: not now.
        internal static int Share = 8;     // pictures until every thing has been looked at once
        internal static float Least = 3f;  // metres the lens may have come until then: it stands still, but it can be off at once,
        internal static float Most = 12f;  // and when a hand whirls the view round it is fast, but does not get far
        internal static float Spare = 4f;  // the engine sorts its lists anew after every change (1.5 to 2 milliseconds), so whoever is next goes along at once
        const float Early = 0.1f;
        struct Thing { public LODGroup It; public Transform Moves; public Vector3 At; public Vector4 Begins, Ends; public bool Timed, Soft; }
        static Thing[] s_Things = new Thing[8192];
        static int s_Count, s_Next;
        static float s_Way, s_Reach;
        static readonly List<int> s_Turn = new List<int>();
        static bool s_New; // the lens has jumped or set off: look at everything at once
        static bool s_Must; // somebody needs the time now
        /// <summary>For Worth: everything changes with time, always, as it was before.</summary>
        internal static bool AllTimed { set { s_AllTimed = value; s_New = true; } }
        static bool s_AllTimed;
        /// <summary>How many things have the time at the moment, and how many there are.</summary>
        internal static (int timed, int all) Count { get { int n = 0; for (int i = 0; i < s_Count; i++) if (s_Things[i].Timed) n++; return (n, s_Count); } }
        static readonly List<(MeshRenderer it, Vector3 at, float wide)> s_Rough = new List<(MeshRenderer, Vector3, float)>();
        static readonly List<MeshRenderer> s_Full = new List<MeshRenderer>();

        /// <summary>The width Unity wants for a soft change that only begins shortly before the switch. Heights are parts of the screen height: the level
        /// is shown from "from" down to "to", and the change begins when the thing is "early" larger than at the switch. Without this, a bench
        /// that vanishes at half a percent would already be half see-through at twenty.</summary>
        public static float Fade(float from, float to, float early = Early) => Mathf.Clamp01(to * early / Mathf.Max(from - to, 1e-4f));

        // A change that depends on the distance alone stands still when the player does, and then a tree is drawn twice, dotted, for as long as one
        // looks at it. So while the game runs a change takes a moment instead of a stretch of way. Unity counts that moment in real time: it also
        // ends while the game is paused.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Listen()
        {
            s_Eye = s_Drawn = default;
            s_Single = s_AllTimed = s_New = s_Must = false;
            System.Array.Clear(s_Things, 0, s_Count);
            s_Count = s_Next = 0;
            s_Way = Least;
            s_Reach = 0f;
            s_Rough.Clear(); s_Full.Clear(); s_Turn.Clear();
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
            RenderPipelineManager.beginContextRendering -= OnFrame;
            RenderPipelineManager.beginContextRendering += OnFrame;
        }

        static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (s_Last == null)
            {
                s_Last = new GameObject("levels") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Last>();
                Object.DontDestroyOnLoad(s_Last.gameObject);
            }
            if (mode == LoadSceneMode.Single)
            {
                int left = 0; // only what has gone: things of the new scene that Know has told are in the list already
                for (int i = 0; i < s_Count; i++) if (s_Things[i].It != null) s_Things[left++] = s_Things[i];
                System.Array.Clear(s_Things, left, s_Count - left);
                s_Count = left;
                s_Next = 0;
                s_Turn.Clear();
                s_Rough.RemoveAll(r => r.it == null);
            }
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include)) Learn(g, true);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include)) Learn(r);
        }

        /// <summary>For things that are made while the scene loads and never saved: a search through the scene does not find those.</summary>
        public static void Know(GameObject root)
        {
            foreach (var g in root.GetComponentsInChildren<LODGroup>(true)) Learn(g, false);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) Learn(r);
        }

        static void Learn(LODGroup g, bool moves)
        {
            LOD[] shapes = g.GetLODs();
            Vector3 s = g.transform.lossyScale;
            float size = g.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
            var t = new Thing { It = g, Moves = moves ? g.transform : null, At = g.transform.TransformPoint(g.localReferencePoint), Soft = g.fadeMode == LODFadeMode.CrossFade };
            float before = 1f;
            for (int i = 0; i < shapes.Length && i < 4; i++)
            {
                float high = Mathf.Max(shapes[i].screenRelativeTransitionHeight, 1e-4f);
                t.Begins[i] = size / Mathf.Max(high + shapes[i].fadeTransitionWidth * (before - high), high);
                t.Ends[i] = size / high;
                before = high;
            }
            g.animateCrossFading = false;
            Harden(t);
            if (s_Count == s_Things.Length) System.Array.Resize(ref s_Things, s_Count * 2);
            s_Things[s_Count++] = t;
        }

        /// <summary>How many metres the lens can move before this thing begins to change its shape or to vanish. Below zero: it is doing so. reach: how far away a thing is that is one
        /// metre high and fills the picture.</summary>
        static float Room(in Thing t, Vector3 eye, float reach)
        {
            if (s_AllTimed) return -1f;
            float far = Vector3.Distance(t.At, eye), room = float.MaxValue;
            for (int i = 0; i < 4 && t.Ends[i] > 0f; i++)
                room = Mathf.Min(room, Mathf.Max(t.Begins[i] * reach * 0.98f - far, far - t.Ends[i] * reach * 1.02f));
            return room;
        }

        static void Look(Vector3 eye, float reach, bool all)
        {
            if (all) { s_Next = 0; s_Turn.Clear(); s_Must = false; }
            for (int n = all ? s_Count : (s_Count + Share - 1) / Share; n > 0; n--)
            {
                ref Thing t = ref s_Things[s_Next];
                if (t.Moves != null && t.It != null) t.At = t.Moves.TransformPoint(t.It.localReferencePoint);
                float room = Room(t, eye, reach);
                if (t.Timed ? room > s_Way + Spare + 1f : room < s_Way + Spare) s_Turn.Add(s_Next);
                s_Must |= !t.Timed && room < s_Way;
                if (++s_Next < s_Count) continue;
                s_Next = 0;
                if (s_Must || s_Turn.Count > 60) Turn(); else s_Turn.Clear(); // all in one picture, and not for one alone that has no hurry
                s_Must = false;
            }
        }

        static void Turn()
        {
            foreach (int i in s_Turn)
            {
                ref Thing t = ref s_Things[i];
                t.Timed = !t.Timed;
                if (t.It != null) t.It.animateCrossFading = t.Timed;
            }
            s_Turn.Clear();
        }

        static void Learn(MeshRenderer r)
        {
            if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null || f.sharedMesh.lodCount < 2) return;
            Bounds b = r.bounds;
            s_Rough.Add((r, b.center, b.extents.magnitude));
        }

        static void OnFrame(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!Application.isPlaying || cameras.Count == 0 || cameras[0] != Camera.main) return; // others that draw now and then, such as the painter's eye, stand somewhere else
            Vector3 eye = cameras[0].transform.position;
            LODGroup.crossFadeAnimationDuration = Single || (eye - s_Drawn).sqrMagnitude > 9f ? Cut : Change; // after a cut nothing may still be changing
            s_Drawn = eye;
        }

        /// <summary>After everything that moves the lens, and before Unity chooses the shapes for the picture.</summary>
        [DefaultExecutionOrder(30000)]
        sealed class Last : MonoBehaviour
        {
            void LateUpdate()
            {
                Camera c = Camera.main;
                if (c == null) return;
                Vector3 eye = c.transform.position;
                float step = (eye - s_Eye).magnitude;
                bool cut = Single || step > 3f;
                s_Eye = eye;
                Release();
                if (cut) { Whole(eye); s_New = true; return; }
                float reach = QualitySettings.lodBias * 0.5f / Mathf.Tan(Mathf.Clamp(c.fieldOfView, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
                if (s_Reach > 0f) step += Mathf.Abs(reach / s_Reach - 1f) * 80f; // whoever zooms comes nearer, too: that much at a thing 80 metres away
                s_Reach = reach;
                float need = Mathf.Clamp(step * Share * 2.5f, Least, Most);
                if (need > s_Way * 1.2f) { s_Way = Mathf.Min(need * 2f, Most); s_New = true; } // it has set off: whoever was looked at before did not know that yet
                else s_Way = Mathf.Max(need, s_Way * 0.98f);
                Look(eye, reach, s_New);
                s_New = false;
            }
        }

        // In the first frame after a cut Unity still draws every shape as rough as it was from the old place, and small things that were too far away
        // to be drawn only begin to appear. A house seen from the other end of the island is a few loose splinters, and for one frame the player stood
        // before those. So for this one frame everything near the lens is drawn in full.
        static void Whole(Vector3 eye)
        {
            for (int i = 0; i < s_Count; i++)
            {
                ref Thing t = ref s_Things[i];
                if (!t.Timed) continue;
                t.Timed = false;
                if (t.It != null) t.It.animateCrossFading = false;
            }
            foreach (var (it, at, wide) in s_Rough)
                if (it != null && (at - eye).sqrMagnitude < (Near + wide) * (Near + wide)) { it.forceMeshLod = 0; s_Full.Add(it); }
        }

        static void Release()
        {
            if (s_Full.Count == 0) return;
            foreach (var r in s_Full) if (r != null) r.forceMeshLod = -1;
            s_Full.Clear();
        }
    }
}
