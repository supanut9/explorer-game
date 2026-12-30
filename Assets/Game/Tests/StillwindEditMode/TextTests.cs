using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What a player reads: short enough for its place, and clean.</summary>
    public sealed class TextTests
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // What is said, from where one has to look, where it is, and the way that is named.
        static readonly object[] s_Directions =
        {
            new object[] { "On the hill west of the village.", "plaza", "windmill", "west" }, new object[] { "In the meadow north of the village.", "plaza", "stones", "north" },
            new object[] { "At the lake in the north-east.", "plaza", "sluice", "north-east" }, new object[] { "On the coast in the east.", "plaza", "lighthouse", "east" },
            new object[] { "On top of the mountain in the north.", "plaza", "summit", "north" }, new object[] { "Follow the road west from the Singing Stones.", "stones", "forest_gate", "west" },
            new object[] { "Pink trees on the hills in the north-west.", "stones", "cherry", "north-west" }, new object[] { "High golden cliffs in the north-east.", "stones", "viewpoint", "north-east" },
            new object[] { "south-west of the pier. Take a boat.", "arrival", "islet", "south-west" }, new object[] { "South-west of the pier there is a very small island.", "arrival", "islet", "south-west" },
            new object[] { "The golden cliffs are north of here.", "lighthouse", "viewpoint", "north" }, new object[] { "There's a tiny island south-west of here.", "arrival", "islet", "south-west" },
            new object[] { "The windmill is west of here, on the hill.", "plaza", "windmill", "west" },
            new object[] { "North-west of the well in the village.", "well", "House 4", "north-west" }, new object[] { "North-west of the well a house has stood empty for years.", "well", "House 4", "north-west" }
        };

        /// <summary>The empty house was said to stand west of the well, where another house is nearer. Whoever changes a sentence or moves a place has to look at both.</summary>
        [TestCaseSource(nameof(s_Directions))]
        public void TheWayThatIsNamedIsTheWayToGo(string words, string from, string to, string way)
        {
            string[] ways = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
            Assert.IsTrue(Directory.GetFiles("Assets/Game/Stillwind", "*.cs", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(words)), $"Nobody says '{words}' any more. Change this list, too.");
            Vector3 way_ = Spot(to) - Spot(from);
            float yaw = Mathf.Atan2(way_.x, way_.z) * Mathf.Rad2Deg, said = 45f * Array.IndexOf(ways, way);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, said)), Is.LessThan(22.5f), $"From {from} to {to} it is {Mathf.Repeat(yaw, 360f):0} degrees, and the sentence says {way}.");
        }

        static Vector3 Spot(string place)
        {
            foreach (var p in UnityEditor.AssetDatabase.LoadAssetAtPath<IslandData>("Assets/Art/World/Baked/Island.asset").places) if (p.name == place) return new Vector3(p.x, 0f, p.z);
            foreach (var p in Dressing.Read().props)
                if (p.id != null && (p.id.EndsWith("/" + place, StringComparison.Ordinal) || p.id == place || place == "well" && p.n == "well")) return new Vector3(p.x, 0f, p.z);
            throw new ArgumentException($"There is no {place} on the island.");
        }

        /// <summary>Pip sat in their own chair and said "Watch how fast I leave", and Juno told of a song with holes when the whole band was playing.</summary>
        [Test]
        public void WhatIsSaidFitsTheHour()
        {
            foreach (string of in new[] { "how fast I leave", "late for running", "You can chase me", "Talking makes my legs itch" })
                Assert.That(VillagerBook.For(Neighbour.Pip).Lines.Any(l => l.Text.Contains(of)), $"Pip no longer says \"{of}\". Give this test the new words, or it finds nothing any more.");
            foreach (Neighbour who in Enum.GetValues(typeof(Neighbour)))
                for (int turn = 1; turn < 7; turn++)
                    foreach (Fact now in new[] { Fact.AtHome | Fact.Night, Fact.AllSix | Fact.Whale | Fact.AtHome, Fact.None, Fact.Storm | Fact.Rain, Fact.AllSix })
                    {
                        VillagerBook book = VillagerBook.For(who);
                        var said = new Said { Turn = turn };
                        var heard = new List<string>();
                        LineKind last = LineKind.News;
                        for (int i; (i = book.Next(now, Fact.None, _ => false, said)) >= 0; said.Add(i)) { heard.Add(book.Lines[i].Text); last = book.Lines[i].Kind; }
                        Assert.That(last, Is.EqualTo(LineKind.Goodbye), $"{who} does not say goodbye ({now}).");
                        Assert.That(heard, Is.Unique, $"{who} says something twice in one visit ({now}).");
                        if ((now & Fact.AtHome) != 0) Assert.That(heard, Has.None.Matches<string>(t => Regex.IsMatch(t, "how fast I leave|late for running|You can chase me")), $"{who} leaves without getting up.");
                        else Assert.That(heard, Has.None.Contains("Talking makes my legs itch"), $"{who} is on their feet and says their legs itch.");
                        if ((now & Fact.AllSix) == Fact.AllSix) Assert.That(heard, Has.None.Contains("a song with holes in it. I play"), "There are no holes left in Juno's song.");
                    }
        }

        /// <summary>"Not when all six are awake" was read as "not when any of them is", and nobody would have heard this story again.</summary>
        [Test]
        public void JunosSongHasHolesUntilAllSixAreAwake([NUnit.Framework.Range(0, 6)] int awake)
        {
            Fact now = Fact.None;
            for (int i = 0; i < awake; i++) now |= (Fact)(1 << i);
            VillagerBook juno = VillagerBook.For(Neighbour.Juno);
            var said = new Said();
            bool told = false;
            for (int visit = 0; visit < 12; visit++) // a visit is seven lines at most, and news come first
            {
                said.Visit = said.Today = 0;
                said.Turn++;
                for (int i; (i = juno.Next(now, Fact.None, _ => false, said)) >= 0; said.Add(i)) told |= juno.Lines[i].Text.Contains("a song with holes in it. I play");
            }
            Assert.That(told, Is.EqualTo(awake < 6), $"With {awake} places awake Juno {(told ? "still tells" : "never tells")} of the song with holes.");
        }

        /// <summary>Every text in the fixed tables of a class, however deep they are nested.</summary>
        internal static List<(string where, string text)> Said(string type)
        {
            Type t = typeof(Progress).Assembly.GetType("Stillwind." + type);
            Assert.IsNotNull(t, $"The game has no class called {type} any more. Give the test the new name.");
            var said = new List<(string, string)>();
            foreach (FieldInfo f in t.GetFields(Any).Where(f => f.IsStatic)) Dig(f.GetValue(null), type + "." + f.Name, said, 0);
            return said;
        }

        static void Dig(object o, string where, List<(string, string)> said, int deep)
        {
            if (o == null || deep > 7) return;
            if (o is string s) { said.Add((where, s)); return; }
            if (o is IDictionary d) { foreach (DictionaryEntry e in d) Dig(e.Value, $"{where}[{e.Key}]", said, deep + 1); return; }
            if (o is IEnumerable list) { int i = 0; foreach (object e in list) Dig(e, $"{where}[{i++}]", said, deep + 1); return; }
            if (o.GetType().IsPrimitive || o.GetType().IsEnum || o.GetType().Assembly != typeof(Progress).Assembly) return;
            foreach (FieldInfo f in o.GetType().GetFields(Any).Where(f => !f.IsStatic)) Dig(f.GetValue(o), $"{where}.{f.Name}", said, deep + 1);
        }

        [Test]
        public void LinesOfTheStoryFitTheirBubble()
        {
            var villagers = Said("VillagerBook");
            Assert.That(villagers.Count(l => l.text.Contains(' ')), Is.GreaterThan(80), "Hardly any lines were found in VillagerBook: has it been built another way? Teach this test to read it.");
            var film = Said("Journey").Where(l => l.where.Contains("s_Lines")).ToList();
            Assert.That(film, Is.Not.Empty, "The lines of the arrival film were not found in Journey.s_Lines.");
            var bad = villagers.Concat(film).Where(l => l.text.Length > 84).Select(l => $"{l.where}: {l.text.Length} characters, \"{l.text}\"").ToArray();
            Assert.That(bad, Is.Empty, "Shorten to 84 characters, or the bubble needs a fourth line:\n" + string.Join("\n", bad));
        }

        [Test]
        public void JournalTitlesAndHintsFitTheirLines()
        {
            foreach (Discovery d in Journal.All)
            {
                Assert.That(d.Title.Length, Is.LessThanOrEqualTo(24), $"The title of '{d.Id}' does not fit on its line: \"{d.Title}\".");
                Assert.That(d.Hint.Length, Is.LessThanOrEqualTo(72), $"Shorten the hint of '{d.Id}': \"{d.Hint}\".");
                Assert.That(".!?", Does.Contain(d.Hint[^1].ToString()).And.Contain(d.Note[^1].ToString()), $"The hint and the note of '{d.Id}' have to end like sentences.");
            }
        }

        /// <summary>What somebody left in a text by accident, or null.</summary>
        static string Slip(string text)
        {
            Match twice = Regex.Match(text, @"\b([A-Za-z]+) +\1\b(?!-)", RegexOptions.IgnoreCase);
            return twice.Success ? $"the word \"{twice.Groups[1].Value}\" twice"
                : text.IndexOf('\u2014') >= 0 || text.IndexOf('\u2013') >= 0 ? "a long dash"
                : text.Contains("!!") ? "a row of exclamation marks"
                : text.Contains(" ,") || Regex.IsMatch(text, @"[a-z] \.(\s|$)") ? "a space before a comma or full stop"
                : null;
        }

        [Test]
        public void EveryLetterAPlayerReadsIsInTheFonts()
        {
            FieldInfo all = typeof(Progress).Assembly.GetType("Stillwind.UiLetters")?.GetField("All", Any);
            Assert.IsNotNull(all, "UiLetters.All, the letters that the fonts are asked for, has got another name. Give it to this test.");
            var known = new HashSet<char>((string)all.GetValue(null)) { '\n', '\r', '\t' };
            var bad = new List<string>();
            foreach (var (where, text) in Said("VillagerBook").Concat(Said("Journey")).Concat(Journal.All.SelectMany(d => new[] { ("journal " + d.Id, d.Title), ("journal " + d.Id, d.Hint), ("journal " + d.Id, d.Note) })))
            {
                string strange = new string(text.Where(c => !known.Contains(c)).Distinct().ToArray());
                if (strange.Length > 0) bad.Add($"{where} needs {string.Join(" ", strange.Select(c => $"'{c}' (U+{(int)c:X4})"))}: \"{text}\"");
            }
            Assert.That(bad, Is.Empty, "These letters would appear late or as an empty box. Add them to UiLetters.All, or write the text without them:\n" + string.Join("\n", bad));
        }

        [Test]
        public void NothingAPlayerReadsHasADoubledWordOrALongDash()
        {
            var bad = new List<string>();
            foreach (var (where, text) in Said("VillagerBook").Concat(Journal.All.SelectMany(d => new[] { ("journal " + d.Id, d.Title), ("journal " + d.Id, d.Hint), ("journal " + d.Id, d.Note) })))
                if (Slip(text) is string slip) bad.Add($"{where} has {slip}: \"{text}\"");
            // prompts, hints and menus are written where they are used
            int read = 0;
            foreach (string path in Directory.GetFiles("Assets/Game/Stillwind", "*.cs", SearchOption.AllDirectories).Where(p => !p.Replace('\\', '/').Contains("/Dev/")))
            {
                string code = Regex.Replace(File.ReadAllText(path), @"""(?:\\.|[^""\\])*""|//[^\r\n]*|/\*[\s\S]*?\*/", m => m.Value[0] == '/' ? " " : m.Value);
                foreach (string line in code.Split('\n'))
                {
                    if (Regex.IsMatch(line, @"Debug\.|\bthrow\b|Tooltip\(")) continue;
                    foreach (Match m in Regex.Matches(line, @"""((?:\\.|[^""\\])*)"""))
                    {
                        string text = m.Groups[1].Value;
                        if (!Regex.IsMatch(text, @"[A-Za-z]{2,} [A-Za-z]")) continue;
                        read++;
                        if (Slip(text) is string slip) bad.Add($"{path} has {slip}: \"{text}\"");
                    }
                }
            }
            Assert.That(read, Is.GreaterThan(300), "Hardly any texts were found in the sources. Is the folder still Assets/Game/Stillwind?");
            Assert.That(bad, Is.Empty, "Repair these texts:\n" + string.Join("\n", bad.Distinct()));
        }

        /// <summary>How tall the letters are where the sheet says so. Keep the whole selector: the same words are smaller on the camera's dials.</summary>
        static Dictionary<string, float> Sizes()
        {
            string sheet = File.ReadAllText("Assets/UI/Resources/Stillwind/Stillwind.uss");
            sheet = Regex.Replace(sheet, @"/\*[\s\S]*?\*/", "");
            var sizes = new Dictionary<string, float>();
            foreach (Match rule in Regex.Matches(sheet, @"([^{}]+)\{([^{}]*)\}"))
            {
                Match size = Regex.Match(rule.Groups[2].Value, @"(?:^|;)\s*font-size\s*:\s*(\d+(?:\.\d+)?)px\b");
                if (!size.Success) continue;
                float pixels = float.Parse(size.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                foreach (string name in rule.Groups[1].Value.Split(','))
                    sizes[Regex.Replace(name.Trim(), @"\s+", " ")] = pixels;
            }
            Assert.That(sizes.Count, Is.GreaterThan(50), "Hardly any sizes of letters were found. Has the way the sheet gives them changed?");
            return sizes;
        }

        /// <summary>Some of the smallest words stayed as small as ever when somebody ticked "Bigger text".</summary>
        [Test]
        public void BiggerTextMakesTheSmallWordsBigger()
        {
            var sizes = Sizes();
            // .unity-label is the common starting size. Each piece of writing has its own rule below it.
            // On the fixed pages of the book the count goes under the heading, a remark beside it, N above the compass and "new!" on the corner of a print.
            // On a photograph the note has only the strip between the title and the place.
            string[] fixedSize = { ".unity-label", ".page-under", ".page-remark", ".map-north", ".entry-new", ".print-note" };
            var bad = new List<string>();
            foreach (var (name, size) in sizes)
            {
                if (size > 26f || !name.StartsWith(".") || name.StartsWith(".large ") || name.StartsWith(".thai ") || name.StartsWith(".large.thai ") || fixedSize.Contains(name)) continue;
                if (!sizes.TryGetValue(".large " + name, out float bigger) || bigger <= size) bad.Add($"{name} ({size}px)");
            }
            Assert.That(bad, Is.Empty, "These words do not grow with Bigger text:\n" + string.Join("\n", bad));
        }

        /// <summary>The Thai size came last and made some of the words small again.</summary>
        [Test]
        public void BiggerTextKeepsTheWordsBigInThaiToo()
        {
            var sizes = Sizes();
            var both = sizes.Keys.Where(k => k.StartsWith(".thai ")).Select(k => k.Substring(".thai ".Length)).Where(k => sizes.ContainsKey(".large " + k)).ToArray();
            Assert.That(both, Is.Not.Empty, "No words with a size of their own in Thai and in Bigger text were found.");
            var bad = both.Where(k => !sizes.ContainsKey(".large.thai " + k)).ToArray();
            Assert.That(bad, Is.Empty, "The Thai size wins over Bigger text for these words:\n" + string.Join("\n", bad));
        }
    }
}
