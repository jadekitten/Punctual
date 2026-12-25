// Punctual - offers punctuation, capitals and (if you like) spelling for what you typed. You decide.
// Copyright (C) 2026 Sara Drew (jadekitten)
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without
// even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License (LICENSE file) for more details, or <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Punctual
{
    public enum ChangeKind { None, Mark, Capital, Apostrophe, Spelling }

    /// <summary>A stretch of the suggestion. Kind says what Punctual changed in it, if anything; Was is what was typed.</summary>
    public sealed record Piece(string Text, ChangeKind Kind, string Was);

    public sealed class TidyOptions
    {
        /// <summary>Also suggest spellings.</summary>
        public bool Spelling { get; set; }
        /// <summary>Finish the last sentence with a full stop. Off suits chat, where many people leave it out.</summary>
        public bool EndStop { get; set; } = true;
        /// <summary>This person never writes "u" for "you": it's a slip for "I", the key next to it.</summary>
        public bool UMeansI { get; set; }
        /// <summary>Three or more of a letter in a row mean the key stuck or was held: "arooooound" is "around".</summary>
        public bool StuckKeys { get; set; }
        /// <summary>Words to keep exactly like this: names, slang, anything.</summary>
        public IReadOnlyCollection<string> MyWords { get; set; } = Array.Empty<string>();
        /// <summary>What the person chose for words Punctual wasn't sure of: as typed (lower case), then the choice.</summary>
        public IReadOnlyDictionary<string, string> Picks { get; set; } = new Dictionary<string, string>();
        /// <summary>The person's own slips, from examples they gave. Empty unless they switched learning on.</summary>
        public IReadOnlyCollection<Slipped> Learned { get; set; } = Array.Empty<Slipped>();
    }

    /// <summary>A word that could be several others, so it was left as typed and the person is asked.</summary>
    public sealed record Unsure(string Typed, IReadOnlyList<string> Choices, bool RealWord = false);

    public sealed class TidyResult
    {
        public string Original { get; init; }
        public string Text { get; init; }
        public IReadOnlyList<Piece> Pieces { get; init; }
        public IReadOnlyList<Unsure> Unsure { get; init; } = Array.Empty<Unsure>();
        public bool Changed => !string.Equals(Original, Text, StringComparison.Ordinal);
        public int Count(ChangeKind k) => Pieces.Count(p => p.Kind == k);

        /// <summary>For the popup and screen readers: "3 marks, 2 capitals".</summary>
        public string Summary()
        {
            if (!Changed) return Unsure.Count > 0 ? "Just one thing to check." : "Nothing to change: it already looks right.";
            var parts = new List<string>();
            void Add(ChangeKind k, string one, string many) { int n = Count(k); if (n > 0) parts.Add($"{n} {(n == 1 ? one : many)}"); }
            Add(ChangeKind.Mark, "punctuation mark", "punctuation marks");
            Add(ChangeKind.Capital, "capital", "capitals");
            Add(ChangeKind.Apostrophe, "apostrophe", "apostrophes");
            Add(ChangeKind.Spelling, "spelling", "spellings");
            return "Added or changed: " + string.Join(", ", parts) + ".";
        }
    }

    /// <summary>
    /// Tidies text. The model only points at places ("a comma here", "a capital there") and rules decide; the marks and
    /// capitals are put onto the person's own words. At the end, Check() compares the words before and after, and if any
    /// word was lost, added or changed (apart from a listed spelling fix), the text is given back untouched.
    /// </summary>
    public sealed class Tidier
    {
        public const int MaxLength = 10000;

        // Tuned on tests/accuracy/dev.txt only. Differences between the model's scores, which run from about -10 to 10.
        const float QuestionMargin = 0f, StatementQuestionMargin = 3f, CommonWordCapMargin = 2.5f, SplitMargin = 2.5f;

        readonly IPunctModel _model;
        readonly ISpeller _speller;
        public Tidier(IPunctModel model, ISpeller speller) { _model = model; _speller = speller ?? new NoSpeller(); }

        sealed class Tok
        {
            public string Space = "", Lead = "", Core = "", Trail = "";    // as typed
            public string NewCore, Added = "", AddSpace = "";                            // the suggestion; Added goes after Trail
            public ChangeKind CoreKind;
            public bool Fixed;                                            // link, email, number, code…: never touched
            public bool Word => Core.Length > 0;
            public string Low;                                            // lower case, straight apostrophes
            public bool Initials;                                         // reads like initials (NHS), so its spelling is left alone
        public bool LeadGone;                                         // the mark in front was a slip for a letter
        public bool Surname;                                         // unknown, and straight after a first name
        public bool Asked;                                           // a likely slip the person is asked about, so not taken for a name
        public bool Start;                                            // first word of a sentence
        }

        static readonly Regex LineSplit = new Regex(@"(\r\n|\r|\n|\v|\u2028|\u2029)");
        static readonly Regex Bullet = new Regex(@"^(\s*)((?:[-*•–—·▪◦>]|\d{1,3}[.)]|[a-zA-Z][)])\s+)");
        static readonly Regex CodeName = new Regex(@"^(C#|F#|C\+\+|VB|ASP)(\.net)?(/(C#|F#|C\+\+|VB|ASP)?(\.net)?)?$", RegexOptions.IgnoreCase);
        static readonly Regex Bracket = new Regex(@"^([^\w]*[\p{L}'’-]{2,})(\([\p{L}'’-]{3,}\)?[.,!?;:]*)$");
        const string Enders = ".!?…。？！";

        readonly object _one = new object();

        /// <summary>
        /// False when this seems to be another language: words of one, or hardly anything that's English or a slip or so from it.
        /// Slips don't count against it, since "sp far sp npt wotking" is English too. (Without a spell checker nobody can tell, so it's true.)
        /// </summary>
        public bool LooksEnglish(string text, IEnumerable<string> mine)
        {
            if (!_speller.Available) return true;
            lock (_one)
                try
                {
                    var own = new HashSet<string>(mine.Select(Norm));
                    var w = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(x => Norm(x).Trim('.', ',', '?', '!', '\'', '"', '(', ')')).Where(x => x.Any(char.IsLetter)).ToList();
                    if (w.Count == 0) return true;
                    int foreign = w.Where(x => !own.Contains(x) && (Words.Foreign.Contains(x) || x.Any(c => c > 127 && char.IsLetter(c)) && !_speller.Knows(x))).Distinct().Count();
                    int known = w.Where(x => !Words.Foreign.Contains(x) && (own.Contains(x) || Words.Contractions.ContainsKey(x) || Words.Casual.Contains(x) || _speller.Knows(x))).Distinct().Count();
                    // One may be a slip ("te" for "the"), but not if there's nothing else to go on.
                    if (foreign > 0 && (known <= 1 || foreign >= 2 && foreign * 2 >= known)) return false;
                    int yes = w.Count(x => own.Contains(x) || Words.Contractions.ContainsKey(x) || Words.Casual.Contains(x) || _speller.Knows(x) || NearEnglish(x));
                    return yes * 2 >= w.Count;
                }
                finally { _speller.Forget(); }
        }

        /// <summary>One slip from an everyday word, or with a mark, a figure or a stuck key in it.</summary>
        bool NearEnglish(string s)
        {
            if (s.Length < 2 || s.Length > 40) return false;
            if (Run.IsMatch(s) || s.Skip(1).Take(s.Length - 2).Any(c => c is ';' or '[' or ',')) return true;
            bool Usual(string x) => Rarity(x) < Rare && _speller.Knows(x);
            if (NextDoor(s).Any(Usual) || s.Length >= 3 && OneMissing(s).Any(Usual)) return true;
            if (s.Length < 4) return false;
            for (int i = 0; i < s.Length; i++)
                if (Usual(s.Remove(i, 1)) || i > 0 && Usual(s.Substring(0, i - 1) + s[i] + s[i - 1] + s.Substring(i + 1))) return true;
            return _speller.Suggest(s).Any(x => Plausible(s, Norm(x)));
        }

        /// <summary>On while a paragraph is being typed: keeps what was looked up for it in memory. Off forgets it.</summary>
        public void Keep(bool on) { lock (_one) _speller.Keep(on); }

        IReadOnlyCollection<Slipped> _taught; Habits _taughtHabits;
        Dictionary<string, string> _exact;                                 // this person's slips, as taught, while a text is being tidied
        [ThreadStatic] static Habits _habits;                              // …and what they have in common

        public TidyResult Tidy(string text, TidyOptions opt) { lock (_one) return TidyOne(text, opt); }

        TidyResult TidyOne(string text, TidyOptions opt)
        {
            text ??= "";
            TidyResult Same() => new TidyResult { Original = text, Text = text, Pieces = new[] { new Piece(text, ChangeKind.None, text) } };
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return Same();
            try
            {
                if (opt.Spelling && opt.Learned.Count > 0)
                {
                    if (!ReferenceEquals(_taught, opt.Learned)) { _taught = opt.Learned; _taughtHabits = new Habits(_taught); }
                    _habits = _taughtHabits.Any ? _taughtHabits : null;
                    _exact = _taught.GroupBy(x => x.Typed).ToDictionary(g => g.Key, g => g.Last().Meant);
                }
                var mine = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var w in opt.MyWords ?? Array.Empty<string>()) if (!string.IsNullOrWhiteSpace(w)) mine[Norm(w.Trim())] = w.Trim();
                char apostrophe = text.Contains('’') && !text.Contains('\'') ? '’' : '\'';

                var parts = LineSplit.Split(text);              // text, break, text, break…
                var lines = new List<int>();
                for (int i = 0; i < parts.Length; i += 2) if (parts[i].Trim().Length > 0) lines.Add(i);
                bool plainList = lines.Count >= 3 && lines.All(i => WordCount(parts[i]) <= 4 && !parts[i].Any(c => Enders.Contains(c) || c is ',' or ';' or ':') || Bullet.IsMatch(parts[i]));

                var pieces = new List<Piece>();
                var unsure = new List<Unsure>();
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i % 2 == 1 || parts[i].Trim().Length == 0) { Put(pieces, parts[i], ChangeKind.None, parts[i]); continue; }
                    int at = lines.IndexOf(i);
                    Line(parts[i], new LineInfo
                    {
                        First = at == 0, Last = at == lines.Count - 1, Only = lines.Count == 1, List = plainList,
                        AfterSignOff = at > 0 && Words.SignOffs.Contains(Plain(parts[lines[at - 1]]))
                    }, opt, mine, apostrophe, pieces, unsure);
                }
                var r = new TidyResult { Original = text, Text = string.Concat(pieces.Select(p => p.Text)), Pieces = pieces, Unsure = unsure };
                return Check(r) ? r : Same();
            }
            finally { _speller.Forget(); _habits = null; _exact = null; }
        }

        struct LineInfo { public bool First, Last, Only, List, AfterSignOff; }

        static string Norm(string s) => s.ToLowerInvariant().Replace('’', '\'').Replace('‘', '\'');
        static string Plain(string line) => Norm(line).Trim().Trim(',', '.', '!');
        static int WordCount(string s) => s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;

        static void Put(List<Piece> l, string text, ChangeKind k, string was)
        {
            if (text.Length == 0 && was.Length == 0) return;
            if (k == ChangeKind.None && l.Count > 0 && l[^1].Kind == ChangeKind.None) l[^1] = new Piece(l[^1].Text + text, k, l[^1].Was + was);
            else l.Add(new Piece(text, k, was));
        }

        // ------------------------------------------------------------------ One line

        void Line(string line, LineInfo info, TidyOptions opt, Dictionary<string, string> mine, char apostrophe, List<Piece> pieces, List<Unsure> unsure)
        {
            string prefix = "";
            var b = Bullet.Match(line);
            bool list = info.List;
            if (b.Success) { prefix = b.Value; line = line.Substring(prefix.Length); list = true; }
            Put(pieces, prefix, ChangeKind.None, prefix);

            var toks = Split(line, out string tail);
            var words = toks.Where(t => t.Word).ToList();
            if (opt.StuckKeys) foreach (var t in words) Stuck(t, mine, opt, unsure);
            if (opt.UMeansI) for (int i = 0; i < words.Count; i++) UIsI(words, i);
            for (int i = 0; i < words.Count; i++) Apostrophe(words, i, apostrophe);
            if (opt.Spelling && words.Any(t => !_speller.Knows(t.Low)))
            {
                var h = _model.Hints(words.Select(ForModel).ToList());
                for (int i = 0; i < words.Count; i++)
                {
                    words[i].Initials = h[i].Case == Caps.Upper && MaybeInitials(words[i].Low);
                }
            }
            if (opt.Spelling) for (int i = 0; i < words.Count; i++) Spell(words, i, mine, opt, unsure);

            // "lol\" at the very end: \ is right beside Enter.
            string stray = "";
            if (opt.Spelling && info.Last && tail.Trim().Length == 0 && toks.Count > 0 && toks[^1].Trail == "\\" && toks[^1].Core.All(char.IsLetter)) { stray = "\\"; toks[^1].Trail = ""; }

            // Marks the person typed themselves cut the line into stretches; each is looked at on its own.
            bool start = true;
            for (int i = 0; i < toks.Count;)
            {
                int j = i;
                while (j < toks.Count - 1 && !EndsSentence(toks[j])) j++;
                var seg = toks.GetRange(i, j - i + 1);
                bool lastSeg = j == toks.Count - 1;
                Segment(seg, start, lastSeg, list, info, opt, mine);
                // Someone trailing off… goes on with the same sentence, and so does "Really?" she said.
                string end = seg[^1].Lead + seg[^1].Trail;
                bool ellipsis = end.Contains("..") || end.Contains('…');
                bool quoteGoesOn = end.Length > 0 && "\"'”’".Contains(end[^1]);
                start = !ellipsis && !quoteGoesOn;
                i = j + 1;
            }

            foreach (var t in toks)
            {
                Put(pieces, t.AddSpace, ChangeKind.Mark, "");
                if (t.LeadGone) { Put(pieces, t.Space, ChangeKind.None, t.Space); Put(pieces, "", ChangeKind.Spelling, t.Lead); }
                else Put(pieces, t.Space + t.Lead, ChangeKind.None, t.Space + t.Lead);
                if (t.Word)
                {
                    string nc = t.NewCore ?? t.Core;
                    bool same = nc == t.Core;
                    Put(pieces, nc, same ? ChangeKind.None : t.CoreKind == ChangeKind.None ? ChangeKind.Capital : t.CoreKind, t.Core);
                }
                Put(pieces, t.Trail, ChangeKind.None, t.Trail);
                Put(pieces, t.Added, ChangeKind.Mark, "");
                if (stray.Length > 0 && t == toks[^1]) Put(pieces, "", ChangeKind.Spelling, stray);
            }
            Put(pieces, tail, ChangeKind.None, tail);
        }

        static List<Tok> Split(string line, out string tail)
        {
            var r = new List<Tok>();
            int i = 0;
            while (true)
            {
                int s = i;
                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                if (i == line.Length) { tail = line.Substring(s); return r; }
                int w = i;
                while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
                string gap = line.Substring(s, w - s), word = line.Substring(w, i - w);
                // "daughter(ruby)" is two words, but "item(s)" is one.
                var br = Bracket.Match(word);
                if (br.Success)
                {
                    r.Add(MakeTok(gap, br.Groups[1].Value));
                    var inner = MakeTok("", br.Groups[2].Value);
                    inner.AddSpace = " ";
                    r.Add(inner);
                }
                else r.Add(MakeTok(gap, word));
            }
        }

        static Tok MakeTok(string space, string s)
        {
            var t = new Tok { Space = space };
            int a = 0, z = s.Length;
            while (a < z && !char.IsLetterOrDigit(s[a]) && s[a] is not ('#' or '@' or '£' or '$' or '€')) a++;
            while (z > a && !char.IsLetterOrDigit(s[z - 1]) && s[z - 1] is not ('/' or '%' or '#' or '+')) z--;
            bool any = false;
            for (int k = a; k < z; k++) any |= char.IsLetterOrDigit(s[k]);
            if (!any) { t.Lead = s; return t; }
            t.Lead = s.Substring(0, a); t.Core = s.Substring(a, z - a); t.Trail = s.Substring(z);
            t.Low = Norm(t.Core);
            t.Fixed = t.Core.Any(c => !char.IsLetter(c) && c is not ('\'' or '’' or '-' or '‘'));
            return t;
        }

        static bool EndsSentence(Tok t)
        {
            string m = t.Lead.Length > 0 && !t.Word ? t.Lead : t.Trail;
            if (!m.Any(c => Enders.Contains(c))) return false;
            if (m.StartsWith('.') && !m.StartsWith("..") && t.Word &&
                (Words.Abbreviations.Contains(t.Low) || t.Core.Length == 1 && t.Low != "i" || t.Core.Contains('.') && !t.Core.Contains('/') && !t.Core.Contains('@') && !t.Core.Any(char.IsDigit) && t.Core.Length <= 5)) return false;
            return true;
        }

        // ------------------------------------------------------------------ One stretch between the person's own marks

        void Segment(List<Tok> seg, bool start, bool lastSeg, bool list, LineInfo info, TidyOptions opt, Dictionary<string, string> mine)
        {
            var w = seg.Where(t => t.Word).ToList();
            if (w.Count == 0 || !w.Any(t => t.Core.Any(char.IsLetter))) return;      // only figures or symbols
            w[0].Start = start;
            var hints = _model.Hints(w.Select(ForModel).ToList());

            bool ended = EndsSentence(seg[^1]);
            // Starts with a capital and ends with a mark: the person has punctuated this one. Leave its marks alone.
            bool theirs = ended && w[0].Core.Any(char.IsLetter) && !w[0].Core.All(c => !char.IsLetter(c) || char.IsLower(c)) && start;

            string plain = string.Join(" ", w.Select(t => t.Low));
            bool greeting = !info.Only && info.First && w.Count <= 4 && (Words.Greetings.Contains(w[0].Low) || w[0].Low == "good" && w.Count > 1 && Words.Greetings.Contains(w[1].Low));
            bool signOff = !info.Only && Words.SignOffs.Contains(plain);
            bool name = info.AfterSignOff && w.Count <= 3;

            if (!list && !theirs && !greeting && !signOff && !name) Marks(seg, w, hints, lastSeg && !ended, opt);
            else if (!list && theirs)
            {
                // Punctuated already, but one full stop may be missing in the middle ("I use C# I like it").
                for (int i = 1; i < w.Count - 2; i++)
                    if (w[i].Trail is "" or "#" or "++" && w[i + 1].Lead.Length == 0 && w[i + 1].Core is "I" or "I'm" or "I've" or "I'll" or "I'd" && RunOn(w, i, hints[i]) && !Belongs(w, i))
                    { w[i].Added = "."; w[i + 1].Start = true; }
            }
            else if (!list && !ended && (greeting || signOff && !info.Last) && seg[^1].Word && seg[^1].Trail.Length == 0) seg[^1].Added = ",";

            for (int i = 0; i < w.Count; i++) Capital(w, i, hints[i], i > 0 ? hints[i - 1].Mark : Mark.None, mine, theirs || list, greeting || name);
        }

        /// <summary>"I went home I was tired": the first part has its own subject, and the model leans towards a mark.</summary>
        static bool RunOn(List<Tok> w, int i, WordHint h)
        {
            int from = i;
            while (from > 0 && w[from - 1].Trail.Length == 0 && w[from - 1].Added.Length == 0) from--;
            if (i - from < 2 || Words.Subordinators.Contains(w[from].Low)) return false;
            if (!(w[from].Low is "i" or "i'm" or "i've" or "we" or "he" or "she" or "it" or "they" or "it's" or "we're" or "that" or "that's")) return false;
            float none = h.Marks[(int)Mark.None], comma = h.Marks[(int)Mark.Comma], stop = h.Marks[(int)Mark.Period];
            return Math.Max(comma, stop) - none > 0.3f && stop > comma - 1.5f;
        }

        static string ForModel(Tok t)
        {
            if (t.Core.Contains('@')) return "email";
            if (CodeName.IsMatch(t.Core + t.Trail)) return "java";      // a word the model knows, in place of C# or VB.net
            if (t.Core.Contains('/') || t.Core.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return "website";
            string s = Norm(t.NewCore ?? t.Core);
            if (s.Any(char.IsDigit)) return "ten";       // the model learned from words, not figures
            return s;
        }

        /// <summary>"it is", "yes he did", "we can", when what follows is plainly a sentence of its own.</summary>
        static bool ShortAnswer(List<Tok> w, int from, int i)
        {
            int k = from;
            if (w[k].Low is "yes" or "yeah" or "yep" or "no" or "nope" or "oh" or "well" && i - from == 2) k++;
            if (i - k != 1 || w[k].Trail.Length > 0) return false;
            if (!(w[k].Low is "i" or "it" or "he" or "she" or "we" or "they" or "that" or "you")) return false;
            if (!(w[i].Low is "is" or "was" or "am" or "are" or "were" or "did" or "does" or "do" or "can" or "will" or "would" or "has" or "have" or "isn't" or "wasn't" or "didn't" or "can't" or "won't" or "don't" or "doesn't")) return false;
            string a = w[i + 1].Low, b = w[i + 2].Low;
            if (a is "i'm" or "i've" or "i'll" or "i'd" or "we're" or "we've" or "we'll" or "they're" or "he's" or "she's" or "it's") return true;
            return a is "i" or "we" or "he" or "she" or "they" && !(b is "who" or "that" or "and" or "or" or "think" or "guess" or "suppose" or "believe" or "hope" or "mean" or "am" or "say");
        }

        void Marks(List<Tok> seg, List<Tok> w, WordHint[] h, bool needsEnd, TidyOptions opt)
        {
            int n = w.Count, from = 0;
            bool askAtEnd = false, endsInName = w[^1].Core.Any(char.IsUpper) || !_speller.Knows(At(w, n - 1, n - 1));      // a name can end a sentence: "thanks, Emma"
            for (int i = 0; i < n - 1; i++)
            {
                var t = w[i];
                var m = h[i].Mark;
                int left = n - 1 - i;
                bool free = t.Trail.All(c => c is ')' or '"' or '”') && w[i + 1].Lead.All(c => c is '(' or '"' or '“' or '\'' or '‘') && seg.IndexOf(w[i + 1]) == seg.IndexOf(t) + 1;
                // "it is i really like it": a short answer, then a new sentence.
                if (free && left >= 2 && ShortAnswer(w, from, i)) { t.Added = "."; w[i + 1].Start = true; from = i + 1; continue; }
                // "I love it lol" is all one.
                if (left == 1 && w[i + 1].Low is "lol" or "lmao" or "rofl" or "lmfao") continue;
                if (m == Mark.None || !free || Words.NoMarkAfter.Contains(t.Low)) continue;

                // Only a few words make sense on their own at the very end ("…, thanks"). "Take it easy. Today." doesn't.
                if (left == 1 && !endsInName && !Words.LoneEnd.Contains(w[i + 1].Low) && (m == Mark.Period || m == Mark.Comma)) continue;

                // "the book you lent me": what comes next belongs to the thing just named.
                if (Belongs(w, i)) continue;

                // "Can you order it? please. I have…": "please" is part of the question, not a sentence of its own.
                if (m != Mark.Comma && left > 2 && w[i + 1].Low is "please" or "pls" or "plz" && h[i + 1].Mark is Mark.Period or Mark.Question or Mark.Comma && w[i + 1].Trail.Length == 0)
                {
                    bool asked = Asks(w, from, i, h[i].Marks[(int)Mark.Question] - h[i].Marks[(int)Mark.Period]);
                    t.Added = ",";
                    w[i + 1].Added = asked ? "?" : ".";
                    w[i + 2].Start = true;
                    from = ++i + 1;
                    continue;
                }

                // "Let me know. if there's anything": the "if" part belongs to what came before, unless it leads on to more (", …").
                if (m == Mark.Period && w[i + 1].Low is "if" or "because" or "until" or "that" && !Words.Subordinators.Contains(w[from].Low))
                {
                    int k = i + 1;
                    while (k < n - 1 && h[k].Mark == Mark.None) k++;
                    if (k == n - 1 || h[k].Mark != Mark.Comma) continue;
                }

                // "…can we do Wednesday? instead": the question goes on for another word or two.
                if (m == Mark.Question && left <= 2)
                {
                    askAtEnd = true;
                    m = w[i + 1].Low is "please" or "then" or "though" or "right" or "thanks" or "pls" or "plz" ? Mark.Comma : Mark.None;
                    if (m == Mark.None) continue;
                }

                // "Testing new, punctual replace": never a comma between "my" or "the" and what it belongs to, nor after "new" unless it ends a thought.
                if (m == Mark.Comma && (Words.NeverCommaAfter.Contains(t.Low) || t.Low == "new" && i > from && !Words.BeforeNewAlone.Contains(w[i - 1].Low))) continue;
                // Two whole sentences joined by a comma ("the parcel came today, it was small"): split them if the model nearly did.
                if (m == Mark.Comma && i - from >= 2 && left >= 2 && Words.ClauseStarts.Contains(w[i + 1].Low) && !Words.Subordinators.Contains(w[from].Low)
                    && !Words.LeadIns.Contains(w[from].Low) && h[i].Marks[(int)Mark.Comma] - Math.Max(h[i].Marks[(int)Mark.Period], h[i].Marks[(int)Mark.Question]) < SplitMargin)
                    m = Mark.Period;

                // "Email me if you get stuck", "idk what you mean": no comma before the joining word.
                if (m == Mark.Comma && !Words.Subordinators.Contains(w[from].Low) && w[i + 1].Low is "if" or "when" or "because" or "that" or "what" or "until" && t.Low is not ("yes" or "no" or "ok" or "sorry")) continue;
                // "Download them all and merge them": one person doing two things, so no comma. Lists keep theirs.
                if (m == Mark.Comma && left >= 3 && w[i + 1].Low is "and" && At(w, i + 3, n - 1) is "it" or "them" && !Words.Subjects.Contains(At(w, i + 2, n - 1)) && !At(w, i + 2, n - 1).Contains('\'')
                    && !Enumerable.Range(from, i - from).Any(k => w[k].Added == "," || w[k].Trail.Contains(','))) continue;
                if (m == Mark.Comma) { t.Added = ","; continue; }
                if (m == Mark.Period && OnlyAnOpening(w, from, i)) { t.Added = ","; continue; }
                bool q = Asks(w, from, i, h[i].Marks[(int)Mark.Question] - h[i].Marks[(int)Mark.Period]);
                t.Added = q ? "?" : ".";
                w[i + 1].Start = true;
                from = i + 1;
            }

            if (!needsEnd) return;
            var last = seg[^1];
            var end = w[n - 1];
            bool ask = askAtEnd && !StatementStart(w, from, n - 1) || Asks(w, from, n - 1, h[n - 1].Marks[(int)Mark.Question] - h[n - 1].Marks[(int)Mark.Period]);
            if (!last.Word)
            {
                // Ends with an emoji or a dash: a question mark still helps, a full stop would only look odd.
                if (ask && end.Trail.Length == 0 && !last.Lead.Any(c => c is '-' or '–' or '—' or ':' or ';')) end.Added = "?";
                return;
            }
            if (end.Trail.Any(c => c is ',' or ':' or ';' or '-' or '–' or '—')) return;
            bool link = end.Fixed && (end.Core.Contains('/') || end.Core.Contains('@') || end.Core.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || end.Core.StartsWith('#'));
            if (link) return;      // a mark on the end can break a link
            if (ask) end.Added = "?";
            else if (opt.EndStop && !(from == n - 1 && n == 1 && Words.Casual.Contains(end.Low) && end.Core.Length <= 2)) end.Added = ".";
        }

        /// <summary>"After finding out they aren't as bad as I had feared": it only leads up to a sentence, so it can't end like one.</summary>
        static bool OnlyAnOpening(List<Tok> w, int from, int i)
        {
            int k = SkipLeadIns(w, from, i);
            if (!(At(w, k, i) is "after" or "before" or "since" or "while" or "by" or "without" or "instead") || i - k < 2) return false;
            if (At(w, k, i) == "instead" && At(w, k + 1, i) == "of") k++;
            string doing = At(w, k + 1, i);
            if (doing.Length < 5 || !doing.EndsWith("ing") || doing is "thing" or "bring" or "string" or "spring" or "during" or "being" or "morning" or "evening" or "nothing" or "something" or "everything" or "anything") return false;
            for (int j = k + 2; j <= i; j++)
            {
                if (j < i && (w[j].Trail.Length > 0 || w[j].Added.Length > 0)) return false;
                // "after eating dinner we left": there's the sentence already.
                if (At(w, j, i) is "i" or "we" or "he" or "she" or "they" or "it" or "you" or "i'm" or "we're" or "it's" && !(At(w, j - 1, i) is "as" or "that" or "than" or "because" or "which" or "when" or "if" or "what" or "how" or "who" or "where" or "why" or "whether" or "of" or "for" or "to" or "with" or "about" or "on" or "in")) return false;
            }
            return true;
        }

        /// <summary>True for "the book | you lent me …": a named thing, then who did what to whom, and nothing more after it.</summary>
        static bool Belongs(List<Tok> w, int i)
        {
            string L(int k) => k >= 0 && k < w.Count ? Norm(w[k].NewCore ?? w[k].Core) : "";
            if (!Words.Determiners.Contains(L(i - 1)) && !Words.Determiners.Contains(L(i - 2))) return false;
            if (L(i + 1) is not ("i" or "you" or "he" or "she" or "we" or "they")) return false;
            if (Words.Aux.Contains(L(i + 2)) || L(i + 2).Contains('\'')) return false;
            if (L(i + 3) is not ("me" or "you" or "him" or "her" or "us" or "them")) return false;
            string after = L(i + 4);
            return after.Length == 0 || after is "and" or "but" or "so" or "is" or "was" or "are" or "were" or "it" or "i" or "he" or "she" or "we" or "they" or "it's" or "when" or "last" or "yesterday" or "today";
        }

        // ------------------------------------------------------------------ Is it a question?

        static string At(List<Tok> w, int i, int to) => i <= to ? Norm(w[i].NewCore ?? w[i].Core) : "";

        static int SkipLeadIns(List<Tok> w, int from, int to)
        {
            while (from < to && Words.LeadIns.Contains(At(w, from, to))) from++;
            return from;
        }

        /// <summary>Starts like something being said, not asked: "I…", "we…", "tell me…".</summary>
        static bool StatementStart(List<Tok> w, int from, int to)
        {
            string a = At(w, SkipLeadIns(w, from, to), to);
            return a is "i" or "i'm" or "i'll" or "i've" or "i'd" or "we" or "he" or "she" or "they" or "it" or "it's" or "my" or "the" or "tell" or "ask" or "idk" or "dunno" or "thanks" or "please" or "see" or "let" or "let's" or "whatever";
        }

        internal static bool? RuleSaysQuestion(IReadOnlyList<string> s)
        {
            string W(int i) => i < s.Count ? s[i] : "";
            int k = 0;
            while (k < s.Count - 1 && Words.LeadIns.Contains(s[k])) k++;
            string a = W(k), b = W(k + 1), c = W(k + 2);
            string z = s[^1], y = s.Count > 1 ? s[^2] : "";

            // …isn't it / …didn't you / …right / …innit
            if (s.Count > 2 && Words.Aux.Contains(y) && y.EndsWith("n't") && Words.Pronouns.Contains(z)) return true;
            if (s.Count > 2 && z is "right" or "huh" or "eh" or "innit" && !(y is "the" or "all" or "is" or "are" or "on" or "to" or "be" or "that's" or "not" or "you're" or "was" or "turn" or "it's" or "my" or "your" or "his" or "her")) return Words.Wh.Contains(a) ? null : true;

            if (a is "r" or "are" or "u" or "you" && b is "u" or "ok" or "okay" && s.Count - k <= 2) return true;
            if (a == "r" && b == "u" || Words.AskStarters.Contains(a) || a == "any" && b is "chance" or "news" or "idea" or "ideas") return true;

            if (Words.Aux.Contains(a))
            {
                if (a is "do" or "have") return b is "you" or "u" or "we" or "they" or "i" or "ya" ? true : null;    // "do the washing", "have a nice day"
                if (a is "don't") return b is "you" or "we" or "they" or "i" ? true : null;
                if (a is "had") return Words.Pronouns.Contains(b) ? true : null;
                return Words.Subjects.Contains(b) ? true : null;                 // "is the…", "can you…"; but "will said he might"
            }
            if (Words.Wh.Contains(a))
            {
                if (a.EndsWith("'s")) return s.Count - k >= 2 ? true : null;      // what's the…, how's it…
                if (a is "how" && b is "come" or "about") return true;
                if (Words.Aux.Contains(b)) return a is "what" or "who" or "which" && s.Count - k <= 2 ? null : true;    // where did…, how was…
                if (a is "what" && b is "a" or "an" or "i" or "you" or "we" or "they" or "he" or "she" or "it" or "matters") return false;  // what a day, what I need is…
                if (a is "when" or "where" or "how" && (Words.Pronouns.Contains(b) || b is "the" or "my" or "your")) return false;           // when I got there…
                if (a is "how" or "what" or "which" or "whose")
                    for (int i = k + 2; i < s.Count && i <= k + 5; i++)
                        if (Words.Aux.Contains(s[i]) && (Words.Subjects.Contains(W(i + 1)) || b is "much" or "many" or "long" or "far" or "old" or "time")) return true;   // which one do you…
                return null;
            }
            if (a is "i" or "we" or "they" or "he" or "she" && !(y is "ok" || z is "ok")) return b.Length > 0 ? false : null;
            if (a is "tell" or "ask" or "let" or "let's" or "idk" or "dunno" or "see" or "thanks" or "whatever" or "whoever") return false;
            return null;
        }

        static bool Asks(List<Tok> w, int from, int to, float margin)
        {
            var s = new List<string>();
            for (int i = from; i <= to; i++) s.Add(At(w, i, to));
            // A sentence with a comma ("when I got there, was it…") is judged on its last part as well by the model.
            if (RuleSaysQuestion(s) is bool sure) return sure || margin > 6;
            return margin > (StatementStart(w, from, to) ? StatementQuestionMargin : QuestionMargin);
        }

        // ------------------------------------------------------------------ Capitals

        static string CapFirst(string s)
        {
            for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return s.Substring(0, i) + char.ToUpperInvariant(s[i]) + s.Substring(i + 1);
            return s;
        }

        void Capital(List<Tok> w, int i, WordHint h, Mark before, Dictionary<string, string> mine, bool careful, bool likelyName)
        {
            var t = w[i];
            string cur = t.NewCore ?? t.Core;
            string low = Norm(cur);
            void Set(string s) { if (s != cur) t.NewCore = s; }

            if (mine.TryGetValue(low, out var own))
            {
                Set(t.Start && own.All(c => !char.IsUpper(c)) ? CapFirst(own) : own);
                return;
            }
            if (low.EndsWith("'s") && mine.TryGetValue(low.Substring(0, low.Length - 2), out own)) { Set(own + cur.Substring(cur.Length - 2)); return; }
            // "Lol, After that": the sentence began with "Lol", so this isn't its first word. Never in a title ("Oh, The Places").
            if (i > 0 && !t.Start && !t.Fixed && Words.SmallAfterLeadIn.Contains(low) && cur.Length > 1 && char.IsUpper(cur[0]) && !cur.Skip(1).Any(char.IsUpper)
                && Words.Chuckles.Contains(w[i - 1].Low) && (w[i - 1].Trail == "," || w[i - 1].Trail.Length == 0 && w[i - 1].Added is "" or ",") && (i == 1 || EndsSentence(w[i - 2]) || w[i - 2].Added is "." or "?")
                && i + 1 < w.Count && !(w[i + 1].Core.Any(char.IsUpper) && w[i + 1].Low is not ("i" or "i'm" or "i've" or "i'll" or "i'd")))
            { Set(low.Replace('\'', cur.Contains('’') ? '’' : '\'')); return; }
            if (t.Fixed || cur.Any(char.IsUpper)) return;           // iPhone, NASA, 3pm, links: as typed

            if (low is "mrs" or "dr" || low == "mr" && i + 1 < w.Count && (IsMr(w, i) || !Words.AfterMe.Contains(w[i + 1].Low))) { Set(CapFirst(cur)); return; }
            if (low is "i" or "i'm" or "i'll" or "i've" or "i'd") { Set(CapFirst(cur)); return; }
            if (Words.DaysAndMonths.Contains(low) || low.EndsWith("'s") && Words.DaysAndMonths.Contains(low.Substring(0, low.Length - 2))) { Set(CapFirst(cur)); return; }

            if (t.Surname && h.Case != Caps.Lower) { Set(CapFirst(cur)); return; }
            if (Words.Initials.TryGetValue(low, out var initials)) { Set(initials); return; }

            if (Words.Names.Contains(low) || low.EndsWith("'s") && Words.Names.Contains(low.Substring(0, low.Length - 2))) { Set(CapFirst(cur)); return; }

            string prev = i > 0 ? Norm(w[i - 1].NewCore ?? w[i - 1].Core) : "";
            if (!Words.Casual.Contains(low) && !t.Asked)
            {
                bool knowsLow = _speller.Knows(cur), knowsCap = _speller.Available && _speller.Knows(CapFirst(cur));
                if (h.Case == Caps.Upper && low.Length is >= 2 and <= 5 && low.All(char.IsLetter))
                {
                    bool ok = low == "id" ? Words.BeforeIdNoun.Contains(prev) : low is "us" or "uk" ? low == "uk" || prev == "the" : _speller.Available && !knowsLow && low != "nw" && !NextDoor(low).Any(x => x.Length > 2 && Rarity(x) < Rare && _speller.Knows(x));
                    if (ok && !careful) { Set(cur.ToUpperInvariant()); return; }
                }
                else if (_speller.Available && !knowsLow && knowsCap) { Set(CapFirst(cur)); return; }        // emma, london, netflix
                else if (likelyName && i > 0) { Set(CapFirst(cur)); return; }
                // The model saw a new sentence here, not a name; and "brcause" is a slip for "because", not a name either.
                else if (h.Case == Caps.Cap && (knowsLow && before is Mark.Period or Mark.Question || !knowsLow && CommonSlip(low))) { }
                else if (h.Case == Caps.Cap && !careful && !Words.NoMarkAfter.Contains(low))
                {
                    float margin = h.Cases[(int)Caps.Cap] - h.Cases[(int)Caps.Lower];
                    if (!t.Start && margin > (knowsLow ? CommonWordCapMargin : 0)) { Set(CapFirst(cur)); return; }
                }
            }
            if (t.Start) Set(CapFirst(cur));
        }

        // ------------------------------------------------------------------ Apostrophes

        static void UIsI(List<Tok> w, int i)
        {
            var t = w[i];
            if (t.Fixed || !(Norm(t.Core) is "u" or "u'm" or "u'll" or "u've" or "u'd") || char.IsUpper(t.Core[0]) && i > 0) return;
            if (t.Core.Length == 1 && i + 1 < w.Count && w[i + 1].Low is "turn" or "turns" or "bend") return;      // a U-turn
            if (t.Core.Length == 1 && i > 0 && w[i - 1].Low is "letter" or "type" or "typed" or "typing" or "write" or "wrote" or "press" or "pressed" or "a") return;      // about the letter itself
            t.NewCore = "I" + t.Core.Substring(1);
            t.Low = Norm(t.NewCore);
            t.CoreKind = ChangeKind.Spelling;
        }

        /// <summary>"he is im the kitchen": a slip for "in", not "I'm".</summary>
        static bool ImIsIn(string prev, string next) => prev is "is" or "was" or "are" or "were" or "am" or "been" or "it's" or "he's" or "she's" or "i'm" or "put" or "live" or "lives" or "sat"
            && next is "the" or "a" or "an" or "my" or "his" or "her" or "your" or "our" or "their" or "this" or "that" or "bed" or "here" or "there";

        static void Apostrophe(List<Tok> w, int i, char mark)
        {
            var t = w[i];
            if (t.Fixed || t.NewCore != null || t.Core.Contains('\'') || t.Core.Contains('’')) return;
            string Low(int k) => k >= 0 && k < w.Count ? w[k].Low : "";
            bool Breaks(int k) => k < 0 || w[k].Trail.Length > 0;      // the person put a mark there
            string next = Breaks(i) ? "" : Low(i + 1), prev = Breaks(i - 1) ? "" : Low(i - 1);
            string s = t.Low, to = null;
            if (s == "im" && ImIsIn(prev, next)) return;
            if (Words.Contractions.TryGetValue(s, out var c)) to = c;
            else if (s == "ill" && Words.AfterIll.Contains(next) && !Words.BeforeIllAdjective.Contains(prev)) to = "i'll";
            else if (s == "id" && Words.AfterId.Contains(next) && !Words.BeforeIdNoun.Contains(prev)) to = "i'd";
            else if (s == "lets" && next.Length > 0 && !Words.AfterLetsOther.Contains(next) && (prev.Length == 0 || Words.LeadIns.Contains(prev))) to = "let's";
            else if (s == "its" && next.Length > 0)
            {
                bool yes = Words.AfterIts.Contains(next) || char.IsDigit(next[0]);
                if (yes && Words.ItsAdjectives.Contains(next))
                {
                    string after = i + 1 < w.Count && w[i + 1].Trail.Length > 0 ? "" : Low(i + 2);
                    yes = after.Length == 0 || Words.AfterAdjective.Contains(after);
                }
                if (yes) to = "it's";
            }
            if (to == null || to.Replace("'", "") != s) return;
            t.NewCore = t.Core.Insert(to.IndexOf('\''), mark.ToString());
            t.CoreKind = ChangeKind.Apostrophe;
        }

        // ------------------------------------------------------------------ Spelling

        static readonly Regex Run = new Regex(@"(.)\1{2,}", RegexOptions.IgnoreCase);

        /// <summary>Shortens runs of three or more of the same letter to one or two, whichever makes a word. If neither does, the word is left.</summary>
        void Stuck(Tok t, Dictionary<string, string> mine, TidyOptions opt, List<Unsure> unsure)
        {
            // "www", "mmm" and "xxx" are left, and so are words in capitals or with capitals inside.
            if (t.Fixed || t.NewCore != null || !_speller.Available || !t.Core.All(char.IsLetter) || !Run.IsMatch(t.Low)
                || t.Low.All(c => c == t.Low[0]) || t.Core.Skip(1).Any(char.IsUpper) || mine.ContainsKey(t.Low)) return;
            var forms = new List<string> { "" };
            int at = 0;
            foreach (Match m in Run.Matches(t.Low))
            {
                string before = t.Low.Substring(at, m.Index - at), c = m.Groups[1].Value;
                forms = forms.SelectMany(f => new[] { f + before + c, f + before + c + c }).Take(32).ToList();
                at = m.Index + m.Length;
            }
            forms = forms.Select(f => f + t.Low.Substring(at)).ToList();
            string Real(string x) => mine.TryGetValue(x, out var own) ? own : _speller.Knows(x) ? x : Words.Contractions.TryGetValue(x, out var c) ? c : Words.Casual.Contains(x) ? x : _speller.Knows(CapFirst(x)) ? CapFirst(x) : null;
            float Cost(string x) => mine.ContainsKey(Norm(x)) ? 0 : Words.Contractions.ContainsValue(x) ? 5 : Rarity(Norm(x)) + (char.IsUpper(x[0]) ? 2 : 0);
            var real = forms.Select(Real).Where(x => x != null).Distinct().OrderBy(Cost).ToList();
            string fix;
            if (opt.Picks.TryGetValue(t.Low, out var picked)) fix = picked;
            else if (real.Count == 0) return;
            else if (real.FirstOrDefault(Words.PlainlyTwo.Contains) is string two) fix = two;
            else if (Words.Casual.Contains(real[0])) return;      // "hmmmm"
            // "tooo" could be "to" or "too".
            else if (real.Count > 1 && (real.Any(Words.OneOrTwo.Contains) || Cost(real[1]) < Common && Cost(real[1]) - Cost(real[0]) < 1)) { Ask(t, unsure, real.Take(3).ToList()); return; }
            else fix = real[0];
            t.NewCore = char.IsUpper(t.Core[0]) ? CapFirst(fix) : fix;
            t.Low = Norm(fix);
            t.CoreKind = ChangeKind.Spelling;
        }

        /// <summary>The keys around the letters, and the letters they're next to.</summary>
        static readonly Dictionary<char, string> Edges = new() { [';'] = "lp'", [','] = "m", ['['] = "p", ['-'] = "p", ['0'] = "op", ['9'] = "io", ['8'] = "ui", ['7'] = "yu", ['6'] = "ty", ['5'] = "rt", ['4'] = "er", ['3'] = "we", ['2'] = "qw" };

        /// <summary>
        /// "rep;ace" is "replace", "don;t" is "don't" and "schoo;" is "school": the finger landed on a mark or figure beside the letter.
        /// Real punctuation ("yes;no", "big,red") stays. True if the word has been dealt with.
        /// </summary>
        bool EdgeKey(List<Tok> w, int i, Dictionary<string, string> mine, TidyOptions opt, List<Unsure> unsure)
        {
            var t = w[i];
            if (t.NewCore != null || !_speller.Available || t.AddSpace.Length > 0) return false;
            bool lead = t.Lead is ";" or "[" or "," or ";;" && (t.Space.Length > 0 || i == 0) && t.Trail != "]", trail = !lead && t.Trail is ";" or "[" or "," or ";;";
            string typed = t.Core;
            if (t.Core.Count(c => !char.IsLetter(c)) == 1 || t.Core.Contains(";;") && t.Core.Count(c => !char.IsLetter(c)) == 2) { lead = trail = false; }
            else if (!t.Core.All(char.IsLetter)) return false;
            else if (lead) typed = t.Lead + t.Core;
            else if (trail) typed = t.Core + t.Trail;
            else return false;
            int at = typed.Select((c, k) => (c, k)).First(x => !char.IsLetter(x.c)).k;
            char edge = typed[at];
            if (!Edges.TryGetValue(edge, out string keys)) return false;
            // A capital in the middle of a sentence, or inside the word, is probably a name or a code.
            if (typed.Skip(1).Any(char.IsUpper) || char.IsUpper(typed[0]) && i > 0 && !EndsSentence(w[i - 1])) return false;
            string s = Norm(typed), a = s.Substring(0, at), b = s.Substring(at + 1).TrimStart(';');
            bool twice = s.Length > a.Length + b.Length + 1;             // "rea;;y"
            if (mine.ContainsKey(s) || mine.ContainsKey(a) && b.Length == 0 || mine.ContainsKey(b) && a.Length == 0) return false;
            // Figures: only inside a longer word ("rememb3r"), not "mp3", "bus7" or "4x4".
            if (char.IsDigit(edge) && (s.Length < 4 || b.Length == 0)) return false;
            bool Usual(string x) => x.Length > 0 && (x is "a" or "i" || x.Length > 1 && Rarity(x) < Listed && _speller.Knows(x));
            bool Real(string x) => x is "a" or "i" || x.Length > 1 && (_speller.Knows(x) || _speller.Knows(CapFirst(x)) || Words.Casual.Contains(x) || Words.Contractions.ContainsKey(x));

            var found = new List<string>();
            foreach (char k in keys)
            {
                string x = a + k + (twice ? k.ToString() : "") + b;
                if (k == '\'') { if (!twice && Words.EdgeContractions.Contains(x)) found.Insert(0, x[0] == 'i' && x[1] == '\'' ? "I" + x.Substring(1) : x); else if (a.Length > 0 && b.Length > 0 && Words.Contractions.TryGetValue(a + b, out var c) && Norm(c) == x) found.Insert(0, c); }
                else if (x.Length > 1 && _speller.Knows(x) && (Rarity(x) < Rare || a.Length > 0 && b.Length > 0 && !char.IsDigit(edge) && edge != '-' && !(Real(a) && Real(b)))) found.Add(x);
            }
            if (opt.Picks.TryGetValue(s, out var picked)) found = new List<string> { picked };
            else if (found.Count == 0) return false;
            else if (!char.IsDigit(edge) && !found[0].Contains('\''))
            {
                // A mark at one end is a mark, unless what's left isn't a word. "[lease" has no closing bracket, so it may be "please".
                if (a.Length == 0 && Real(b) && !(b.Length > 2 && edge != ',' && found.Min(Rarity) < Rarity(b) - (edge == '[' ? 0 : 1.5f)) || b.Length == 0 && Real(a)) return false;
                // "yes;no", "big,red", "well-known".
                if (a.Length > 0 && b.Length > 0 && (edge == '-' ? Real(a) && Real(b) : Usual(a) && Usual(b))) return false;
            }
            found = found.OrderBy(x => x.Contains('\'') ? 0 : Rarity(x)).ToList();
            bool ask = found.Count > 1 && !found[0].Contains('\'') && Rarity(found[1]) - Rarity(found[0]) < 1.5f;
            if (ask) { Ask(t, unsure, found); if (unsure.Count > 0 && unsure[^1].Typed == t.Low && t.Low != s) unsure[^1] = new Unsure(s, found); return true; }
            t.Core = typed; t.Lead = lead ? "" : t.Lead; t.Trail = trail ? "" : t.Trail;
            t.Fixed = false;
            t.NewCore = char.IsUpper(typed[0]) ? CapFirst(found[0]) : found[0];
            t.Low = Norm(t.NewCore);
            t.CoreKind = ChangeKind.Spelling;
            return true;
        }

        void Spell(List<Tok> w, int i, Dictionary<string, string> mine, TidyOptions opt, List<Unsure> unsure)
        {
            var t = w[i];
            if (t.Asked) return;                                           // a stuck key, and the person is being asked
            if (EdgeKey(w, i, mine, opt, unsure)) return;
            if (t.Fixed || t.NewCore != null || t.Core.Length < 2 || !_speller.Available) return;
            string after = i + 1 < w.Count && t.Trail.Length == 0 ? w[i + 1].Low : "";
            if (t.Low == "it's" && after == "own" && !(i + 2 < w.Count && w[i + 2].Low is "brand" or "label" or "goal"))
            {
                t.NewCore = t.Core.Substring(0, 2) + t.Core.Substring(3);
                t.CoreKind = ChangeKind.Spelling;
                return;
            }
            // ", pre" typed as ",pre" after a space: M is next to the comma, so it may be "more".
            if (t.Lead == "," && t.Space.Length > 0 && i > 0 && w[i - 1].Trail.Length == 0 && t.Core.All(char.IsLetter))
            {
                string key = "," + t.Low;
                if (opt.Picks.TryGetValue(key, out var m)) { t.LeadGone = true; t.NewCore = m; t.CoreKind = ChangeKind.Spelling; return; }
                var ms = NextDoor("m" + t.Low).Prepend("m" + t.Low).Where(x => x[0] == 'm' && Rarity(x) < Common && _speller.Knows(x)).Take(3).ToList();
                if (ms.Count > 0) { if (!unsure.Any(u => u.Typed == key)) unsure.Add(new Unsure(key, ms)); t.Asked = true; return; }
            }
            // One of the person's own words with a slip in it, whatever its capitals ("AutoHotkeu").
            if (t.Core.Skip(1).Any(char.IsUpper) && t.Low.Length >= 5 && !mine.ContainsKey(t.Low) && mine.Keys.FirstOrDefault(k => k.Length == t.Low.Length && Slip(t.Low, k) <= 0.5) is string own)
            {
                t.NewCore = mine[own];
                t.CoreKind = ChangeKind.Spelling;
                return;
            }
            if (t.Core.Skip(1).Any(char.IsUpper) || !t.Core.All(c => char.IsLetter(c) || c is '\'' or '’')) return;
            if (char.IsUpper(t.Core[0]) && i > 0 && !EndsSentence(w[i - 1])) return;       // a capital in the middle: probably a name
            string s = t.Low;
            if (mine.ContainsKey(s) || Words.Initials.ContainsKey(s) && _exact?.ContainsKey(s) != true || t.Initials && !opt.Picks.ContainsKey(s) && _exact?.ContainsKey(s) != true || Words.Names.Contains(s)) return;
            // Taught by the person. A real, everyday word may be meant as it is ("form", "from"), so then they're asked.
            if (_exact != null && !opt.Picks.ContainsKey(s) && _exact.TryGetValue(s, out var taught))
            {
                if (Words.Everyday.Contains(s) || Words.Casual.Contains(s) || Rarity(s) < Listed && _speller.Knows(s)) { Ask(t, unsure, new[] { taught }, true); return; }
                t.NewCore = char.IsUpper(t.Core[0]) ? CapFirst(taught) : taught;
                t.CoreKind = ChangeKind.Spelling;
                return;
            }
            // "u" is next to "i", so "u'll" can be either.
            if (s is "u'll" or "u've" or "u'd" && !opt.Picks.ContainsKey(s) && w.Skip(i + 1).Take(2).Any(x => x.Low is "you" or "u")) { Ask(t, unsure, new[] { "I" + s.Substring(1), "yo" + s }); return; }
            // "no and np": after these it's more likely "no" than "no problem".
            if (s == "np" && i > 0 && w[i - 1].Low is "and" or "or" && w[i - 1].Trail.Length == 0 && !opt.Picks.ContainsKey(s)) { Ask(t, unsure, new[] { "no" }, true); return; }
            if (Words.Casual.Contains(s) && !opt.Picks.ContainsKey(s)) return;
            if (s is "mrs" or "dr" && !opt.Picks.ContainsKey(s)) return;
            // R is next to E: "please tell mr about it" is "me", and "mr smith" is Mr Smith. With a dot after it, it's a title.
            if (s == "mr" && !opt.Picks.ContainsKey(s))
            {
                bool dotted = t.Trail.StartsWith('.') && i + 1 < w.Count, last = i + 1 == w.Count || t.Trail.Length > 0;
                string prev = i > 0 && w[i - 1].Trail.Length == 0 ? w[i - 1].Low : "";
                if (IsMr(w, i)) return;
                if (!dotted && prev.Length > 0 && (last ? Words.BeforeMe.Contains(prev) : Words.AfterMe.Contains(after))) { t.NewCore = "me"; t.CoreKind = ChangeKind.Spelling; return; }
            }
            string fix = null;
            if (opt.Picks.TryGetValue(s, out var picked)) fix = picked;
            else if (s == "im" && i > 0 && ImIsIn(w[i - 1].Low, after)) fix = "in";
            else if (s == "om" && after.Length > 0) fix = "on";
            else if (s is "tp" or "sp" or "og" or "pf" && (after.Length > 0 || i > 0)) fix = s switch { "tp" => "to", "sp" => "so", _ => "of" };
            else if (s is "rge" or "yge" or "fge" or "gge" or "rje" or "yje" or "fje" or "gje") fix = "the";      // the hand one key over: no word is anywhere near as likely
            else if (s == "aks") fix = "ask";      // Windows takes them for words
            else if (s == "ot" && after is "was" or "is" or "has" or "will" or "would" or "should" or "works" or "looks" or "seems") { Ask(t, unsure, new[] { "it" }, true); return; }   // or occupational therapy
            else if (s.StartsWith("punct") && s.EndsWith("s") && Slip(s, "punctuals") <= 1) fix = "Punctual's";      // this app's own name
            else if (Words.SplitWords.TryGetValue(s, out var two)) fix = two;
            else
            {
                // "wass" is a surname, but typed small it's "was" with a key held a moment too long.
                if (s.Length >= 4 && !_speller.Knows(s) && _speller.Knows(CapFirst(s)) && !(i > 0 && Words.BeforeName.Contains(w[i - 1].Low))
                    && Enumerable.Range(1, s.Length - 1).Where(k => s[k] == s[k - 1]).Select(k => s.Remove(k, 1)).FirstOrDefault(x => Rarity(x) < 7 && _speller.Knows(x)) is string once) fix = once;
                // "last minth": Windows knows a Minth, but after "last" or "the", typed small, it's "month" with a finger one key over.
                else if (s.Length >= 5 && Rarity(s) >= Rare && !Words.Everyday.Contains(s) && !_speller.Knows(s) && _speller.Knows(CapFirst(s)) && char.IsLower(t.Core[0])
                    && i > 0 && w[i - 1].Trail.Length == 0 && Words.BeforeThing.Contains(w[i - 1].NewCore != null ? Norm(w[i - 1].NewCore) : w[i - 1].Low)
                    && NextDoor(s).Where(x => Rarity(x) < 9.6f && _speller.Knows(x)).Distinct().Take(2).ToList() is { Count: 1 } thing) fix = thing[0];
                else if (_speller.Knows(s) || _speller.Knows(CapFirst(s)))      // right, or right with a capital: a name
                {
                    if (s is "sill" or "sills" && i > 0 && w[i - 1].Low is "window" or "door" or "the" or "a") return;
                    // A rare word one key away from a very common one ("dine", "done"), or a letter short of one ("sill", "still"), is left, but asked about.
                    if (s.Length == 3 && !Words.Everyday.Contains(s) && Rarity(s) is >= 9.5f and < Rare)
                    {
                        // "bur" is in the dictionary, but "but" is a few hundred times commoner.
                        var usual = NextDoor(s).Where(x => Rarity(x) < 6.3f && _speller.Knows(x)).Take(3).ToList();
                        if (usual.Count > 0) Ask(t, unsure, usual, true);
                    }
                    if (!Words.Everyday.Contains(s) && s.Length is >= 3 and <= 6 && Rarity(s) >= Rare)
                    {
                        var common = NextDoor(s).Concat(s.Length >= 4 && _speller.Knows(s) ? OneMissing(s) : Array.Empty<string>()).Where(x => Rarity(x) < Common && _speller.Knows(x)).Distinct().OrderBy(Rarity).Take(3).ToList();
                        if (common.Count > 0) Ask(t, unsure, common, true);
                    }
                    return;
                }
                // One of the person's own words, nearly right.
                if (fix != null) { }
                else if (s.Length == 2)
                {
                    // "tp" can only be "to". If there's more than one likely word, ask.
                    var small = NextDoor(s).Where(Words.Small.Contains).Concat(OneMissing(s).Where(x => Rarity(x) < 7.5f && _speller.Knows(x))).OrderBy(Rarity).ToList();
                    if (small.Count == 1 && small[0].Length == 2 && Rarity(small[0]) < 5) t.NewCore = char.IsUpper(t.Core[0]) ? CapFirst(small[0]) : small[0];
                    else if (small.Count > 0) Ask(t, unsure, small.Take(4).ToList());
                    if (t.NewCore != null) t.CoreKind = ChangeKind.Spelling;
                    return;
                }
                // "diesnt" is "doesn't" with a slip in it and no apostrophe.
                if (fix == null && s.Length >= 5) fix = Words.Contractions.Where(c => c.Key.Length == s.Length && Slip(s, c.Key) <= 0.5).OrderBy(c => Slip(s, c.Key)).Select(c => c.Value).FirstOrDefault();
                if (fix == null && s.Length >= 4) fix = mine.Keys.Where(k => k.Length >= 4 && Slip(s, k) <= 1).OrderBy(k => Slip(s, k)).Select(k => mine[k]).FirstOrDefault();
                if (fix == null)
                {
                    var all = _speller.Suggest(s);
                    if (all.Any(x => Words.BritishOf(s, x))) return;
                    if (MissingSpace(s) is string split)
                    {
                        // "toher": "to her", or "other"? "inthe" can only be "in the".
                        var other = all.Where(x => Plausible(s, Norm(x)) && Slip(s, Norm(x)) <= 0.8 && Rarity(Norm(x)) < Rare).Take(2).ToList();
                        // "adress" is "address", not "a dress".
                        if (other.Count > 0 && split.StartsWith("a ")) split = null;
                        else if (other.Count > 0) { Ask(t, unsure, other.Prepend(split).ToList()); return; }
                        fix = split;
                    }
                    fix ??= (Sure(s) is string sure && Rarity(Norm(sure)) < Rare && !LikelierByHabit(s, Norm(sure)) ? sure : null) ?? Closest(s, all, unsure, out t.Asked);
                    // "sarah wilkie": after a first name, an unknown word is a surname, not a slip for "walkie". A slip for an everyday word is still put right.
                    if (AfterFirstName(w, i) && !(s.EndsWith("ed") || s.EndsWith("ing") || s.EndsWith("ly") || s.EndsWith("s")) && (fix == null || Rarity(Norm(fix)) >= Listed && !Words.AfterAName.Contains(Norm(fix))))
                    {
                        if (fix != null) Ask(t, unsure, new[] { fix }, true);
                        t.Asked = false; t.Surname = true;
                        return;
                    }
                    // Nothing likely, or only a rare name ("akibe": Akiba?). Offer everyday words up to three slips away, and don't assume.
                    bool rareName = fix != null && char.IsUpper(fix[0]) && !_speller.Knows(fix.ToLowerInvariant()) && Rarity(Norm(fix)) >= Rare && !Words.DaysAndMonths.Contains(Norm(fix));
                    if (!t.Asked && (fix == null || rareName && s.Length >= 5))
                    {
                        var far = s.Length is < 5 or > 8 ? new List<string>() : _model.Common.Where(x => x.Length == s.Length && Slips(s, x) <= 3 && _speller.Knows(x)).OrderBy(x => Slips(s, x)).ThenBy(Rarity).Take(4).ToList();
                        if (fix != null) far.Add(fix);
                        if (far.Count > 0) { Ask(t, unsure, far); return; }
                    }
                    // "sioned" is a name, not a slip for "signed": a name is never respelled without asking.
                    if (fix != null && i > 0 && Words.BeforeName.Contains(w[i - 1].Low)) { Ask(t, unsure, new[] { fix }, true); return; }
                }
            }
            if (fix == null) return;
            t.NewCore = char.IsUpper(t.Core[0]) ? CapFirst(fix) : fix;
            t.CoreKind = ChangeKind.Spelling;
        }

        /// <summary>"mr smith", "mr and mrs jones".</summary>
        /// <summary>The word before is a first name ("andrew", "Sarah"), with nothing in between.</summary>
        bool AfterFirstName(List<Tok> w, int i)
        {
            if (i == 0 || w[i - 1].Trail.Length > 0 || w[i - 1].NewCore != null && w[i - 1].CoreKind == ChangeKind.Spelling) return false;
            string p = w[i - 1].Low;
            if (p.Length < 3 || !p.All(char.IsLetter) || Words.DaysAndMonths.Contains(p) || Words.Initials.ContainsKey(p)) return false;
            return Words.Names.Contains(p) || !_speller.Knows(p) && _speller.Knows(CapFirst(p));
        }

        bool IsMr(List<Tok> w, int i)
        {
            if (i + 1 >= w.Count || w[i].Trail.Trim('.').Length > 0) return false;
            string n = w[i + 1].Low;
            return n is "and" or "or" ? i + 2 < w.Count && w[i + 2].Low is "mrs" or "ms" or "miss" : char.IsUpper(w[i + 1].Core[0]) || !Words.AfterMe.Contains(n) && !_speller.Knows(n) && _speller.Knows(CapFirst(n));
        }

        const float Rare = 12, Common = 8.8f, Listed = 10.4f;

        /// <summary>How rare a word is. Everyday words the model doesn't list ("soup", "doc") count as fairly common.</summary>
        float Rarity(string x) => Words.Odd.Contains(x) ? Rare : Math.Min(_model.Rarity(x), Words.Everyday.Contains(x) ? Listed : Rare);

        static void Ask(Tok t, List<Unsure> unsure, IReadOnlyList<string> choices, bool realWord = false)
        {
            t.Asked = !realWord;
            if (!unsure.Any(u => u.Typed == t.Low)) unsure.Add(new Unsure(t.Low, choices, realWord));
        }

        /// <summary>Short, unknown, and not a slip or two from an everyday word.</summary>
        bool MaybeInitials(string s) => s.Length is >= 3 and <= 5 && s.All(char.IsLetter) && !_speller.Knows(s) && !_speller.Knows(CapFirst(s))
            && !NextDoor(s).Any(x => (s.Length == 3 || Rarity(x) < Rare) && _speller.Knows(x)) && TwoSlips(s) == null && MissingSpace(s) == null && !(s.Length == 3 && NextDoor(s).SelectMany(NextDoor).Any(x => Rarity(x) < 5 || x[0] == s[0] && Rarity(x) < 6));

        /// <summary>"inthe" is "in the": a little word and an everyday word (or initials) that have run together.</summary>
        string MissingSpace(string s)
        {
            if (s.Length < 4 || !s.All(char.IsLetter)) return null;
            string best = null; float score = 99;
            for (int i = 1; i < s.Length; i++)
            {
                string a = s.Substring(0, i), b = s.Substring(i);
                bool joinA = Words.Joins.Contains(a), joinB = Words.Joins.Contains(b);
                if (!joinA && !joinB) continue;
                string initials = joinA && Words.Initials.TryGetValue(b, out var up) ? up : null;
                bool Real(string x) => Words.Joins.Contains(x) || x.Length >= 2 && (Rarity(x) < Rare || Words.Everyday.Contains(x)) && _speller.Knows(x);
                if (!Real(a) || initials == null && !Real(b)) continue;
                if (a == "a" && "aeiou".Contains(b[0]) || a == "an" && initials == null && !"aeiouh".Contains(b[0])) continue;
                float f = Rarity(a) + Rarity(b);
                if (f < score) { score = f; best = (a == "i" ? "I" : a) + " " + (b == "i" ? "I" : initials ?? b); }
            }
            return best;
        }

        /// <summary>How many letters are the key next door, or a lot if any letter is further off.</summary>
        static int Slips(string s, string x)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++) if (s[i] != x[i]) { if (!Near(s[i], x[i])) return 99; n++; }
            return n;
        }

        /// <summary>"haooy" is "happy" with two keys next door: only an everyday word counts, and only one.</summary>
        string TwoSlips(string s)
        {
            if (s.Length is < 5 or > 6) return null;
            var found = NextDoor(s).SelectMany(NextDoor).Distinct().Where(x => Rarity(x) < 10.5f && _speller.Knows(x)).Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        /// <summary>An unknown word that's one small slip from a common one.</summary>
        bool CommonSlip(string s) => s.Length >= 5 && _speller.Available && !_speller.Knows(CapFirst(s)) && (NextDoor(s).Any(x => Rarity(x) < Rare && _speller.Knows(x)) || TwoSlips(s) != null || MissingSpace(s) != null);

        /// <summary>Going by this person's own habits, another everyday word is likelier than the one Windows is sure of.</summary>
        bool LikelierByHabit(string s, string sure)
        {
            if (_habits == null) return false;
            double Cost(string x) => Slip(s, x) + (x[0] == s[0] ? 0 : 0.05) + 0.07 * Rarity(x);
            double best = Cost(sure) - 0.08;
            return NextDoor(s).Concat(OftenMissing(s)).Any(x => Rarity(x) < Rare && Cost(x) < best && _speller.Knows(x));
        }

        string Sure(string s) => _speller.Sure(s) is string x && Plausible(s, Norm(x)) && !(Norm(x).EndsWith("'s") && Rarity(Norm(x)[..^2]) >= Rare) ? x : null;

        bool Plausible(string s, string l)
        {
            if (l.Any(c => !char.IsLetter(c) && c != '\'')) return false;
            int d = Distance(s, l);
            bool sameLetters = string.Concat(s.OrderBy(c => c)) == string.Concat(l.OrderBy(c => c));
            bool missesFirst = _habits != null && d == 1 && l.Length == s.Length + 1 && l.EndsWith(s, StringComparison.Ordinal) && _habits.OftenMissing.Contains(l[0]);
            if (l[0] != s[0] && !sameLetters && !missesFirst && !(d == 1 && l.Length == s.Length && Near(s[0], l[0]))) return false;
            return d <= (s.Length >= 7 ? 2 : 1) || sameLetters && d <= 3;
        }

        /// <summary>
        /// The likeliest suggestion: fewest slips first, then the commoner word. A short word that could just as well be one
        /// of several others ("pwws": paws? pews?) isn't guessed: the person is asked.
        /// </summary>
        string Closest(string s, IReadOnlyList<string> all, List<Unsure> unsure, out bool asked)
        {
            asked = false;
            if (s == "evry") return "every";      // otherwise "very", two swapped letters, looks closer
            // Windows doesn't always think of the key next door, so those words are looked up too.
            var words = all.Concat(NextDoor(s).Concat(OftenMissing(s)).Where(_speller.Knows)).Distinct();
            // "punctals" isn't "puncta's": an apostrophe is only put in for a word people use.
            words = words.Where(x => !(Norm(x).EndsWith("'s") && Rarity(Norm(x)[..^2]) >= Rare));
            var ranked = words.Select((x, i) => (Word: x, Low: Norm(x), Order: i)).Where(x => Plausible(s, x.Low))
                .Select(x => (x.Word, Score: Slip(s, x.Low) + (x.Low[0] == s[0] ? 0 : 0.05) + 0.07 * Rarity(x.Low) + 0.01 * Math.Min(x.Order, 8))).OrderBy(x => x.Score).ToList();
            // "repace" is one key from "repave", but it's far more often "replace" with a letter missing. A rare word only wins if no
            // everyday word is about as close, and Windows doesn't always list that one, so it's looked up.
            if (s.Length >= 5 && ranked.Count > 0 && Rarity(Norm(ranked[0].Word)) >= Rare)
            {
                double close = Slip(s, Norm(ranked[0].Word)) + 0.35;
                var everyday = _model.Common.Concat(Words.Everyday).Where(x => x.Length >= 5 && Math.Abs(x.Length - s.Length) <= 1 && x[0] == s[0] && Rarity(x) < Rare && Distance(s, x) <= 2 && Slip(s, x) <= close)
                    .Select(x => (Word: x, Score: Slip(s, x) + 0.07 * Rarity(x))).OrderBy(x => x.Score).FirstOrDefault(x => _speller.Knows(x.Word));
                if (everyday.Word != null) return everyday.Word;
            }
            // "rge" is one slip from "rye", but it's far more often two slips from "the".
            var far = s.Length > 4 ? new List<string>() : NextDoor(s).SelectMany(NextDoor).Distinct().Where(x => Distance(s, x) == 2 && _speller.Knows(x)).OrderBy(Rarity).ToList();
            bool veryCommon = far.Count > 0 && Rarity(far[0]) < (ranked.Count == 0 || Rarity(Norm(ranked[0].Word)) >= Rare ? 8 : 6) && (ranked.Count == 0 || 1 + 0.07 * Rarity(far[0]) < ranked[0].Score + 0.1);
            if (ranked.Count == 0 && !veryCommon) return TwoSlips(s);
            // "ypi" is "you" with two keys next door: the first letter is right, and nothing else nearly as common is that close.
            if (s.Length == 3 && ranked.All(x => Rarity(Norm(x.Word)) >= Rare))
            {
                var same = far.Where(x => x[0] == s[0]).Take(2).ToList();
                if (same.Count > 0 && Rarity(same[0]) < 6 && (same.Count == 1 || Rarity(same[1]) - Rarity(same[0]) >= 2)) return same[0];
            }
            if (s.Length <= 4 && (veryCommon || ranked.Count > 1 && ranked[1].Score - ranked[0].Score < 0.08))
            {
                asked = true;
                if (unsure.Any(u => u.Typed == s)) return null;
                // Two slips in one short word are only worth offering, never assuming.
                var near = ranked.Select(x => x.Word).Take(4);
                unsure.Add(new Unsure(s, (veryCommon ? far.Take(1).Concat(near) : near).Concat(far.Where(x => x[0] == s[0])).Distinct().Take(8).ToList()));
                return null;
            }
            return ranked[0].Word;
        }

        /// <summary>The word with one letter put in, after its first.</summary>
        static IEnumerable<string> OneMissing(string s)
        {
            for (int i = 1; i <= s.Length; i++)
                foreach (char c in Keys.Keys) yield return s.Substring(0, i) + c + s.Substring(i);
        }

        /// <summary>The word with a letter put in that this person often misses.</summary>
        static IEnumerable<string> OftenMissing(string s) => _habits == null ? Array.Empty<string>()
            : _habits.OftenMissing.ToList().SelectMany(c => Enumerable.Range(0, s.Length + 1).Select(i => s.Substring(0, i) + c + s.Substring(i)));

        /// <summary>The word with each letter in turn swapped for a key next to it.</summary>
        static IEnumerable<string> NextDoor(string s)
        {
            for (int i = 0; i < s.Length; i++)
                foreach (char c in Keys.Keys)
                    if (Near(s[i], c)) yield return s.Substring(0, i) + c + s.Substring(i + 1);
        }

        const string Rows = "qwertyuiop|asdfghjkl|zxcvbnm";
        static readonly Dictionary<char, (double X, int Y)> Keys = Rows.Split('|').SelectMany((r, y) => r.Select((c, x) => (c, X: x + new[] { 0, 0.25, 0.75 }[y], y))).ToDictionary(k => k.c, k => (k.X, k.y));

        /// <summary>The two keys touch on a QWERTY keyboard.</summary>
        internal static bool Touching(char a, char b) => Keys.TryGetValue(a, out var p) && Keys.TryGetValue(b, out var q) && a != b && Math.Abs(p.Y - q.Y) <= 1 && Math.Abs(p.X - q.X) <= (p.Y == q.Y ? 1 : 0.8);

        /// <summary>The keys touch, or this person often lands on one instead of the other.</summary>
        static bool Near(char typed, char meant) => Touching(typed, meant) || _habits != null && _habits.Usual(typed, meant);

        static bool Vowel(char c) => "aeiou".Contains(c);

        /// <summary>Like Distance, but a slip onto the next key, one vowel for another, a doubled letter or two swapped letters count for less.</summary>
        internal static double Slip(string a, string b) => SlipTable(a, b)[a.Length, b.Length];

        internal static double SwapCost(char a, char b) => a == b ? 0 : Touching(a, b) || Vowel(a) && Vowel(b) ? 0.5 : 1;
        internal static double ExtraCost(string a, int i) => i > 1 && a[i - 1] == a[i - 2] ? 0.5 : 0.8;

        internal static double[,] SlipTable(string a, string b)
        {
            var h = _habits;
            var d = new double[a.Length + 1, b.Length + 1];
            for (int i = 1; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 1; j <= b.Length; j++) d[0, j] = d[0, j - 1] + (h == null ? 1 : h.Missing(b[j - 1], 1));
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    double swap = SwapCost(a[i - 1], b[j - 1]);
                    double extra = ExtraCost(a, i), missing = j > 1 && b[j - 1] == b[j - 2] ? 0.5 : 0.8;
                    if (h != null)
                    {
                        if (swap > 0) swap = h.Instead(a[i - 1], b[j - 1], swap);
                        extra = h.Extra(a[i - 1], i > 1 && a[i - 1] == a[i - 2], extra);
                        missing = h.Missing(b[j - 1], missing);
                    }
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + extra, d[i, j - 1] + missing), d[i - 1, j - 1] + swap);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + (h == null ? 0.5 : h.Swapped(0.5)));
                }
            return d;
        }

        /// <summary>Letters added, dropped, changed or swapped with a neighbour.</summary>
        internal static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            return d[a.Length, b.Length];
        }

        // ------------------------------------------------------------------ The promise: your words stay your words

        /// <summary>
        /// True when the suggestion has exactly the typed letters and figures, in order, apart from listed spelling fixes, and
        /// every mark the person typed is still there. Works from the finished text, so a mistake above can't slip past it.
        /// </summary>
        internal static bool Check(TidyResult r)
        {
            if (string.Concat(r.Pieces.Select(p => p.Text)) != r.Text || string.Concat(r.Pieces.Select(p => p.Was)) != r.Original) return false;
            foreach (var p in r.Pieces)
            {
                switch (p.Kind)
                {
                    case ChangeKind.None: if (p.Text != p.Was) return false; break;
                    case ChangeKind.Mark: if (p.Was.Length > 0 || p.Text is not ("." or "," or "?" or " ")) return false; break;
                    case ChangeKind.Capital: if (!string.Equals(p.Text, p.Was, StringComparison.OrdinalIgnoreCase)) return false; break;
                    case ChangeKind.Apostrophe:
                        if (!string.Equals(p.Text.Replace("'", "").Replace("’", ""), p.Was, StringComparison.OrdinalIgnoreCase)) return false; break;
                    case ChangeKind.Spelling: if (p.Was.Any(char.IsWhiteSpace) || p.Text.Length > p.Was.Length + 4) return false; break;
                }
            }
            return true;
        }
    }
}
