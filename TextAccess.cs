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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Threading;

namespace Punctual
{
    /// <summary>A stretch of text in some app's text box.</summary>
    public interface ITextSpan
    {
        string Text { get; }
        void Select();
        /// <summary>Where it is on the screen, in pixels, or Rect.Empty.</summary>
        Rect Where { get; }
        bool ReadOnly { get; }
    }

    /// <summary>The text box that has the keyboard focus, as Windows' accessibility interface shows it.</summary>
    public interface ITextField
    {
        bool IsPassword { get; }
        /// <summary>False when the app doesn't share its text this way.</summary>
        bool HasText { get; }
        ITextSpan Selection();
        ITextSpan Paragraph();
        ITextSpan Whole();
        ITextSpan Find(string text);
        /// <summary>Tells this box apart from others.</summary>
        string Id { get; }
        /// <summary>A search box, an address bar and the like, where sentences aren't wanted.</summary>
        bool ShortAnswer { get; }
        /// <summary>The paragraph the cursor is in, and whether the cursor is right at its end. False if it can't be told, or can't be edited.</summary>
        bool Typing(out string text, out bool atEnd);
    }

    /// <summary>Everything Punctual does to the rest of the computer goes through here, so the tests can use a pretend one.</summary>
    public interface IDesk
    {
        IntPtr Foreground();
        bool BringBack(IntPtr window);
        bool AboveUs(IntPtr window);
        bool IsCommandWindow(IntPtr window);
        void WaitForKeysUp();
        ITextField Focused();
        /// <summary>Presses Ctrl and this letter.</summary>
        void PressCtrl(char key);
        uint ClipboardVersion();
        string ReadClipboard();
        object SaveClipboard();
        void SetClipboard(string text);
        void RestoreClipboard(object saved);
        void Wait(int ms);

        // For "Tidy as I type"
        /// <summary>When a key or the mouse was last used, on the same clock as Clock.</summary>
        uint LastInput();
        long Clock();
        /// <summary>Where the mouse pointer is, as one number. Only used to tell moving the mouse from typing.</summary>
        long Pointer();
        /// <summary>Some key or mouse button is held, or was pressed since this was last asked. It never says which.</summary>
        bool KeyDown();
        bool IsOurs(IntPtr window);
        /// <summary>The program's name, such as "notepad".</summary>
        string AppName(IntPtr window);
        /// <summary>Presses Backspace this many times and types the text, all in one go.</summary>
        bool TypeOver(int back, string text);
    }

    /// <summary>Something Punctual can offer a tidier version of, and put back.</summary>
    public interface IOfferTarget
    {
        string Text { get; }
        Rect Where { get; }
        bool CanReplace { get; }
        /// <summary>Puts the new text in place. Returns null, or what went wrong in plain words.</summary>
        string Replace(string text);
        /// <summary>Puts the original words back. Returns null, or what went wrong.</summary>
        string Undo();
        /// <summary>False when the text can't be found again once it's been put in, so it can't be changed a second time.</summary>
        bool CanSwap { get; }
        /// <summary>Changes text that's there now for something else. Returns null, or what went wrong.</summary>
        string Swap(string now, string with);
    }

    public sealed class GrabResult
    {
        public IOfferTarget Target;
        /// <summary>Why there's nothing to offer, in plain words.</summary>
        public string Problem;
    }

    /// <summary>
    /// Takes the selected text (or the paragraph the cursor is in) from the app in front, and puts the new version back.
    /// Runs only when asked. Reading goes through Windows' accessibility interface where the app has it, and through
    /// Ctrl+C where it doesn't. The clipboard is put back as it was either way.
    /// </summary>
    public sealed class TextGrabber
    {
        public const string PasswordProblem = "This is a password box, so Punctual hasn't looked at it.";
        public const string SelectFirst = "Punctual can't see the text in this app yet. Click in your text once more, then ask again. If that doesn't help, select your words first, for example with Ctrl+A.";
        const string Moved = "The text changed while Punctual was working, so it left it alone. Please ask again.";
        const string NotTaken = "This app didn't take the new text, so your words are still as they were.";
        const string NotInFront = "Punctual couldn't get back to the app you were typing in, so nothing was changed. You can use Copy instead.";

        readonly IDesk _desk;
        public TextGrabber(IDesk desk) => _desk = desk;

