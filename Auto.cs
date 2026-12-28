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
using System.Threading;

namespace Punctual
{
    /// <summary>A change to the end of what was just typed: this many Backspaces, then these characters.</summary>
    public sealed class TailEdit
    {
        public int Back;
        public string Type;
        public TidyResult Result;
    }

    /// <summary>
    /// Follows one paragraph while it's being typed. It remembers what the person really typed, apart from what Punctual
    /// made of it, so each new look starts from their own words: a full stop put in at a pause goes again if they carry on.
    /// It works on words typed while it was watching, and on the paragraph in hand when the person switches it on. What else was there before, was pasted, or was gone back into and
    /// corrected by hand is settled: it stays as it is, and only what's typed after it is tidied.
    /// </summary>
    public sealed class AutoTyping
    {
        /// <summary>How much may already be there when a paragraph is first seen and still count as just typed.</summary>
        const int JustStarted = 12;
        const int MaxTail = 1500, MinWords = 3;

        sealed class State { public string Text; public List<Piece> Pieces; public bool Off, Fresh, Word, Whole; public int Settled; public HashSet<string> Done; }

        State _s;
        string _field;
        long _seenAt;
        /// <summary>When the text last changed.</summary>
        public long TextAt { get; private set; }
        /// <summary>There's something new to look at once they pause.</summary>
        public bool Waiting => _s != null && !_s.Off && _s.Fresh;
        readonly List<State> _before = new List<State>();

        /// <summary>The paragraph as it is now.</summary>
        public string Now => _s?.Text;
        /// <summary>What the person typed.</summary>
        public string Typed => _s == null ? null : string.Concat(_s.Pieces.Select(p => p.Was));
        /// <summary>This paragraph is being left alone.</summary>
        public bool Off => _s == null || _s.Off;

        static State New(string text, bool off) => new State { Text = text, Pieces = Plain(text), Off = off, Fresh = !off, Word = !off, Done = new HashSet<string>() };
        /// <summary>Text that isn't Punctual's to change, though what comes after it is.</summary>
        static State Settle(string text) { var s = New(text, false); s.Settled = text.Length; s.Fresh = s.Word = false; return s; }
        static List<Piece> Plain(string t) => t.Length == 0 ? new List<Piece>() : new List<Piece> { new Piece(t, ChangeKind.None, t) };

        /// <summary>The person went to another box or app.</summary>
        public void Leave()
        {
            if (_s != null && _s.Text.Trim().Length > 0)
            {
                _before.RemoveAll(x => x.Text == _s.Text);
                _before.Add(_s);
                if (_before.Count > 6) _before.RemoveAt(0);
            }
            _s = null; _field = null;
        }

        /// <summary>It was switched on with this paragraph there already, which is asking for all of it to be tidied.</summary>
        /// <param name="now">Straight away. Otherwise once something more is typed there.</param>
        public void TakeAll(bool now)
        {
            if (_s == null) return;
            _s = New(_s.Text, false); _s.Fresh = _s.Word = _s.Whole = now;
            if (now) TextAt = 0;          // no need to wait for a pause
        }

        /// <summary>Forgets everything, when this is switched off.</summary>
        public void Forget() { _s = null; _field = null; _before.Clear(); }

        /// <summary>From now on this paragraph is the person's own business.</summary>
        public void LeaveAlone(string text) { if (_s != null) _s = New(text, true); }

        /// <summary>Punctual changed this paragraph another way (the shortcut): carry on from there.</summary>
        public void Adopt(TidyResult r)
        {
            if (_s == null || _s.Text != TextGrabber.Breaks(r.Original, "\n")) return;
            _s = New(r.Text, false); _s.Fresh = _s.Word = false;
            _s.Pieces = r.Pieces.ToList(); _s.Done.Add(r.Text);
        }

        void Begin(string text)
        {
            var known = text.Trim().Length == 0 ? null : _before.LastOrDefault(x => x.Text == text);
            // Words that were there already weren't typed just now, so they aren't Punctual's to change.
            _s = known ?? (text.Trim().Length > JustStarted ? Settle(text) : New(text, false));
            // Nothing is changed until something is typed: this might not be the person's at all, but a hint in an empty box.
            if (known == null) _s.Fresh = _s.Word = false;
        }

