// Punctual tests. Copyright (C) 2026 Sara Drew (jadekitten). SPDX-License-Identifier: GPL-3.0-or-later
//
// Run:  dotnet run -c Release --project tests\Punctual.Tests                (safe: sends no keys, leaves your clipboard alone)
//       dotnet run -c Release --project tests\Punctual.Tests -- --report    (also rewrites docs\accuracy.md)
//       dotnet run -c Release --project tests\Punctual.Tests -- --say "some text"

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Punctual;

static class Program
{
    static int _pass, _fail;
    static readonly List<string> Failures = new List<string>();
    static readonly WindowsSpeller Speller = new WindowsSpeller();
    static Tidier _t;

    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!args.Contains("--say") && !OwnDesktop.Here(args)) return OwnDesktop.Run(args);
        _t = new Tidier(new PunctModel(), Speller);
        if (args.Length >= 2 && args[0] == "--say")
        {
            foreach (bool sp in new[] { false, true }) { var r = _t.Tidy(args[1], new TidyOptions { Spelling = sp, UMeansI = args.Contains("--u") }); Console.WriteLine(r.Text); foreach (var u in r.Unsure) Console.WriteLine("  unsure: " + u.Typed + " " + string.Join("/", u.Choices)); }
            return 0;
        }
        string root = Root();
        // Everything runs, unless "--half 1" or "--half 2" is given, so the two halves can run side by side.
        int h = Array.IndexOf(args, "--half");
        string half = h >= 0 ? args[h + 1] : "";
        if (half != "2")
        {
            Section("Rules"); Rules();
            Section("Spelling"); Spelling();
            Section("Taking text and putting it back (pretend computer, no keys sent)"); Grabbing();
            Section("Accuracy hasn't dropped"); AccuracyFloor(root, args.Contains("--report"));
            Section("Privacy and licences"); Privacy();
        }
        if (half != "1")
        {
            Section("Your words stay your words"); Promise();
            Section("Random typing: nothing is ever lost or added"); Fuzz();
            Section("Real text boxes through Windows' accessibility interface (own off-screen window, no keys sent)"); RealBoxes();
            Section("Help"); HelpTests(root);
            Section("The real Punctual window, through UI Automation (off-screen, nothing sent)"); Ui();
        }
        Console.WriteLine();
        Console.WriteLine($"{_pass} passed, {_fail} failed.");
        foreach (var f in Failures) Console.WriteLine("  FAILED: " + f);
        return _fail == 0 ? 0 : 1;
    }

    static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Punctual.csproj"))) d = d.Parent;
        return d.FullName;
    }

    static void Section(string name) { Console.WriteLine(); Console.WriteLine("== " + name); }
    static void Check(bool ok, string what)
    {
        if (ok) { _pass++; Console.WriteLine("  ok    " + what); } else { _fail++; Failures.Add(what); Console.WriteLine("  FAIL  " + what); }
    }
    static string Show(string s) => s?.Replace("\r", "\\r").Replace("\n", "\\n") ?? "(null)";
    static void Eq(string got, string want, string what) => Check(got == want, got == want ? $"{what}: {Show(got)}" : $"{what} (got {Show(got)}, wanted {Show(want)})");
    static string Tidy(string s, bool spelling = false, bool endStop = true, params string[] mine) => _t.Tidy(s, new TidyOptions { Spelling = spelling, EndStop = endStop, MyWords = mine }).Text;
    static string Letters(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    // ------------------------------------------------------------------ Engine

    static void Promise()
    {
        foreach (var s in new[] { "", "   ", "\r\n\r\n", "😊", "...", "?!", "-", "123", "https://example.com/A?b=C&d=e" })
            Eq(Tidy(s), s, "left alone");
        Eq(Tidy("Hello.  Two spaces stay.\r\n\r\n\tAnd tabs."), "Hello.  Two spaces stay.\r\n\r\n\tAnd tabs.", "spacing and line breaks are kept exactly");
        Eq(Tidy("one line here\r\nand another one there"), Tidy("one line here\nand another one there").Replace("\n", "\r\n"), "Windows line breaks stay Windows line breaks");
        string longText = string.Concat(Enumerable.Repeat("i went to the shop and then i came home because it was raining ", 60));
        var r = _t.Tidy(longText, new TidyOptions());
        Check(Letters(r.Text) == Letters(longText) && r.Changed, $"a long message ({longText.Length} characters) keeps every word");
        Check(!_t.Tidy(new string('a', Tidier.MaxLength + 1), new TidyOptions()).Changed, "text over the limit is left alone");
        foreach (var s in new[] { "je ne sais pas ce que tu veux dire", "привет как дела", "你好 今天 天气 很好", "ich komme morgen später" })
            Check(Letters(Tidy(s)) == Letters(s), "another language: letters untouched: " + Tidy(s));

        // A broken model that shouts "comma, capital" at everything, or random things, still can't change a word.
        var bad = new Tidier(new BadModel(), Speller);
        foreach (var s in new[] { "please leave my words alone thank you", "the cat sat on the mat and then it left" })
        {
            var x = bad.Tidy(s, new TidyOptions());
            Check(Letters(x.Text) == Letters(s) && x.Text.Replace(",", "").Replace(".", "").Replace("?", "").Length == s.Length, "even a broken model can't change words: " + x.Text);
        }
        TidyResult Fake(string text, params Piece[] p) => new TidyResult { Original = string.Concat(p.Select(q => q.Was)), Text = text, Pieces = p };
        Check(!Tidier.Check(Fake("hello there", new Piece("hello there", ChangeKind.None, "hello"))), "the final check refuses an added word");
        Check(!Tidier.Check(Fake("goodbye", new Piece("goodbye", ChangeKind.Capital, "hello"))), "…a changed word");
        Check(!Tidier.Check(Fake("", new Piece("", ChangeKind.Mark, "!"))), "…a removed mark");
        Check(Tidier.Check(Fake("Hello.", new Piece("Hello", ChangeKind.Capital, "hello"), new Piece(".", ChangeKind.Mark, ""))), "…and lets an honest one through");
    }

    sealed class BadModel : IPunctModel
    {
        readonly Random _r = new Random(5);
        public WordHint[] Hints(IReadOnlyList<string> w) => w.Select(_ => new WordHint(Enumerable.Range(0, 4).Select(i => (float)_r.NextDouble() * 20).ToArray(), Enumerable.Range(0, 4).Select(i => (float)_r.NextDouble() * 20).ToArray())).ToArray();
    }

    static void Rules()
    {
        Eq(Tidy("i’m sure thats right, dont worry"), "I’m sure that’s right, don’t worry.", "curly apostrophes stay curly");
        Eq(Tidy("see you later", endStop: false), "See you later", "last full stop switched off");
        Eq(Tidy("are you there", endStop: false), "Are you there?", "…question marks still suggested");
        Eq(Tidy("my friend aoife likes ebay", false, true, "Aoife", "eBay"), "My friend Aoife likes eBay.", "My words sets the capitals");
        Eq(Tidy("this is aoife's coat", false, true, "Aoife"), "This is Aoife's coat.", "…with 's too");
        Eq(Tidy("SHE SAID NO"), "SHE SAID NO.", "text in capitals keeps them");
        Eq(Tidy("the code is AB12-cd and the site is www.example.com ok"), Tidy("the code is AB12-cd and the site is www.example.com ok"), "codes and links");
        Check(Tidy("go to www.example.com/a_b?c=1 and log in").Contains("www.example.com/a_b?c=1"), "a link in the middle is untouched");
        Check(Tidy("ask @sam_b about #lunch").Contains("@sam_b") && Tidy("ask @sam_b about #lunch").Contains("#lunch"), "@names and #tags are untouched");
        Eq(Tidy("dear mrs jones\nthank you for the cake\nbest wishes\nsara"), "Dear Mrs Jones,\nThank you for the cake.\nBest wishes,\nSara", "a letter: greeting, sign-off and name");
        Check(!Tidy("its bark was loud").Contains("It's"), "its bark: no apostrophe");
        Check(!Tidy("we were ill but well be fine").Contains('\''), "were, ill and well are left when they're unclear");
        Eq(Tidy(Tidy("i cant make it on monday can we do wednesday instead")), "I can't make it on Monday. Can we do Wednesday instead?", "tidying twice changes nothing more");
        var r = _t.Tidy("i dont know", new TidyOptions());
        Eq(r.Summary(), "Added or changed: 1 punctuation mark, 1 capital, 1 apostrophe.", "summary");
    }

    static void Spelling()
    {
        Check(Speller.Available, "Windows' English spell checker is here: " + string.Join(", ", Speller.Languages));
        Check(!Tidy("i definately know").Contains("definitely"), "spelling off: a misspelling is left alone");
        Eq(Tidy("i definately know", true), "I definitely know.", "spelling on");
        Eq(Tidy("Teh shop", true), "The shop.", "a capital at the start is kept");
        foreach (var w in "colour favourite realise organised centre theatre grey travelled cancelled programme tyre cheque jewellery catalogue licence practise apologise analyse mould pyjamas mum".Split(' '))
            if (!Tidy("the " + w + " here", true).Contains(w)) Check(false, "British spelling changed: " + w);
        Check(true, "British spellings are left alone");
        Eq(Tidy("we had jollof with zxqvbn", true, true, "jollof"), "We had jollof with zxqvbn.", "unknown words with no close match are left");
        Check(Tidy("email bobb@exmaple.com", true).Contains("bobb@exmaple.com"), "addresses are never respelled");
        Check(Tidy("im gonna brb lol", true).ToLower().Contains("gonna brb"), "slang isn't respelled");
        Eq(Tidy("i asked maripisa about it", true, true, "Mariposa"), "I asked Mariposa about it.", "a slip in one of My words is corrected");
        Eq(Tidy("the item(s) are here"), "The item(s) are here.", "item(s) stays one word");
        var un = _t.Tidy("she pwws a lot", new TidyOptions { Spelling = true });
        Check(un.Text.Contains("pwws") && un.Unsure.Count == 1 && un.Unsure[0].Choices.Contains("paws"), "a short word that could be several is left, and asked about: " + string.Join("/", un.Unsure.SelectMany(u => u.Choices)));
        Eq(_t.Tidy("she pwws a lot", new TidyOptions { Spelling = true, Picks = new Dictionary<string, string> { ["pwws"] = "paws" } }).Text, "She paws a lot.", "…and the choice is used");
        Check(Tidy("use a pc brcause it is faster").Contains("PC brcause"), "PC in capitals, and a slip isn't taken for a name");
        Check(Tidy("mind the step, see i painted it", true).Contains(", see"), "no capital straight after a comma for an ordinary word");
        Check(_t.Tidy("the cake is not dine yet", new TidyOptions { Spelling = true }).Unsure.Any(u => u.RealWord && u.Choices[0] == "done"), "dine is left, but done is offered");
        Check(_t.Tidy("i saw rge cat", new TidyOptions { Spelling = true }).Unsure.Any(u => u.Choices[0] == "the"), "rge: the is offered first");
        Check(_t.Tidy("u'll let you know", new TidyOptions { Spelling = true }).Unsure.Any(u => u.Choices.SequenceEqual(new[] { "I'll", "you'll" })), "u'll let you: asks I'll or you'll");
        string U(string s, bool sp = false) => _t.Tidy(s, new TidyOptions { UMeansI = true, Spelling = sp }).Text;
        Eq(U("u think u'll go home"), "I think I'll go home.", "u means I, when switched on");
        Check(U("i never type u on its own").Contains("type u on"), "…or when it's about the letter");
        Eq(U("we did a u turn"), "We did a u turn.", "…but not in a u turn");
        Check(Tidy("i think u know", true).Contains(" u know"), "u is left alone when it's off");
        Eq(Tidy("we want tp go", true), "We want to go.", "tp is to");
        Eq(Tidy("the cat has it's own bed", true), "The cat has its own bed.", "it's own");
        Eq(Tidy("the tap diesn't drip now", true), "The tap doesn't drip now.", "a slip inside a contraction");
        Eq(Tidy("the bus diesnt stop here", true), "The bus doesn't stop here.", "…and with no apostrophe");
        Check(!Tidy("we didnt wabt that").Contains("WABT"), "a slip isn't taken for initials");
        var nw = _t.Tidy("a nw example", new TidyOptions { Spelling = true });
        Check(nw.Text.Contains(" nw ") && nw.Unsure.Any(u => u.Choices.Contains("new")), "nw: new is offered: " + string.Join("/", nw.Unsure.SelectMany(u => u.Choices)));
        foreach (var x in new[] { "adhd", "nhs", "itv", "bbc", "nasa", "ptsd", "fbi", "hiv", "mri" })
            foreach (var f in new[] { "ask them about {0} today", "my {0} letter came", "i read about {0}" })
                Check(Tidy(string.Format(f, x), true).Contains(x.ToUpperInvariant()), "initials aren't respelled: " + Tidy(string.Format(f, x), true));
        Eq(Tidy("the cat looks haooy today", true), "The cat looks happy today.", "two slips in an everyday word");
        Check(Tidy("the cat is so haooy").Contains(" haooy"), "…and it isn't taken for a name");
        foreach (var x in new[] { "zofia", "oisin", "sioned", "saoirse", "niamh", "yusuf", "ngozi", "emma", "maya", "tina", "blenkin", "tarrow" })
        {
            string got = Tidy($"i met {x} at the shop yesterday", true);
            Check(got.ToLowerInvariant().Contains($"met {x} at"), "a name is never respelled without asking: " + got);
        }
        var ak = _t.Tidy("he sang akibe on stage", new TidyOptions { Spelling = true });
        Check(ak.Text.Contains(" akibe ") && ak.Unsure.Any(u => u.Choices.Contains("alone")), "three slips: alone is offered, not assumed: " + string.Join("/", ak.Unsure.SelectMany(u => u.Choices)));
        Check(Tidy("jish likes tea", true) == "Josh likes tea.", "a slip in a common name");
        foreach (var (a, b) in new[] { ("i sat inthe garden witha friend", "I sat in the garden with a friend."), ("we need anroi form", "We need an ROI form."), ("i need tosee the doctor abouta letter", "I need to see the doctor about a letter."), ("please adress it to me", "Please address it to me.") })
            Eq(Tidy(a, true), b, "a missing space");
        Check(_t.Tidy("i sat on the lamp", new TidyOptions { Spelling = true }).Unsure.Count == 0, "everyday words aren't asked about");
        var foc = _t.Tidy("yes and np, the foc is late", new TidyOptions { Spelling = true });
        Check(foc.Unsure.Any(u => u.Typed == "foc" && u.Choices.Contains("doc")) && foc.Unsure.Any(u => u.Typed == "np" && u.Choices[0] == "no"), "foc: doc is offered; and np: no is offered: " + string.Join("/", foc.Unsure.SelectMany(u => u.Choices)));
        Eq(_t.Tidy("yes and np", new TidyOptions { Spelling = true, Picks = new Dictionary<string, string> { ["np"] = "no" } }).Text.Replace(",", ""), "Yes and no.", "…and np can be swapped");
        Check(_t.Tidy("np thanks", new TidyOptions { Spelling = true }).Unsure.Count == 0 && !Tidy("the foc is late").Contains("FOC"), "np on its own is left alone, and foc isn't initials");
        Eq(Tidy("it is i painted it lol"), "It is. I painted it lol.", "a short answer, then a sentence, and lol stays with it");
        Eq(Tidy("yes he did i saw him").Replace(",", ""), "Yes he did. I saw him.", "yes he did");
        Eq(Tidy("it is i who called"), "It is I who called.", "it is I who…");
        Eq(Tidy("i loved it\\", true), "I loved it.", "a stray \\ beside Enter");
        Eq(Tidy("i loved it\\").Contains("\\") ? "kept" : "gone", "kept", "…stays when spelling is off");
        Check(_t.Tidy("the shop is sill open", new TidyOptions { Spelling = true }).Unsure.Any(u => u.Choices.Contains("still")) && _t.Tidy("it's on the window sill", new TidyOptions { Spelling = true }).Unsure.Count == 0, "sill: still is offered, but not for a window sill");
        Eq(Tidy("he is im the kitchen", true), "He is in the kitchen.", "im for in");
        Eq(Tidy("im in the kitchen", true), "I'm in the kitchen.", "…but usually it's I'm");
        Eq(Tidy("put it om the table", true), "Put it on the table.", "om for on");
        Eq(Tidy("is iy just me?", true), "Is it just me?", "iy for it");
        var real = _t.Tidy("I tried it bur rgen gave up, there was one ,pre step.", new TidyOptions { Spelling = true });
        Check(real.Unsure.Any(u => u.Typed == "bur" && u.Choices.Contains("but")) && real.Unsure.Any(u => u.Choices.Contains("then")) && real.Unsure.Any(u => u.Typed == ",pre" && u.Choices.Contains("more")), "bur, rgen and ,pre: but, then and more are offered: " + string.Join("/", real.Unsure.SelectMany(u => u.Choices)));
        Eq(_t.Tidy("There was one ,pre step.", new TidyOptions { Spelling = true, Picks = new Dictionary<string, string> { [",pre"] = "more" } }).Text, "There was one more step.", "…and picking more replaces the comma too");
        Eq(_t.Tidy("I use NotePaf daily.", new TidyOptions { Spelling = true, MyWords = new[] { "NotePad" } }).Text, "I use NotePad daily.", "a slip in one of My words with capitals inside");
        Eq(Tidy("I went home I was tired."), "I went home. I was tired.", "one full stop missing in text that's already punctuated");
        foreach (var x in new[] { "As far as I know I did.", "The person I met said I could go when I want.", "He said I could.", "I think I know what I want.", "Last night I slept.", "I know I can and I will.", "It was the only thing I had when I left." })
            Eq(Tidy(x), x, "already right, so left alone");
        var none = new Tidier(new PunctModel(), new NoSpeller());
        Eq(none.Tidy("i saw teh dog on friday", new TidyOptions { Spelling = true }).Text, "I saw teh dog on Friday.", "no spell checker in Windows: everything else still works");
    }

    static void Fuzz()
    {
        var rnd = new Random(42);
        string[] bits = { "i", "im", "dont", "hello", "Sam", "london", "its", "ill", "id", "lets", "?", "!", "...", ",", "-", "(ok)", "\"yes\"", "😊", "\n", "\r\n", "- ", "3pm", "£4.50", "a@b.com", "U.S.", "what", "are", "you", "teh", "the", "and", "  ", "\t", "e.g.", "NASA", "it’s", "'", "…", "1.", "wow!!", "x" };
        int bad = 0, changed = 0, n = 1500;
        for (int k = 0; k < n; k++)
        {
            string s = string.Join(rnd.Next(4) == 0 ? "" : " ", Enumerable.Range(0, rnd.Next(1, 14)).Select(_ => bits[rnd.Next(bits.Length)]));
            var r = _t.Tidy(s, new TidyOptions { EndStop = rnd.Next(2) == 0 });
            string strip(string x) => string.Concat(x.Where(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))).ToLowerInvariant();
            int Marks(string x, char c) => x.Count(q => q == c);
            bool ok = strip(r.Text) == strip(s) && ".,?!'\"-()…😊".All(c => Marks(r.Text, c) >= Marks(s, c)) && Marks(r.Text, '!') == Marks(s, '!');
            if (!ok && bad++ < 5) Console.WriteLine("        " + Show(s) + "  →  " + Show(r.Text));
            if (r.Changed) changed++;
        }
        Check(bad == 0, $"{n} random messages: every letter, space and mark kept ({changed} got suggestions)");
    }

    // ------------------------------------------------------------------ A pretend computer

    sealed class FakeDesk : IDesk
    {
        public string Doc = ""; public int A, Z;                   // the text box and its selection
        public string Clip = "holiday photos"; uint _ver = 1;
        public bool Password, Shares = true, Admin, Command, Gone, ReadOnlyBox, CopiesLine, ClipBusy;
        public readonly List<string> Log = new List<string>();
        public Action OnReturn;

        public IntPtr Foreground() => (IntPtr)7;
        public bool BringBack(IntPtr w) { OnReturn?.Invoke(); return !Gone; }
        public bool AboveUs(IntPtr w) => Admin;
        public bool IsCommandWindow(IntPtr w) => Command;
        public void WaitForKeysUp() { }
        public void Wait(int ms) { }
        public ITextField Focused() => new Field(this);
        public void PressCtrl(char k)
        {
            Log.Add("Ctrl+" + k);
            if (k == 'C' && !Password && Z > A) { Clip = Doc.Substring(A, Z - A); _ver++; }
            else if (k == 'C' && CopiesLine) { Clip = Doc + "\r\n"; _ver++; }
            if (k == 'V') { string c = Clip.Replace("\r\n", "\n"); Doc = Doc.Substring(0, A) + c + Doc.Substring(Z); A = Z = A + c.Length; }
        }
        public uint ClipboardVersion() => _ver;
        public string ReadClipboard() => Clip;
        public object SaveClipboard() => ClipBusy ? null : Clip;
        public void SetClipboard(string t) { Clip = t; _ver++; }
        public void RestoreClipboard(object o) { Clip = (string)o; _ver++; }

        sealed class Field : ITextField
        {
            readonly FakeDesk _d; public Field(FakeDesk d) => _d = d;
            public bool IsPassword => _d.Password;
            public bool HasText => _d.Shares && !_d.Password;
            public ITextSpan Selection() => new Span(_d, _d.A, _d.Z);
            public ITextSpan Whole() => new Span(_d, 0, _d.Doc.Length);
            public ITextSpan Paragraph()
            {
                int a = _d.A == 0 ? 0 : _d.Doc.LastIndexOf('\n', _d.A - 1) + 1, z = _d.Doc.IndexOf('\n', _d.A);
                return new Span(_d, a, z < 0 ? _d.Doc.Length : z);
            }
            public ITextSpan Find(string t) { int i = _d.Doc.LastIndexOf(t, StringComparison.Ordinal); return i < 0 ? null : new Span(_d, i, i + t.Length); }
        }
        sealed class Span : ITextSpan
        {
            readonly FakeDesk _d; readonly int _a, _z;
            public Span(FakeDesk d, int a, int z) { _d = d; _a = a; _z = z; }
            public string Text => _z <= _d.Doc.Length ? _d.Doc.Substring(_a, _z - _a) : "";
            public void Select() { _d.A = _a; _d.Z = _z; }
            public Rect Where => Rect.Empty;
            public bool ReadOnly => _d.ReadOnlyBox;
        }
    }

    static void Grabbing()
    {
        var d = new FakeDesk { Doc = "first line\nhow are you\nlast line", A = 14, Z = 14 };
        var g = new TextGrabber(d).Grab(false);
        Eq(g.Target?.Text, "how are you", "with nothing selected: the paragraph the cursor is in");
        Check(d.Log.Count == 0, "reading it pressed no keys and didn't touch the clipboard");
        Check(d.Doc == "first line\nhow are you\nlast line", "asking changes nothing by itself");
        Check(g.Target.Replace("How are you?") == null, "accepting works");
        Eq(d.Doc, "first line\nHow are you?\nlast line", "…only that paragraph changed");
        Eq(d.Clip, "holiday photos", "…the clipboard is back as it was");
        Check(g.Target.Undo() == null, "undo works");
        Eq(d.Doc, "first line\nhow are you\nlast line", "…and brings back exactly what was typed");
        Eq(d.Clip, "holiday photos", "…clipboard still as it was");
        Check(g.Target.Undo() != null, "undoing twice does nothing, and says so");

        g = new TextGrabber(d).Grab(true);
        Eq(g.Target?.Text, d.Doc, "“everything in the box” takes it all");
        d.A = 0; d.Z = 5;
        Eq(new TextGrabber(d).Grab(true).Target?.Text, "first", "a selection always wins");

        d = new FakeDesk { Doc = "how are you" };
        g = new TextGrabber(d).Grab(false);
        d.OnReturn = () => d.Doc = "how are they";
        Check(g.Target.Replace("How are you?") != null && d.Doc == "how are they" && !d.Log.Contains("Ctrl+V"), "if the text changed meanwhile, it's left alone");

        d = new FakeDesk { Doc = "how are you" };
        g = new TextGrabber(d).Grab(false);
        g.Target.Replace("How are you?");
        d.Doc += " i am fine"; d.A = d.Z = d.Doc.Length;
        Check(g.Target.Undo() == null, "undo after typing on");
        Eq(d.Doc, "how are you i am fine", "…keeps what was typed since");
        g = new TextGrabber(d).Grab(false); g.Target.Replace("x y z"); d.Doc = "all new"; d.A = d.Z = 0;
        Check(g.Target.Undo() is string && d.Doc == "all new", "undo with the text gone: nothing touched, and it says why");

        d = new FakeDesk { Doc = "hunter2", Password = true, A = 0, Z = 7 };
        g = new TextGrabber(d).Grab(false);
        Check(g.Target == null && g.Problem == TextGrabber.PasswordProblem && d.Log.Count == 0, "a password box: not read, no keys, clipboard untouched");
        d = new FakeDesk { Doc = "hunter2", Password = true, Shares = false, A = 0, Z = 7 };
        Check(new TextGrabber(d).Grab(true).Target == null && d.Log.Count == 0, "…also when the app doesn't share its text");
        d = new FakeDesk { Doc = "how are you" };
        g = new TextGrabber(d).Grab(false); d.Password = true;
        Check(g.Target.Replace("How are you?") == TextGrabber.PasswordProblem && !d.Log.Contains("Ctrl+V"), "focus moved to a password box: nothing is pasted into it");

        d = new FakeDesk { Doc = "say how are you now", Shares = false, A = 4, Z = 15 };
        g = new TextGrabber(d).Grab(false);
        Eq(g.Target?.Text, "how are you", "an app that doesn't share its text: the selection, by Ctrl+C");
        Eq(d.Clip, "holiday photos", "…clipboard put back");
        Check(g.Target.Replace("How are you?") == null, "…accept works there too");
        Eq(d.Doc, "say How are you? now", "…in the right place");
        Eq(d.Clip, "holiday photos", "…clipboard put back again");
        Check(g.Target.Undo().Contains("Ctrl+Z"), "…undo there says to use Ctrl+Z");
        d = new FakeDesk { Doc = "say how are you now", Shares = false, A = 4, Z = 15 };
        g = new TextGrabber(d).Grab(false); d.OnReturn = () => d.Z = d.A;
        Check(g.Target.Replace("How are you?") != null && !d.Log.Contains("Ctrl+V"), "…if the selection was lost, nothing is pasted");
        d = new FakeDesk { Doc = "how are you", Shares = false };
        Check(new TextGrabber(d).Grab(false).Problem == TextGrabber.SelectFirst && d.Clip == "holiday photos", "…with nothing selected, it asks you to select first");
        d.CopiesLine = true;
        Check(new TextGrabber(d).Grab(false).Target == null && d.Clip == "holiday photos", "…an editor that copies the whole line isn't trusted");

        d = new FakeDesk { Doc = "rm files", Command = true };
        Check(new TextGrabber(d).Grab(false).Target == null && d.Log.Count == 0, "command windows: no Ctrl+C is ever sent");
        d = new FakeDesk { Doc = "hello", Admin = true };
        Check(new TextGrabber(d).Grab(false).Problem.Contains("administrator") && d.Log.Count == 0, "programs run as administrator: says why");
        d = new FakeDesk { Doc = "look \uFFFC nice" };
        Check(new TextGrabber(d).Grab(false).Problem?.Contains("picture") == true, "a picture in the text: stops rather than lose it");
        d = new FakeDesk { Doc = "" };
        Check(new TextGrabber(d).Grab(false).Problem?.Contains("no text") == true, "an empty box: says so");
        d = new FakeDesk { Doc = new string('a', Tidier.MaxLength + 1) };
        Check(new TextGrabber(d).Grab(false).Problem?.Contains("a lot of text") == true, "too much text: says so");
        d = new FakeDesk { Doc = "how are you", ReadOnlyBox = true };
        Check(new TextGrabber(d).Grab(false).Target?.CanReplace == false, "text that can't be edited: offers Copy only");
        d = new FakeDesk { Doc = "how are you" };
        g = new TextGrabber(d).Grab(false); d.Gone = true;
        Check(g.Target.Replace("How are you?") != null && d.Doc == "how are you" && d.Log.Count == 0, "the app has closed: nothing happens, and it says so");
        d = new FakeDesk { Doc = "how are you" };
        g = new TextGrabber(d).Grab(false); d.ClipBusy = true;
        Check(g.Target.Replace("How are you?").Contains("clipboard") && d.Doc == "how are you" && d.Clip == "holiday photos", "clipboard in use elsewhere: nothing is risked");
    }

    // ------------------------------------------------------------------ Real text boxes

    static void RealBoxes()
    {
        IntPtr handle = IntPtr.Zero;
        System.Windows.Threading.Dispatcher disp = null;
        TextBox box = null;
        using var ready = new ManualResetEventSlim();
        var th = new Thread(() =>
        {
            box = new TextBox { AcceptsReturn = true, Text = "one two\r\nhow are you\r\nbye" };
            AutomationProperties.SetAutomationId(box, "box");
            var pw = new PasswordBox { Password = "not-a-real-password" };
            AutomationProperties.SetAutomationId(pw, "pw");
            var rich = new RichTextBox();
            rich.Document.Blocks.Clear();
            rich.Document.Blocks.Add(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("rich text here")));
            rich.Document.Blocks.Add(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("second part")));
            AutomationProperties.SetAutomationId(rich, "rich");
            var w = new Window { Left = -20000, Top = 0, Width = 400, Height = 300, ShowActivated = false, ShowInTaskbar = false, Content = new StackPanel { Children = { box, pw, rich } } };
            w.Loaded += (_, __) => { box.CaretIndex = 12; handle = new System.Windows.Interop.WindowInteropHelper(w).Handle; ready.Set(); };
            w.Show();
            disp = w.Dispatcher;
            System.Windows.Threading.Dispatcher.Run();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        ready.Wait(10000);
        try
        {
            var win = AutomationElement.FromHandle(handle);
            AutomationElement Find(string id) => win.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            var f = new UiaField(Find("box"));
            Eq(f.Paragraph()?.Text, "how are you", "the paragraph under the cursor, without its line break");
            Check(TextGrabber.SameText(f.Whole()?.Text, "one two\nhow are you\nbye"), "the whole box");
            var span = f.Paragraph();
            span.Select();
            Eq(f.Selection()?.Text, "how are you", "it can be selected again exactly");
            Eq(disp.Invoke(() => box.SelectedText), "how are you", "…the box agrees");
            Check(!span.ReadOnly, "an editable box isn't read-only");
            Eq(f.Find("bye")?.Text, "bye", "text can be found again for undo");
            Check(f.Find("not there") == null, "text that isn't there isn't found");
            var p = new UiaField(Find("pw"));
            Check(p.IsPassword && !p.HasText, "a real password box is recognised, and its text isn't touched");
            var r = new UiaField(Find("rich"));
            Eq(r.Paragraph()?.Text, "rich text here", "a rich text box: the paragraph");
        }
        finally { disp?.InvokeShutdown(); }
    }

    // ------------------------------------------------------------------ Accuracy

    static void AccuracyFloor(string root, bool report)
    {
        string dir = Path.Combine(root, "tests", "accuracy");
        var md = new StringBuilder();
        void Set(string file, string title, bool spell, int floor)
        {
            var (ok, n, words) = Accuracy.Run(Path.Combine(dir, file + ".txt"), _t, new TidyOptions { Spelling = spell }, md, title);
            Check(ok >= floor && words == 0, $"{title}: {ok} of {n} exactly right (at least {floor} expected), {words} with a changed word");
        }
        Set("messages-final", "Longer messages, final set", false, 22);
        Set("heldout", "Short sentences, held back at first", false, 91);
        Set("spelling-heldout", "Spelling, held back", true, 14);
        Set("dev", "Short sentences used while building", false, 93);
        Set("messages-dev", "Longer messages used while building", false, 14);
        Set("spelling-dev", "Spelling used while building", true, 13);
        Set("slips-heldout", "Slips onto neighbouring keys, first set", true, 10);
        Set("slips-random", "Slips made by a program", true, 19);
        Set("slips-random2", "More slips made by a program", true, 23);
        int asks = Accuracy.Load(Path.Combine(dir, "heldout.txt")).Concat(Accuracy.Load(Path.Combine(dir, "messages-final.txt"))).Sum(c => { var u = _t.Tidy(c.Typed, new TidyOptions { Spelling = true }).Unsure; foreach (var x in u) Console.WriteLine("        asked: " + x.Typed + " " + string.Join("/", x.Choices)); return u.Count; });
        Check(asks <= 6, $"it rarely asks about words that are right: {asks} times in 128 messages");
        Set("slips-dev", "Slips onto neighbouring keys, used while building", true, 6);
        if (report) File.WriteAllText(Path.Combine(root, "docs", "accuracy.md"), File.ReadAllText(Path.Combine(dir, "report-intro.md")) + md);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) Tidy("hi sam thanks for the lift yesterday it really helped are you free on friday " + i);
        Check(sw.ElapsedMilliseconds / 20 < 500, $"a short message takes about {sw.ElapsedMilliseconds / 20} ms");
    }

    // ------------------------------------------------------------------ Privacy, help

    static void Privacy()
    {
        var asm = typeof(Tidier).Assembly;
        var net = asm.GetReferencedAssemblies().Where(a => a.Name.StartsWith("System.Net") || a.Name.Contains("WebRequest") || a.Name.Contains("Sockets")).ToList();
        Check(net.Count == 0, "Punctual's own code uses no networking at all");
        var native = asm.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).Where(m => m.Attributes.HasFlag(MethodAttributes.PinvokeImpl)).Select(m => m.Name).ToList();
        string src = File.ReadAllText(Path.Combine(Root(), "PunctModel.cs"));
        int off = src.IndexOf("OrtEnv.Instance().DisableTelemetryEvents();"), use = src.IndexOf("new InferenceSession(");
        bool once = Directory.GetFiles(Root(), "*.cs").Sum(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"new InferenceSession\(").Count) == 1;
        Check(off > 0 && off < use && once, "ONNX Runtime's usage reporting is switched off before it's used");
        Check(!native.Any(n => n.Contains("Hook")), "it has no keyboard hook, so it can't watch typing");
        foreach (var n in new[] { "Punctual.LICENSE", "Punctual.THIRDPARTY", "Punctual.ORTNOTICES" }) Check(asm.GetManifestResourceStream(n)?.Length > 5000, n + " is inside the app");
    }

    static void HelpTests(string root)
    {
        string xaml = File.ReadAllText(Path.Combine(root, "MainWindow.xaml"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xaml, "Help\\.Topic=\"([^\"]+)\""))
            if (!HelpContent.Topics.Any(t => t.Id == m.Groups[1].Value)) Check(false, "missing help topic " + m.Groups[1].Value);
        Check(HelpContent.Topics.Select(t => t.Id).Distinct().Count() == HelpContent.Topics.Length, "help topics are complete and unique");
        foreach (var file in new[] { "MainWindow.xaml", "OfferWindow.xaml" })
        {
            var bare = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, file)), "<(Button|CheckBox|TextBox)\\s[^>]*>").Where(m => !m.Value.Contains("ToolTip=")).Select(m => m.Value).ToList();
            Check(bare.Count == 0, $"every control in {file} has a tooltip" + (bare.Count > 0 ? ": " + bare[0] : ""));
        }
        string guide = Path.Combine(root, "docs", "HELP.md");
        Check(File.Exists(guide) && File.ReadAllText(guide).Replace("\r\n", "\n") == Help.ToMarkdown(HelpContent.App, HelpContent.Intro, HelpContent.Topics).Replace("\r\n", "\n"), "docs/HELP.md matches the help in the app");
    }

    // ------------------------------------------------------------------ The real window

    static void Ui()
    {
        string scratch = Path.Combine(Path.GetTempPath(), "Punctual-tests-" + Environment.ProcessId);
        Directory.CreateDirectory(scratch);
        string exe = Path.Combine(AppContext.BaseDirectory, "Punctual.exe");
        var psi = new ProcessStartInfo(exe, "--test") { UseShellExecute = false };
        psi.Environment["PUNCTUAL_SETTINGS_DIR"] = scratch;
        var p = Process.Start(psi);
        try
        {
            // A window found the moment it appears may not have its contents yet, so wait for those too.
            AutomationElement Top(string title) => Wait(() => Now(title, p) is { } w && w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)) != null ? w : null);
            AutomationElement In(AutomationElement w, string id) => Wait(() => w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)));
            void Click(AutomationElement e) => ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            string Value(AutomationElement e) => ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            void SetValue(AutomationElement e, string v) => ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).SetValue(v);
            void Toggle(AutomationElement e) => ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Toggle();

            var main = Top("Punctual");
            Check(main != null, "the window opens");
            var box = In(main, "TryBox");
            SetValue(box, "are you free on friday");
            Click(In(main, "TidyButton"));
            var offer = Top("Punctual suggests");
            Check(offer != null, "Tidy this opens the offer");
            Check(In(offer, "Suggestion").Current.Name.EndsWith("Are you free on Friday?"), "…with the suggestion, readable by screen readers: " + In(offer, "Suggestion").Current.Name);
            Eq(Value(box), "are you free on friday", "…and nothing has changed yet");
            Click(In(offer, "KeepButton"));
            Check(Gone(() => Now("Punctual suggests", p)), "Keep mine closes it");
            Eq(Value(box), "are you free on friday", "…and leaves the text");

            Click(In(main, "TidyButton"));
            Click(In(Top("Punctual suggests"), "UseButton"));
            Wait(() => Value(box) == "Are you free on Friday?" ? "" : null);
            Eq(Value(box), "Are you free on Friday?", "Use this puts it in");
            var bar = Top("Punctual: undo");
            Check(bar != null, "the Undo bar appears");
            Click(Wait(() => bar.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Undo"))));
            Wait(() => Value(box) == "are you free on friday" ? "" : null);
            Eq(Value(box), "are you free on friday", "Undo brings the words back");

            Click(In(main, "TidyButton")); Click(In(Top("Punctual suggests"), "UseButton"));
            Wait(() => Value(box) == "Are you free on Friday?" ? "" : null);
            Click(In(main, "TidyButton"));
            var again = Top("Punctual suggests");
            Click(In(again, "UndoButton"));
            Wait(() => Value(box) == "are you free on friday" ? "" : null);
            Eq(Value(box), "are you free on friday", "asking again offers Put my words back, and it works");

            SetValue(box, "i definately agree");
            Click(In(main, "TidyButton"));
            offer = Top("Punctual suggests");
            string before = In(offer, "Suggestion").Current.Name;
            Toggle(In(offer, "SpellingSwitch"));
            Wait(() => In(offer, "Suggestion").Current.Name != before ? "" : null);
            Check(before.EndsWith("I definately agree.") && In(offer, "Suggestion").Current.Name.EndsWith("I definitely agree."), "switching spelling on in the offer updates it straight away");
            Click(In(offer, "KeepButton"));
            SetValue(box, "She pwws a lot.");
            Click(In(main, "TidyButton"));
            offer = Top("Punctual suggests");
            var pick = Wait(() => offer.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "paws, in place of pwws")));
            Check(pick != null, "a word it isn't sure of gets a button for each choice");
            Click(pick);
            Wait(() => In(offer, "Suggestion").Current.Name.EndsWith("She paws a lot.") ? "" : null);
            Click(In(offer, "UseButton"));
            Wait(() => Value(box) == "She paws a lot." ? "" : null);
            Eq(Value(box), "She paws a lot.", "…and clicking one puts that word in");
            SetValue(box, "i definitely agree");
            Click(In(main, "TidyButton"));
            offer = Top("Punctual suggests");
            Click(In(offer, "EditButton"));
            SetValue(In(offer, "Editor"), "I definitely agree!");
            Click(In(offer, "UseButton"));
            Wait(() => Value(box) == "I definitely agree!" ? "" : null);
            Eq(Value(box), "I definitely agree!", "Edit first uses your own version");

            SetValue(In(main, "WordsBox"), "Aoife\r\neBay");
            Toggle(In(main, "EndStopSwitch"));
            Toggle(In(main, "USwitch"));
            Thread.Sleep(300);
            Environment.SetEnvironmentVariable("PUNCTUAL_SETTINGS_DIR", scratch);
            var s = Store.Load();
            Check(s.Spelling && !s.EndStop && s.UMeansI && s.MyWords.SequenceEqual(new[] { "Aoife", "eBay" }), $"settings are saved straight away, and load again (spelling {s.Spelling}, full stop {s.EndStop}, words {string.Join("/", s.MyWords)})");
            string saved = File.ReadAllText(Path.Combine(scratch, "settings.json"));
            Check(!saved.Contains("friday", StringComparison.OrdinalIgnoreCase) && !saved.Contains("agree"), "…with nothing that was typed in them");
            Check(Directory.GetFiles(scratch).Length == 1, "…and no other file was written");
            File.WriteAllText(Path.Combine(scratch, "settings.json"), "{ broken");
            Check(Store.Load().EndStop, "a damaged settings file means defaults, not a crash");
        }
        catch (Exception ex) { Check(false, "window test: " + ex.Message + " " + ex.StackTrace.Split('\n').FirstOrDefault(l => l.Contains("Program.cs"))); }
        finally
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { }        // our own test copy: it has no tray icon to leave behind
            try { Directory.Delete(scratch, true); } catch { }
        }
    }

    static AutomationElement Now(string title, Process p) => AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id)).Cast<AutomationElement>().FirstOrDefault(e => e.Current.Name == title);
    static bool Gone(Func<object> f) { for (int i = 0; i < 50; i++) { try { if (f() == null) return true; } catch { return true; } Thread.Sleep(100); } return false; }
    static T Wait<T>(Func<T> f) where T : class
    {
        for (int i = 0; i < 80; i++) { try { var x = f(); if (x != null) return x; } catch { } Thread.Sleep(100); }
        return null;
    }
}