        /// <summary>Text that Punctual typed in as you went, so that it can be put back.</summary>
        public IOfferTarget Followed(IntPtr win, string original, string now) => new SpanTarget(_desk, win, original, now);

        static GrabResult No(string why) => new GrabResult { Problem = why };

        public GrabResult Grab(bool wholeBox)
        {
            IntPtr win = _desk.Foreground();
            if (win == IntPtr.Zero) return No("Click in the text you want tidied, then ask again.");
            if (_desk.AboveUs(win)) return No("This program runs as administrator, and Windows doesn't let Punctual work in it. Copy your text into Punctual's own box instead.");
            if (_desk.IsCommandWindow(win)) return No("Punctual stays out of command windows, because Ctrl+C there would stop what's running.");
            _desk.WaitForKeysUp();

            var f = _desk.Focused();
            if (f != null && f.IsPassword) return No(PasswordProblem);
            if (f == null || !f.HasText)
            {
                // Browsers, and apps built like them, only start sharing their text once something has asked. Ask again.
                _desk.Wait(300);
                f = _desk.Focused();
                if (f != null && f.IsPassword) return No(PasswordProblem);
            }
            if (f != null && f.HasText)
            {
                var span = f.Selection();
                if (span == null || string.IsNullOrWhiteSpace(span.Text)) span = wholeBox ? f.Whole() : f.Paragraph();
                if (span != null)
                {
                    if (string.IsNullOrWhiteSpace(span.Text)) return No("There's no text here yet. Put the cursor in the words you want tidied, then ask again.");
                    return TextProblem(span.Text) is string p ? No(p) : new GrabResult { Target = new SpanTarget(_desk, win, span) };
                }
            }

            string text = CopySelection(_desk);
            if (string.IsNullOrWhiteSpace(text)) return No(SelectFirst);
            if (TextProblem(text) is string q) return No(q);
            // Some editors copy the whole line when nothing is selected. Pasting would then add a second copy.
            if (text.EndsWith("\n") || text.EndsWith("\r")) return No("Punctual can't tell exactly what's selected here. Select just your words, without the end of the line, then ask again.");
            return new GrabResult { Target = new CopyTarget(_desk, win, text) };
        }

        static string TextProblem(string t)
        {
            if (t.Length > Tidier.MaxLength) return $"That's a lot of text ({t.Length:N0} characters). Select a part of it, up to {Tidier.MaxLength:N0} characters, then ask again.";
            if (t.Any(c => c == '\uFFFC' || char.IsControl(c) && c is not ('\r' or '\n' or '\t' or '\v')))
                return "There's a picture, table or something else in this text that replacing it would lose. Select just the words, then ask again.";
            return null;
        }

        /// <summary>What Ctrl+C copies, or null if nothing was. The clipboard is put back.</summary>
        static string CopySelection(IDesk d)
        {
            var saved = d.SaveClipboard();
            if (saved == null) return null;                       // another program is using it: don't risk losing what's there
            uint before = d.ClipboardVersion();
            d.PressCtrl('C');
            for (int i = 0; i < 20 && d.ClipboardVersion() == before; i++) d.Wait(30);
            if (d.ClipboardVersion() == before) return null;      // nothing copied, so the clipboard is still as it was
            d.Wait(30);
            string text = d.ReadClipboard();
            d.RestoreClipboard(saved);
            return text;
        }

        static string Paste(IDesk d, string text)
        {
            var saved = d.SaveClipboard();
            if (saved == null) return "Another program is using the clipboard right now, so nothing was changed. Please try again.";
            d.SetClipboard(Breaks(text, "\r\n"));
            d.PressCtrl('V');
            d.Wait(400);                                          // let the app read it before putting the old clipboard back
            d.RestoreClipboard(saved);
            return null;
        }