        /// <summary>Notes how the paragraph looks now.</summary>
        public void See(string field, string text, bool atEnd, long ms)
        {
            long since = ms - _seenAt; _seenAt = ms;
            if (_s == null || field != _field || text != _s.Text) TextAt = ms;
            // Web pages sometimes rebuild the box while it's being typed in: the same words in the same window go on as they were.
            if (_s != null && field != _field && field.Split('/')[0] == _field.Split('/')[0] && _s.Text.Trim().Length >= 3 && text.StartsWith(_s.Text, StringComparison.Ordinal) && text.Length - _s.Text.Length <= JustStarted) _field = field;
            if (_s == null || field != _field) { Leave(); _field = field; Begin(text); return; }
            if (text == _s.Text) return;
            if (text.Trim().Length == 0) { _s = New(text, false); return; }
            int k = Same(_s.Text, text);
            if (_s.Text.Trim().Length > 0 && k < Math.Min(_s.Text.Length, text.Length) / 2.0) { Leave(); _field = field; Begin(text); return; }
            if (_s.Off) { _s = New(text, true); return; }
            // Changed in the middle: that's a correction by hand. A lot at once: that's pasted, not typed.
            if (!atEnd || text.Length - k > 30 + since / 50 || SameEnd(_s.Text, text, k) >= 4) { var done = _s.Done; _s = Settle(text); _s.Done = done; return; }
            _s.Settled = Math.Min(_s.Settled, k);
            _s.Pieces = Cut(_s.Pieces, k);
            if (text.Length > k) _s.Pieces.Add(new Piece(text.Substring(k), ChangeKind.None, text.Substring(k)));
            _s.Text = text; _s.Fresh = _s.Word = true; _s.Whole = false;
        }

        /// <summary>The first k characters of what's on the screen, still knowing what was typed for them.</summary>
        static List<Piece> Cut(List<Piece> pieces, int k)
        {
            var l = new List<Piece>();
            foreach (var p in pieces)
            {
                if (k <= 0) break;
                if (p.Text.Length <= k) { l.Add(p); k -= p.Text.Length; continue; }
                string t = p.Text.Substring(0, k);
                l.Add(new Piece(t, p.Kind, p.Was.Length == p.Text.Length ? p.Was.Substring(0, k) : t));
                k = 0;
            }
            return l;
        }

        /// <summary>How much of the end is the same, after the first k characters.</summary>
        static int SameEnd(string a, string b, int k) { int i = 0; while (i < a.Length - k && i < b.Length - k && a[a.Length - 1 - i] == b[b.Length - 1 - i]) i++; return i; }

        static int Same(string a, string b) { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return i; }

        /// <summary>A word was just finished with a space, and hasn't been looked at yet.</summary>
        public bool WordDone => _s != null && !_s.Off && _s.Word && _s.Text.EndsWith(' ');

