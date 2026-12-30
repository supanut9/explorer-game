using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Lets a script drive a background Editor through small text files. Does nothing unless SW_REMOTE names a folder.
    /// "12.cmd" holds a command and its arguments, one per line. The answer is written to "12.out".</summary>
    [InitializeOnLoad]
    static class Remote
    {
        static readonly string s_Folder = Environment.GetEnvironmentVariable("SW_REMOTE");

        static Remote()
        {
            if (string.IsNullOrEmpty(s_Folder)) return;
            Directory.CreateDirectory(s_Folder);
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) System.Threading.Thread.Sleep(25); // a background Editor would otherwise use a whole core
            File.WriteAllText(Path.Combine(s_Folder, "state.txt"), State());
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            string next = Directory.GetFiles(s_Folder, "*.cmd").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault();
            if (next == null) return;
            var lines = File.ReadAllLines(next).Where(l => l.Length > 0).ToArray();
            File.Delete(next);
            string answer;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { answer = Run(lines); }
            catch (Exception e) { answer = "FAILED " + (e is TargetInvocationException t ? t.InnerException : e); }
            File.WriteAllText(Path.ChangeExtension(next, ".tmp"), $"{answer}\n[{clock.ElapsedMilliseconds} ms]\n");
            File.Move(Path.ChangeExtension(next, ".tmp"), Path.ChangeExtension(next, ".out"));
        }

        static string State() => $"compiling={EditorApplication.isCompiling} updating={EditorApplication.isUpdating} failed={EditorUtility.scriptCompilationFailed} playing={EditorApplication.isPlaying} time={Time.time.ToString("F1", CultureInfo.InvariantCulture)} at={DateTime.Now:HH:mm:ss}";

        internal static string Run(string[] a)
        {
            switch (a[0])
            {
                case "state": return State();
                case "refresh": AssetDatabase.Refresh(); return State();
                case "play": EditorApplication.EnterPlaymode(); return "entering play mode";
                case "stop": EditorApplication.ExitPlaymode(); return "leaving play mode";
                case "quit": EditorApplication.delayCall += () => EditorApplication.Exit(0); return "closing";
                case "get": { Find(a[1], out var type, out var name); return Text(Read(type, null, name)); }
                case "set": { Find(a[1], out var type, out var name); Write(type, name, a[2]); return Text(Read(type, null, name)); }
                default: // Type.Method and its arguments
                {
                    Find(a[0], out var type, out var name);
                    var args = a.Skip(1).ToArray();
                    var m = type.GetMethods(All).FirstOrDefault(x => x.Name == name && x.GetParameters().Length >= args.Length && x.GetParameters().Skip(args.Length).All(p => p.IsOptional));
                    if (m == null) return $"FAILED no method {a[0]} taking {args.Length} arguments";
                    var ps = m.GetParameters();
                    return Text(m.Invoke(null, ps.Select((p, i) => i < args.Length ? Parse(args[i], p.ParameterType) : p.DefaultValue).ToArray()));
                }
            }
        }

        const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static void Find(string path, out Type type, out string member)
        {
            int dot = path.LastIndexOf('.');
            string name = path.Substring(0, dot);
            member = path.Substring(dot + 1);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                foreach (var prefix in new[] { "", "Stillwind.", "Stillwind.EditorTools.", "UnityEngine.", "UnityEditor." })
                    if ((type = assembly.GetType(prefix + name)) != null) return;
            throw new ArgumentException("No type called " + name);
        }

        static object Read(Type t, object o, string name) => t.GetProperty(name, All) is PropertyInfo p ? p.GetValue(o) : t.GetField(name, All)?.GetValue(o);

        static void Write(Type t, string name, string value)
        {
            if (t.GetProperty(name, All) is PropertyInfo p) p.SetValue(null, Parse(value, p.PropertyType));
            else { var f = t.GetField(name, All); f.SetValue(null, Parse(value, f.FieldType)); }
        }

        internal static void Put(string path, string value) { Find(path, out var type, out var name); Write(type, name, value); }

        internal static void Put(object of, string name, string value)
        {
            if (of.GetType().GetProperty(name, All) is PropertyInfo p && p.CanWrite) p.SetValue(of, Parse(value, p.PropertyType));
            else { var f = of.GetType().GetField(name, All) ?? throw new ArgumentException($"{of.GetType().Name} has nothing called {name} that can be set."); f.SetValue(of, Parse(value, f.FieldType)); }
        }

        static object Parse(string s, Type t)
        {
            if (t == typeof(string)) return s;
            if (t.IsEnum) return Enum.Parse(t, s, true);
            if (t == typeof(Vector3)) { var v = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(v[0], v[1], v[2]); }
            return Convert.ChangeType(s, t, CultureInfo.InvariantCulture);
        }

        static string Text(object o) => o is null ? "null" : o is string s ? s : o is System.Collections.IEnumerable e ? string.Join("\n", e.Cast<object>()) : Convert.ToString(o, CultureInfo.InvariantCulture);
    }
}