        internal static string Breaks(string s, string with) => (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", with);
        internal static bool SameText(string a, string b) => Breaks(a, "\n").Replace('\u00A0', ' ') == Breaks(b, "\n").Replace('\u00A0', ' ');

        static string ReplaceSpan(IDesk d, ITextField f, ITextSpan span, string expect, string with)
        {
            if (!SameText(span.Text, expect)) return Moved;
            span.Select();
            d.Wait(40);
            var now = f?.Selection();
            if (now == null || !SameText(now.Text, expect)) return "Punctual couldn't select your text again in this app, so nothing was changed. You can use Copy instead.";
            if (Paste(d, with) is string p) return p;
            // Say so if the app ignored the paste, rather than claim it worked.
            var after = d.Focused();
            if (after != null && after.HasText && !SameText(expect, with) && after.Find(with) == null && after.Find(expect) != null) return NotTaken;
            return null;
        }

        /// <summary>Text read through the accessibility interface: it can be checked and selected again exactly.</summary>
        sealed class SpanTarget : IOfferTarget
        {
            readonly IDesk _d; readonly IntPtr _win; readonly ITextSpan _span;
            string _now;
            public string Text { get; }
            public Rect Where { get; }
            public bool CanReplace { get; }
            public SpanTarget(IDesk d, IntPtr win, ITextSpan span) { _d = d; _win = win; _span = span; Text = span.Text; Where = span.Where; CanReplace = !span.ReadOnly; }

            public SpanTarget(IDesk d, IntPtr win, string original, string now) { _d = d; _win = win; Text = original; _now = now; Where = Rect.Empty; CanReplace = true; }

            ITextField Back(out string problem)
            {
                problem = null;
                if (!_d.BringBack(_win)) { problem = NotInFront; return null; }
                _d.WaitForKeysUp();
                var f = _d.Focused();
                if (f != null && f.IsPassword) problem = PasswordProblem;
                else if (f == null || !f.HasText) problem = NotInFront;
                return f;
            }

            public string Replace(string text)
            {
                if (_span == null) return Swap(_now, text);
                var f = Back(out string p);
                if (p != null) return p;
                p = ReplaceSpan(_d, f, _span, Text, text);
                if (p == null) _now = text;
                return p;
            }

            public string Undo()
            {
                if (_now == null) return "There's nothing to undo.";
                string p = Swap(_now, Text);
                if (p == null) _now = null;
                return p;
            }

            public bool CanSwap => true;
            public string Swap(string now, string with)
            {
                var f = Back(out string p);
                if (p != null) return p;
                var span = f.Find(now);
                if (span == null) return "The text has changed since, so Punctual left it alone. Ctrl+Z in the app may still do it, or use Copy my words.";
                p = ReplaceSpan(_d, f, span, now, with);
                if (p == null) _now = with;
                return p;
            }
        }

        /// <summary>Text taken with Ctrl+C. The only way back is Ctrl+V over the same selection, so it's checked again first.</summary>
        sealed class CopyTarget : IOfferTarget
        {
            readonly IDesk _d; readonly IntPtr _win;
            public string Text { get; }
            public Rect Where => Rect.Empty;
            public bool CanReplace => true;
            public CopyTarget(IDesk d, IntPtr win, string text) { _d = d; _win = win; Text = text; }

            public string Replace(string text)
            {
                if (!_d.BringBack(_win)) return NotInFront;
                _d.WaitForKeysUp();
                if (_d.Focused()?.IsPassword == true) return PasswordProblem;
                if (!SameText(CopySelection(_d), Text)) return Moved;
                return Paste(_d, text);
            }

            public string Undo()
            {
                _d.BringBack(_win);
                return "This app doesn't let Punctual find the text again. Press Ctrl+Z there to undo, or use Copy my words.";
            }

            public bool CanSwap => false;
            public string Swap(string now, string with) => Undo();
        }
    }

    // ============================================================================ The real thing

    /// <summary>A text box seen through UI Automation, the interface screen readers use.</summary>
    public sealed class UiaField : ITextField
    {
        readonly AutomationElement _e;
        readonly TextPattern _text;

        public UiaField(AutomationElement e)
        {
            _e = e;
            IsPassword = e.Current.IsPassword;
            if (IsPassword) return;
            // The focus is sometimes on a small part inside the text box, so look a little way up too.
            var walker = TreeWalker.ControlViewWalker;
            for (int i = 0; e != null && i < 4; i++)
            {
                if (e.Current.IsPassword) { IsPassword = true; return; }
                if (e.TryGetCurrentPattern(TextPattern.Pattern, out var p)) { _text = (TextPattern)p; return; }
                if (e.Current.ControlType == ControlType.Window) return;
                e = walker.GetParent(e);
            }
        }