        /// <summary>The change to make, or null. Asks once for each new thing typed.</summary>
        /// <param name="shortToo">At a pause, tidy one or two words as well, though without a mark on the end: nothing else will.</param>
        /// <param name="pause">True after a pause, when the sentence may be over. False after a space: then no mark goes on the end yet.</param>
        public TailEdit Decide(Tidier tidier, TidyOptions options, bool pause, bool shortToo = false)
        {
            if (_s == null || _s.Off || !(pause ? _s.Fresh : WordDone)) return null;
            _s.Word = false;
            if (pause) _s.Fresh = false;
            string typed = Typed;
            int words = typed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
            bool few = words < MinWords;
            // A single word with no space after it may not be finished.
            if (typed.Length > MaxTail || pause && few && !(shortToo && (words == 2 || typed.EndsWith(' ')))) return null;
            if (!tidier.LooksEnglish(typed, options.MyWords)) return null;
            var r = tidier.Tidy(typed, options);
            // Just switched on: they may be in the middle of a sentence, or this may be a hint in an empty box.
            if (!pause || few || _s.Whole) r = NoEnd(r);
            if (_s.Settled > 0) r = After(r, _s.Settled);
            // An emoji among words that were there already: leave what's before it, rather than all of it.
            if (typed == _s.Text)
            {
                int first = Same(_s.Text, r.Text), last = _s.Text.Length - 1;
                while (last >= first && !Awkward(_s.Text[last])) last--;
                if (last >= first && last + 1 > _s.Settled) { _s.Settled = last + 1; r = After(r, _s.Settled); }
            }
            // If it was like this before and the person changed it, they didn't want it.
            if (r.Text == _s.Text || _s.Done.Contains(r.Text)) return null;
            int k = Same(_s.Text, r.Text);
            // Backspace takes emoji and some accents apart differently from app to app: don't go back over them.
            if (_s.Text.Skip(k).Concat(r.Text.Skip(k)).Any(Awkward)) return null;
            return new TailEdit { Back = _s.Text.Length - k, Type = r.Text.Substring(k), Result = r };
        }

        static bool Awkward(char c) => char.IsSurrogate(c) || char.IsControl(c) || c is '\u200D' or '\uFE0F' || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;

        /// <summary>The same with the first n characters just as they are.</summary>
        static TidyResult After(TidyResult r, int n)
        {
            string head = r.Original.Substring(0, n);
            var l = Plain(head);
            int at = 0;
            foreach (var p in r.Pieces)
            {
                int end = at + p.Was.Length;
                if (at >= n && (at > n || p.Was.Length > 0 || p.Kind != ChangeKind.None)) l.Add(p);
                else if (end > n) { string rest = p.Was.Substring(n - at); l.Add(new Piece(rest, ChangeKind.None, rest)); }
                at = end;
            }
            return new TidyResult { Original = r.Original, Text = string.Concat(l.Select(p => p.Text)), Pieces = l, Unsure = r.Unsure };
        }

        /// <summary>The same without a mark added after the last word: more words are probably coming.</summary>
        static TidyResult NoEnd(TidyResult r)
        {
            var l = r.Pieces.ToList();
            int i = l.FindLastIndex(p => p.Text.Trim().Length > 0);
            if (i < 0 || l[i].Kind != ChangeKind.Mark || l[i].Was.Length > 0) return r;
            l.RemoveAt(i);
            return new TidyResult { Original = r.Original, Text = string.Concat(l.Select(p => p.Text)), Pieces = l, Unsure = r.Unsure };
        }

        public void TryLater() { if (_s != null) _s.Fresh = _s.Word = true; }

        public void Did(TailEdit e) { _s.Text = e.Result.Text; _s.Pieces = e.Result.Pieces.ToList(); _s.Done.Add(e.Result.Text); }
    }

    /// <summary>
    /// "Tidy as I type". There's no keyboard hook: Windows says when a key or the mouse was last used, but not which, and
    /// Punctual then looks at the paragraph in the text box. After a space, or a pause, it puts the tidied end of it in, as one burst of
    /// Backspaces and characters that Windows keeps together, so a key pressed at that moment can't land in the middle.
    /// </summary>
    public sealed class AutoRunner
    {
        readonly IDesk _desk;
        readonly Func<AppSettings> _settings;
        readonly Func<Tidier> _tidier;
        readonly AutoTyping _typing = new AutoTyping();
        /// <summary>How long after the last key an app has surely shown it.</summary>
        const int Settled = 90;
        uint _tick, _act, _asked, _looked, _mine;
        long _pointer;
        bool _any, _again, _kept;
        /// <summary>How long an app may take to agree with itself on the text and the place of the cursor.</summary>
        const int CatchUp = 400;
        long _thinking;
        int _failed;
        string _expect, _was; long _expectUntil;

        /// <summary>Held while Punctual reads or changes text, so the shortcut and this never do so at once.</summary>
        public object Gate { get; } = new object();
        /// <summary>After each change: the window, what was typed, and what it became.</summary>
        public event Action<IntPtr, string, string> Changed;

