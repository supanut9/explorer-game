using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Stillwind
{
    /// <summary>The first time a piece of the program is used, the computer has to translate it, and that takes a moment. A game that shows something new every
    /// minute stops for a moment every minute that way. So all of it is translated ahead of time: a lot while the screen is still dark, and the rest a few
    /// thousandths of a second in each picture while the title is showing. "-late" leaves this out, to see what it is good for.</summary>
    public sealed class EarlyCode : MonoBehaviour
    {
        const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        Type[] kinds;
        readonly List<MethodBase> waiting = new List<MethodBase>();
        int kind, done, refused, pictures;
        double spent, longest;
        string slowest = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
#if ENABLE_MONO
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-late") >= 0) return;
            var g = new GameObject("Early code");
            DontDestroyOnLoad(g);
            g.AddComponent<EarlyCode>();
#endif
        }

        /// <summary>Seconds in this picture: much while nobody sees anything, little while something moves, very little once somebody plays.</summary>
        static double Slice => !StateList.Ready ? 0.010 : Game.Mode == GameMode.Title ? 0.003 : 0.001;

        void Update()
        {
            pictures++;
            if (!Go(Slice)) return;
            Debug.Log($"{done} pieces of the program were translated ahead of time ({refused} refused) in {spent:F2} s, spread over {pictures} pictures, {Time.realtimeSinceStartup:F1} s after the start. The longest took {longest * 1000.0:F0} ms: {slowest}");
            Destroy(gameObject);
        }

        /// <summary>Translates for that many seconds. True when nothing is left.</summary>
        bool Go(double seconds)
        {
            long begun = Stopwatch.GetTimestamp();
            double gone = 0.0;
            kinds ??= typeof(EarlyCode).Assembly.GetTypes();
            while (gone < seconds)
            {
                if (waiting.Count == 0)
                {
                    if (kind >= kinds.Length) { spent += gone; return true; }
                    Type t = kinds[kind++];
                    if (t.ContainsGenericParameters || t.IsInterface) continue;
                    waiting.AddRange(t.GetMethods(Own));
                    waiting.AddRange(t.GetConstructors(Own));
                }
                else
                {
                    MethodBase m = waiting[waiting.Count - 1];
                    waiting.RemoveAt(waiting.Count - 1);
                    if (m.IsAbstract || m.ContainsGenericParameters || (m.Attributes & MethodAttributes.PinvokeImpl) != 0 || (m.GetMethodImplementationFlags() & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime)) != 0) continue;
                    double before = gone;
                    try { m.MethodHandle.GetFunctionPointer(); done++; }
                    catch (Exception) { refused++; } // then it is translated when it is needed, as it would have been anyway
                    gone = (Stopwatch.GetTimestamp() - begun) / (double)Stopwatch.Frequency;
                    if (gone - before > longest) { longest = gone - before; slowest = m.DeclaringType.Name + "." + m.Name; }
                }
                gone = (Stopwatch.GetTimestamp() - begun) / (double)Stopwatch.Frequency;
            }
            spent += gone;
            return false;
        }

        /// <summary>For a look at it in the Editor, while the game is playing: all at once.</summary>
        public static string Everything()
        {
            var e = new GameObject("Early code").AddComponent<EarlyCode>();
            long begun = Stopwatch.GetTimestamp();
            e.Go(1000.0);
            string words = $"{e.done} pieces of {e.kinds.Length} kinds, {e.refused} refused, in {(Stopwatch.GetTimestamp() - begun) / (double)Stopwatch.Frequency:F2} s, the longest {e.longest * 1000.0:F0} ms: {e.slowest}";
            if (Application.isPlaying) Destroy(e.gameObject); else DestroyImmediate(e.gameObject);
            return words;
        }
    }
}