        /// <summary>The best way to work with this box: classic Windows ones, such as Notepad's, often fail through UI Automation, so they're asked directly.</summary>
        public static ITextField Open(AutomationElement e)
        {
            var f = new UiaField(e);
            if (f.IsPassword || !System.Text.RegularExpressions.Regex.IsMatch(e.Current.ClassName ?? "", @"^(Edit$|WindowsForms10\.EDIT\.|TEdit$|TMemo$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) || e.Current.NativeWindowHandle == 0) return f;
            var h = (IntPtr)e.Current.NativeWindowHandle;
            int style = Native.GetWindowLong(h, Native.GWL_STYLE);
            return (style & Native.ES_PASSWORD) != 0 ? new EditField(h, true, true, true) : new EditField(h, false, (style & Native.ES_READONLY) != 0, f.ShortAnswer);
        }

        public bool IsPassword { get; }
        public bool HasText => _text != null;

        TextPatternRange Caret()
        {
            var s = _text.GetSelection();
            return s != null && s.Length > 0 ? s[0] : null;
        }

        public ITextSpan Selection() => Caret() is { } r ? new Span(r) : null;

        public ITextSpan Paragraph()
        {
            var caret = Caret();
            if (caret == null) return null;
            var r = caret.Clone();
            r.ExpandToEnclosingUnit(TextUnit.Paragraph);
            // In an empty box, browsers can hand over the paragraph before it on the page. Never go outside this box.
            var box = _text.DocumentRange;
            if (r.CompareEndpoints(TextPatternRangeEndpoint.Start, box, TextPatternRangeEndpoint.Start) < 0) r.MoveEndpointByRange(TextPatternRangeEndpoint.Start, box, TextPatternRangeEndpoint.Start);
            if (r.CompareEndpoints(TextPatternRangeEndpoint.End, box, TextPatternRangeEndpoint.End) > 0) r.MoveEndpointByRange(TextPatternRangeEndpoint.End, box, TextPatternRangeEndpoint.End);
            var all = new Span(r);
            if (all.Text.IndexOfAny(new[] { '\r', '\n' }) < 0) return all;

            // Some plain text boxes call the whole box one paragraph: narrow it down to the line the cursor is on.
            var before = r.Clone();
            before.MoveEndpointByRange(TextPatternRangeEndpoint.End, caret, TextPatternRangeEndpoint.Start);
            string head = before.GetText(Tidier.MaxLength + 100) ?? "";
            if (!all.Text.StartsWith(head, StringComparison.Ordinal)) return all;
            int a = head.LastIndexOfAny(new[] { '\r', '\n' }) + 1, z = all.Text.IndexOfAny(new[] { '\r', '\n' }, head.Length);
            if (z < 0) z = all.Text.Length;
            string want = all.Text.Substring(a, z - a);
            var line = caret.Clone();
            line.MoveEndpointByRange(TextPatternRangeEndpoint.End, caret, TextPatternRangeEndpoint.Start);
            line.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -(head.Length - a));
            if (z > head.Length) line.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, z - head.Length);
            if (want.Length == 0) return new Span(line);
            if ((line.GetText(Tidier.MaxLength + 100) ?? "") == want) return new Span(line);
            // Emoji and the like can be counted differently: look for the line by its text, if it's there only once.
            if (all.Text.IndexOf(want, StringComparison.Ordinal) == all.Text.LastIndexOf(want, StringComparison.Ordinal))
                try { var x = r.FindText(want, false, false); if (x != null) return new Span(x); } catch { }
            return all;
        }

        public ITextSpan Whole() => new Span(_text.DocumentRange.Clone());

        public string Id { get { try { return string.Join(".", _e.GetRuntimeId()); } catch { return ""; } } }