        public AutoRunner(IDesk desk, Func<AppSettings> settings, Func<Tidier> tidier) { _desk = desk; _settings = settings; _tidier = tidier; }

        /// <summary>For the tests: what went wrong in a look.</summary>
        internal Action<Exception> Trouble;

        public void Start(Func<bool> stop, Func<bool> busy)
        {
            var t = new Thread(() =>
            {
                while (!stop())
                {
                    int rest = 80;
                    if (!_settings().AutoNow) { lock (Gate) { _typing.Forget(); Remember(false); } rest = 500; }
                    else if (!busy())
                    {
                        long a = Environment.TickCount64;
                        _thinking = 0;
                        // A box can vanish or be rebuilt in the middle of a look: look again, though not for ever.
                        try { lock (Gate) Step(); _failed = 0; } catch (Exception x) { _again = ++_failed < 6; Trouble?.Invoke(x); }
                        // An app that's slow to answer is asked less often. Punctual's own thinking doesn't count.
                        rest += (int)Math.Min(1500, Math.Max(0, Environment.TickCount64 - a - _thinking - 100) * 2);
                    }
                    Thread.Sleep(rest);
                }
            }) { IsBackground = true, Name = "Tidy as I type" };
            t.Start();
        }

        /// <summary>How long after switching on the first paragraph still counts as the one in hand.</summary>
        const int InHand = 120000;
        sealed class Request { public IntPtr Win; public bool Here; public long At; }
        volatile Request _asking; Request _all;

        /// <summary>The person has just switched this on: the paragraph they're in is to be tidied too, not only what comes next.</summary>
        /// <param name="here">With the keys, in the app in front: tidy it now. Otherwise wait until they type somewhere.</param>
        public void SwitchedOn(bool here)
        {
            var win = here ? _desk.Foreground() : IntPtr.Zero;
            here = win != IntPtr.Zero && !_desk.IsOurs(win);
            _asking = new Request { Here = here, Win = here ? win : IntPtr.Zero, At = _desk.Clock() };
        }

        void Remember(bool on) { if (on == _kept) return; _kept = on; _tidier()?.Keep(on); }

