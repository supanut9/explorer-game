using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Makes the playable apps. The first game keeps its own name and settings: Stillwind's are only used while building.</summary>
    public static class Builder
    {
        public const string Icon = "Assets/UI/icon.png"; // tools/art/icon.py
        const string Letter = "tools/release/READ ME FIRST.txt"; // how to get past the warnings of Windows

        // for people: the steps that the scripts in tools/dev call by name
        [MenuItem("Stillwind/Open the island", priority = 0)]
        static void MenuOpen() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(WorldBuilder.ScenePath); }

        [MenuItem("Stillwind/Build the island again", priority = 1)]
        static void MenuIsland()
        {
            if (!EditorUtility.DisplayDialog("Build the island again?", "It takes in changed plans, models, sounds and numbers in the code. That takes some minutes.\n\nWhatever was moved by hand in the scene goes back to where the plan in tools/world has it.", "Build", "Cancel")) return;
            Debug.Log(WorldBuilder.Assets());
            Debug.Log(WorldBuilder.Scene());
            if (WorldBuilder.Missing.Length > 0) Debug.LogWarning("Not found: " + string.Join(", ", WorldBuilder.Missing));
        }

        [MenuItem("Stillwind/Open the island", true), MenuItem("Stillwind/Build the island again", true)]
        static bool Idle() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem("Stillwind/How to change things", priority = 2)] static void MenuHelp() => EditorUtility.OpenWithDefaultApp("docs/how-to-change-things.md");
        [MenuItem("Stillwind/Build for Mac", priority = 20)] static void MenuMac() => Debug.Log(Mac());
        [MenuItem("Stillwind/Build for Windows", priority = 21)] static void MenuWindows() => Debug.Log(Windows());

        public static string Mac(string path = "Builds/Mac/Stillwind.app", bool develop = false)
        {
#if UNITY_EDITOR_OSX
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
            return Run(BuildTarget.StandaloneOSX, path, develop);
        }

        public static string Windows(string path = "Builds/Windows/Stillwind.exe", bool develop = false) => Run(BuildTarget.StandaloneWindows64, path, develop);

        /// <summary>Puts the recordings of the robots together: the list of everything the app gets ready at its title (World/StateList.cs).</summary>
        public static string States(string folder, string graphics = "Metal")
        {
            string into = $"Assets/UI/Resources/Stillwind/States_{graphics}.graphicsstate";
            var s = new StringBuilder();
            UnityEngine.Rendering.GraphicsStateCollection all = null;
            foreach (string file in Directory.GetFiles(folder, "*.graphicsstate").OrderBy(f => f, StringComparer.Ordinal))
            {
                var one = new UnityEngine.Rendering.GraphicsStateCollection(file);
                s.Append($"{Path.GetFileNameWithoutExtension(file)} {one.totalGraphicsStateCount}, ");
                if (one.totalGraphicsStateCount == 0) continue;
                if (all == null) all = one; else all.Append(one);
            }
            if (all == null) return $"nothing recorded in {folder}: {s}";
            all.SaveToFile(Path.GetFullPath(into));
            AssetDatabase.ImportAsset(into);
            var made = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.GraphicsStateCollection>(into);
            return $"{s}together {(made != null ? made.totalGraphicsStateCount : 0)} states of {(made != null ? made.variantCount : 0)} shader variants, {made?.graphicsDeviceType}, {made?.runtimePlatform}, \"{made?.qualityLevelName}\"";
        }

        /// <summary>The computer the project prepares pictures and shaders for while one works on it. A change takes some minutes.</summary>
        public static string For(string computer = "StandaloneOSX")
        {
            var target = (BuildTarget)Enum.Parse(typeof(BuildTarget), computer);
            bool done = EditorUserBuildSettings.activeBuildTarget == target || EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, target);
            return $"{(done ? "now" : "still")} for {EditorUserBuildSettings.activeBuildTarget}";
        }

        /// <summary>What belongs beside the app, and what does not.</summary>
        static void Tidy(BuildTarget target, string path)
        {
            string folder = Path.GetDirectoryName(path), stem = Path.Combine(folder, Path.GetFileNameWithoutExtension(path));
            foreach (string rest in new[] { stem + "_BackUpThisFolder_ButDontShipItWithYourGame", stem + "_BurstDebugInformation_DoNotShip" })
                if (Directory.Exists(rest)) Directory.Delete(rest, true); // the build has just made it, for whoever hunts a crash. Players have no use for it
            if (target == BuildTarget.StandaloneOSX) Unnamed(path);
            if (target != BuildTarget.StandaloneWindows64) return;
            if (File.Exists(Letter)) File.Copy(Letter, Path.Combine(folder, Path.GetFileName(Letter)), true);
            else Debug.LogWarning("There is no letter for players at " + Letter);
        }

        /// <summary>One library in a Mac app is called after the folder in which it was made, and with that after whoever made it. It gets a neutral name, and the app a new signature.</summary>
        static void Unnamed(string app)
        {
            string library = Path.Combine(app, "Contents/PlugIns/lib_burst_generated.bundle");
            if (!File.Exists(library)) return;
            if (!Tool("xcode-select", "-p") || !Tool("install_name_tool", $"-id @rpath/lib_burst_generated.bundle \"{library}\"")
                || !Tool("codesign", $"--force --sign - \"{library}\"") || !Tool("codesign", $"--force --sign - \"{app}\"") || !Tool("codesign", $"--verify --deep \"{app}\""))
                Debug.LogWarning("The app still says in which folder it was made, or its signature is not good: look at Builder.Unnamed.");
        }

        static bool Tool(string name, string words)
        {
            using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/" + name, words)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            string said = run.StandardError.ReadToEnd() + run.StandardOutput.ReadToEnd();
            run.WaitForExit();
            if (run.ExitCode != 0) Debug.LogWarning($"{name}: {said}");
            return run.ExitCode == 0;
        }

        static string Run(BuildTarget target, string path, bool develop)
        {
            string world = WorldBuilder.Scene();
            if (WorldBuilder.Missing.Length > 0) return "Not built. " + world;
            string product = PlayerSettings.productName, company = PlayerSettings.companyName, version = PlayerSettings.bundleVersion;
            bool background = PlayerSettings.runInBackground, retina = PlayerSettings.macRetinaSupport, timing = PlayerSettings.enableFrameTimingStats, native = PlayerSettings.defaultIsNativeResolution;
            bool single = PlayerSettings.forceSingleInstance;
            string[] compiler = PlayerSettings.GetAdditionalCompilerArguments(NamedBuildTarget.Standalone);
            var mode = PlayerSettings.fullScreenMode;
            var home = EditorUserBuildSettings.activeBuildTarget;
            string id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone);
            Texture2D[] icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            try
            {
                var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(Icon);
                if (picture == null) Debug.LogWarning("There is no picture for the app at " + Icon);
                else PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { picture }, IconKind.Any); // "unknown" is the default for every kind of computer
                PlayerSettings.productName = "Stillwind";
                PlayerSettings.companyName = "Explorer Game";
                PlayerSettings.bundleVersion = "2.0.0";
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.explorergame.stillwind");
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.defaultIsNativeResolution = true;
                PlayerSettings.macRetinaSupport = true; // words are sharp, and Sharpness sees to it that the world is not drawn larger than the computer can bear
                PlayerSettings.runInBackground = false; // time and music wait while the player is in another window
                PlayerSettings.enableFrameTimingStats = true;
                // A game that was forgotten in the background would write its older journey over the newer one of a second copy. A Mac brings the running one back by itself.
                if (target == BuildTarget.StandaloneWindows64) PlayerSettings.forceSingleInstance = true;
                // or every program file says in which folder it was made, and with that the name of whoever made it
                PlayerSettings.SetAdditionalCompilerArguments(NamedBuildTarget.Standalone, compiler.Append($"-pathmap:\"{Directory.GetCurrentDirectory()}\"=.").ToArray());
                Whole.Check("Assets");
                UiSetup.Build();
                Shots.EveryPoint();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { WorldBuilder.ScenePath }, locationPathName = path, target = target, targetGroup = BuildTargetGroup.Standalone,
                    options = develop ? BuildOptions.Development : BuildOptions.None,
                });
                var s = new StringBuilder();
                s.AppendLine($"{report.summary.result}: {path}, {report.summary.totalSize / 1048576} MB, {report.summary.totalErrors} errors, {report.summary.totalTime.TotalSeconds:F0} s");
                if (report.summary.result == BuildResult.Succeeded) Tidy(target, path);
                foreach (var m in report.steps.SelectMany(x => x.messages).Where(x => x.type == LogType.Error || x.type == LogType.Exception).Take(20)) s.AppendLine("  " + m.content);
                return s.ToString();
            }
            finally
            {
                PlayerSettings.productName = product; PlayerSettings.companyName = company; PlayerSettings.bundleVersion = version;
                PlayerSettings.runInBackground = background; PlayerSettings.macRetinaSupport = retina; PlayerSettings.enableFrameTimingStats = timing;
                PlayerSettings.defaultIsNativeResolution = native; PlayerSettings.fullScreenMode = mode; PlayerSettings.forceSingleInstance = single;
                PlayerSettings.SetAdditionalCompilerArguments(NamedBuildTarget.Standalone, compiler);
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, id);
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, icons, IconKind.Any);
                AssetDatabase.SaveAssets();
                if (EditorUserBuildSettings.activeBuildTarget != home) EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(home), home); // the project stays on the computer's own kind of app
            }
        }
    }
}
