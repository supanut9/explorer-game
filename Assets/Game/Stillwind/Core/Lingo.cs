using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The game is written in English. This gives the same words in the player's language, at the moment they are shown, so whoever has
    /// something to say never has to think about it. The Thai lives in Resources/Stillwind/Thai.txt, which tools/words/thai.py makes.</summary>
    public static class Lingo
    {
        public const int English = 0, ThaiLanguage = 1;

        /// <summary>Stands between two Thai words, where a line may end: Thai is written without spaces, and the engine knows no Thai words. It cannot be seen.</summary>
        public const char Gap = '\u200B';

        const string Path = "Stillwind/Thai", Arrow = " => ";
        static Dictionary<string, string> s_Lines;
        static readonly List<Pattern> s_Patterns = new List<Pattern>();
        static readonly Dictionary<string, string> s_Said = new Dictionary<string, string>();

        /// <summary>Texts that were shown in English because nobody has written their Thai yet. For tests.</summary>
        public static readonly HashSet<string> Missing = new HashSet<string>();

        public static bool Thai => Settings.Language == ThaiLanguage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Lines = null; s_Patterns.Clear(); s_Said.Clear(); Missing.Clear(); }

        /// <summary>The same in the player's language. A text without a translation stays as it is.</summary>
        public static string Say(string english)
        {
            if (!Thai || string.IsNullOrEmpty(english)) return english;
            if (s_Said.TryGetValue(english, out string said)) return said;
            said = Find(english, 0);
            if (said == null) { if (Wordy(english) && !HasThai(english)) Missing.Add(english); said = english; }
            if (s_Said.Count > 4000) s_Said.Clear(); // numbers make new sentences for ever
            return s_Said[english] = said;
        }

        /// <summary>For what is printed on a key: "Mouse" has a Thai word, "Esc" stays "Esc".</summary>
        public static string Key(string printed) => Thai && Lines.TryGetValue(printed ?? "", out string said) ? said : printed;

        static Dictionary<string, string> Lines { get { if (s_Lines == null) Open(); return s_Lines; } }

        static void Open()
        {
            s_Lines = new Dictionary<string, string>(1600);
            s_Patterns.Clear();
            var file = Resources.Load<TextAsset>(Path);
            if (file == null) { Debug.LogWarning("There is no Thai: Assets/UI/Resources/" + Path + ".txt is missing. Run tools/words/thai.py."); return; }
            foreach (string raw in file.text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                int at = line.Length > 0 && line[0] != '#' ? line.IndexOf(Arrow, StringComparison.Ordinal) : -1;
                if (at <= 0) continue;
                string english = line.Substring(0, at), thai = line.Substring(at + Arrow.Length);
                if (english.IndexOf('{') >= 0) s_Patterns.Add(new Pattern(english, thai)); else s_Lines[english] = thai;
            }
            Resources.UnloadAsset(file);
        }

        static string Find(string s, int deep)
        {
            if (Lines.TryGetValue(s, out string said)) return said;
            if (HasThai(s)) return s;
            if (s.IndexOf('\n') >= 0)
            {
                string[] rows = s.Split('\n');
                for (int i = 0; i < rows.Length; i++) rows[i] = Say(rows[i]);
                return string.Join("\n", rows);
            }
            if (deep < 4) foreach (Pattern p in s_Patterns) if ((said = p.Match(s, deep + 1)) != null) return said;
            // Thai has no full stop, and here and there the code sets one behind a name
            return s.Length > 2 && s[s.Length - 1] == '.' && s[s.Length - 2] != '.' ? Find(s.Substring(0, s.Length - 1), deep) : null;
        }

        /// <summary>A sentence with holes in it: "{0} places left. Next: {1}."</summary>
        sealed class Pattern
        {
            readonly string[] parts; // the words around the holes
            readonly char[] kinds; // '#' a number, '*' anything, '0' a text that can be translated itself, or a number
            readonly int[] holes;
            readonly string thai;

            public Pattern(string english, string thai)
            {
                this.thai = thai;
                var p = new List<string>();
                var k = new List<char>();
                var h = new List<int>();
                int at = 0;
                for (int open; (open = english.IndexOf('{', at)) >= 0;)
                {
                    int close = english.IndexOf('}', open);
                    p.Add(english.Substring(at, open - at));
                    h.Add(english[open + 1] - '0');
                    k.Add(close - open > 2 ? english[open + 2] : '0');
                    at = close + 1;
                }
                p.Add(english.Substring(at));
                parts = p.ToArray();
                kinds = k.ToArray();
                holes = h.ToArray();
            }

            public string Match(string s, int deep)
            {
                if (!s.StartsWith(parts[0], StringComparison.Ordinal) || !s.EndsWith(parts[parts.Length - 1], StringComparison.Ordinal)) return null;
                var found = new string[10];
                if (!Fill(s, parts[0].Length, 0, found, deep)) return null;
                string said = thai;
                foreach (int i in holes) said = said.Replace("{" + i + "}", found[i]);
                return said;
            }

            bool Fill(string s, int at, int hole, string[] found, int deep)
            {
                bool last = hole == kinds.Length - 1;
                string next = parts[hole + 1];
                int end = last ? s.Length - next.Length : s.IndexOf(next, Math.Min(at + 1, s.Length), StringComparison.Ordinal);
                while (end > at)
                {
                    string part = s.Substring(at, end - at);
                    part = Number(part) ? part : kinds[hole] == '*' ? part : kinds[hole] == '#' ? null : Find(part, deep);
                    if (part != null)
                    {
                        found[holes[hole]] = part;
                        if (last || Fill(s, end + next.Length, hole + 1, found, deep)) return true;
                    }
                    if (last) return false;
                    end = s.IndexOf(next, end + 1, StringComparison.Ordinal);
                }
                return false;
            }
        }

        static bool Number(string s)
        {
            bool digit = false;
            foreach (char c in s) { if (c >= '0' && c <= '9') digit = true; else if (c != '.' && c != ',' && c != '-' && c != ':') return false; }
            return digit;
        }

        /// <summary>Two letters side by side: a word, and not only a number or a sign.</summary>
        static bool Wordy(string s)
        {
            for (int i = 1; i < s.Length; i++) if (Latin(s[i]) && Latin(s[i - 1])) return true;
            return false;
        }
        static bool Latin(char c) => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';

        // ---- letters
        public static bool HasThai(string s)
        {
            if (s != null) foreach (char c in s) if (c >= '\u0E01' && c <= '\u0E5B') return true;
            return false;
        }

        /// <summary>A vowel or tone mark above or below a letter. It takes no room of its own.</summary>
        public static bool Mark(char c) => c == '\u0E31' || c >= '\u0E34' && c <= '\u0E3A' || c >= '\u0E47' && c <= '\u0E4E';

        /// <summary>How many characters belong to the letter that begins here: the vowel written before it, the letter, and all that is written on it.</summary>
        public static int Cluster(string s, int at)
        {
            int i = at;
            while (i < s.Length - 1 && s[i] >= '\u0E40' && s[i] <= '\u0E44') i++;
            i++;
            while (i < s.Length && (Mark(s[i]) || s[i] == '\u0E33')) i++;
            return i - at;
        }

        /// <summary>Lines of about equal length, none with more letters than this. They end where somebody who reads aloud would breathe: Thai at the space between
        /// two phrases rather than inside one, English after a comma or a stop. For text that is not wrapped by the engine.</summary>
        public static string Wrap(string s, int longest)
        {
            var b = new StringBuilder(s.Length + 4);
            foreach (string line in s.Split('\n')) { if (b.Length > 0) b.Append('\n'); Rows(line, longest, b); }
            return b.ToString();
        }

        static readonly List<(int from, int to, int wide, bool space, float dear)> s_Pieces = new List<(int, int, int, bool, float)>();

        static void Rows(string s, int longest, StringBuilder b)
        {
            const float Inside = 0.3f, Between = 0.09f, Row = 0.22f; // what it costs to tear a phrase apart, to end an English line between two words, and one more line
            const int More = 2;
            s_Pieces.Clear();
            int all = 0;
            for (int i = 0; i < s.Length;)
            {
                bool space = false, gap = false;
                for (; i < s.Length && (s[i] == ' ' || s[i] == Gap); i++) { space |= s[i] == ' '; gap = true; }
                if (i >= s.Length) break;
                int from = i, wide = 0;
                for (; i < s.Length && s[i] != ' ' && s[i] != Gap; i++) if (!Mark(s[i])) wide++;
                char last = gap && from > 1 ? s[from - 1] == ' ' ? s[from - 2] : s[from - 1] : ' ';
                float dear = !space ? Inside : HasThai(s) || ".,;:!?\u201D".IndexOf(last) >= 0 ? 0f : Between;
                if (s_Pieces.Count == 0) space = false;
                s_Pieces.Add((from, i, wide, space, dear));
                all += wide + (space ? 1 : 0);
            }
            int n = s_Pieces.Count;
            if (n == 0) return;
            int least = Math.Max(1, (all + longest - 1) / longest), best = 0;
            var cost = new float[least + More, n + 1];
            var back = new int[least + More, n + 1];
            var end = new List<int>();
            float low = float.MaxValue;
            for (int rows = least; rows < least + More; rows++)
            {
                for (int r = 0; r <= rows; r++) for (int j = 0; j <= n; j++) cost[r, j] = r + j == 0 ? 0f : float.MaxValue;
                for (int r = 1; r <= rows; r++)
                for (int i = 0; i < n; i++)
                {
                    if (cost[r - 1, i] == float.MaxValue) continue;
                    int wide = 0;
                    for (int j = i + 1; j <= n; j++)
                    {
                        var p = s_Pieces[j - 1];
                        wide += p.wide + (p.space && j - 1 > i ? 1 : 0);
                        if (wide > longest && j > i + 1) break;
                        float off = ((float)all / rows - wide) / longest, c = cost[r - 1, i] + 1.6f * off * off + (wide > longest ? 2f : 0f) + (i > 0 ? s_Pieces[i].dear : 0f);
                        if (c < cost[r, j]) { cost[r, j] = c; back[r, j] = i; }
                    }
                }
                if (cost[rows, n] == float.MaxValue || cost[rows, n] + rows * Row >= low) continue;
                low = cost[rows, n] + rows * Row;
                best = rows;
                end.Clear();
                for (int r = rows, j = n; r > 0; j = back[r, j], r--) end.Add(j);
            }
            if (best == 0) { end.Clear(); for (int j = n; j > 0; j--) end.Add(j); } // words longer than a line: one on each
            for (int i = 0, r = end.Count - 1; r >= 0; r--)
            {
                for (int k = i; k < end[r]; k++)
                {
                    if (k > i && s_Pieces[k].space) b.Append(' ');
                    b.Append(s, s_Pieces[k].from, s_Pieces[k].to - s_Pieces[k].from);
                }
                i = end[r];
                if (r > 0) b.Append('\n');
            }
        }
    }
}