        /// <summary>One look. Reads nothing unless a key or the mouse was used since the last one.</summary>
        public void Step()
        {
            var s = _settings();
            if (Interlocked.Exchange(ref _asking, null) is { } asked) { _typing.Forget(); _expect = null; _all = s.AutoEarlier ? asked : null; _again = true; }
            if (_all != null && _desk.Clock() - _all.At > InHand) _all = null;
            uint tick = _desk.LastInput(); long pointer = _desk.Pointer();
            bool moved = !_any || tick != _tick, mouse = _any && pointer != _pointer;
            // Moving the mouse isn't typing: it mustn't put off a pause, or the end of a word.
            if (moved && (_desk.KeyDown() || !mouse)) _act = tick;
            _pointer = pointer;
            uint act = _act, idle = unchecked((uint)_desk.Clock() - act);
            bool paused = _typing.Waiting && _desk.Clock() - _typing.TextAt >= s.AutoPauseMs, settled = idle >= Settled;
            bool pause = paused && settled && _asked != tick, space = s.AutoSpace && settled && _looked != act;
            if (idle > 60000) Remember(false);
            if (!moved && !pause && !space && _expect == null && !_again) return;
            // Some apps take a moment before they can be read.
            _again = _all != null && _all.Here && _desk.Clock() - _all.At < 3000;
            _tick = tick; _any = true;
            if (settled) _looked = act;

            var win = _desk.Foreground();
            if (win == IntPtr.Zero || _desk.IsOurs(win) || _desk.IsCommandWindow(win) || _desk.AboveUs(win) || Skipped(_desk.AppName(win), s.AutoSkip)) { _typing.Leave(); Remember(false); _expect = null; return; }
            bool seen = Look(out string field, out string text, out bool atEnd);
            // Apps often show new text a moment before they say where the cursor is. Look again before making anything of it.
            if ((!seen || !atEnd) && idle < CatchUp && _typing.Now != null) { _again = true; if (settled) _looked = act - 1; return; }
            if (pause) _asked = tick;
            if (!seen) { _typing.Leave(); Remember(false); _expect = null; return; }
            field = win + "/" + field;

            if (_expect != null)
            {
                // Give the app a moment to show what was just put in, before taking what's there for the person's typing.
                bool here = text.StartsWith(_expect, StringComparison.Ordinal);
                if (!here && idle < 400 && _desk.Clock() < _expectUntil) return;
                // Not there, and nobody has typed since: this app did something else with it, so don't try again here.
                if (!here && unchecked(act - _mine) <= 60) { if (_desk.Clock() < _expectUntil) return; _typing.LeaveAlone(text); }
                // They've typed on, but after the old words: it was ignored.
                else if (!here && text.StartsWith(_was, StringComparison.Ordinal)) { _typing.LeaveAlone(text); }
                _expect = null;
            }
            string had = _typing.Now;
            _typing.See(field, text, atEnd, _desk.Clock());
            if (_all != null && atEnd && (!_all.Here || _all.Win == win)) { _typing.TakeAll(_all.Here); _all = null; _again = false; }
            // Typed while the mouse was moving too: give the app its moment to show the rest.
            if (mouse && _typing.Now != had) { _act = tick; if (unchecked((uint)_desk.Clock() - tick) < Settled) return; }
            if (text.Trim().Length == 0) Remember(false);
            if (!atEnd || !settled) return;
            if (pause && _desk.Clock() - _typing.TextAt < s.AutoPauseMs) pause = false;
            if (!pause && (!s.AutoSpace || !_typing.WordDone)) return;

            Remember(true);
            long before = Environment.TickCount64;
            var e = _typing.Decide(_tidier(), s.Options(), pause, !s.AutoSpace);
            _thinking = Environment.TickCount64 - before;
            if (e == null) return;
            // Look once more, right before changing anything: working it out took a moment.
            if (_desk.Foreground() != win || !Look(out string field2, out string text2, out bool end2) || win + "/" + field2 != field || text2 != text || !end2 || _desk.KeyDown() || _desk.LastInput() != tick && _desk.Pointer() == pointer || !_settings().AutoNow)
            { _typing.TryLater(); _asked = tick - 1; _looked = act - 1; return; }
            string typed = _typing.Typed;
            if (!_desk.TypeOver(e.Back, e.Type)) { _typing.LeaveAlone(text); return; }
            _typing.Did(e);
            _tick = _act = _mine = _looked = _desk.LastInput(); _pointer = _desk.Pointer();
            if (pause) _asked = _mine;
            _expect = e.Result.Text; _was = text; _expectUntil = _desk.Clock() + 3000;
            Changed?.Invoke(win, typed, e.Result.Text);
        }

        bool Look(out string field, out string text, out bool atEnd)
        {
            field = text = null; atEnd = false;
            var f = _desk.Focused();
            if (f == null || f.IsPassword || !f.HasText || f.ShortAnswer) return false;
            field = f.Id;
            return f.Typing(out text, out atEnd);
        }

        internal static bool Skipped(string app, IEnumerable<string> list) =>
            app == null || list.Any(x => string.Equals(x.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x.Trim()[..^4] : x.Trim(), app, StringComparison.OrdinalIgnoreCase));

        // Called while holding Gate.
        /// <summary>What the person typed for this text, if Punctual changed it as they went; otherwise null.</summary>
        public string WhatWasTyped(string text)
        {
            string t = TextGrabber.Breaks(text, "\n").Replace('\u00A0', ' ');
            return _settings().AutoNow && !_typing.Off && _typing.Now == t && _typing.Typed != t ? _typing.Typed : null;
        }
        public void PutBack(string typed) => _typing.LeaveAlone(TextGrabber.Breaks(typed, "\n"));
        public void Tidied(TidyResult r) => _typing.Adopt(r);
    }
}
