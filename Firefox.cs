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
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Accessibility;

namespace Punctual
{
    /// <summary>
    /// A text box in Firefox, Thunderbird and their relatives. They don't share text through UI Automation, but do through
    /// IAccessible2, the interface that screen readers use with them.
    /// </summary>
    public sealed class FirefoxField : ITextField
    {
        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServices { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, out IntPtr found); }

        [ComImport, Guid("24FD2FFB-3AAD-4A08-8335-A3AD89C0FB4B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IText
        {
            [PreserveSig] int addSelection(int start, int end);
            [PreserveSig] int get_attributes(int offset, out int start, out int end, [MarshalAs(UnmanagedType.BStr)] out string attributes);
            [PreserveSig] int get_caretOffset(out int offset);
            [PreserveSig] int get_characterExtents(int offset, int coordType, out int x, out int y, out int width, out int height);
            [PreserveSig] int get_nSelections(out int n);
            [PreserveSig] int get_offsetAtPoint(int x, int y, int coordType, out int offset);
            [PreserveSig] int get_selection(int index, out int start, out int end);
            [PreserveSig] int get_text(int start, int end, [MarshalAs(UnmanagedType.BStr)] out string text);
            [PreserveSig] int get_textBeforeOffset(int offset, int boundary, out int start, out int end, [MarshalAs(UnmanagedType.BStr)] out string text);
            [PreserveSig] int get_textAfterOffset(int offset, int boundary, out int start, out int end, [MarshalAs(UnmanagedType.BStr)] out string text);
            [PreserveSig] int get_textAtOffset(int offset, int boundary, out int start, out int end, [MarshalAs(UnmanagedType.BStr)] out string text);
            [PreserveSig] int removeSelection(int index);
            [PreserveSig] int setCaretOffset(int offset);
            [PreserveSig] int setSelection(int index, int start, int end);
            [PreserveSig] int get_nCharacters(out int n);
        }

        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
        [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible parent, int start, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] children, out int got);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetInt(IntPtr self, out int value);

        static Guid _acc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"), _acc2 = new Guid("E89F726E-C4F4-4C19-BB19-B647D7FA8478"), _textId = new Guid("24FD2FFB-3AAD-4A08-8335-A3AD89C0FB4B");
        const int ReadOnlyState = 0x40, ProtectedState = 0x20000000, SingleLine = 0x2000, Editable = 0x8;

        readonly IAccessible _box;
        readonly IText _text;
        readonly int _states;

        public bool IsPassword { get; }
        public bool HasText => _text != null;
        public bool ShortAnswer { get; }
        public string Id { get; } = "";

        public static bool Is(string windowClass) => windowClass != null && windowClass.StartsWith("Mozilla", StringComparison.Ordinal);

        static readonly System.Collections.Generic.HashSet<IntPtr> Seen = new();

        /// <summary>The box with the keyboard focus in this window, or null.</summary>
        public static FirefoxField Focused(IntPtr window)
        {
            // Firefox gets this ready the first time something asks, which takes a moment.
            bool first; lock (Seen) first = Seen.Add(window);
            for (int i = first ? 0 : 5; ; i++)
            {
                var at = Root(window);
                for (int depth = 0; at != null && depth < 30; depth++)
                {
                    object f; try { f = at.accFocus; } catch { f = null; }
                    if (f is not IAccessible next || ReferenceEquals(next, at)) break;
                    at = next;
                }
                var field = at == null ? null : new FirefoxField(at);
                if (field != null && (field.IsPassword || field.HasText) || i == 5) return field;
                Thread.Sleep(200);
            }
        }

        internal static IAccessible Root(IntPtr window) => AccessibleObjectFromWindow(window, 0xFFFFFFFC, ref _acc, out var a) == 0 ? a : null;

        internal static IAccessible[] Children(IAccessible a)
        {
            int n; try { n = a.accChildCount; } catch { return Array.Empty<IAccessible>(); }
            if (n <= 0) return Array.Empty<IAccessible>();
            var kids = new object[Math.Min(n, 500)];
            return AccessibleChildren(a, 0, kids.Length, kids, out int got) < 0 ? Array.Empty<IAccessible>() : kids.Take(got).OfType<IAccessible>().ToArray();
        }

        static IntPtr Service(IAccessible a, Guid iid)
        {
            try { return a is IServices s && s.QueryService(ref _acc2, ref iid, out var p) == 0 ? p : IntPtr.Zero; } catch { return IntPtr.Zero; }
        }

        static IText TextOf(IAccessible a)
        {
            var p = Service(a, _textId);
            if (p == IntPtr.Zero) return null;
            try { return Marshal.GetObjectForIUnknown(p) as IText; } finally { Marshal.Release(p); }
        }

        /// <summary>A number from IAccessible2, by its place in the interface (after IAccessible's own 28).</summary>
        static int Number(IAccessible a, int place)
        {
            var p = Service(a, _acc2);
            if (p == IntPtr.Zero) return 0;
            try { return Marshal.GetDelegateForFunctionPointer<GetInt>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p), (28 + place) * IntPtr.Size))(p, out int v) == 0 ? v : 0; }
            finally { Marshal.Release(p); }
        }

        internal FirefoxField(IAccessible box)
        {
            _box = Outer = box;
            int state = 0; try { state = Convert.ToInt32(box.get_accState(0)); } catch { }
            IsPassword = (state & ProtectedState) != 0;
            if (IsPassword) return;
            _states = Number(box, 7);
            if ((state & ReadOnlyState) != 0 || (_states & Editable) == 0) return;
            string name = ""; try { name = box.get_accName(0) ?? ""; } catch { }
            ShortAnswer = (_states & SingleLine) != 0 && UiaField.WantsShort(name);
            var t = TextOf(box);
            // In a rich box each paragraph is a part of its own: go down to the one with the cursor in it.
            for (int depth = 0; t != null && depth < 12 && All(t).Contains('\uFFFC'); depth++)
            {
                // Several paragraphs selected: no one part has it all, so leave it to be copied instead.
                if (t.get_nSelections(out int sel) == 0 && sel > 0 && t.get_selection(0, out int from, out int to) == 0 && Math.Abs(to - from) > 1) { t = null; break; }
                IAccessible inner = null; IText it = null; int at = -1;
                foreach (var kid in Children(box))
                {
                    var x = TextOf(kid);
                    if (x != null && x.get_caretOffset(out int c) == 0 && c >= 0) { inner = kid; it = x; at = c; break; }
                }
                if (inner == null) break;
                // Text straight in the box, with an empty paragraph after it: Firefox says the cursor is in both. It's after the text.
                string here = All(t);
                if (at == 0 && t.get_caretOffset(out int p) == 0 && p > 0 && p < here.Length && here[p] == '\uFFFC' && here[p - 1] != '\uFFFC' && here[p - 1] != '\n' && Role(inner) != Link) { _before = true; break; }
                box = inner; t = it;
            }
            _text = t;
            Id = Number(_box, 13) + "." + Number(box, 13);
        }

        /// <summary>For the tests: what each part of the box holds, and where the cursor is in it.</summary>
        internal static string Describe(IAccessible a, int depth = 0)
        {
            var t = TextOf(a); int c = -9, n = 0, x = 0, y = 0;
            if (t != null) { t.get_caretOffset(out c); if (t.get_nSelections(out n) == 0 && n > 0) t.get_selection(0, out x, out y); }
            return new string(' ', depth * 2) + (t == null ? "no text" : $"'{All(t).Replace("\n", "\\n").Replace('\uFFFC', '#')}' cursor {c}, {n} selected {x}-{y}") + "\n" + string.Concat(depth > 3 ? Array.Empty<string>() : Children(a).Select(k => Describe(k, depth + 1)));
        }
        internal IAccessible Outer;

        const int Link = 30;
        static int Role(IAccessible a) { try { return Convert.ToInt32(a.get_accRole(0)); } catch { return 0; } }
        readonly bool _before;

        static string All(IText t) => t.get_nCharacters(out int n) == 0 && n > 0 && t.get_text(0, n, out string s) == 0 ? s ?? "" : "";

        bool Read(out string text, out int a, out int z)
        {
            a = z = 0; text = null;
            if (_text == null) return false;
            text = All(_text);
            if (_text.get_nSelections(out int n) == 0 && n > 0 && _text.get_selection(0, out a, out z) == 0) { if (a > z) (a, z) = (z, a); }
            else if (_text.get_caretOffset(out a) == 0) z = a;
            else return false;
            return a >= 0 && z <= text.Length;
        }

        Span Line(string t, int at)
        {
            int a = at == 0 ? 0 : t.LastIndexOf('\n', at - 1) + 1, z = t.IndexOf('\n', at);
            if (z < 0) z = t.Length;
            if (_before && t.IndexOf('\uFFFC', at) is >= 0 and int next && next < z) z = next;
            return new Span(this, a, z);
        }

        public ITextSpan Selection() => Read(out _, out int a, out int z) ? new Span(this, a, z) : null;
        public ITextSpan Paragraph() => Read(out var t, out int a, out _) ? Line(t, a) : null;
        public ITextSpan Whole() => Read(out var t, out _, out _) ? new Span(this, 0, t.TrimEnd('\n').Length) : null;
        public ITextSpan Find(string text)
        {
            if (!Read(out var t, out _, out _)) return null;
            string x = TextGrabber.Breaks(text, "\n").Replace('\u00A0', ' ');
            int i = x.Length == 0 ? -1 : t.Replace('\u00A0', ' ').LastIndexOf(x, StringComparison.Ordinal);
            return i < 0 ? null : new Span(this, i, i + x.Length);
        }

        public bool Typing(out string text, out bool atEnd)
        {
            text = null; atEnd = false;
            if (!Read(out var t, out int a, out int z)) return false;
            var line = Line(t, a);
            text = t.Substring(line.A, line.Z - line.A).Replace('\u00A0', ' ');
            atEnd = a == z && a == line.Z;
            return true;
        }

        sealed class Span : ITextSpan
        {
            readonly FirefoxField _f; public readonly int A, Z;
            public Span(FirefoxField f, int a, int z) { _f = f; A = a; Z = z; }
            // As it is now, so a change made meanwhile is noticed.
            public string Text { get { string t = All(_f._text); return Z <= t.Length ? t.Substring(A, Z - A) : null; } }
            public void Select()
            {
                bool any = _f._text.get_nSelections(out int n) == 0 && n > 0;
                int hr = any ? _f._text.setSelection(0, A, Z) : _f._text.addSelection(A, Z);
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            }
            public bool ReadOnly => false;
            public Rect Where
            {
                get
                {
                    try { _f._box.accLocation(out int x, out int y, out int w, out int h, 0); return w > 0 && h > 0 ? new Rect(x, y, w, h) : Rect.Empty; }
                    catch { return Rect.Empty; }
                }
            }
        }
    }
}
