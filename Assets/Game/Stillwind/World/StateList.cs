using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>The first time something is drawn in a new way, the graphics driver has to translate the recipe for it, and the picture stands still for a
    /// moment. So the game brings a list of all recipes along and has them translated while the title is showing. The list is recorded by robots that
    /// play in a development build ("-states file", then Builder.States, see tools/dev/README.md). "-cold" leaves the list out, to see what it is good for.</summary>
    sealed class StateList : MonoBehaviour
    {
        static StateList s_Now;
        GraphicsStateCollection list, trace;
        string file;
        /// <summary>A robot is playing to have every way of drawing written down.</summary>
        public static bool Recording { get; private set; }
        /// <summary>Everything is translated, or there is nothing to translate.</summary>
        public static bool Ready => s_Now == null || s_Now.list == null;

        /// <summary>How much of it is done, from 0 to 1.</summary>
        public static float Share => Ready ? 1f : s_Now.list.completedWarmupCount / Mathf.Max(1f, s_Now.list.totalGraphicsStateCount);

        const float Stuck = 5f; // seconds without any progress: whatever is not ready then is translated when it is needed
        int was, done, atOnce = 4;
        float begun = -1f, before, idle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            if (Application.isEditor) return;
            string[] a = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(a, "-states");
            GraphicsStateCollection known = null;
            if (at < 0 && Array.IndexOf(a, "-cold") < 0) known = Resources.Load<GraphicsStateCollection>("Stillwind/States_" + SystemInfo.graphicsDeviceType);
            if (known == null && at < 0)
            {
                if (Array.IndexOf(a, "-cold") < 0) Debug.Log("There is no list of graphics states for " + SystemInfo.graphicsDeviceType + ": the picture may stop for a moment when something is drawn for the first time.");
                return;
            }
            var g = new GameObject("States");
            DontDestroyOnLoad(g);
            var s = g.AddComponent<StateList>();
            s.list = known;
            s_Now = s;
            if (at < 0 || at + 1 >= a.Length) return;
            s.file = a[at + 1];
            s.trace = System.IO.File.Exists(s.file) ? new GraphicsStateCollection(s.file) : new GraphicsStateCollection(); // a list that is there already grows
            s.was = s.trace.totalGraphicsStateCount;
            if (!Debug.isDebugBuild) Debug.LogWarning("Only a development build can record graphics states: Builder.Mac <path> True");
            else if (!(Recording = s.trace.BeginTrace())) Debug.LogWarning("The graphics states cannot be recorded.");
        }

        void Update()
        {
            if (list == null) return;
            float now = Time.realtimeSinceStartup;
            if (begun < 0f) begun = before = now;
            else if (now - before > 0.15f) atOnce = Mathf.Max(1, atOnce / 2); // the thread on the dark screen has to go on moving
            else if (now - before < 0.06f) atOnce = Mathf.Min(64, atOnce * 2);
            idle = list.completedWarmupCount > done ? 0f : idle + Mathf.Min(now - before, 0.5f); // the game may have been in the background
            done = list.completedWarmupCount;
            before = now;
            if (!list.isWarmedUp && idle < Stuck) { list.WarmUpProgressively(atOnce, default); return; }
            Debug.Log($"{list.completedWarmupCount} of {list.totalGraphicsStateCount} graphics states are ready {Time.realtimeSinceStartup:F1} s after the start, it took {Time.realtimeSinceStartup - begun:F1} s");
            list = null;
            if (trace == null) Destroy(gameObject);
        }

        void OnApplicationQuit()
        {
            if (trace == null) return;
            trace.EndTrace();
            bool saved = trace.SaveToFile(file);
            Debug.Log($"{trace.totalGraphicsStateCount} graphics states ({trace.totalGraphicsStateCount - was} new) of {trace.variantCount} shader variants {(saved ? "saved in " + file : "could not be saved")}");
        }
    }
}