        static readonly System.Text.RegularExpressions.Regex Short = new System.Text.RegularExpressions.Regex(@"\b(search|address|e-?mail address|user ?name|url|web ?site|phone|postcode|zip code|subject|to|cc|bcc|first name|last name|full name)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// <summary>By its name, this box wants a few words rather than sentences.</summary>
        internal static bool WantsShort(string name) => name.Length < 60 && !name.Contains("message", StringComparison.OrdinalIgnoreCase) && Short.IsMatch(name);

        public bool ShortAnswer
        {
            get
            {
                try
                {
                    var c = _e.Current;
                    string name = c.Name ?? "";
                    return c.ControlType == ControlType.ComboBox || c.ClassName == "OmniboxViewViews" || c.AutomationId == "urlbar-input" || (c.LocalizedControlType ?? "").Contains("search", StringComparison.OrdinalIgnoreCase)
                        || c.ControlType == ControlType.Edit && WantsShort(name);
                }
                catch { return true; }
            }
        }

        public bool Typing(out string text, out bool atEnd)
        {
            text = null; atEnd = false;
            var caret = Caret();
            if (caret == null || Paragraph() is not Span p || p.ReadOnly) return false;
            // Web pages turn a space at the end into a special one.
            text = p.Text.Replace('\u00A0', ' ');
            atEnd = p.EndsAt(caret);
            return true;
        }

        public ITextSpan Find(string text)
        {
            foreach (var br in new[] { null, "\r", "\n", "\r\n" })
            {
                string t = br == null ? text : TextGrabber.Breaks(text, br);
                try
                {
                    var r = _text.DocumentRange.FindText(t, true, false);
                    if (r != null) return new Span(r);
                }
                catch { }
            }
            // Text over several lines often can't be searched for: try the paragraph and the whole box.
            foreach (var s in new[] { Paragraph(), Whole() }) if (s != null && TextGrabber.SameText(s.Text, text)) return s;
            return null;
        }

        sealed class Span : ITextSpan
        {
            readonly TextPatternRange _r;
            public Span(TextPatternRange r)
            {
                _r = r;
                Text = r.GetText(Tidier.MaxLength + 100) ?? "";
                // Leave the line break at the end out of it, so it isn't replaced.
                for (int i = 0; i < 6 && Text.Length > 0 && Text[^1] is '\r' or '\n'; i++)
                {
                    if (r.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, -1) == 0) break;
                    Text = r.GetText(Tidier.MaxLength + 100) ?? "";
                }
            }
            public string Text { get; private set; }
            public void Select() => _r.Select();
            /// <summary>Nothing is selected, and the cursor is right at the end of this.</summary>
            public bool EndsAt(TextPatternRange caret)
            {
                if (!string.IsNullOrEmpty(caret.GetText(2))) return false;
                if (caret.CompareEndpoints(TextPatternRangeEndpoint.Start, _r, TextPatternRangeEndpoint.End) == 0) return true;
                // Browsers can call one place by two names, so see whether there's any text between the two, either way round.
                TextPatternRange after = _r.Clone(), before = _r.Clone();
                after.MoveEndpointByRange(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.Start);
                after.MoveEndpointByRange(TextPatternRangeEndpoint.End, _r, TextPatternRangeEndpoint.End);
                before.MoveEndpointByRange(TextPatternRangeEndpoint.Start, _r, TextPatternRangeEndpoint.End);
                before.MoveEndpointByRange(TextPatternRangeEndpoint.End, caret, TextPatternRangeEndpoint.Start);
                return string.IsNullOrEmpty(after.GetText(2)) && string.IsNullOrEmpty(before.GetText(2));
            }
            public bool ReadOnly { get { try { return _r.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is true; } catch { return false; } } }
            public Rect Where
            {
                get
                {
                    try
                    {
                        var all = Rect.Empty;
                        foreach (var x in _r.GetBoundingRectangles()) if (x.Width > 0 && x.Height > 0) all.Union(x);
                        return all;
                    }
                    catch { return Rect.Empty; }
                }
            }
        }
    }

    /// <summary>A classic Windows text box.</summary>
    public sealed class EditField : ITextField
    {
        readonly IntPtr _h; readonly bool _readOnly;
        public EditField(IntPtr h, bool password, bool readOnly, bool shortAnswer) { _h = h; IsPassword = password; _readOnly = readOnly; ShortAnswer = shortAnswer; }
        public bool IsPassword { get; }
        public bool HasText => !IsPassword;
        public bool ShortAnswer { get; }
        public string Id => _h.ToString();

