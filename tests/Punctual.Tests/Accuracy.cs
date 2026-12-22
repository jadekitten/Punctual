// Punctual accuracy measurements. Copyright (C) 2026 Sara Drew (jadekitten). SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Punctual;

/// <summary>Runs the test sentences through the real engine and counts what's right, missed and wrong.</summary>
static class Accuracy
{
    public sealed record Case(string Kind, string Typed, string[] Good);

    public static List<Case> Load(string file) => File.ReadAllLines(file).Where(l => l.Length > 0 && l[0] != '#').Select(l =>
    {
        var p = l.Split(" | ").Select(x => x.Trim().Replace("\\n", "\n")).ToArray();
        return new Case(p[0], p[1], p.Skip(2).ToArray());
    }).ToList();

    static string Letters(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>Marks after each word, and which letters are capitals, so two versions of a sentence can be compared.</summary>
    static (List<string> marks, List<bool> caps) Shape(string s)
    {
        var marks = new List<string>(); var caps = new List<bool>(); var gap = new StringBuilder();
        foreach (char c in s)
        {
            if (char.IsLetterOrDigit(c)) { marks.Add(gap.ToString()); gap.Clear(); caps.Add(char.IsUpper(c)); }
            else if (".,?!'’".Contains(c)) gap.Append(c);
        }
        marks.Add(gap.ToString());
        return (marks, caps);
    }

    public static (int exact, int total, int words) Run(string file, Tidier t, TidyOptions opt, StringBuilder md, string title)
    {
        var cases = Load(file);
        var byKind = new SortedDictionary<string, (int ok, int n)>();
        var bad = new List<(Case c, string got)>();
        int exact = 0, offered = 0, asked = 0, changedWords = 0, mr = 0, mm = 0, mw = 0, cr = 0, cm = 0, cw = 0;
        foreach (var c in cases)
        {
            var res = t.Tidy(c.Typed, opt);
            string got = res.Text;
            asked += res.Unsure.Count;
            bool ok = c.Good.Contains(got);
            byKind.TryGetValue(c.Kind, out var k);
            byKind[c.Kind] = (k.ok + (ok ? 1 : 0), k.n + 1);
            if (ok) exact++; else { bad.Add((c, got)); if (Picks(res.Unsure).Any(p => c.Good.Contains(t.Tidy(c.Typed, new TidyOptions { Spelling = opt.Spelling, Picks = p }).Text))) offered++; }
            if (!opt.Spelling && Letters(got) != Letters(c.Typed)) changedWords++;
            // Compare with the closest accepted answer.
            var g = Shape(got); var typed = Shape(c.Typed);
            var best = c.Good.Select(Shape).Where(x => x.caps.Count == g.caps.Count && typed.caps.Count == g.caps.Count)
                .OrderBy(x => x.marks.Zip(g.marks).Count(p => p.First != p.Second) + x.caps.Zip(g.caps).Count(p => p.First != p.Second)).Cast<(List<string> marks, List<bool> caps)?>().FirstOrDefault();
            if (best is not { } b) continue;
            for (int i = 0; i < g.marks.Count; i++)
            {
                if (g.marks[i] == b.marks[i]) { if (g.marks[i] != typed.marks[i]) mr++; }
                else if (g.marks[i] == typed.marks[i]) mm++;
                else mw++;
            }
            for (int i = 0; i < g.caps.Count; i++)
            {
                if (g.caps[i] == b.caps[i]) { if (g.caps[i] != typed.caps[i]) cr++; }
                else if (g.caps[i]) cw++;
                else cm++;
            }
        }
        md.Append($"\n## {title}\n\n**{exact} of {cases.Count}** came out exactly as an accepted answer ({100.0 * exact / cases.Count:0}%).\n\n");
        md.Append($"| | Right | Missed | Wrong |\n|---|---|---|---|\n| Marks added | {mr} | {mm} | {mw} |\n| Capitals added | {cr} | {cm} | {cw} |\n\n");
        if (!opt.Spelling) md.Append($"Sentences where a word was changed, added or lost: **{changedWords}**.\n\n");
        if (opt.Spelling) md.Append($"Punctual asked about {asked} words, and in **{offered}** more sentences clicking a word it offered gives the right answer.\n\n");
        Console.WriteLine($"        {title}: asked {asked}, right after clicking {offered} more");
        md.Append("| Kind of sentence | Exactly right |\n|---|---|\n");
        foreach (var k in byKind) md.Append($"| {k.Key} | {k.Value.ok} of {k.Value.n} |\n");
        md.Append("\nEvery one it got wrong:\n\n");
        foreach (var (c, got) in bad) md.Append($"- Typed: `{Show(c.Typed)}`<br>Punctual: `{Show(got)}`<br>Wanted: `{Show(c.Good[0])}`\n");
        if (bad.Count == 0) md.Append("- none\n");
        return (exact, cases.Count, changedWords);
    }

    /// <summary>Every way of answering the questions.</summary>
    static IEnumerable<Dictionary<string, string>> Picks(IReadOnlyList<Unsure> u)
    {
        IEnumerable<Dictionary<string, string>> all = new[] { new Dictionary<string, string>() };
        foreach (var x in u) all = all.SelectMany(d => x.Choices.Select(c => new Dictionary<string, string>(d) { [x.Typed] = c }).Append(d)).ToList();
        return all;
    }

    static string Show(string s) => s.Replace("\n", " ⏎ ");
}
