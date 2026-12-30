using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Runs test assemblies from a script and leaves the result as text. "-" means nothing has finished yet.</summary>
    [InitializeOnLoad]
    public static class TestRun
    {
        const string Key = "Stillwind.TestRun", World = "Assets/Scenes/Stillwind.unity";
        public static string Result => SessionState.GetString(Key, "-");

        static TestRun()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.hideFlags = HideFlags.HideAndDontSave;
            api.RegisterCallbacks(new Listener());
        }

        /// <summary>Runs at once and answers with the result. name limits it to tests whose full name matches this pattern.</summary>
        public static string Edit(string assembly = "Game.Stillwind.Tests.EditMode", string name = "")
        {
            Start(TestMode.EditMode, assembly, name, true);
            return Result;
        }

        /// <summary>Starts play mode tests; read Result later.</summary>
        public static string Play(string assembly = "Game.Stillwind.Tests.PlayMode", string name = "")
        {
            Start(TestMode.PlayMode, assembly, name, false);
            return "started";
        }

        static void Start(TestMode mode, string assembly, string name, bool now)
        {
            SessionState.SetString(Key, "-");
            // After a run the runner goes back to the scene that was open. One that is no longer there breaks it.
            string open = EditorSceneManager.GetActiveScene().path;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && (!File.Exists(open) || open.Contains("InitTestScene")) && File.Exists(World)) EditorSceneManager.OpenScene(World);
            var filter = new Filter { testMode = mode, assemblyNames = new[] { assembly } };
            if (name.Length > 0) filter.groupNames = new[] { name };
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(filter) { runSynchronously = now });
        }

        sealed class Listener : IErrorCallbacks
        {
            /// <summary>The runner itself broke. Without this, whoever waits for a result would wait forever.</summary>
            public void OnError(string message)
            {
                if (Result == "-") Tell("0 passed, the test runner broke: " + message.Trim() + "\nStart the Editor again, then repeat the tests.");
            }

            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor r)
            {
                var s = new StringBuilder();
                s.AppendLine($"{r.PassCount} passed, {r.FailCount} failed, {r.InconclusiveCount} inconclusive, {r.SkipCount} skipped in {r.Duration:F1} s");
                List(r, s);
                Tell(s.ToString());
            }

            static void Tell(string result)
            {
                SessionState.SetString(Key, result);
                string folder = Environment.GetEnvironmentVariable("SW_REMOTE");
                if (!string.IsNullOrEmpty(folder)) File.WriteAllText(Path.Combine(folder, "tests.txt"), result);
            }

            static void List(ITestResultAdaptor r, StringBuilder s)
            {
                if (r.HasChildren) { foreach (var c in r.Children) List(c, s); return; }
                string note = r.TestStatus == TestStatus.Passed ? "" : "\n      " + (r.Message ?? "").Trim().Replace("\n", "\n      ");
                s.AppendLine($"  {r.TestStatus,-12} {r.Test.FullName.Split('.').Last()} ({r.Duration:F2} s){note}");
            }
        }
    }
}