        bool Read(out string text, out int a, out int z)
        {
            a = z = 0;
            text = IsPassword ? null : Native.EditText(_h);
            return text != null && Native.EditSelection(_h, out a, out z) && a <= z && z <= text.Length;
        }
        ITextSpan Line(string t, int at)
        {
            int a = at == 0 ? 0 : t.LastIndexOf('\n', at - 1) + 1, z = t.IndexOf('\n', at);
            if (z < 0) z = t.Length;
            while (z > a && t[z - 1] == '\r') z--;
            return new Span(this, a, z, t.Substring(a, z - a));
        }
        public ITextSpan Selection() => Read(out var t, out int a, out int z) ? new Span(this, a, z, t.Substring(a, z - a)) : null;
        public ITextSpan Paragraph() => Read(out var t, out int a, out _) ? Line(t, a) : null;
        public ITextSpan Whole()
        {
            if (!Read(out var t, out _, out _)) return null;
            string s = t.TrimEnd('\r', '\n');
            return new Span(this, 0, s.Length, s);
        }
        public ITextSpan Find(string text)
        {
            if (!Read(out var t, out _, out _)) return null;
            string x = TextGrabber.Breaks(text, "\r\n");
            int i = x.Length == 0 ? -1 : t.LastIndexOf(x, StringComparison.Ordinal);
            return i < 0 ? null : new Span(this, i, i + x.Length, x);
        }
        public bool Typing(out string text, out bool atEnd)
        {
            text = null; atEnd = false;
            if (_readOnly || !Read(out var t, out int a, out int z)) return false;
            var line = (Span)Line(t, a);
            text = line.Text; atEnd = a == z && a == line.End;
            return true;
        }

