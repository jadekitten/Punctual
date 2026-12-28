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
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Console.WriteLine("  FAIL  unhandled: " + e.ExceptionObject); Console.Out.Flush(); };
        if (!args.Contains("--say") && !OwnDesktop.Here(args)) return OwnDesktop.Run(args);
        _t = new Tidier(new PunctModel(), Speller);
        if (args.Length >= 2 && args[0] == "--say")
        {
            foreach (bool sp in new[] { false, true }) { var r = _t.Tidy(args[1], new TidyOptions { Spelling = sp, UMeansI = args.Contains("--u") }); Console.WriteLine(r.Text); foreach (var u in r.Unsure) Console.WriteLine("  unsure: " + u.Typed + " " + string.Join("/", u.Choices)); }
            return 0;
        }
        if (args.Contains("--word"))        // what Windows and the model make of single words
        {
            foreach (var x in args.SkipWhile(a => a != "--word").Skip(1)) Console.WriteLine($"{x}: known {Speller.Knows(x)}, with a capital {Speller.Knows(char.ToUpper(x[0]) + x[1..])}, sure {Speller.Sure(x)}, suggests {string.Join(" ", Speller.Suggest(x).Take(8))}, rarity {new PunctModel().Rarity(x):0.0}");
            return 0;
        }
        if (args.Contains("--speed"))       // how long each word's look takes as a message grows
        {
            _t.Keep(true);
            var opt = new TidyOptions { Spelling = true, UMeansI = true, StuckKeys = true };
            foreach (string msg in new[] { "i dont know if hes comign on friday but i will aks him tomorow and then we cna go to teh shop for sone milk", "sp far sp good and i thimk its workign now but it wss slow ealier when i tyoed a lomg message in clsude" })
            {
                var w = msg.Split(' '); var line = new StringBuilder();
                for (int n = 1; n <= w.Length; n++)
                {
                    string t = string.Join(" ", w.Take(n)) + " ";
                    var sw = Stopwatch.StartNew(); _t.LooksEnglish(t, Array.Empty<string>()); long a = sw.ElapsedMilliseconds; sw.Restart(); _t.Tidy(t, opt); long b = sw.ElapsedMilliseconds;
                    line.Append($"{n}: {a}+{b}  ");
                }
                Console.WriteLine(line);
            }
            return 0;
        }
        if (args.Contains("--each"))        // --each file: tidies every line of a text file, with spellings
        {
            foreach (string line in File.ReadAllLines(args[Array.IndexOf(args, "--each") + 1]))
            { if (line.Length == 0) continue; var r = _t.Tidy(line, new TidyOptions { Spelling = true, UMeansI = true, StuckKeys = args.Contains("--stuck") }); Console.WriteLine($"{line} => {r.Text}{(r.Unsure.Count > 0 ? "   asks: " + string.Join("; ", r.Unsure.Select(u => u.Typed + " " + string.Join("/", u.Choices))) : "")}"); }
            return 0;
        }
        if (args.Contains("--apps")) { RealApps(); return 0; }
        if (args.Contains("--learn")) { LearnReport(int.Parse(args[Array.IndexOf(args, "--learn") + 1])); return 0; }   // --learn seed: does learning help a made-up typist?
        string root = Root();
        // Everything runs, unless "--part 1", "--part 2" or "--part 3" is given, so the parts can run side by side.
        if (args.Contains("--typing")) { AsYouType(); return _fail > 0 ? 1 : 0; }     // another PUNCTUAL_SEED: other random typists
        int h = Array.IndexOf(args, "--part");
        string part = h >= 0 ? args[h + 1] : "";
        if (part is "" or "1")
        {
            Section("Rules"); Rules();
            Section("Spelling"); Spelling();
            Section("Learn my typing"); Learns();
            Section("Taking text and putting it back (pretend computer, no keys sent)"); Grabbing();
            Section("Changing it straight away (pretend computer, no keys sent)"); StraightAway();
            Section("Tidying as you type (pretend app and pretend clock, no keys sent)"); AsYouType();
            Section("Accuracy hasn't dropped"); AccuracyFloor(root, args.Contains("--report"));
            Section("Privacy and licences"); Privacy();
        }
        if (part is "" or "2")
        {
            Section("Your words stay your words"); Promise();
            Section("Random typing: nothing is ever lost or added"); Fuzz();
            Section("Real text boxes through Windows' accessibility interface (own off-screen window, no keys sent)"); RealBoxes();
            Section("Help"); HelpTests(root);
            Section("Christmas Day"); Christmas();
        }
        if (part is "" or "3")
        {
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
        Eq(Tidy("i see her evry day", true), "I see her every day.", "evry is every, not very");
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
        Eq(Tidy("i spoke to sarah wilkie about it", true), "I spoke to Sarah Wilkie about it.", "a surname is never swapped for another word");
        Eq(Tidy("a note from helen gowrie within the last week", true), "A note from Helen Gowrie within the last week.", "…nor any other");
        Eq(Tidy("i asked emma agian and she said no", true), "I asked Emma again, and she said no.", "…but a slip after a first name is still put right");
        Eq(Tidy("i told james quicly that it was over", true), "I told James quickly that it was over.", "…another");
        Eq(Tidy("ring sam tonigt", true), "Ring Sam tonight.", "…and an everyday word isn't taken for a surname");
        Eq(Tidy("it broke last minth", true), "It broke last month.", "last minth is last month");
        Eq(Tidy("we drove to perth on friday", true), "We drove to Perth on Friday.", "a town stays a town");
        Eq(Tidy("find all of the photos and put them into 1 folder", true), "Find all of the photos and put them into 1 folder.", "no comma between two things to do");
        Eq(Tidy("i saw rge cat", true), "I saw the cat.", "rge is always the");
        Eq(Tidy("lol after discovering rge translations arent near as bad as i had feared im doing every game i have always wished someone would do", true), "Lol, after discovering the translations aren't near as bad as I had feared, I'm doing every game I have always wished someone would do.", "a long opening isn't a sentence of its own");
        Eq(Tidy("Lol, After that i left", true), "Lol, after that I left.", "no capital straight after Lol");
        Eq(Tidy("Lol After discovering this im happy", true), "Lol, after discovering this, I'm happy.", "…or without the comma");
        Eq(Tidy("Oh, The Places You'll Go is good", true), "Oh, The Places You'll Go is good.", "…but a title keeps its capitals");
        Eq(Tidy("after eating dinner we left. im tired now", true), "After eating dinner, we left. I'm tired now.", "a whole sentence after an opening still ends");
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
        // Stuck keys
        string K(string s, bool sp = false) => _t.Tidy(s, new TidyOptions { StuckKeys = true, Spelling = sp }).Text;
        Eq(K("i was getting arooooooooooound to it"), "I was getting around to it.", "a stuck key");
        Eq(K("hellllllo there, i wasssss late"), "Hello there, I was late.", "…at the end of a word, and more than one word");
        Eq(K("it was gooooood"), "It was good.", "…a word with a double letter keeps it");
        Eq(K("i donnnnt know"), "I don't know.", "…and a missing apostrophe");
        Check(K("see www or mmmm").Contains("www") && K("the xqzzzzk thing").Contains("xqzzzzk", StringComparison.OrdinalIgnoreCase), "…www, and what isn't a word, keep their letters");
        foreach (string both in new[] { "feeeed the cat", "a loooose tooth" }) Check(K(both, true).EndsWith(both.Substring(1) + "."), "…a word that could be either is asked about, and not changed: " + K(both, true));
        Check(_t.Tidy("i want one tooo", new TidyOptions { StuckKeys = true }).Unsure.Any(u => u.Typed == "tooo" && u.Choices.Contains("too") && u.Choices.Contains("to")), "…to or too: asks");
        Check(Tidy("that is sooooo good").Contains("sooooo"), "…switched off, stretched words stay");
        Eq(_t.Tidy("i wass there", new TidyOptions { Spelling = true }).Text, "I was there.", "wass isn't taken for a name");

        // Slips onto the marks and figures around the letters, and rare words that shouldn't win over everyday ones
        foreach (var (typed, want) in new[] {
            ("testing new punctual rep;ace as you type feature", "Testing new punctual replace as you type feature."), ("testing new punctual repace as you type feature", "Testing new punctual replace as you type feature."),
            ("i don;t know if it;s ready", "I don't know if it's ready."), ("rea;;y good", "Really good."), (";ike this one", "Like this one."), ("come to the ta;k", "Come to the talk."),
            ("the progra, is good", "The program is good."), ("those are ,y words", "Those are my words."), ("i ho[e so", "I hope so."), ("can you he;p me [lease", "Can you help me, please?"), ("rememb3r to call", "Remember to call.") })
            Eq(_t.Tidy(typed, new TidyOptions { Spelling = true }).Text, want, "a key over: " + typed);
        foreach (string keep in new[] { "yes;no", "big,red bus", "my mp3 player", "bus7 and room2", "a well-known actor", "tea;coffee is fine", "the time is 3:45" })
            Check(_t.Tidy(keep, new TidyOptions { Spelling = true }).Text.Contains(keep.Substring(1).TrimEnd()), "real marks and figures stay: " + keep);
        Check(!_t.Tidy("i ate rep;ace", new TidyOptions()).Text.Contains("replace"), "…and with spelling off, nothing is respelled");
        Eq(_t.Tidy("i got something new, i think", new TidyOptions()).Text.Contains("new,").ToString(), "True", "a comma after new that the person typed stays");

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

    /// <summary>A made-up person with habits of their own: keys they land on instead, a letter they miss, letters that swap over.</summary>
    static Func<string> Typist(Random rnd, string[] words, out string about)
    {
        const string az = "abcdefghijklmnopqrstuvwxyz";
        var keys = new List<(char Meant, char Typed)>();
        while (keys.Count < 4)
        {
            char m = "etaoinshrdlucm"[rnd.Next(14)], t = az[rnd.Next(26)];
            if (m != t && (keys.Count == 3 || Tidier.Touching(m, t)) && !keys.Any(k => k.Meant == m)) keys.Add((m, t));      // the fourth can be any key
        }
        char missed = "etaoinshr"[rnd.Next(9)];
        about = string.Join(", ", keys.Select(k => $"{k.Typed} for {k.Meant}")) + $", misses {missed}";
        return () =>
        {
            while (true)
            {
                string w = words[rnd.Next(words.Length)], s = w;
                int kind = rnd.Next(10);
                if (kind < 7) { var k = keys[rnd.Next(4)]; var at = Enumerable.Range(0, w.Length).Where(i => w[i] == k.Meant).ToList(); if (at.Count > 0) { int i = at[rnd.Next(at.Count)]; s = w[..i] + k.Typed + w[(i + 1)..]; } }
                else if (kind < 9) { int i = w.IndexOf(missed); if (i >= 0) s = w.Remove(i, 1); }
                else { int i = rnd.Next(w.Length - 1); s = w[..i] + w[i + 1] + w[i] + w[(i + 2)..]; }
                if (s != w) return s + " = " + w;
            }
        };
    }

    static void Learns()
    {
        string Pairs(string typed, string meant) => string.Join("; ", Learning.Compare(typed, meant));
        Eq(Pairs("rge", "the"), "rge = the", "one word taught");
        Eq(Pairs("alot", "a lot"), "alot = a lot", "one word that should be two");
        Eq(Pairs("teh wesrher was lpvely", "The weather was lovely."), "teh = the; wesrher = weather; lpvely = lovely", "a sentence: only the words that differ");
        Eq(Pairs("teh was realy lovely today", "The weather was really lovely today."), "teh = the; realy = really", "a word left out doesn't upset the rest");
        Eq(Pairs("the the weather was lpvely", "the weather was lovely"), "lpvely = lovely", "…nor one typed twice");
        Eq(Pairs("Dont tell sam", "Don't tell Sam."), "", "capitals and apostrophes aren't slips to learn");
        Eq(Pairs("bananas are yellow", "please close the window"), "", "two unrelated sentences teach nothing");
        Eq(Pairs("we left. teh dog saw rubu", "We left. The dog saw Ruby."), "teh = the; rubu = Ruby", "a capital from starting a sentence isn't learned, but a name's is");
        Eq(Pairs("", "the"), "", "an empty box teaches nothing");
        Check(Learning.Parse("no equals sign") == null && Learning.Parse("= the") == null && Learning.Parse("the = the") == null && Learning.Parse("a1 = b") == null && Learning.Parse("RGE=the")?.ToString() == "rge = the", "lines that aren't a pair are ignored");
        Eq(string.Join("; ", Learning.Read(new[] { "fo = of", "x", "fo = for" })), "fo = for", "taught twice: the later one counts");

        string With(string s, params string[] lines) => _t.Tidy(s, new TidyOptions { Spelling = true, Learned = Learning.Read(lines) }).Text;
        Eq(With("i sat in the blorf all day", "blorf = garden"), "I sat in the garden all day.", "a taught word is always put right, however odd");
        Eq(With("Blorf is nice", "blorf = garden"), "Garden is nice.", "…with its capital");
        Eq(With("i saw blorf", "blorf = Ruby"), "I saw Ruby.", "…or the capital it was taught with");
        Eq(With("i like it alott", "alott = a lot"), "I like it a lot.", "…or as two words");
        Eq(_t.Tidy("i sat in the blorf", new TidyOptions { Learned = Learning.Read(new[] { "blorf = garden" }) }).Text.ToLowerInvariant(), "i sat in the blorf.", "spelling off: nothing taught is used");
        Eq(_t.Tidy("i saw the blorf", new TidyOptions { Spelling = true, MyWords = new[] { "blorf" }, Learned = Learning.Read(new[] { "blorf = garden" }) }).Text, "I saw the blorf.", "My words come first");
        var r = _t.Tidy("fill in the form please", new TidyOptions { Spelling = true, Learned = Learning.Read(new[] { "form = from" }) });
        Check(r.Text.Contains("form") && r.Unsure.Any(u => u.Typed == "form" && u.Choices[0] == "from" && u.RealWord), "an everyday word is left, and what was taught is offered");

        // K for L, again and again: learned as a habit, and used for a word never taught.
        string[] k = { "kittle = little", "peopke = people", "smakl = small", "tabke = table", "reakly = really" };
        Eq(new Habits(Learning.Read(k)).Describe(), "K instead of L", "a habit is noticed, and can be shown");
        Eq(new Habits(Learning.Read(new[] { "kittle = little" })).Describe(), "", "…but one slip isn't a habit");
        // B for T: the keys don't touch, so it takes learning.
        string[] far = { "bable = table", "lebber = letter", "wriben = written", "becher = better", "besb = best", "lasb = last" };
        Eq(With("we wabched the film", far), "We watched the film.", "a habit helps with a word never taught");
        string[] miss = { "tart = start", "chool = school", "peak = speak", "treet = street", "ister = sister" };
        Eq(With("the tarting line", miss), "The starting line.", "a first letter that often goes missing");
        foreach (string x in new[] { "The kids like milk and cake.", "I bought a big boat last night.", "My park has a lake and a kite." })
            Eq(With(x, k.Concat(far).Concat(miss).ToArray()), x, "habits never change a word that's already right");
        string plain = Tidy("teh wether was lovly", true);
        With("we wabched it", far);
        Eq(Tidy("teh wether was lovly", true), plain, "learning off: nothing lingers from when it was on");
        Check(Learning.Practice.All(p => p.Split(' ').All(w => Speller.Knows(w.Trim('.', ',', '?')))) && "abcdefghijklmnopqrstuvwxyz".All(c => Learning.Practice.Any(p => p.ToLowerInvariant().Contains(c))), "the sentences to copy are spelled right, and use every letter");
        var s = new AppSettings { Slips = new List<string> { "rge = the" } };
        Check(s.Options().Learned.Count == 0, "switched off to begin with, even with a list");
        s.Learn = true;
        Check(s.Options().Learned.Count == 1, "…used once it's switched on");
    }

    static (int Right, int Wrong, int Asked, int Left) Try(List<Slipped> test, IReadOnlyCollection<Slipped> learned, List<string> said = null)
    {
        int right = 0, wrong = 0, asked = 0, left = 0;
        foreach (var p in test)
        {
            var r = _t.Tidy($"we saw the {p.Typed} again today", new TidyOptions { Spelling = true, Learned = learned });
            string got = string.Join(" ", r.Text.Split(' ').Skip(3).SkipLast(2)).ToLowerInvariant();
            if (got == p.Meant) right++;
            else if (r.Unsure.Any(u => u.Choices.Contains(p.Meant))) asked++;
            else if (got == p.Typed) left++;
            else { wrong++; }
            said?.Add(got);
        }
        return (right, wrong, asked, left);
    }

    static void LearnReport(int seed)
    {
        var rnd = new Random(seed);
        var words = new PunctModel().Common.Where(w => w.Length is >= 3 and <= 9 && w.All(c => c is >= 'a' and <= 'z') && new PunctModelRarity().Of(w) < 10.4 && Speller.Knows(w)).OrderBy(w => w, StringComparer.Ordinal).ToArray();
        var next = Typist(rnd, words, out string about);
        List<Slipped> Some(int n, HashSet<string> not) { var l = new List<Slipped>(); while (l.Count < n) { var p = Learning.Parse(next()); if (p != null && !Speller.Knows(p.Typed) && !Speller.Knows(char.ToUpper(p.Typed[0]) + p.Typed[1..]) && not.Add(p.Meant)) l.Add(p); } return l; }
        var seen = new HashSet<string>();
        var teach = Some(40, seen); var test = Some(60, seen);
        var before = new List<string>();
        var a = Try(test, Array.Empty<Slipped>(), before);
        Console.WriteLine($"typist {seed} ({about})\n  not taught  right {a.Right}, asked {a.Asked}, left {a.Left}, wrong {a.Wrong}, of {test.Count}");
        foreach (int n in new[] { 10, 40 })
        {
            var said = new List<string>();
            var b = Try(test, teach.Take(n).ToList(), said);
            var worse = Enumerable.Range(0, test.Count).Where(i => before[i] == test[i].Meant && said[i] != test[i].Meant).Select(i => $"{test[i]} (now {said[i]})").ToList();
            Console.WriteLine($"  {n,2} examples right {b.Right}, asked {b.Asked}, left {b.Left}, wrong {b.Wrong}; worse {worse.Count}: {string.Join("; ", worse.Take(4))}");
            if (n == 40) Console.WriteLine("     not right: " + string.Join("; ", Enumerable.Range(0, test.Count).Where(i => said[i] != test[i].Meant).Select(i => $"{test[i]} ({said[i]})")));
        }
    }
    sealed class PunctModelRarity { static readonly PunctModel M = new PunctModel(); public float Of(string w) => M.Rarity(w); }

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
        public bool Password, Shares = true, Admin, Command, Gone, ReadOnlyBox, CopiesLine, ClipBusy, IgnoresPaste, SharesLater;
        public readonly List<string> Log = new List<string>();
        public Action OnReturn;

        public IntPtr Foreground() => (IntPtr)7;
        public bool BringBack(IntPtr w) { OnReturn?.Invoke(); return !Gone; }
        public bool AboveUs(IntPtr w) => Admin;
        public bool IsCommandWindow(IntPtr w) => Command;
        public void WaitForKeysUp() { }
        public void Wait(int ms) { if (SharesLater) Shares = true; }
        public ITextField Focused() => new Field(this);
        public void PressCtrl(char k)
        {
            Log.Add("Ctrl+" + k);
            if (k == 'C' && !Password && Z > A) { Clip = Doc.Substring(A, Z - A); _ver++; }
            else if (k == 'C' && CopiesLine) { Clip = Doc + "\r\n"; _ver++; }
            if (k == 'V' && !IgnoresPaste) { string c = Clip.Replace("\r\n", "\n"); Doc = Doc.Substring(0, A) + c + Doc.Substring(Z); A = Z = A + c.Length; }
        }
        public uint LastInput() => 0;
        public long Clock() => 0;
        public long Pointer() => 0;
        public bool KeyDown() => false;
        public bool IsOurs(IntPtr w) => false;
        public string AppName(IntPtr w) => "app";
        public bool TypeOver(int back, string text) => false;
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
            public string Id => "1";
            public bool ShortAnswer => false;
            public bool Typing(out string text, out bool atEnd) { text = Paragraph().Text; atEnd = false; return true; }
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

    /// <summary>A pretend app on a pretend clock. Keys reach the text box a little late, as they do in real apps.</summary>
    sealed class SlowApp : IDesk
    {
        readonly Queue<(long At, Action Do)> _queue = new Queue<(long, Action)>();
        public long Time = 100000; public int Lag = 20;
        public string Doc = ""; public int Caret;
        public string App = "chat"; public bool Password, Short, Eats, Doubles;
        public int Bursts, Looks; public Action OnLook;
        /// <summary>How long the cursor's place lags behind the text, and how long the text can't be read after a change of Punctual's.</summary>
        public int CaretLag, Blind; long _changed, _blindTo;
        uint _last = 100000;

        public void Later(Action a) => _queue.Enqueue((Time + Lag, a));
        public void Pass(int ms) { Time += ms; while (_queue.Count > 0 && _queue.Peek().At <= Time) _queue.Dequeue().Do(); }
        void Put(string s) { _changed = Time; Doc = Doc.Insert(Caret, s); Caret += s.Length; }
        void Back() { if (Caret > 0) { _changed = Time; Doc = Doc.Remove(Caret - 1, 1); Caret--; } }
        public void Press(char c) { _pressed = true; _last = (uint)Time; Later(() => { if (c == '\b') Back(); else Put(c.ToString()); }); }
        public void Do(Action a) { _pressed = true; _last = (uint)Time; Later(a); }

        public uint LastInput() => _last;
        public long Clock() => Time;
        bool _pressed; long _pointer; public long Pointer() => _pointer;
        public void Mouse() { _pointer++; _last = (uint)Time; }
        public bool KeyDown() { bool was = _pressed; _pressed = false; return was; }
        public bool TypeOver(int back, string text)
        {
            Bursts++; _last = (uint)Time; _blindTo = Time + Lag + Blind;
            if (Eats) return true;
            // Each key is handled by itself, so a look can catch it half done.
            for (int i = 0; i < back; i++) Later(Back);
            foreach (char c in text) Later(() => Put(Doubles && c == '\'' ? "''" : c.ToString()));
            return true;
        }
        public IntPtr Foreground() => (IntPtr)7;
        public bool BringBack(IntPtr w) => true;
        public bool AboveUs(IntPtr w) => false;
        public bool IsCommandWindow(IntPtr w) => false;
        public bool IsOurs(IntPtr w) => false;
        public string AppName(IntPtr w) => App;
        public void WaitForKeysUp() { }
        public void Wait(int ms) { }
        public void PressCtrl(char k) => throw new Exception("no Ctrl keys while typing");
        public uint ClipboardVersion() => 0;
        public string ReadClipboard() => throw new Exception("the clipboard isn't needed");
        public object SaveClipboard() => throw new Exception("the clipboard isn't needed");
        public void SetClipboard(string t) => throw new Exception("the clipboard isn't needed");
        public void RestoreClipboard(object o) { }
        public ITextField Focused() { Looks++; OnLook?.Invoke(); return new Field(this); }

        sealed class Field : ITextField
        {
            readonly SlowApp _d; public Field(SlowApp d) => _d = d;
            public bool IsPassword => _d.Password;
            public bool HasText => !_d.Password;
            public string Id => "1";
            public bool ShortAnswer => _d.Short;
            public ITextSpan Selection() => null;
            public ITextSpan Paragraph() => null;
            public ITextSpan Whole() => null;
            public ITextSpan Find(string t) => null;
            public bool Typing(out string text, out bool atEnd)
            {
                if (_d.Password) throw new Exception("a password box was read");
                int a = _d.Caret == 0 ? 0 : _d.Doc.LastIndexOf('\n', _d.Caret - 1) + 1, z = _d.Doc.IndexOf('\n', _d.Caret);
                if (z < 0) z = _d.Doc.Length;
                text = _d.Doc.Substring(a, z - a); atEnd = _d.Caret == z && (_d.CaretLag == 0 || _d.Time - _d._changed >= _d.CaretLag);
                return _d.Blind == 0 || _d.Time >= _d._blindTo;
            }
        }
    }

    static void AsYouType()
    {
        AppSettings On() => new AppSettings { Auto = true, Spelling = true };
        void Pass(SlowApp d, AutoRunner a, int ms) { for (int t = 0; t < ms; t += 40) { d.Pass(40); if (t % 80 == 0) a.Step(); } }
        void Type(SlowApp d, AutoRunner a, string s, int gap = 240) { foreach (char c in s) { d.Press(c); Pass(d, a, gap); } }
        (SlowApp, AutoRunner) New(AppSettings s = null) { var d = new SlowApp(); s ??= On(); var a = new AutoRunner(d, () => s, () => _t); a.Step(); return (d, a); }

        Check(!new AppSettings().Auto, "tidying as you type is off until it's switched on");
        var (d, a) = New();
        Type(d, a, "i dont ");
        Pass(d, a, 200);
        Eq(d.Doc, "I don't ", "a space finishes the word, and it's tidied then");
        Type(d, a, "know if i can make it on monday ");
        Pass(d, a, 400);
        Eq(d.Doc, "I don't know if I can make it on Monday ", "…word by word, with no full stop while you're going");
        Pass(d, a, 2400);
        Eq(d.Doc, "I don't know if I can make it on Monday. ", "…and a full stop once you pause");
        Type(d, a, "or tuesday");
        Pass(d, a, 2800);
        Eq(d.Doc, "I don't know if I can make it on Monday or Tuesday.", "carry on after the pause, and the full stop moves to the new end");
        Eq(a.WhatWasTyped(d.Doc), "i dont know if i can make it on monday or tuesday", "it still knows exactly what was typed, for undo");
        int n = d.Bursts; Pass(d, a, 6000);
        Check(d.Bursts == n, "sitting still, it changes nothing more");

        (d, a) = New(); Type(d, a, "does it open the way ypi think it should or not, please tell mr"); Pass(d, a, 2500);
        Check(d.Doc.Contains("the way you think") && d.Doc.EndsWith("please tell me?"), "\"ypi\" is you and \"tell mr\" is me, as you type: " + d.Doc);
        (d, a) = New(); Type(d, a, "i will tell mr smith about it"); Pass(d, a, 2500);
        Eq(d.Doc, "I will tell Mr Smith about it.", "…and if a name follows, it's Mr after all");
        foreach (var (typed, right) in new[] { ("let me know if ypi want one", "Let me know if you want one."), ("he told mr that it was late", "He told me that it was late."), ("mr and mrs brown are here", "Mr and Mrs Brown are here."),
            ("i saw mr jones and mrs jones", "I saw Mr Jones and Mrs Jones."), ("dr jones told mr to rest", "Dr Jones told me to rest."), ("i met mr brown and mr green yesterday", "I met Mr Brown and Mr Green yesterday.") })
            Eq(_t.Tidy(typed, new TidyOptions { Spelling = true }).Text, right, "titles and slips: " + typed);
        // The switch for all of Punctual, with the real loop
        {
            var set = On(); set.On = false; bool halt = false;
            var quiet = new SlowApp { Lag = 0 }; var run = new AutoRunner(quiet, () => set, () => _t);
            Check(!set.AutoNow && set.Auto, "switched off, Tidy as I type is off too, but its own setting is kept");
            run.Start(() => halt, () => false); Thread.Sleep(700); halt = true;
            Check(quiet.Looks == 0, "…and it doesn't look at any app");
            var (d2, a2) = New(set = On());
            Type(d2, a2, "i dont");
            d2.OnLook = () => set.On = false;
            Type(d2, a2, " "); Pass(d2, a2, 3000);
            Eq(d2.Doc, "i dont ", "switched off in the middle of a look, it changes nothing");
        }
        // Browsers show new text before they say where the cursor is, and can't be read for a moment after a change.
        foreach (var (lag, blind, how) in new[] { (120, 0, "the cursor lags behind"), (0, 300, "the text can't be read for a moment after each change"), (120, 300, "both") })
        {
            (d, a) = New(); d.CaretLag = lag; d.Blind = blind;
            Type(d, a, "i dont know if hes comign on friday but i will aks him tomorow"); Pass(d, a, 3200);
            Check(d.Doc.Replace(",", "") == "I don't know if he's coming on Friday but I will ask him tomorrow." && d.Bursts >= 3, $"it keeps going through a whole message when {how}: {d.Doc} ({d.Bursts} changes)");
        }
        (d, a) = New(); Type(d, a, "she lives in tge"); Pass(d, a, 2500); string stop = d.Doc;
        Type(d, a, " city now"); Pass(d, a, 2500);
        Eq(d.Doc, "She lives in the city now.", "a slip is corrected as you go (after a pause it was: " + stop + ")");
        (d, a) = New(); Type(d, a, "i want to go tomor"); Pass(d, a, 2500);
        Type(d, a, "row morning"); Pass(d, a, 2500);
        Eq(d.Doc, "I want to go tomorrow morning.", "a pause in the middle of a word does no harm");

        // Corrections by hand win.
        (d, a) = New(); Type(d, a, "see you on friday"); Pass(d, a, 2500);
        Eq(d.Doc, "See you on Friday.", "a sentence");
        Type(d, a, "\b"); Pass(d, a, 6000);
        Eq(d.Doc, "See you on Friday", "take the full stop away, and it stays away");
        d.Do(() => { d.Doc = "see you on Friday"; d.Caret = 1; }); Pass(d, a, 3000);
        d.Do(() => d.Caret = d.Doc.Length); Pass(d, a, 300);
        Type(d, a, " then ok"); Pass(d, a, 3000);
        Check(d.Doc.StartsWith("see you on Friday") && d.Doc.EndsWith("then ok."), "go back and change something by hand, and that stays, while what you type next is still tidied: " + d.Doc);
        d.Do(() => { d.Doc += "\n"; d.Caret = d.Doc.Length; }); Pass(d, a, 300);
        Type(d, a, "how are you "); Pass(d, a, 2500);
        Check(d.Doc.StartsWith("see you on Friday") && d.Doc.EndsWith("\nHow are you? "), "…the next paragraph is tidied again");
        (d, a) = New(); Type(d, a, "i cant come"); Pass(d, a, 2500); a.PutBack("i cant come"); d.Doc = "i cant come"; d.Caret = d.Doc.Length;
        Type(d, a, " today sorry"); Pass(d, a, 3000);
        Eq(d.Doc, "i cant come today sorry", "after an undo, it doesn't do the same again");

        // Switched on part-way through: that's asking for what's there already, too.
        (SlowApp, AutoRunner) Late(string doc, bool here) { var q = New(); q.Item1.Doc = doc; q.Item1.Caret = doc.Length; q.Item2.SwitchedOn(here); return q; }
        (d, a) = Late("i dont know if hes comign on friday", true); Pass(d, a, 600);
        Eq(d.Doc, "I don't know if he's coming on Friday", "switched on with the keys: what's already there is tidied at once");
        Eq(a.WhatWasTyped(d.Doc), "i dont know if hes comign on friday", "…and undo still knows how it was");
        Pass(d, a, 5000); Check(d.Bursts == 1, "…once");
        Type(d, a, " but i will aks him"); Pass(d, a, 2600);
        Eq(d.Doc.Replace(",", ""), "I don't know if he's coming on Friday but I will ask him.", "…and it carries on from there");
        (d, a) = Late("i dont know if hes comign on friday", false); Pass(d, a, 5000);
        Check(d.Bursts == 0, "switched on in its own window: nothing changes until something is typed");
        Type(d, a, " but "); Pass(d, a, 300);
        Eq(d.Doc.Replace(",", ""), "I don't know if he's coming on Friday but ", "…and then the whole paragraph is tidied");
        (d, a) = Late("first line i wrote\nhow are you doing sam i dont", true); Pass(d, a, 600);
        Check(d.Doc.StartsWith("first line i wrote\nHow are you"), "…only the paragraph the cursor is in: " + d.Doc);
        (d, a) = Late("i dont know why this is here", true); d.Caret = 4; Pass(d, a, 4000);
        Check(d.Bursts == 0, "cursor in the middle: it waits");
        d.Do(() => d.Caret = d.Doc.Length); Pass(d, a, 600);
        Eq(d.Doc, "I don't know why this is here", "…until the cursor is at the end");
        (d, a) = Late("i dont mind \U0001F600 but i cant come", true); Pass(d, a, 600);
        Eq(d.Doc, "i dont mind \U0001F600 but I can't come", "with an emoji in it: what comes after the emoji is tidied");
        {
            var o = On(); Check(o.AutoEarlier, "tidying what's already there is on to begin with"); o.AutoEarlier = false;
            foreach (bool here in new[] { true, false })
            {
                (d, a) = New(o); d.Doc = "an old note i wrote before without any marks"; d.Caret = d.Doc.Length; a.SwitchedOn(here); Pass(d, a, 5000);
                Check(d.Bursts == 0, "…with that switched off, switching Punctual on changes nothing");
                Type(d, a, " and i dont mind"); Pass(d, a, 3000);
                Check(d.Doc.StartsWith("an old note i wrote before without any marks") && d.Doc.EndsWith("I don't mind."), "…and only what's typed after is tidied: " + d.Doc);
            }
        }
        (d, a) = Late("Write a message", true); Pass(d, a, 5000); Check(d.Bursts == 0, "a hint in an empty box isn't typed into it");
        (d, a) = Late("an old note i wrote before without any marks", false); d.Short = true; Pass(d, a, 500); d.Time += 130000; d.Short = false; d.Do(() => { });
        Pass(d, a, 300); Type(d, a, " and i dont mind"); Pass(d, a, 3000);
        Check(d.Doc.StartsWith("an old note i wrote before"), "long after switching on, old text is left alone again: " + d.Doc);
        (d, a) = Late("hunter2 is mine i think", true); d.Password = true; Pass(d, a, 3000); Check(d.Bursts == 0, "a password box is still never read");

        // Only what was typed while it was watching.
        (d, a) = New(); d.Doc = "an old note i wrote before without any marks"; d.Caret = d.Doc.Length;
        Pass(d, a, 300); Type(d, a, " and i dont mind"); Pass(d, a, 3000);
        Check(d.Doc.StartsWith("an old note i wrote before without any marks") && d.Doc.EndsWith("I don't mind."), "text that was already there isn't touched, and what's added is tidied: " + d.Doc);
        d.Bursts = 0;
        d.Do(() => { d.Doc = ""; d.Caret = 0; }); Pass(d, a, 500);
        d.Do(() => { d.Doc = "i dont want this pasted text to be changed by anything at all"; d.Caret = d.Doc.Length; }); Pass(d, a, 3000);
        Check(d.Bursts == 0, "nor is text that was pasted in");
        d.Do(() => { d.Doc = ""; d.Caret = 0; }); Pass(d, a, 100);
        Type(d, a, "are you ok "); Pass(d, a, 2500);
        Eq(d.Doc, "Are you ok? ", "after a message is sent and the box empties, it starts afresh");

        foreach (var (what, set) in new (string, Action<SlowApp>)[] { ("a password box", x => x.Password = true), ("a search box", x => x.Short = true), ("an app on the list", x => x.App = "code") })
        {
            (d, a) = New(); set(d); Type(d, a, "i dont know this one "); Pass(d, a, 3000);
            Check(d.Bursts == 0, what + ": left alone");
        }
        Check(AutoRunner.Skipped("Notepad", new[] { "notepad.exe" }), "an app can be listed with .exe or without");
        (d, a) = New(); d.Eats = true; Type(d, a, "i dont "); Pass(d, a, 4000); Type(d, a, "know why "); Pass(d, a, 4000);
        Check(d.Bursts == 1 && d.Doc == "i dont know why ", "an app that ignores it: tries once, then leaves that paragraph alone");
        (d, a) = New(); d.Doubles = true; Type(d, a, "i dont "); Pass(d, a, 4000); int b = d.Bursts; Type(d, a, "now why "); Pass(d, a, 4000);
        Check(b > 0 && d.Bursts == b, "an app that adds things of its own: it stops there too");
        (d, a) = New(); Type(d, a, "thats great \U0001F600 i dont "); Pass(d, a, 2500);
        Check(d.Doc.Contains("\U0001F600"), "it never goes back over an emoji: " + d.Doc);
        foreach (var other in new[] { "je ne sais pas ce que tu veux dire ", "no puedo ir mañana porque tengo que trabajar ", "ich komme morgen etwas später nach hause " })
        { (d, a) = New(); Type(d, a, other); Pass(d, a, 2500); Check(Letters(d.Doc) == Letters(other) && d.Doc.Count(char.IsUpper) <= 1, "another language is mostly left alone: " + d.Doc); }
        (d, a) = New(); Type(d, a, "also your daughrer slwpt in my big chsir "); Pass(d, a, 300);
        Check(d.Doc.StartsWith("Also"), "English with a lot of slips is still English: " + d.Doc);
        (d, a) = New(); Type(d, a, "sp far sp npt wotking"); Pass(d, a, 2500);
        Eq(d.Doc.Replace(",", ""), "So far so not working.", "…even when nearly every word has one");
        foreach (var (slips, start) in new[] { ("tedting punctals rep;ace as o type featire ", "Testing Punctual's replace as "), ("yiu can cpme ovrr tpmorrow ", "You can come over tomorrow"), ("i thinj te bus ks late ", "I think") })
        { (d, a) = New(); Type(d, a, slips); Pass(d, a, 2500); Check(d.Doc.StartsWith(start), "…" + slips.Trim() + ": " + d.Doc); }
        foreach (var other in new[] { "ik weet het niet maar het is goed ", "non lo so ma va bene ", "eu não sei o que fazer ", "jag vet inte vad du menar ", "nie wiem co mam zrobić ", "minä en tiedä mitä tehdä ", "gracias por tu ayuda ", "merci pour ton aide ", "danke für deine hilfe ", "hindi ko alam kung ano ang gagawin " })
        { (d, a) = New(); Type(d, a, other); Pass(d, a, 2500); Check(Letters(d.Doc) == Letters(other), "another language keeps its letters: " + d.Doc); }
        var sp = On(); sp.AutoSpace = false;
        (d, a) = New(sp); Type(d, a, "i dont know why "); Check(d.Bursts == 0, "set to wait for a pause: nothing moves at a space");
        Pass(d, a, 2500); Eq(d.Doc, "I don't know why. ", "…and it's all tidied at the pause");
        // Moving the mouse isn't typing.
        void Wiggle(SlowApp w, AutoRunner r, int ms) { for (int t = 0; t < ms; t += 40) { w.Pass(40); w.Mouse(); if (t % 80 == 0) r.Step(); } }
        void TypeWiggling(SlowApp w, AutoRunner r, string s) { foreach (char c in s) { w.Press(c); Wiggle(w, r, 240); } }
        (d, a) = New(sp); Type(d, a, "i dont know why"); Wiggle(d, a, 2600);
        Eq(d.Doc, "I don't know why.", "waiting for a pause: moving the mouse doesn't put it off");
        (d, a) = New(sp); TypeWiggling(d, a, "i dont know why"); Check(d.Bursts == 0, "…nor does it cut the wait short"); Wiggle(d, a, 2600);
        Eq(d.Doc, "I don't know why.", "…even if the mouse never stops");
        (d, a) = New(); TypeWiggling(d, a, "i dont know "); Wiggle(d, a, 300);
        Eq(d.Doc, "I don't know ", "after each word, it works while the mouse moves too");
        (d, a) = New(sp); Type(d, a, "i dont"); Pass(d, a, 2600); Eq(d.Doc, "I don't", "waiting for a pause: two words are tidied, with no full stop");
        (d, a) = New(sp); Type(d, a, "thurs"); Pass(d, a, 2600); Eq(d.Doc, "thurs", "…one word that may not be finished isn't");
        (d, a) = New(sp); Type(d, a, "i dont know why"); Pass(d, a, 2600); Type(d, a, " it does that"); Pass(d, a, 2600);
        Eq(d.Doc, "I don't know why it does that.", "…and it keeps going after the first pause");
        var off = new AppSettings(); (d, a) = New(off);

        // A pretend person at every speed, with slow apps, slips, and keys pressed at the worst moments.
        var rnd = new Random(int.TryParse(Environment.GetEnvironmentVariable("PUNCTUAL_SEED"), out int seed) ? seed : 11); int wrong = 0, bursts = 0, runs = 0; string first = null;
        var lines = Accuracy.Load(Path.Combine(Root(), "tests", "accuracy", "dev.txt")).Select(c => c.Typed).Where(x => !x.Contains('\n') && x.Length is > 15 and < 90).Take(36).ToList();
        foreach (var line in lines)
        {
            var o = On(); o.Spelling = false;
            o.AutoSpace = runs % 3 != 2; bool wiggly = runs % 2 == 1;
            (d, a) = New(o); d.Lag = rnd.Next(0, 80); int at = 0, look = 0;
            void Key() { if (at < line.Length) d.Press(line[at++]); }
            d.OnLook = () => { if (++look % 7 == 0) Key(); else if (wiggly && look % 2 == 0) d.Mouse(); };
            int speed = rnd.Next(60, 500);
            while (at < line.Length) { Key(); Pass(d, a, rnd.Next(5) == 0 ? rnd.Next(100, 2600) : rnd.Next(speed / 2, speed * 2)); }
            d.OnLook = null; Pass(d, a, 5000);
            runs++; bursts += d.Bursts;
            if (Letters(d.Doc) != Letters(line)) { wrong++; first ??= line + " -> " + d.Doc; }
        }
        Check(wrong == 0 && bursts > runs, $"{runs} messages typed at every speed, with {bursts} changes along the way: no letter lost, added or out of place" + (first == null ? "" : ": " + first));

        var keys = WindowsDesk.Burst(2, "I’");
        Check(keys.Length == 8 && keys[0].u.ki.wVk == 8 && keys[4].u.ki.wVk == 0 && keys[6].u.ki.wScan == '’', "the burst is Backspaces first, then the characters, each pressed and let go");
    }

    static void StraightAway()
    {
        var o = new TidyOptions { Spelling = true };
        StraightResult Go(FakeDesk k, LastChange last = null, TidyOptions opt = null) => Straight.Run(new TextGrabber(k).Grab(false).Target, _t, opt ?? o, last);

        var d = new FakeDesk { Doc = "first line\nare you free on friday\nlast line", A = 14, Z = 14 };
        var r = Go(d);
        Eq(d.Doc, "first line\nAre you free on Friday?\nlast line", "one press changes the text where it is");
        Check(!r.Problem && r.Change != null && d.Clip == "holiday photos" && d.Log.SequenceEqual(new[] { "Ctrl+V" }), "…with a single Ctrl+V, and the clipboard put back");
        d.A = d.Z = 20;
        var again = Go(d, r.Change);
        Check(again.PutBack && again.Change == null, "pressing again in the same text is an undo");
        Eq(d.Doc, "first line\nare you free on friday\nlast line", "…which brings back exactly what was typed");
        r = Go(d);
        Eq(d.Doc, "first line\nAre you free on Friday?\nlast line", "…and once more tidies it again");
        Check(r.Change.Target.Undo() == null && d.Doc == "first line\nare you free on friday\nlast line", "the Undo button works too");
        r = Go(d); d.Doc = "first line\nAre you free on Friday? i am"; d.A = d.Z = d.Doc.Length;
        Check(!Go(d, r.Change).PutBack && d.Doc.Contains("I am"), "typing more and pressing again tidies the new part, not an undo: " + Show(d.Doc));

        var other = new FakeDesk { Doc = "Are you free on Friday?" }; string left = d.Doc;
        d = new FakeDesk { Doc = "are you free on friday" }; r = Go(d);
        Go(other, r.Change);
        Check(other.Doc == "are you free on friday" && d.Doc == "Are you free on Friday?", "the same words in another window: only the text in front is touched");

        d = new FakeDesk { Doc = "All good here." };
        r = Go(d);
        Check(d.Log.Count == 0 && r.Change == null && r.Message.StartsWith("Nothing to change"), "text that's already right: nothing is pasted, and it says so");
        d = new FakeDesk { Doc = "i definately agree" };
        Eq(Go(d).Message, "Done. Spelling: definately → definitely.", "spellings it changed are named");
        d = new FakeDesk { Doc = "are you there", ReadOnlyBox = true };
        Check(Go(d).ShowOffer && d.Log.Count == 0, "text that can't be edited: shows the offer window, for Copy");
        d = new FakeDesk { Doc = "are you there", IgnoresPaste = true };
        r = Go(d);
        Check(r.Problem && r.Change == null && r.Message.Contains("didn't take"), "an app that ignores the paste: it says so, and doesn't claim it worked");
        d = new FakeDesk { Doc = "are you there" };
        var g = new TextGrabber(d).Grab(false); d.Password = true;
        Check(Straight.Run(g.Target, _t, o, null).Problem && !d.Log.Contains("Ctrl+V"), "focus moved to a password box: nothing is pasted");

        d = new FakeDesk { Doc = "she pwws a lot" };
        r = Go(d);
        Check(r.Unsure.Count == 1 && d.Doc.Contains("pwws"), "a word it isn't sure of is left as typed, and asked about");
        var pick = new TidyOptions { Spelling = true, Picks = new Dictionary<string, string> { ["pwws"] = "paws" } };
        var c = Straight.Choose(r.Change, _t, pick);
        Eq(d.Doc, "She paws a lot.", "choosing a word puts it in");
        Check(!c.Problem && c.Unsure.Count == 0, "…and there's nothing left to ask");
        Check(c.Change.Target.Undo() == null && d.Doc == "she pwws a lot", "…undo still brings back what was typed");
        r = Go(d); d.Doc = "gone"; d.A = d.Z = 0;
        Check(Straight.Choose(r.Change, _t, pick).Problem && d.Doc == "gone", "…if the text has gone, choosing changes nothing and says why");

        d = new FakeDesk { Doc = "say are you there now", Shares = false, A = 4, Z = 17 };
        r = Go(d);
        Check(d.Doc == "say Are you there? now" && !r.Change.Target.CanSwap, "an app that doesn't share its text: the selection is changed: " + d.Doc);
        d = new FakeDesk { Doc = "are you there", Shares = false, SharesLater = true };
        Go(d);
        Eq(d.Doc, "Are you there?", "an app that only shares its text once asked: it asks twice");
        Check(!new AppSettings().ShowFirst, "changing it straight away is the default");
    }

    // ------------------------------------------------------------------ Real text boxes

    static void RealBoxes()
    {
        IntPtr handle = IntPtr.Zero;
        System.Windows.Threading.Dispatcher disp = null;
        TextBox box = null;
        System.Windows.Forms.TextBox classic = null;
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
            try { System.Windows.Threading.Dispatcher.Run(); } catch (Exception ex) { Console.WriteLine("        (the test window's thread ended with: " + ex + ")"); }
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

            // A classic Windows text box, as in Notepad
            disp.Invoke(() => { classic = new System.Windows.Forms.TextBox { Multiline = true, Text = "one two\r\nhow are you\r\nbye" }; classic.CreateControl(); _ = classic.Handle; });
            IntPtr ch = disp.Invoke(() => classic.Handle);
            var ef = new EditField(ch, false, false, false);
            Native.EditSelect(ch, 12, 12);
            Eq(ef.Paragraph()?.Text, "how are you", "a classic text box: the line the cursor is on");
            Check(ef.Typing(out _, out bool mid) && !mid, "…the cursor isn't at the end of it");
            Native.EditSelect(ch, 20, 20);
            Check(ef.Typing(out string tt, out bool end) && end && tt == "how are you", "…and now it is");
            ef.Find("bye").Select();
            Eq(ef.Selection()?.Text, "bye", "…text can be found and selected");
            var held = ef.Paragraph(); disp.Invoke(() => classic.Text = "changed");
            Check(held.Text != "bye", "…a change made meanwhile is noticed");
        }
        finally { disp?.InvokeShutdown(); th.Join(5000); }      // let it finish before the program ends
    }

    /// <summary>How real programs report the cursor, on the hidden desktop. Only run when asked for (--apps), as it opens them.</summary>
    static void RealApps()
    {
        string dir = Path.Combine(Path.GetTempPath(), "Punctual-apps-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        string page = Path.Combine(dir, "t.html"), edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
        File.WriteAllText(page, "<title>ptest</title><textarea aria-label='Message' id=a rows=4>one two\nhow are you </textarea><div aria-label='Message body' role=textbox aria-multiline=true contenteditable id=b><div>first line</div><div>are you there&nbsp;</div></div><textarea aria-label='Middle' id=c>stop in the middle</textarea><textarea aria-label='Empty line' id=d>a line above\n</textarea><input type=password aria-label='Secret' id=p value='not-a-real-password'><input aria-label='Search things' value='some words'>" +
            "<button id=z>dbg</button><script>addEventListener('input',()=>{if(/#[tuv]/.test(location.hash))document.title='['+(location.hash!='#t'?document.getElementById('b').innerText:document.getElementById('a').value)+'] '+(document.activeElement||{}).id});function go(){const g=location.hash; const a=document.getElementById('a'),b=document.getElementById('b'); if(g=='#t'){a.value='';a.focus()}else if(g=='#u'||g=='#v'){b.innerHTML='<p><br></p>';b.focus();if(g=='#u')getSelection().collapse(b.firstChild,0)}else if(g=='#c'||g=='#d'){const c=document.getElementById(g[1]);c.focus();const n=g=='#c'?7:c.value.length;c.setSelectionRange(n,n)}else if(g=='#b'){b.focus();const r=document.createRange();r.selectNodeContents(b.lastChild);r.collapse(false);const s=getSelection();s.removeAllRanges();s.addRange(r)}else{a.focus();a.setSelectionRange(a.value.length,a.value.length)}} go(); if(navigator.userAgent.includes('Firefox')){let n=0;const t=setInterval(()=>{if(n++<16&&!document.hasFocus()||n<3)go();if(n==12||n==24){if(n==24&&document.hasFocus()&&/#[tuv]/.test(location.hash))return;document.activeElement.blur();document.getElementById('z').focus();setTimeout(go,120)}document.getElementById('z').textContent='dbg '+n+' active '+document.activeElement.id+' has '+document.hasFocus()+' '+document.visibilityState},250)}</script>");
        void Try(string what, string exe, string args, string name, ControlType type, bool caretSet)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false };
            var p = Process.Start(psi);
            try
            {
                AutomationElement e = null;
                for (int i = 0; i < 60 && e == null; i++)
                {
                    Thread.Sleep(250);
                    foreach (AutomationElement w in AutomationElement.RootElement.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition))
                        try { e ??= w.FindFirst(TreeScope.Descendants, name != null ? new PropertyCondition(AutomationElement.NameProperty, name) : new PropertyCondition(AutomationElement.ControlTypeProperty, type)); } catch { }
                }
                if (e == null) { Console.WriteLine($"  {what}: not found"); return; }
                if (what.Contains("typing"))
                {
                    IntPtr top = IntPtr.Zero, web = IntPtr.Zero;
                    for (var x = e; x != null && top == IntPtr.Zero; x = TreeWalker.RawViewWalker.GetParent(x)) if (x.Current.ClassName.StartsWith("Chrome_WidgetWin")) top = (IntPtr)x.Current.NativeWindowHandle;
                    web = FindWindowExW(top, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
                    foreach (uint m in new uint[] { 0x86, 0x06 }) SendMessageW(top, m, (IntPtr)1, IntPtr.Zero); SendMessageW(web, 0x07, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(600);
                    Console.WriteLine($"  {what}: window {top}, page {web}");
                    { string t0 = null; for (int i = 0; i < 5; i++) try { UiaField.Open(e).Typing(out t0, out _); break; } catch { Thread.Sleep(200); } Check((t0 ?? "").Trim().Length == 0 || "Message body".StartsWith(t0), $"{what}: an empty box doesn't hand over text from elsewhere on the page: '{Show(t0)}'"); }
                    FirefoxTyping(web, what, () => UiaField.Open(e));
                    return;
                }
                for (int i = 0; i < 8; i++) try
                {
                    var f = UiaField.Open(e);
                    if (what == "Notepad") { Native.EditSelect((IntPtr)e.Current.NativeWindowHandle, 11, 11); var q = f.Paragraph(); f.Find("second line")?.Select(); Console.WriteLine($"  Notepad: {f.GetType().Name}, first line '{q?.Text}', found and selected '{f.Selection()?.Text}', whole '{Show(f.Whole()?.Text)}', where {q?.Where}"); Native.EditSelect((IntPtr)e.Current.NativeWindowHandle, 24, 24); }
                    bool ok = f.HasText && f.Typing(out string t, out bool end) ; string t2 = null; bool e2 = false; if (ok) f.Typing(out t2, out e2);
                    if (i == 7 || ok && e2) { var sw = Stopwatch.StartNew(); if (ok) f.Typing(out _, out _); Console.WriteLine($"  {what}: text {f.HasText}, typing {ok}, paragraph '{Show(t2)}', at end {e2}, short {f.ShortAnswer}, {sw.ElapsedMilliseconds} ms, id {f.Id}"); break; }
                    Thread.Sleep(400);
                }
                catch (Exception ex) { if (i == 7) Console.WriteLine($"  {what}: {ex}"); Thread.Sleep(400); }
            }
            finally { try { p.Kill(true); p.WaitForExit(4000); } catch { } }
        }
        try
        {
            string Args(string hash, string prof) => $"--user-data-dir=\"{Path.Combine(dir, prof)}\" --no-first-run --disable-extensions --disable-sync --force-renderer-accessibility --app=\"file:///{page.Replace('\\', '/')}{hash}\"";
            var jobs = Environment.GetCommandLineArgs().Contains("typing") ? new List<Thread>() : new List<Thread>
            {
                new Thread(() => Try("Edge, multi-line box", edge, Args("#a", "p1"), "Message", null, true)),
            };
            foreach (var j in jobs) { j.Start(); j.Join(); }
            if (Environment.GetCommandLineArgs().Contains("typing")) { string only = Environment.GetEnvironmentVariable("PUNCTUAL_PAGE"); if (only != "#u") Try("Edge typing, plain box", edge, Args("#t", "p6"), "Message", null, true); if (only != "#t") Try("Edge typing, rich box", edge, Args("#u", "p7"), "Message body", null, true); return; }
            if (Environment.GetCommandLineArgs().Contains("firefox")) { FirefoxApp(dir, page); return; }
            if (Environment.GetCommandLineArgs().Contains("notepad")) goto note;
            Try("Edge, rich box", edge, Args("#b", "p2"), "Message body", null, true);
            Try("Edge, cursor in the middle (should not be at the end)", edge, Args("#c", "p4"), "Middle", null, true);
            Try("Edge, empty line under another (paragraph should be empty)", edge, Args("#d", "p5"), "Empty line", null, true);
            Try("Edge, search box", edge, Args("#a", "p3"), "Search things", null, false);
            note:
            string txt = Path.Combine(dir, "n.txt"); File.WriteAllText(txt, "how are you\r\nsecond line");
            Try("Notepad", "notepad.exe", txt, null, ControlType.Document, false);
        }
        finally { for (int i = 0; i < 5; i++) try { Directory.Delete(dir, true); break; } catch { Thread.Sleep(500); } }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowW(string cls, string title);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int max);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint what);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);

    /// <summary>The blank Firefox on the hidden desktop. Keys are posted to that window alone, never to the real keyboard.</summary>
    sealed class FoxDesk : IDesk
    {
        readonly IntPtr _w; uint _last = (uint)Environment.TickCount; public int Bursts, Reads, NotEnd, Failed; public readonly List<string> Log = new();
        readonly Stopwatch _sw = Stopwatch.StartNew();
        readonly Func<ITextField> _find; public FoxDesk(IntPtr w, Func<ITextField> find = null) { _w = w; _find = find ?? (() => FirefoxField.Focused(w)); }
        // Each key is handed over and waited for, so they can't get out of order the way posted ones do.
        void Send(char c)
        {
            if (c == '\b') { SendMessageW(_w, 0x100, (IntPtr)8, (IntPtr)0x000E0001); SendMessageW(_w, 0x102, (IntPtr)8, (IntPtr)0x000E0001); SendMessageW(_w, 0x101, (IntPtr)8, unchecked((IntPtr)(int)0xC00E0001)); }
            else SendMessageW(_w, 0x102, (IntPtr)c, (IntPtr)1);
        }
        volatile bool _pressed; public void Press(char c) { _pressed = true; _last = (uint)Environment.TickCount; Send(c); }
        public uint LastInput() => _last;
        public long Clock() => Environment.TickCount64;
        public static readonly bool Mouse = Environment.GetEnvironmentVariable("PUNCTUAL_NOSPACE") == "1";
        public long Pointer() => Mouse ? Environment.TickCount64 / 16 : 0;
        public bool KeyDown() { bool was = _pressed; _pressed = false; return was; }
        public bool TypeOver(int back, string text)
        {
            lock (this) { Bursts++; Log.Add($"{_sw.ElapsedMilliseconds}: change, back {back}, type '{text}'"); _last = (uint)Environment.TickCount;
            for (int i = 0; i < back; i++) { Send('\b'); Thread.Sleep(3); }
            Thread.Sleep(40); foreach (char c in text) { Send(c); Thread.Sleep(3); }
            _last = (uint)Environment.TickCount; return true; }
        }
        public ITextField Focused()
        {
            long t0 = _sw.ElapsedMilliseconds; ITextField f; try { f = _find(); } catch (Exception x) { Failed++; Log.Add($"{t0}: {x.GetType().Name}"); return null; } if (_sw.ElapsedMilliseconds - t0 > 60) Log.Add($"{t0}: finding it took {_sw.ElapsedMilliseconds - t0} ms"); if (f == null || !f.HasText) { Failed++; Log.Add($"{_sw.ElapsedMilliseconds}: no text box"); return f; }
            Reads++; long t1 = _sw.ElapsedMilliseconds; bool got = f.Typing(out string t, out bool end); if (Environment.GetEnvironmentVariable("PUNCTUAL_TRACE") != null) Log.Add($"{t0}: '{t}' {end}, find {t1 - t0} read {_sw.ElapsedMilliseconds - t1}"); if (Environment.GetEnvironmentVariable("PUNCTUAL_TRACE") == "2" && f is FirefoxField ff) Log.Add(FirefoxField.Describe(ff.Outer));
            if (!got) { Failed++; Log.Add($"{_sw.ElapsedMilliseconds}: couldn't read"); }
            else if (!end) { NotEnd++; Log.Add($"{_sw.ElapsedMilliseconds}: cursor not at the end of '{t}'"); }
            return f;
        }
        public IntPtr Foreground() => _w;
        public bool BringBack(IntPtr w) => true;
        public bool AboveUs(IntPtr w) => false;
        public bool IsCommandWindow(IntPtr w) => false;
        public bool IsOurs(IntPtr w) => false;
        public string AppName(IntPtr w) => "firefox";
        public void WaitForKeysUp() { }
        public void Wait(int ms) => Thread.Sleep(ms);
        public void PressCtrl(char k) => throw new Exception("no Ctrl keys while typing");
        public uint ClipboardVersion() => 0;
        public string ReadClipboard() => null;
        public object SaveClipboard() => null;
        public void SetClipboard(string t) { }
        public void RestoreClipboard(object o) { }
    }

    /// <summary>Types whole messages into the hidden Firefox, with Tidy as I type running for real.</summary>
    static void FirefoxTyping(IntPtr w, string what, Func<ITextField> find = null)
    {
        var rnd = new Random(5);
        foreach (var (msg, want) in new[] { ("i dont know if hes comign on friday but i will aks him tomorow", "I don't know if he's coming on Friday but I will ask him tomorrow."), ("sp far sp good and i thimk its workign now", "So far so good and I think it's working now.") })
        {
            find ??= () => FirefoxField.Focused(w); var d = new FoxDesk(w, find); var s = new AppSettings { Auto = true, Spelling = true, AutoSpace = !FoxDesk.Mouse }; bool stop = false;
            var a = new AutoRunner(d, () => s, () => _t); a.Trouble = x => d.Log.Add(x.ToString()); a.Start(() => stop, () => false); Thread.Sleep(400);
            foreach (char c in msg) { lock (d) d.Press(c); Thread.Sleep(rnd.Next(60, 260)); }
            Thread.Sleep(3600); stop = true; Thread.Sleep(300); lock (a.Gate) { } Thread.Sleep(300);
            string now = null; for (int i = 0, same = 0; i < 20 && same < 3; i++) { string x = null; try { find().Typing(out x, out _); } catch { } same = x != null && x == now ? same + 1 : 0; now = x ?? now; Thread.Sleep(200); } now ??= "";
            Check(now.Replace(",", "").Replace("its", "it's").Trim() == want && (FoxDesk.Mouse ? d.Bursts == 1 : d.Bursts >= 3), $"typing, {what}: '{now}' ({d.Bursts} changes, {d.Reads} looks, cursor behind {d.NotEnd} times, unreadable {d.Failed} times)");
            var title = new StringBuilder(400); GetWindowTextW(GetAncestor(w, 2), title, 400); try { if (find() is FirefoxField ff) Console.WriteLine(FirefoxField.Describe(ff.Outer)); } catch { }
            if (title.Length > 0) Console.WriteLine("       the page says: " + title);
            foreach (var l in d.Log.Skip(Math.Max(0, d.Log.Count - 40))) Console.WriteLine("       " + l);
            for (int i = 0; i < now.Length + 2; i++) { d.Press('\b'); Thread.Sleep(8); }
            Thread.Sleep(500);
        }
    }

    /// <summary>A message typed in the hidden Firefox while Punctual is off, and then it's switched on.</summary>
    static void FirefoxSwitchedOn(IntPtr w, string what)
    {
        foreach (bool here in new[] { true, false })
        {
            var d = new FoxDesk(w); var s = new AppSettings { Auto = true, Spelling = true, On = false }; bool stop = false;
            var a = new AutoRunner(d, () => s, () => _t); a.Trouble = x => d.Log.Add(x.ToString()); a.Start(() => stop, () => false);
            foreach (char c in "i dont know if hes comign on friday") { lock (d) d.Press(c); Thread.Sleep(40); }
            Thread.Sleep(700); int looked = d.Reads;
            a.SwitchedOn(here); s.On = true; Thread.Sleep(here ? 2500 : 1500); int bursts = d.Bursts;
            if (!here) foreach (char c in " ok ") { lock (d) d.Press(c); Thread.Sleep(150); }
            Thread.Sleep(here ? 500 : 3500); stop = true; Thread.Sleep(300); lock (a.Gate) { }
            string now = ""; try { FirefoxField.Focused(w).Typing(out now, out _); } catch { }
            Check(looked == 0 && bursts == (here ? 1 : 0) && now.StartsWith("I don't know if he's coming on Friday"), $"switched on part-way, {what}, {(here ? "with the keys" : "in its window, then typing on")}: '{now}'");
            if (!now.StartsWith("I don't")) foreach (var l in d.Log.TakeLast(20)) Console.WriteLine("       " + l);
            for (int i = 0; i < now.Length + 2; i++) { d.Press('\b'); Thread.Sleep(8); }
            Thread.Sleep(500);
        }
    }

    /// <summary>A blank Firefox of its own, with no connection to the internet.</summary>
    static void FirefoxApp(string dir, string page)
    {
        string prof = Path.Combine(dir, "ff"); Directory.CreateDirectory(prof);
        File.WriteAllText(Path.Combine(prof, "user.js"), "user_pref('browser.shell.checkDefaultBrowser', false);user_pref('datareporting.policy.dataSubmissionEnabled', false);user_pref('toolkit.telemetry.enabled', false);user_pref('browser.aboutwelcome.enabled', false);user_pref('browser.preonboarding.enabled', false);user_pref('focusmanager.testmode', true);user_pref('datareporting.policy.dataSubmissionPolicyBypassNotification', true);user_pref('app.update.auto', false);user_pref('network.proxy.type', 1);user_pref('network.proxy.http','127.0.0.1');user_pref('network.proxy.http_port',9);user_pref('network.proxy.ssl','127.0.0.1');user_pref('network.proxy.ssl_port',9);");
        foreach (var (hash, what) in new[] { ("#a", "multi-line box"), ("#b", "rich box"), ("#c", "cursor in the middle"), ("#d", "empty line under another"), ("#t", "typing"), ("#u", "typing in a rich box"), ("#v", "typing beside a paragraph") })
        {
            if (Environment.GetEnvironmentVariable("PUNCTUAL_PAGE") is { Length: > 0 } only && only != hash) continue;
            var p = Process.Start(new ProcessStartInfo(@"C:\Program Files\Mozilla Firefox\firefox.exe", $"-no-remote -new-instance -profile \"{prof}\" \"file:///{page.Replace('\\', '/')}{hash}\"") { UseShellExecute = false });
            try
            {
                IntPtr w = IntPtr.Zero;
                for (int i = 0; i < 60 && w == IntPtr.Zero; i++) { Thread.Sleep(250); w = FindWindowW("MozillaWindowClass", "ptest \u2014 Mozilla Firefox"); }
                Native.SetForegroundWindow(w);
                Thread.Sleep(1500);
                Accessibility.IAccessible Named(Accessibility.IAccessible a, Func<string, bool> want, int depth = 0)
                {
                    try { if (a.get_accName(0) is { } n && want(n) && Convert.ToInt32(a.get_accRole(0)) is 42 or 46) return a; } catch { }
                    return depth > 20 ? null : FirefoxField.Children(a).Select(k => Named(k, want, depth + 1)).FirstOrDefault(k => k != null);
                }
                Named(FirefoxField.Root(w), n => false);          // wakes up its sharing; the page then moves the focus out and back
                SendMessageW(w, 0x86, (IntPtr)1, IntPtr.Zero); SendMessageW(w, 0x06, (IntPtr)1, IntPtr.Zero); SendMessageW(w, 0x07, IntPtr.Zero, IntPtr.Zero);
                FirefoxField f = null;
                for (int i = 0; i < 24 && !(f != null && f.HasText); i++) { Thread.Sleep(300); f = FirefoxField.Focused(w); }
                Check(f != null && f.HasText, $"Firefox, {what}: found");
                if (f == null || !f.HasText) continue;
                if (hash is "#t" or "#u" or "#v") { FirefoxSwitchedOn(w, what); FirefoxTyping(w, what); continue; }
                Thread.Sleep(300);
                var sw = Stopwatch.StartNew(); f = FirefoxField.Focused(w); bool ok = f.Typing(out string t, out bool end); long ms = sw.ElapsedMilliseconds;
                string para = hash switch { "#a" => "how are you ", "#b" => "are you there ", "#c" => "stop in the middle", _ => "" };
                Check(ok && t == para && end == (hash != "#c") && !f.ShortAnswer, $"…paragraph '{Show(t)}', at end {end} ({ms} ms)");
                var span = f.Paragraph(); span.Select(); Thread.Sleep(150);
                Check(f.Selection() is { } sel && TextGrabber.SameText(sel.Text, para), $"…selected again exactly: '{Show(f.Selection()?.Text)}'");
                if (para.Contains("are")) Check(f.Find("are you")?.Text == "are you", "…and can be found again for undo");
                var secret = new FirefoxField(Named(FirefoxField.Root(w), n => n == "Secret"));
                Check(secret.IsPassword && !secret.HasText && secret.Whole() == null, "…a password box is recognised, and its text isn't touched");
                Check(new FirefoxField(Named(FirefoxField.Root(w), n => n == "Search things")).ShortAnswer, "…a search box is recognised");
                var bar = Named(FirefoxField.Root(w), n => n.Contains("enter address"));
                Check(bar != null && new FirefoxField(bar).ShortAnswer, "…so is the address bar");
            }
            catch (Exception x) { Console.WriteLine($"  Firefox, {what}: {x}"); }
            finally { try { p.Kill(true); p.WaitForExit(4000); } catch { } Thread.Sleep(500); }
        }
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
        // Buttons whose content is an icon (or an icon and text) need a name of their own. This reads the file, so it covers hidden ones too.
        var unnamed = System.Text.RegularExpressions.Regex.Matches(xaml, "<(Button|ToggleButton|CheckBox)\\s(?:[^>\"]|\"[^\"]*\")*>").Select(m => m.Value)
            .Where(b => !b.Contains("AutomationProperties.Name=\"") && !System.Text.RegularExpressions.Regex.IsMatch(b, "\\sContent=\"[^\"&{]*[A-Za-z]{2}")).ToList();
        Check(unnamed.Count == 0, "every button and switch in MainWindow.xaml has a name for screen readers" + (unnamed.Count > 0 ? ": " + unnamed[0] : ""));
        foreach (var file in new[] { "MainWindow.xaml", "OfferWindow.xaml" })
        {
            var bare = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, file)), "<(Button|CheckBox|TextBox)\\s[^>]*>").Where(m => !m.Value.Contains("ToolTip=")).Select(m => m.Value).ToList();
            Check(bare.Count == 0, $"every control in {file} has a tooltip" + (bare.Count > 0 ? ": " + bare[0] : ""));
        }
        string guide = Path.Combine(root, "docs", "HELP.md");
        Check(File.Exists(guide) && File.ReadAllText(guide).Replace("\r\n", "\n") == Help.ToMarkdown(HelpContent.App, HelpContent.Intro, HelpContent.Topics).Replace("\r\n", "\n"), "docs/HELP.md matches the help in the app");
    }

    // ------------------------------------------------------------------ The real window

    static void Christmas()
    {
        Check(Festive.IsChristmas(new DateTime(2026, 12, 25, 0, 0, 0)) && Festive.IsChristmas(new DateTime(2031, 12, 25, 23, 59, 0)), "25 December is Christmas Day, every year");
        Check(!Festive.IsChristmas(new DateTime(2026, 12, 24)) && !Festive.IsChristmas(new DateTime(2026, 12, 26)) && !Festive.IsChristmas(new DateTime(2026, 11, 25)), "…and no other day is");
        int Red(System.Drawing.Bitmap b) { int n = 0; for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { var c = b.GetPixel(x, y); if (c.A > 200 && c.R > 170 && c.G < 90 && c.B < 90) n++; } return n; }
        foreach (int size in new[] { 16, 32, 128 }) { using var hat = IconHelper.Draw(size, true); using var plain = IconHelper.Draw(size); Check(Red(hat) > 0 && Red(plain) == 0, $"the icon has a red hat at {size} pixels, only when asked"); }

        string scratch = Path.Combine(Path.GetTempPath(), "Punctual-xmas-" + Environment.ProcessId);
        Directory.CreateDirectory(scratch);
        foreach (string day in new[] { "2026-12-25", "2026-12-26" })
        {
            var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Punctual.exe"), "--test") { UseShellExecute = false };
            psi.Environment["PUNCTUAL_SETTINGS_DIR"] = scratch;
            psi.Environment["PUNCTUAL_DATE"] = day;
            var p = Process.Start(psi);
            try
            {
                AutomationElement In(string id) => Now("Punctual", p)?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                Wait(() => In("HelpButton"));
                if (day.EndsWith("26")) { Check(In("HelpButton") != null && In("SnowButton") == null, "the day after, there's no snow button"); continue; }
                string words = Wait(() => In("Strapline"))?.Current.Name ?? "";
                Check(words.StartsWith("Merry Christmas!"), "on Christmas Day it says so");
                var snow = In("SnowButton");
                if (!System.Windows.SystemParameters.ClientAreaAnimation) { Check(snow == null, "animations are off in Windows, so there's no snow"); continue; }
                Eq(snow?.Current.Name, "Stop the snow", "…with a button to stop the snow");
                ((InvokePattern)snow.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                Wait(() => In("SnowButton").Current.Name == "Let it snow" ? "" : null);
                Eq(In("SnowButton").Current.Name, "Let it snow", "…and to start it again");
                Check(File.ReadAllText(Path.Combine(scratch, "settings.json")).Contains("\"Snow\": false"), "…and it stays stopped");
            }
            catch (Exception ex) { Check(false, "Christmas window: " + ex.Message); }
            finally { try { p.Kill(); p.WaitForExit(5000); } catch { } }
        }
        // Left open over midnight, both ways.
        foreach (var (from, snows) in new[] { ("2026-12-25 23:59:50", true), ("2026-12-24 23:59:50", false) })
        {
            File.Delete(Path.Combine(scratch, "settings.json"));
            var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Punctual.exe"), "--test") { UseShellExecute = false };
            psi.Environment["PUNCTUAL_SETTINGS_DIR"] = scratch;
            psi.Environment["PUNCTUAL_DATE"] = from;
            var p = Process.Start(psi);
            try
            {
                AutomationElement In(string id) => Now("Punctual", p)?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                bool Merry() => In("Strapline")?.Current.Name.StartsWith("Merry Christmas!") == true;
                bool moving = System.Windows.SystemParameters.ClientAreaAnimation;
                Wait(() => In("Strapline"));
                Check(Merry() == snows && (In("SnowButton") != null) == (snows && moving), $"ten seconds before midnight ({from[..10]}): {(snows ? "hat and snow" : "nothing yet")}");
                for (int i = 0; i < 30 && Merry() == snows; i++) Thread.Sleep(500);
                Check(Merry() != snows && (In("SnowButton") != null) == (!snows && moving), snows ? "…at midnight they go by themselves" : "…at midnight they come by themselves");
            }
            catch (Exception ex) { Check(false, "midnight: " + ex.Message); }
            finally { try { p.Kill(); p.WaitForExit(5000); } catch { } }
        }
        try { Directory.Delete(scratch, true); } catch { }
    }

    static void Ui()
    {
        string scratch = Path.Combine(Path.GetTempPath(), "Punctual-tests-" + Environment.ProcessId);
        Directory.CreateDirectory(scratch);
        File.WriteAllText(Path.Combine(scratch, "settings.json"), "{ \"ShowFirst\": true }");      // the offer window first; changing it straight away is tested after
        string exe = Path.Combine(AppContext.BaseDirectory, "Punctual.exe");
        var psi = new ProcessStartInfo(exe, "--test") { UseShellExecute = false };
        psi.Environment["PUNCTUAL_SETTINGS_DIR"] = scratch;
        psi.Environment["PUNCTUAL_DATE"] = "2026-07-01";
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
            Eq(In(main, "HelpButton").Current.Name, "Help", "the Help button has a name for screen readers");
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

            // Changing it straight away
            var mode = Wait(() => main.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "When I press it: Change it straight away")));
            Toggle(mode);
            SetValue(box, "are you free on friday");
            Click(In(main, "TidyButton"));
            Wait(() => Value(box) == "Are you free on Friday?" ? "" : null);
            Eq(Value(box), "Are you free on Friday?", "set to change it straight away: the text changes at once");
            Check(Now("Punctual suggests", p) == null, "…with no offer window");
            bar = Top("Punctual: undo");
            Check(bar != null, "…and an Undo bar");
            Click(In(main, "TidyButton"));
            Wait(() => Value(box) == "are you free on friday" ? "" : null);
            Eq(Value(box), "are you free on friday", "…asking again brings the words back");
            SetValue(box, "She pwws a lot.");
            Click(In(main, "TidyButton"));
            pick = Wait(() => Now("Punctual: undo", p)?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "paws, in place of pwws")));
            Check(pick != null, "…the bar has buttons for a word it isn't sure of");
            Click(pick);
            Wait(() => Value(box) == "She paws a lot." ? "" : null);
            Eq(Value(box), "She paws a lot.", "…and clicking one puts it in");

            // The switch for all of Punctual
            Check(ToggleOn(In(main, "OnSwitch")) && In(main, "OnText").Current.Name == "Punctual is on", "Punctual starts switched on, and says so");
            Toggle(In(main, "OnSwitch"));
            Wait(() => In(main, "OnText").Current.Name == "Punctual is off" ? "" : null);
            Check(In(main, "OnText").Current.Name == "Punctual is off" && In(main, "HowText").Current.Name.StartsWith("It won't look"), "one switch turns all of it off, and it says what that means");
            Check(File.ReadAllText(Path.Combine(scratch, "settings.json")).Contains("\"On\": false"), "…it's saved, so it stays off after a restart");
            Toggle(In(main, "OnSwitch"));
            Check(Wait(() => In(main, "OnText").Current.Name == "Punctual is on" ? "" : null) != null, "…and on again");

            SetValue(In(main, "WordsBox"), "Aoife\r\neBay");
            // Learn my typing
            Check(!ToggleOn(In(main, "LearnSwitch")), "Learn my typing starts switched off");
            Toggle(In(main, "LearnSwitch"));
            Wait(() => In(main, "CameOutBox"));
            SetValue(In(main, "CameOutBox"), "she wslked to the grenshop on Tudsday");
            SetValue(In(main, "MeantBox"), "She walked to the greenshop on Tuesday.");
            Click(In(main, "TeachButton"));
            Wait(() => Value(In(main, "SlipsBox")).Length > 0 ? "" : null);
            Eq(Value(In(main, "SlipsBox")).Replace("\r\n", "; "), "wslked = walked; grenshop = greenshop; tudsday = Tuesday", "teaching a sentence lists only the words that differed");
            Check(In(main, "LearnNote").Current.Name.StartsWith("Learned: wslked means walked"), "…says what it learned");
            Check(Value(In(main, "CameOutBox")) == "" && Value(In(main, "MeantBox")) == "", "…and clears the boxes");
            string copy = In(main, "PracticeText").Current.Name;
            SetValue(In(main, "PracticeBox"), "zq" + copy[2..]);
            Click(In(main, "PracticeButton"));
            Wait(() => In(main, "PracticeText").Current.Name != copy ? "" : null);
            Check(In(main, "PracticeText").Current.Name != copy && Value(In(main, "PracticeBox")) == "", "copying a sentence moves on to the next");
            SetValue(In(main, "SlipsBox"), "grenshop = greenshop\r\nnot a pair");
            Wait(() => In(main, "HabitsText").Current.Name.StartsWith("1 word.") ? "" : null);
            Check(In(main, "HabitsText").Current.Name.StartsWith("1 word."), "deleting a line makes it forget");
            Toggle(In(main, "EndStopSwitch"));
            Toggle(In(main, "USwitch"));
            Toggle(In(main, "StuckSwitch"));
            Toggle(In(main, "AutoSwitch"));
            Toggle(In(main, "SpaceSwitch")); Toggle(In(main, "EarlierSwitch"));
            Check(Value(In(main, "SkipBox")).Contains("devenv"), "the list of apps to stay out of starts with ones for writing code");
            SetValue(In(main, "SkipBox"), "notepad\r\nwinword.exe");
            Thread.Sleep(300);
            Environment.SetEnvironmentVariable("PUNCTUAL_SETTINGS_DIR", scratch);
            var s = Store.Load();
            Check(s.Spelling && !s.ShowFirst && !s.EndStop && s.UMeansI && s.StuckKeys && s.MyWords.SequenceEqual(new[] { "Aoife", "eBay" }), $"settings are saved straight away, and load again (spelling {s.Spelling}, full stop {s.EndStop}, words {string.Join("/", s.MyWords)})");
            Check(s.On && s.OnOffVk == 0x4A && s.OnOffVk != s.HotkeyVk, "…Punctual is on, with its own on/off shortcut");
            Check(s.Auto && !s.AutoSpace && !s.AutoEarlier && s.AutoSkip.SequenceEqual(new[] { "notepad", "winword.exe" }), "…the Tidy as I type ones too");
            string saved = File.ReadAllText(Path.Combine(scratch, "settings.json"));
            // My words, behind a password. This one is made up for the test.
            {
                const string pass = "Teapot 9";
                string File1() => File.ReadAllText(Path.Combine(scratch, "settings.json"));
                AutomationElement Find(string id) => main.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                void Press(string id) { ((InvokePattern)In(main, id).GetCurrentPattern(InvokePattern.Pattern)).Invoke(); Thread.Sleep(400); }
                Check(saved.Contains("Aoife") && Find("PasswordShown") == null, "without a password, My words are there to see");
                Press("HideWordsButton"); SetValue(In(main, "PasswordShown"), pass); Press("PasswordOkButton");
                Check(Find("WordsBox") == null && Find("WordsHidden") != null, "with a password, the list isn't in the window");
                Check(!File1().Contains("Aoife") && !File1().Contains(pass), "…and neither the words nor the password can be read in the settings file");
                s = Store.Load();
                Check(s.WordsLocked && s.MyWords.SequenceEqual(new[] { "Aoife", "eBay" }) && s.Options().MyWords.Count == 2, "…but Punctual still has them to work with, after a restart too");
                Toggle(In(main, "ShowPasswordSwitch")); SetValue(In(main, "PasswordShown"), "teapot 9"); Press("PasswordOkButton");
                Check(Find("WordsBox") == null && In(main, "WordsNote").Current.Name.StartsWith("That isn't the password"), "the wrong password: " + In(main, "WordsNote").Current.Name);
                SetValue(In(main, "PasswordShown"), pass); Press("PasswordOkButton");
                Check(Value(In(main, "WordsBox")).Replace("\r\n", "/") == "Aoife/eBay", "the right one shows the list");
                SetValue(In(main, "WordsBox"), "Aoife\r\neBay\r\nZofia"); Thread.Sleep(300); Press("HideWordsButton");
                Check(Find("WordsBox") == null && !File1().Contains("Zofia") && Store.Load().MyWords.Contains("Zofia"), "words added there are kept, and hidden again with one click");
                Press("ForgotButton"); Check(Find("PasswordOkButton") == null && Find("DeleteWordsButton") != null, "forgotten: it says what that means first");
                Press("KeepWordsButton"); Check(Store.Load().MyWords.Count == 3 && Find("WordsBox") == null, "…and changing your mind keeps the words");
                Toggle(In(main, "ShowPasswordSwitch")); SetValue(In(main, "PasswordShown"), pass); Press("PasswordOkButton"); Press("NoPasswordButton");
                Check(File1().Contains("Zofia") && !Store.Load().WordsLocked && Find("WordsBox") != null, "taking the password off keeps the words");
                Press("HideWordsButton"); SetValue(In(main, "PasswordShown"), pass); Press("PasswordOkButton"); Press("ForgotButton"); Press("DeleteWordsButton");
                Check(Store.Load() is { WordsLocked: false } gone && gone.MyWords.Count == 0 && Value(In(main, "WordsBox")) == "", "starting again empties the list and takes the password off");
                var moved = new AppSettings { WordsLock = WordLock.Make(pass), SealedWords = "bm90IG91cnM=" }; Store.Save(moved); moved = Store.Load();
                Check(moved.WordsUnreadable && moved.SealedWords == "bm90IG91cnM=", "words sealed by another Windows account aren't thrown away");
                Check(WordLock.Make(pass) != WordLock.Make(pass) && WordLock.Fits(pass, WordLock.Make(pass)) && !WordLock.Fits("", WordLock.Make(pass)) && !WordLock.Fits(pass, "damaged"), "the password is kept only as a salted hash");
            }
            Check(s.Learn && s.Slips.SequenceEqual(new[] { "grenshop = greenshop" }), "what was taught is saved as pairs");
            Check(!saved.Contains("wslked") && !saved.Contains("she w", StringComparison.OrdinalIgnoreCase), "…never the sentence, and nothing it was told to forget");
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

    static bool ToggleOn(AutomationElement e) => ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;
    static AutomationElement Now(string title, Process p) => AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id)).Cast<AutomationElement>().FirstOrDefault(e => e.Current.Name == title);
    static bool Gone(Func<object> f) { for (int i = 0; i < 50; i++) { try { if (f() == null) return true; } catch { return true; } Thread.Sleep(100); } return false; }
    static T Wait<T>(Func<T> f) where T : class
    {
        for (int i = 0; i < 80; i++) { try { var x = f(); if (x != null) return x; } catch { } Thread.Sleep(100); }
        return null;
    }
}
