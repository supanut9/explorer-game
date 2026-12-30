using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    public sealed class SourceTests
    {
        readonly Dictionary<string, string> files = new Dictionary<string, string>();
        readonly List<string> skipped = new List<string>();

        [OneTimeSetUp]
        public void ReadRuntime()
        {
            files.Clear();
            skipped.Clear();
            ReadFolder("Assets/Game/Stillwind");
            Assert.IsNotEmpty(files, "Check the Stillwind runtime source directory.");
        }

        void ReadFolder(string folder)
        {
            if (File.Exists(Path.Combine(folder, "Unfinished.asmdef")))
            {
                skipped.Add(folder);
                return;
            }
            foreach (string path in Directory.GetFiles(folder, "*.cs"))
            {
                string code = File.ReadAllText(path);
                // Keep quoted strings intact when removing comments.
                files[path] = Regex.Replace(code, @"""(?:\\.|[^""\\])*""|//[^\r\n]*|/\*[\s\S]*?\*/",
                    m => m.Value[0] == '/' ? " " : m.Value);
            }
            foreach (string child in Directory.GetDirectories(folder)) ReadFolder(child);
        }

        [SetUp]
        public void ReportSkippedFolders()
        {
            if (skipped.Count > 0) TestContext.WriteLine("Skipped Unfinished.asmdef folders: " + string.Join(", ", skipped));
        }

        [Test]
        public void ThePoolBelowTheFallFillsAsItIsDrawn()
        {
            string course = files.Single(f => Path.GetFileName(f.Key) == "RiverCourse.cs").Value;
            string shader = File.ReadAllText("Assets/Art/Shaders/Water/SwRiver.shader");
            string Sum(string source, string start)
            {
                Match m = Regex.Match(source, start + @"\s*([^;]+);");
                Assert.IsTrue(m.Success, $"Cannot find {start}.");
                string sum = Regex.Replace(m.Groups[1].Value, @"\s+", "");
                return Regex.Replace(sum, @"(\d+)(?:\.0+)?f?\b", "$1");
            }
            string above = Sum(course, @"bool\s+AboveFall\(float s\)\s*=>");
            string basin = Sum(course, @"float\s+Basin\(float s\)\s*=>").Replace("AboveFall(s)", above);
            string drawn = Sum(shader, @"float\s+basin\s*=").Replace("_SwFallPool.w", "LipS").Replace("_SwFallFoot", "FootS")
                .Replace("_SwRiver.w", "FallAge").Replace("smoothstep", "Smooth");
            Assert.That(drawn, Is.EqualTo(basin), "The pool in SwRiver and the water under the explorer disagree.");
        }

        [Test]
        public void DiscoveryAwardsMatchJournalPages()
        {
            var pages = new SortedSet<string>(Journal.All.Select(p => p.Id));
            var awards = new SortedSet<string>();
            var mentions = new Dictionary<string, HashSet<string>>();
            bool forwardsPage = files.Values.Any(s => Regex.IsMatch(s, @"\bDiscover\s*\(\s*Page\s*\)"));
            bool forwardsNotice = files.Any(f => Path.GetFileName(f.Key) == "Animal.cs" &&
                Regex.IsMatch(f.Value, @"\bDiscover\s*\(\s*id\s*\)"));
            foreach (var file in files)
            {
                if (Path.GetFileName(file.Key) == "Journal.cs") continue;
                // A matching sound, model or place alone does not award a discovery.
                foreach (Match literal in Regex.Matches(file.Value, @"""(\w+)"""))
                {
                    string id = literal.Groups[1].Value;
                    if (!pages.Contains(id)) continue;
                    if (!mentions.TryGetValue(id, out var paths)) mentions[id] = paths = new HashSet<string>();
                    paths.Add(Path.GetFileName(file.Key));
                }
                // Notice forwards its id to Discover. LandmarkSite passes its derived Page.
                foreach (Match m in Regex.Matches(file.Value, @"\b(Discover|Notice|Page)\s*(?:\(|=>)\s*""([^""]*)""\s*(?=[,);])"))
                {
                    if (m.Groups[1].Value == "Page" && !forwardsPage) continue;
                    if (m.Groups[1].Value == "Notice" && !forwardsNotice) continue;
                    awards.Add(m.Groups[2].Value);
                }
                // Hold in the sky watcher passes its id on once the sight has lasted long enough.
                if (Path.GetFileName(file.Key) == "SkyWatcher.cs" && Regex.IsMatch(file.Value, @"\bDiscover\s*\(\s*id\s*\)"))
                    foreach (Match m in Regex.Matches(file.Value, @"\bHold\s*\(\s*ref\s+\w+\s*,\s*[\d.]+f?\s*,\s*""([^""]+)"""))
                        awards.Add(m.Groups[1].Value);
                if (Path.GetFileName(file.Key) == "PlaceWatcher.cs" && Regex.IsMatch(file.Value, @"Discover\s*\(\s*s\.id\s*\)"))
                    foreach (Match m in Regex.Matches(file.Value, @"\(\s*""([^""]+)""\s*,\s*""[^""]+""\s*,\s*[\d.]"))
                        awards.Add(m.Groups[1].Value);
                // Include ids selected by a conditional or a local id table passed to Discover.
                foreach (Match call in Regex.Matches(file.Value, @"\bDiscover\s*\(([^;]+?)\)\s*;"))
                {
                    string argument = call.Groups[1].Value.Trim();
                    foreach (Match m in Regex.Matches(argument, @"""([^""]+)""")) awards.Add(m.Groups[1].Value);
                    var variable = Regex.Match(argument, @"^(\w+)(?:\[.+\])?$");
                    if (!variable.Success) continue;
                    string assignment = @"\b" + variable.Groups[1].Value + @"\s*=\s*([^;]+);";
                    foreach (Match value in Regex.Matches(file.Value, assignment))
                    foreach (Match id in Regex.Matches(value.Groups[1].Value, @"""([\w_]+)"""))
                        awards.Add(id.Groups[1].Value);
                }
            }
            var missing = pages.Except(awards).ToArray();
            var unknown = awards.Except(pages).ToArray();
            if (missing.Length + unknown.Length > 0)
                Assert.Fail("Add discovery awards for: " + string.Join(", ", missing.Select(id =>
                    mentions.TryGetValue(id, out var paths) ? id + " (mentioned in " + string.Join(", ", paths) + ")" : id)) +
                    "\nAdd pages or correct unknown award ids: " + string.Join(", ", unknown) +
                    "\nSkipped unfinished folders: " + string.Join(", ", skipped));
        }

        [Test]
        public void SoundLiteralsResolveInBank()
        {
            Assert.IsNotNull(Bank.Asset, "Build the Stillwind Bank with Assets/Audio.");
            var missing = new SortedSet<string>();
            foreach (string code in files.Values)
            foreach (Match m in Regex.Matches(code, @"\bSfx\s*\.\s*(?:Play2D|Play|Loop)\s*\(\s*""([^""]*)""\s*(?=[,)])"))
            {
                string name = m.Groups[1].Value;
                if (Bank.Clips(name).Length == 0) missing.Add(name);
            }
            Assert.IsEmpty(missing, "Generate these sound files or numbered variants and rebuild Bank: " + string.Join(", ", missing));
        }

        [Test]
        public void RequiredModelsAreInBank()
        {
            Assert.IsNotNull(Bank.Asset, "Build the Stillwind Bank before checking model names.");
            var names = new SortedSet<string>(ModelTests.Contracts().Keys);
            var dressing = Dressing.Read();
            foreach (var p in dressing.props.Concat(dressing.plants))
                if (p != null && !string.IsNullOrEmpty(p.n)) names.Add(p.n);
            foreach (string code in files.Values)
            foreach (Match m in Regex.Matches(code, @"\bBank\s*\.\s*(?:Spawn|Model)\s*\(\s*""([^""]+)""\s*(?=[,)])"))
                names.Add(m.Groups[1].Value);
            names.ExceptWith(Bank.Asset.models.Where(m => m != null).Select(m => m.name));
            Assert.That(names, Is.Empty, "Generate these models and build the Bank again, they are missing on the island: " + string.Join(", ", names));
        }

        [Test]
        public void ChildLookupsAreCoveredByModelContracts()
        {
            var table = ModelTests.Contracts();
            var errors = new List<string>();
            foreach (var file in files)
            foreach (Match call in Regex.Matches(file.Value, @"\bBank\s*\.\s*Child\s*\(\s*([^,;]+),\s*""([^""]+)""\s*\)"))
            {
                string root = call.Groups[1].Value.Trim();
                string child = call.Groups[2].Value;
                string owner = Path.GetFileNameWithoutExtension(file.Key);
                string model = root.Split('.')[0];
                // Asked for politely: when the part is missing, the code brings its own.
                if (owner == "GiantTree" && child == "heart_crown" || owner == "Portrait" && child == "canvas") continue;
                if (owner == "Sluice") model = root.StartsWith("mill") ? "watermill" : root == "dam" ? "sluice" : "capstan";
                else if (owner == "HumanRigParts") model = "explorer_f";
                else if (owner == "SpeechBubble" || owner == "PromptTag") model = "villager_fisher";
                else if (owner == "Villager" && model == "house") model = "house_a";
                else
                {
                    var binding = Regex.Match(file.Value, @"\b" + Regex.Escape(model) + @"\s*=\s*Bank\.(?:Spawn|Model)\s*\(\s*""([^""]+)""");
                    if (binding.Success) model = binding.Groups[1].Value;
                    else if (model == "transform") model = owner.ToLowerInvariant();
                }
                if (!table.TryGetValue(model, out var names) || !names.Contains(child))
                    errors.Add($"{file.Key}: map {root} to its model and add '{child}' to ModelTests.Contracts (inferred '{model}').");
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        /// <summary>The robots have the interface drawn into a picture that is wiped first. Once that had been saved: on the screen every finished game wiped away the island and showed
        /// words on black, and no run without a window could see it. The tests draw the world smaller; saved, that would make it blurred.</summary>
        [Test]
        public void TheToolsHaveLeftNothingInTheSettings()
        {
            string panel = File.ReadAllText("Assets/UI/Resources/Stillwind/Panel.asset");
            StringAssert.Contains("m_ClearColor: 0", panel);
            StringAssert.Contains("m_TargetTexture: {fileID: 0}", panel);
            var loaded = Resources.Load<PanelSettings>("Stillwind/Panel");
            Assert.IsFalse(loaded.clearColor, "The interface would wipe away the island: call Shots.UiOff.");
            Assert.IsTrue(loaded.targetTexture == null, "The interface is still drawn into a picture: call Shots.UiOff.");
            string[] pipes = Directory.GetFiles("Assets/Settings/Stillwind", "*_Pipeline.asset");
            Assert.AreEqual(3, pipes.Length);
            foreach (string file in pipes) StringAssert.IsMatch(@"m_RenderScale: 1\s", File.ReadAllText(file), file);
        }
    }
}