        sealed class Span : ITextSpan
        {
            readonly EditField _f; readonly int _a; public readonly int End; readonly string _was;
            public Span(EditField f, int a, int z, string text) { _f = f; _a = a; End = z; _was = text; }
            // As it is now, so a change made meanwhile is noticed.
            public string Text => _f.Read(out var t, out _, out _) && End <= t.Length ? t.Substring(_a, End - _a) : _was.Length == 0 ? "" : null;
            public void Select() => Native.EditSelect(_f._h, _a, End);
            public bool ReadOnly => _f._readOnly;
            public Rect Where => Native.GetWindowRect(_f._h, out var r) ? new Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top)) : Rect.Empty;
        }
    }

    /// <summary>The real computer: the app in front, the clipboard, and Ctrl+C / Ctrl+V.</summary>
    public sealed class WindowsDesk : IDesk
    {
        readonly Dispatcher _ui;
        public WindowsDesk(Dispatcher ui) => _ui = ui;      // the clipboard has to be used from a window's thread

        public IntPtr Foreground() => Native.GetForegroundWindow();
        public bool AboveUs(IntPtr w) => Native.AboveUs(w);
        public void Wait(int ms) => Thread.Sleep(ms);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        static string ClassOf(IntPtr w)
        {
            var sb = new System.Text.StringBuilder(128);
            GetClassName(w, sb, sb.Capacity);
            return sb.ToString();
        }
        public bool IsCommandWindow(IntPtr w)
        {
            return ClassOf(w) is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "mintty" or "PuTTY" or "VirtualConsoleClass";
        }

        public bool BringBack(IntPtr w)
        {
            if (!Native.IsWindow(w)) return false;
            for (int i = 0; i < 20; i++)
            {
                if (Native.GetForegroundWindow() == w) { Thread.Sleep(60); return true; }
                if (i % 5 == 0) _ui.Invoke(() => Native.SetForegroundWindow(w));
                Thread.Sleep(40);
            }
            return false;
        }

        public void WaitForKeysUp()
        {
            // Someone may hold the shortcut for a while, or have it held by Sticky Keys: wait up to 3 seconds.
            for (int i = 0; i < 150; i++)
            {
                if (!new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x0D }.Any(vk => (Native.GetAsyncKeyState(vk) & 0x8000) != 0)) return;
                Thread.Sleep(20);
            }
        }

        public ITextField Focused()
        {
            // A program that has stopped answering must not take Punctual with it.
            var t = Task.Run<ITextField>(() =>
            {
                try
                {
                    var w = Native.GetForegroundWindow();
                    if (FirefoxField.Is(ClassOf(w)) && FirefoxField.Focused(w) is { } f && (f.IsPassword || f.HasText)) return f;
                }
                catch { }
                try { var e = AutomationElement.FocusedElement; return e == null ? null : UiaField.Open(e); } catch { return null; }
            });
            return t.Wait(2500) ? t.Result : null;
        }

        public void PressCtrl(char key)
        {
            var keys = new List<(int, bool)> { (0x11, false), (key, false), (key, true), (0x11, true) };
            // Shift, Alt or the Windows key still down (held a long time, or by Sticky Keys) would make this a different shortcut: let go of them first.
            foreach (int vk in new[] { 0x10, 0x12, 0x5B, 0x5C }) if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) keys.Insert(1, (vk, true));
            var list = keys.Select(k => new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = (ushort)k.Item1, wScan = (ushort)Native.MapVirtualKey((uint)k.Item1, 0), dwFlags = k.Item2 ? Native.KEYEVENTF_KEYUP : 0 } }
            }).ToArray();
            Native.SendInput((uint)list.Length, list, Marshal.SizeOf<Native.INPUT>());
        }

        public uint LastInput()
        {
            var i = new Native.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<Native.LASTINPUTINFO>() };
            return Native.GetLastInputInfo(ref i) ? i.dwTime : 0;
        }
        public long Clock() => Environment.TickCount64;
        public long Pointer() => Native.GetCursorPos(out var p) ? ((long)p.X << 32) | (uint)p.Y : 0;
        // Any key or mouse button held right now. Caps Lock and the like only count while pressed.
        // Goes through them all each time, so that a quick tap is noticed once and not again.
        public bool KeyDown() { bool any = false; for (int vk = 1; vk < 255; vk++) any |= Native.GetAsyncKeyState(vk) != 0; return any; }
        public bool IsOurs(IntPtr w) { Native.GetWindowThreadProcessId(w, out int pid); return pid == Environment.ProcessId; }
        public string AppName(IntPtr w)
        {
            try { Native.GetWindowThreadProcessId(w, out int pid); using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName; } catch { return null; }
        }

        internal static Native.INPUT[] Burst(int back, string text)
        {
            var l = new List<Native.INPUT>();
            void Add(ushort vk, ushort scan, uint flags) => l.Add(new Native.INPUT { type = Native.INPUT_KEYBOARD, u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } });
            ushort scan = (ushort)Native.MapVirtualKey(0x08, 0);
            for (int i = 0; i < back; i++) { Add(0x08, scan, 0); Add(0x08, scan, Native.KEYEVENTF_KEYUP); }
            foreach (char c in text) { Add(0, c, Native.KEYEVENTF_UNICODE); Add(0, c, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP); }
            return l.ToArray();
        }

        public bool TypeOver(int back, string text)
        {
            var b = Burst(back, text);
            return Native.SendInput((uint)b.Length, b, Marshal.SizeOf<Native.INPUT>()) == b.Length;
        }

        public uint ClipboardVersion() => Native.GetClipboardSequenceNumber();

        T OnUi<T>(Func<T> f) => _ui.Invoke(() =>
        {
            for (int i = 0; ; i++) try { return f(); } catch when (i < 8) { Thread.Sleep(30); } catch { return default; }
        });

        public string ReadClipboard() => OnUi(() => Clipboard.ContainsText() ? Clipboard.GetText() : "");

        public object SaveClipboard() => OnUi<object>(() =>
        {
            var d = new DataObject();
            var cur = Clipboard.GetDataObject();
            if (cur != null)
                foreach (var f in cur.GetFormats(false))
                    try { var v = cur.GetData(f, false); if (v != null) d.SetData(f, v); } catch { }
            return d;
        });

        public void SetClipboard(string text) => OnUi(() => { Clipboard.SetDataObject(Quiet(new DataObject(DataFormats.UnicodeText, text)), true); return true; });

        public void RestoreClipboard(object saved) => OnUi(() =>
        {
            if (saved is not DataObject d) return true;
            if (d.GetFormats(false).Length == 0) Clipboard.Clear(); else Clipboard.SetDataObject(Quiet(d), true);
            return true;
        });

        /// <summary>Asks Windows not to keep this in the clipboard history (Win+V) or copy it to other devices.</summary>
        static DataObject Quiet(DataObject d)
        {
            foreach (var f in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }) d.SetData(f, new MemoryStream(BitConverter.GetBytes(0)));
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(1)));
            return d;
        }
    }
}
