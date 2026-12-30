using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Things are found by their names here, so a wrong letter is silent. These tests make it loud.</summary>
    public sealed class NameTests
    {
        readonly Dictionary<string, string> code = new Dictionary<string, string>();

        [OneTimeSetUp]
        public void Read()
        {
            code.Clear();
            foreach (string path in Directory.GetFiles("Assets/Game/Stillwind", "*.cs", SearchOption.AllDirectories))
                code[path] = Regex.Replace(File.ReadAllText(path), @"""(?:\\.|[^""\\])*""|//[^\r\n]*|/\*[\s\S]*?\*/", m => m.Value[0] == '/' ? " " : m.Value);
            Assert.That(code.Count, Is.GreaterThan(100), "The sources of the game are not in Assets/Game/Stillwind any more.");
        }

        [SetUp] public void HasBank() => Assert.IsNotNull(Bank.Asset, "Build the Stillwind Bank first.");

        /// <summary>The arguments of a call, from just behind its opening bracket.</summary>
        static List<string> Arguments(string s, int at)
        {
            var all = new List<string>();
            int deep = 0, from = at;
            bool quoted = false;
            for (int i = at; i < s.Length; i++)
            {
                char c = s[i];
                if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; }
                else if (c == '"') quoted = true;
                else if (c == '(' || c == '[' || c == '{') deep++;
                else if (c == ')' || c == ']' || c == '}')
                {
                    if (deep-- > 0) continue;
                    all.Add(s.Substring(from, i - from));
                    break;
                }
                else if (c == ',' && deep == 0) { all.Add(s.Substring(from, i - from)); from = i + 1; }
            }
            return all;
        }

        /// <summary>The names an expression can come to, also both sides of a question. What a name is compared with does not count, and
        /// of a name that is put together only the beginning is known.</summary>
        static IEnumerable<(string name, bool whole)> Names(string expression)
        {
            string s = Regex.Replace(expression, @"(==|!=|\bis\b)\s*""[^""]*""", " ");
            foreach (Match m in Regex.Matches(s, @"(\$?)""((?:\\.|[^""\\])*)""(\s*\+)?"))
            {
                bool built = m.Groups[1].Length > 0 && m.Groups[2].Value.Contains("{") || m.Groups[3].Success;
                yield return (built ? m.Groups[2].Value.Split('{')[0] : m.Groups[2].Value, !built);
            }
        }

        /// <summary>Both answers of a question, without the question.</summary>
        static string Answers(string expression) => Regex.Replace(expression, @"[^?:{},]*\?(?![?.\[])", " ");

        /// <summary>What the variables, tables and properties of an expression are set to in the same file.</summary>
        static string Told(string expression, string file)
        {
            var told = new System.Text.StringBuilder();
            foreach (string word in Regex.Matches(Regex.Replace(Answers(expression), @"""[^""]*""|\[[^\]]*\]", " "), @"(?<![\w.])[A-Za-z_]\w*(?!\s*[.(\w])").Cast<Match>().Select(m => m.Value).Distinct())
            foreach (Match m in Regex.Matches(file, $@"(?<![\w.]){word}\s*(?:=>|=(?!=)|\?\?=)\s*([^;]*);"))
                if (!m.Value.Contains("ThingShapes.Sound(")) told.Append(' ').Append(Answers(m.Groups[1].Value));
            return told.ToString();
        }

        [Test]
        public void EverySoundTheCodeAsksForExists()
        {
            string[] clips = Bank.Asset.clips.Where(c => c != null).Select(c => c.name).ToArray();
            bool There((string name, bool whole) n) => n.whole ? Bank.Clips(n.name).Length > 0 : clips.Any(c => c.StartsWith(n.name));
            var missing = new SortedSet<string>();
            int asked = 0;
            foreach (var file in code)
            {
                foreach (Match call in Regex.Matches(file.Value, @"\bSfx\s*\.\s*(?:Play2D|Play|Loop)\s*\("))
                {
                    string name = Arguments(file.Value, call.Index + call.Length).FirstOrDefault() ?? "";
                    if (name.Contains("Sound(")) continue; // a list to choose from, see below
                    foreach (var n in Names(name + Told(name, file.Value))) { asked++; if (!There(n)) missing.Add($"\"{n.name}\" in {file.Key}"); }
                }
                // the first one of these that exists is taken
                foreach (Match call in Regex.Matches(file.Value, @"\bThingShapes\s*\.\s*Sound\s*\("))
                {
                    var names = Arguments(file.Value, call.Index + call.Length).SelectMany(Names).ToArray();
                    asked++;
                    if (names.Length > 0 && !names.Any(There)) missing.Add($"none of \"{string.Join("\", \"", names.Select(n => n.name))}\" in {file.Key}");
                }
            }
            Assert.That(asked, Is.GreaterThan(120), "Hardly any calls of Sfx were found. Has it got another name?");
            Assert.That(missing, Is.Empty, "These sounds stay silent. Correct the name, or make the file in Assets/Audio and build the Bank:\n" + string.Join("\n", missing));
        }

        [Test]
        public void EveryMaterialPictureAndShaderTheCodeAsksForExists()
        {
            // Shader.Find knows every shader in the Editor. A build has only those that the Bank lists or that are in a Resources folder.
            var packed = new HashSet<string>(Directory.GetFiles("Assets", "*.shader", SearchOption.AllDirectories).Where(p => p.Replace('\\', '/').Contains("/Resources/"))
                .Select(p => Regex.Match(File.ReadAllText(p), @"^\s*Shader\s+""([^""]+)""", RegexOptions.Multiline).Groups[1].Value));
            var ways = new (string call, Func<string, bool> there)[]
            {
                (@"\bBank\s*\.\s*Material\s*\(", n => Bank.Material(n) != null), (@"\bBank\s*\.\s*Texture\s*\(", n => Bank.Texture(n) != null),
                (@"\bBank\s*\.\s*Compute\s*\(", n => Bank.Compute(n) != null), (@"\bBank\s*\.\s*Shader\s*\(", n => packed.Contains(n) || Bank.Asset.shaders.Any(s => s != null && s.name == n))
            };
            var missing = new SortedSet<string>();
            int asked = 0;
            foreach (var file in code)
            foreach (var way in ways)
            foreach (Match call in Regex.Matches(file.Value, way.call))
            foreach (var n in Names(Arguments(file.Value, call.Index + call.Length).FirstOrDefault() ?? ""))
            {
                if (!n.whole) continue;
                asked++;
                if (!way.there(n.name)) missing.Add($"\"{n.name}\" in {file.Key}");
            }
            Assert.That(asked, Is.GreaterThan(8), "Hardly any calls of the Bank were found. Has it got another name?");
            Assert.That(missing, Is.Empty, "The Bank has no such material, texture or shader:\n" + string.Join("\n", missing));
        }

        [Test]
        public void EveryPlaceTheCodeAsksForIsOnTheIsland()
        {
            var places = new HashSet<string>(Bank.Asset.island.places.Select(p => p.name));
            var rooms = new HashSet<string>(Home.s_AllIds.SelectMany(HomeSpots.Of).Select(s => s.Name)); // points inside the houses have a list of their own
            Assert.That(rooms, Is.Not.Empty, "The list of points inside the houses is gone.");
            var missing = new SortedSet<string>();
            int asked = 0;
            foreach (var file in code)
            {
                // whoever asks first whether it is there has an answer for both cases
                var careful = new HashSet<string>(Regex.Matches(file.Value, @"\bHasPlace\s*\(\s*""(\w+)""").Cast<Match>().Select(m => m.Groups[1].Value));
                foreach (Match m in Regex.Matches(file.Value, @"(?:\bIsland\s*\.\s*(?:Place|FlatDistance)|\bnew\s+Knot|(?<!new\s)\bSpot|\bNear)\s*\(\s*""([a-z_]+)"""))
                {
                    asked++;
                    string name = m.Groups[1].Value;
                    if (places.Contains(name) || careful.Contains(name) || m.Value.StartsWith("Spot") && rooms.Contains(name)) continue;
                    missing.Add($"\"{name}\" in {file.Key}");
                }
                // lists that are gone through with HasPlace: a place it does not know is passed over, and nobody hears of it
                foreach (Match list in Regex.Matches(file.Value, @"\{([^{}]*)\}\s*\)\s*if\s*\(\s*!?\s*Island\s*\.\s*HasPlace\s*\(\s*\w+\s*\)"))
                foreach (Match m in Regex.Matches(list.Groups[1].Value, @"""(\w+)"""))
                {
                    asked++;
                    if (!places.Contains(m.Groups[1].Value)) missing.Add($"\"{m.Groups[1].Value}\" in {file.Key}");
                }
            }
            Assert.That(asked, Is.GreaterThan(60), "Hardly any named places were found in the code. Has Island.Place got another name?");
            Assert.That(missing, Is.Empty, "The island has no such place, and Island.Place answers with the middle of the map:\n" + string.Join("\n", missing));
        }

        [Test]
        public void EveryPlaceWithAPageInTheJournalCanBeVisited()
        {
            var spots = typeof(PlaceWatcher).GetField("s_Spots", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as (string id, string place, float near, float high)[];
            Assert.That(spots, Is.Not.Null.And.Not.Empty, "PlaceWatcher keeps its places in another way now. Teach this test the new one.");
            foreach (var s in spots)
            {
                Assert.IsTrue(Bank.Asset.island.places.Any(p => p.name == s.place), $"PlaceWatcher waits at '{s.place}', which is not on the island: nobody can ever find the page '{s.id}'.");
                Assert.IsTrue(Journal.TryGet(s.id, out _), $"PlaceWatcher awards '{s.id}', and the journal has no such page.");
                Assert.That(s.near, Is.GreaterThan(5f), $"One has to stand within {s.near} m of '{s.place}' to find it.");
            }
        }

        [Test]
        public void EveryModelOfTheDressingIsInTheBank()
        {
            var bank = new HashSet<string>(Bank.Asset.models.Where(m => m != null).Select(m => m.name));
            var files = new HashSet<string>(Directory.GetFiles("Assets/Art/Models", "*.fbx", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension));
            Dressing d = Dressing.Read();
            string[] missing = d.props.Concat(d.plants).Where(p => !string.IsNullOrEmpty(p.n)).Select(p => p.n).Distinct().Where(n => !bank.Contains(n))
                .Select(n => $"{n} ({(files.Contains(n) ? "the file is there: build the Bank again" : "no such file in Assets/Art/Models")})").ToArray();
            Assert.That(missing, Is.Empty, "dressing.json puts models on the island that do not exist:\n" + string.Join("\n", missing));
        }

        [Serializable] sealed class Layout { public IslandData.Place[] places; }

        [Test]
        public void TheBakedIslandHasThePlacesOfTheLayout()
        {
            // three copies of the same numbers: layout.py is written by hand, island.json comes from it, Island.asset comes from that
            var json = JsonUtility.FromJson<Layout>(File.ReadAllText("Assets/Art/World/island.json")).places.ToDictionary(p => p.name);
            var baked = Bank.Asset.island.places.ToDictionary(p => p.name);
            var plan = new Dictionary<string, Vector2>();
            foreach (Match m in Regex.Matches(File.ReadAllText("tools/world/layout.py"), @"""(\w+)"":\s*\((-?[\d.]+),\s*(-?[\d.]+),\s*-?[\d.]+,\s*-?[\d.]+,\s*(?:None|-?[\d.]+)\)"))
                plan[m.Groups[1].Value] = new Vector2(Number(m.Groups[2].Value), Number(m.Groups[3].Value));
            Assert.That(plan.Count, Is.GreaterThan(20), "PLACES was not found in tools/world/layout.py. Has it got another form?");
            foreach (var p in plan)
            {
                Assert.IsTrue(json.TryGetValue(p.Key, out var at), $"'{p.Key}' is in layout.py and not in island.json. Run tools/world/build_island.py.");
                Assert.That(new Vector2(at.x, at.z), Is.EqualTo(p.Value).Using<Vector2>((a, b) => (a - b).magnitude < 0.02f ? 0 : 1), $"'{p.Key}' is at {p.Value} in layout.py and at ({at.x}, {at.z}) in island.json. Run tools/world/build_island.py.");
            }
            foreach (var p in json)
            {
                Assert.IsTrue(baked.TryGetValue(p.Key, out var at), $"'{p.Key}' is in island.json and not in Island.asset. Run IslandImporter.Build.");
                Assert.That(Vector3.Distance(new Vector3(at.x, at.y, at.z), new Vector3(p.Value.x, p.Value.y, p.Value.z)), Is.LessThan(0.02f), $"'{p.Key}' was moved in island.json and not in Island.asset. Run IslandImporter.Build.");
            }
        }

        static float Number(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    }
}
