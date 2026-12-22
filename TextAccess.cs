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
        public const string SelectFirst = "Punctual can't see the text in this app by itself. Select your words first (for example with Ctrl+A or Shift and the arrow keys), then ask again.";
        const string Moved = "The text changed while Punctual was open, so it left it alone. Please ask again.";
        const string NotInFront = "Punctual couldn't get back to the app you were typing in, so nothing was changed. You can use Copy instead.";

        readonly IDesk _desk;
        public TextGrabber(IDesk desk) => _desk = desk;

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
        internal static bool SameText(string a, string b) => Breaks(a, "\n") == Breaks(b, "\n");

        static string ReplaceSpan(IDesk d, ITextField f, ITextSpan span, string expect, string with)
        {
            if (!SameText(span.Text, expect)) return Moved;
            span.Select();
            d.Wait(40);
            var now = f?.Selection();
            if (now == null || !SameText(now.Text, expect)) return "Punctual couldn't select your text again in this app, so nothing was changed. You can use Copy instead.";
            return Paste(d, with);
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
                var f = Back(out string p);
                if (p != null) return p;
                p = ReplaceSpan(_d, f, _span, Text, text);
                if (p == null) _now = text;
                return p;
            }

            public string Undo()
            {
                if (_now == null) return "There's nothing to undo.";
                var f = Back(out string p);
                if (p != null) return p;
                var span = f.Find(_now);
                if (span == null) return "The text has changed since, so Punctual can't put it back by itself. Ctrl+Z in the app may still do it, or use Copy my words.";
                p = ReplaceSpan(_d, f, span, _now, Text);
                if (p == null) _now = null;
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

    /// <summary>The real computer: the app in front, the clipboard, and Ctrl+C / Ctrl+V.</summary>
    public sealed class WindowsDesk : IDesk
    {
        readonly Dispatcher _ui;
        public WindowsDesk(Dispatcher ui) => _ui = ui;      // the clipboard has to be used from a window's thread

        public IntPtr Foreground() => Native.GetForegroundWindow();
        public bool AboveUs(IntPtr w) => Native.AboveUs(w);
        public void Wait(int ms) => Thread.Sleep(ms);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        public bool IsCommandWindow(IntPtr w)
        {
            var sb = new System.Text.StringBuilder(128);
            GetClassName(w, sb, sb.Capacity);
            return sb.ToString() is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "mintty" or "PuTTY" or "VirtualConsoleClass";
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
            var t = Task.Run(() => { try { var e = AutomationElement.FocusedElement; return e == null ? null : new UiaField(e); } catch { return null; } });
            return t.Wait(2500) ? t.Result : null;
        }

        public void PressCtrl(char key)
        {
            var keys = new[] { (0x11, false), ((int)key, false), ((int)key, true), (0x11, true) };
            var list = keys.Select(k => new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = (ushort)k.Item1, wScan = (ushort)Native.MapVirtualKey((uint)k.Item1, 0), dwFlags = k.Item2 ? Native.KEYEVENTF_KEYUP : 0 } }
            }).ToArray();
            Native.SendInput((uint)list.Length, list, Marshal.SizeOf<Native.INPUT>());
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
