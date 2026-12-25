// Punctual - Copyright (C) 2026 Able-Ware. GPL-3.0-or-later; see LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Punctual
{
    /// <summary>How something came out, and what was meant: "rge", "the".</summary>
    public sealed record Slipped(string Typed, string Meant)
    {
        public override string ToString() => Typed + " = " + Meant;
    }

    /// <summary>
    /// Learns from examples a person chooses to give. Only pairs of words are kept, never the sentences they came from.
    /// </summary>
    public static class Learning
    {
        public const int MaxPairs = 2000;

        static string Low(string s) => s.Trim().ToLowerInvariant().Replace('’', '\'').Replace('‘', '\'');
        static bool Wordy(string s) => s.Length > 0 && s.Length <= 40 && s.Any(char.IsLetter) && s.All(c => char.IsLetter(c) || c == '\'');

        /// <summary>One line of the list: "rge = the". Null if it isn't one.</summary>
        public static Slipped Parse(string line)
        {
            int at = (line ?? "").IndexOf('=');
            if (at < 1) return null;
            string typed = Low(line.Substring(0, at)), meant = string.Join(" ", line.Substring(at + 1).Replace('’', '\'').Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return Good(typed, meant) ? new Slipped(typed, meant) : null;
        }

        static bool Good(string typed, string meant)
        {
            var words = meant.Split(' ');
            return Wordy(typed) && typed.Length >= 2 && words.Length <= 3 && words.All(Wordy) && Low(meant) != typed;
        }

        /// <summary>The pairs in a saved list. If a slip is there twice, the later line counts.</summary>
        public static List<Slipped> Read(IEnumerable<string> lines)
        {
            var d = new Dictionary<string, Slipped>(StringComparer.Ordinal);
            foreach (var p in (lines ?? Array.Empty<string>()).Select(Parse)) if (p != null) { d.Remove(p.Typed); d[p.Typed] = p; }
            return d.Values.ToList();
        }

        /// <summary>Everyday sentences to copy. Between them they use every letter, and the common ones often.</summary>
        public static readonly string[] Practice =
        {
            "Could you please bring my blue jacket when you come over tomorrow?",
            "The weather was lovely this morning, so we sat outside for an hour.",
            "I forgot to charge my phone, but I will call you after lunch.",
            "Thank you for helping me find the right size and the right colour.",
            "We should probably leave before the traffic gets really bad.",
            "My favourite programme starts at eight, just after the news.",
            "There is some soup in the kitchen if anyone gets hungry later.",
            "The doctor said everything looks fine and to come back in six weeks.",
            "Have you heard the new song they keep playing on the radio?",
            "It took quite a while to explain the problem, but they fixed it quickly.",
            "The dog was asleep on the sofa and would not move for anybody.",
            "Please remember to lock the back door and turn off the lights.",
            "I would rather stay home tonight and watch something funny.",
            "Our neighbours are having a party next weekend with a jazz band.",
            "She asked a very interesting question about the zoo trip.",
            "What time does the train arrive, and which platform is it on?",
        };

        static List<string> Split(string s) => (s ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('.', ',', '!', '?', ';', ':', '"', '“', '”', '(', ')', '‘', '’', '\'').Replace('’', '\'')).Where(w => w.Length > 0).ToList();

        /// <summary>
        /// The slips in what was typed, given what was meant: a word each, or whole sentences. Words are matched up in order, so
        /// one left out or put in doesn't upset the rest. Different capitals or a missing apostrophe aren't slips worth learning.
        /// </summary>
        public static List<Slipped> Compare(string typed, string meant)
        {
            var a = Split(typed); var b = Split(meant);
            // "The" at the start of a sentence is only "the".
            var starts = (meant ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Any(char.IsLetter)).ToList();
            if (b.Count > 1 && starts.Count == b.Count)
                for (int i = 0; i < b.Count; i++)
                    if ((i == 0 || starts[i - 1].TrimEnd('"', '”', ')')[^1] is '.' or '!' or '?') && b[i].Skip(1).All(c => !char.IsUpper(c))) b[i] = b[i].ToLowerInvariant();
            var found = new List<Slipped>();
            if (a.Count == 0 || b.Count == 0 || a.Count > 400 || b.Count > 400) return found;
            void Add(string t, string m)
            {
                t = Low(t);
                if (Good(t, m) && t.Replace("'", "") != Low(m).Replace("'", "") && !found.Any(f => f.Typed == t)) found.Add(new Slipped(t, m));
            }
            if (a.Count == 1 && b.Count <= 3) { Add(a[0], string.Join(" ", b)); return found; }      // said outright, however different

            var d = new double[a.Count + 1, b.Count + 1];
            double Cost(int i, int j)
            {
                string x = Low(a[i]), y = Low(b[j]);
                return x == y ? 0 : Alike(x, y) ? 0.2 + 0.6 * Tidier.Distance(x, y) / Math.Max(x.Length, y.Length) : 1.9;
            }
            for (int i = 1; i <= a.Count; i++) d[i, 0] = i;
            for (int j = 1; j <= b.Count; j++) d[0, j] = j;
            for (int i = 1; i <= a.Count; i++)
                for (int j = 1; j <= b.Count; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + Cost(i - 1, j - 1));
            for (int i = a.Count, j = b.Count; i > 0 && j > 0;)
            {
                if (Math.Abs(d[i, j] - d[i - 1, j - 1] - Cost(i - 1, j - 1)) < 1e-9)
                {
                    if (Alike(Low(a[i - 1]), Low(b[j - 1]))) Add(a[i - 1], b[j - 1]);
                    i--; j--;
                }
                else if (Math.Abs(d[i, j] - d[i - 1, j] - 1) < 1e-9) i--;
                else j--;
            }
            found.Reverse();
            return found;
        }

        /// <summary>Could be a slip for it, rather than another word altogether.</summary>
        static bool Alike(string x, string y)
        {
            int n = Math.Max(x.Length, y.Length), far = Tidier.Distance(x, y);
            if (far * 2 <= n) return true;
            return x.Length == y.Length && x.Zip(y, (p, q) => p == q || Tidier.Touching(p, q)).All(ok => ok);      // the whole hand one key over
        }
    }

    /// <summary>
    /// What the examples have in common: which keys this person lands on instead, which letters go missing, and so on.
    /// It makes a likely word likelier; it never makes up a word.
    /// </summary>
    public sealed class Habits
    {
        readonly Dictionary<(char Typed, char Meant), int> _instead = new();
        readonly Dictionary<char, int> _missing = new(), _extra = new();
        int _swapped, _doubled;

        public Habits(IEnumerable<Slipped> pairs)
        {
            foreach (var p in pairs) if (!p.Meant.Contains(' ')) Note(p.Typed, p.Meant.ToLowerInvariant());
        }

        public bool Any => _instead.Count + _missing.Count + _extra.Count + _swapped + _doubled > 0;

        void Note(string a, string b)
        {
            if (Tidier.Distance(a, b) > Math.Max(2, b.Length / 2)) return;      // too different to say which key did what
            static void Up<T>(Dictionary<T, int> d, T k) { d.TryGetValue(k, out int n); d[k] = n + 1; }
            var d = Tidier.SlipTable(a, b);
            for (int i = a.Length, j = b.Length; i > 0 || j > 0;)
            {
                bool At(double v) => Math.Abs(d[i, j] - v) < 1e-9;
                if (i > 0 && j > 0 && a[i - 1] == b[j - 1] && At(d[i - 1, j - 1])) { i--; j--; }
                else if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1] && At(d[i - 2, j - 2] + 0.5)) { _swapped++; i -= 2; j -= 2; }
                else if (i > 0 && j > 0 && At(d[i - 1, j - 1] + Tidier.SwapCost(a[i - 1], b[j - 1]))) { Up(_instead, (a[i - 1], b[j - 1])); i--; j--; }
                else if (i > 0 && At(d[i - 1, j] + Tidier.ExtraCost(a, i))) { if (i > 1 && a[i - 1] == a[i - 2]) _doubled++; else Up(_extra, a[i - 1]); i--; }
                else { if (j < 1) return; Up(_missing, b[j - 1]); j--; }
            }
        }

        /// <summary>In words, for the person to see: what it has noticed.</summary>
        public string Describe()
        {
            var l = _instead.Where(x => x.Value >= 2).OrderByDescending(x => x.Value).Take(6).Select(x => $"{char.ToUpper(x.Key.Typed)} instead of {char.ToUpper(x.Key.Meant)}").ToList();
            l.AddRange(_missing.Where(x => x.Value >= 2).OrderByDescending(x => x.Value).Take(4).Select(x => $"{char.ToUpper(x.Key)} left out"));
            l.AddRange(_extra.Where(x => x.Value >= 2).OrderByDescending(x => x.Value).Take(3).Select(x => $"an extra {char.ToUpper(x.Key)}"));
            if (_doubled >= 2) l.Add("a letter typed twice");
            if (_swapped >= 3) l.Add("two letters swapped over");
            return string.Join(", ", l);
        }

        static double Less(double cost, int n) => cost / (1 + 0.5 * Math.Min(n, 4));

        /// <summary>Seen twice or more, so it's a habit even if the keys don't touch.</summary>
        public bool Usual(char typed, char meant) => _instead.TryGetValue((typed, meant), out int n) && n >= 2;
        public IEnumerable<char> OftenMissing => _missing.Where(x => x.Value >= 2).Select(x => x.Key);

        public double Instead(char typed, char meant, double cost) => _instead.TryGetValue((typed, meant), out int n) ? cost > 0.5 && n < 2 ? cost : Less(Math.Min(cost, 0.7), n) : cost;
        public double Missing(char c, double cost) => _missing.TryGetValue(c, out int n) && n >= 2 ? Less(cost, n - 1) : cost;
        public double Extra(char c, bool again, double cost) => again ? _doubled >= 2 ? Less(cost, _doubled - 1) : cost : _extra.TryGetValue(c, out int n) && n >= 2 ? Less(cost, n - 1) : cost;
        public double Swapped(double cost) => _swapped >= 3 ? Less(cost, _swapped - 2) : cost;
    }
}
