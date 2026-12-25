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
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace Punctual
{
    /// <summary>Looks words up and suggests spellings.</summary>
    public interface ISpeller
    {
        bool Available { get; }
        /// <summary>True when the word is spelled right, exactly as written (so "emma" is wrong but "Emma" is right).</summary>
        bool Knows(string word);
        IReadOnlyList<string> Suggest(string word);
        /// <summary>The fix Windows is certain of ("teh" is "the"), or null.</summary>
        string Sure(string word);
        /// <summary>Forgets the words looked up so far, so none of what was typed is kept.</summary>
        void Forget();
        /// <summary>While somebody is typing a paragraph, words already looked up are kept for the next look, or each would take longer than the last. Off forgets them.</summary>
        void Keep(bool on) { }
    }

    /// <summary>Stands in when Windows has no English spell checker.</summary>
    public sealed class NoSpeller : ISpeller
    {
        public bool Available => false;
        public bool Knows(string word) => true;
        public IReadOnlyList<string> Suggest(string word) => Array.Empty<string>();
        public string Sure(string word) => null;
        public void Forget() { }
    }

    /// <summary>
    /// The spell checker built into Windows 10 and 11. It runs on this PC. Every English dictionary Windows has is asked:
    /// a word that's right in any of them (say, British "colour" with American Windows) counts as right.
    /// </summary>
    public sealed class WindowsSpeller : ISpeller
    {
        readonly List<ISpellChecker> _checkers = new List<ISpellChecker>();
        readonly Dictionary<string, bool> _known = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly object _lock = new object();
        public IReadOnlyList<string> Languages { get; }

        public WindowsSpeller()
        {
            var langs = new List<string>();
            // Made on a background thread, so that any thread can use it directly. Made on the window's thread, every look-up
            // from another one would have to wait for the window.
            System.Threading.Tasks.Task.Run(() => Open(langs)).Wait();
            Languages = langs;
        }

        void Open(List<string> langs)
        {
            try
            {
                var f = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
                f.get_SupportedLanguages(out var all);
                string mine = CultureInfo.CurrentCulture.Name;
                foreach (var l in Read(all).Where(l => l.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                             .OrderBy(l => string.Equals(l, mine, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(l => l is "en-GB" or "en-US" ? 0 : 1).ThenBy(l => l))
                {
                    f.CreateSpellChecker(l, out var c);
                    _checkers.Add(c); langs.Add(l);
                    if (langs.Count == 4) break;   // plenty; more would only be slower
                }
            }
            catch { }
        }

        public bool Available => _checkers.Count > 0;

        public bool Knows(string word)
        {
            if (!Available || word.Length == 0) return true;
            lock (_lock)
            {
                if (_known.TryGetValue(word, out bool k)) return k;
                return _known[word] = Ask(word);
            }
        }

        readonly Dictionary<string, IReadOnlyList<string>> _suggested = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> _sure = new(StringComparer.Ordinal);
        bool _keep;

        public void Forget() { lock (_lock) if (!_keep || _known.Count > 200000) Clear(); }
        public void Keep(bool on) { lock (_lock) { _keep = on; if (!on) Clear(); } }
        void Clear() { _known.Clear(); _suggested.Clear(); _sure.Clear(); }

        bool Ask(string word)
        {
            foreach (var c in _checkers)
            {
                try
                {
                    c.Check(word, out var errors);
                    if (errors.Next(out _) != 0) return true;   // S_FALSE: no mistakes found
                }
                catch { return true; }
            }
            return false;
        }

        public IReadOnlyList<string> Suggest(string word)
        {
            var r = new List<string>();
            lock (_lock)
            {
                if (_suggested.TryGetValue(word, out var had)) return had;
                foreach (var c in _checkers)
                    try
                    {
                        // Some mistakes ("teh") have one certain fix, which Windows gives with the error itself.
                        c.Check(word, out var errors);
                        if (errors.Next(out var e) == 0)
                        {
                            e.get_CorrectiveAction(out int action);
                            if (action == 2) { e.get_Replacement(out string rep); if (!r.Contains(rep)) r.Insert(0, rep); }
                        }
                        c.Suggest(word, out var s);
                        foreach (var x in Read(s)) if (!r.Contains(x)) r.Add(x);
                    }
                    catch { }
                _suggested[word] = r;
            }
            return r;
        }

        public string Sure(string word)
        {
            lock (_lock) return _sure.TryGetValue(word, out var had) ? had : _sure[word] = AskSure(word);
        }

        string AskSure(string word)
        {
                foreach (var c in _checkers)
                    try
                    {
                        c.Check(word, out var errors);
                        if (errors.Next(out var e) != 0) continue;
                        e.get_CorrectiveAction(out int action);
                        if (action == 2) { e.get_Replacement(out string rep); return rep; }
                    }
                    catch { }
            return null;
        }

        static List<string> Read(IEnumString e)
        {
            var r = new List<string>();
            var buf = new string[1];
            while (e != null && r.Count < 200 && e.Next(1, buf, IntPtr.Zero) == 0) r.Add(buf[0]);
            return r;
        }

        // ---- Windows' interfaces (spellcheck.h) ----

        [ComImport, Guid("00000101-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumString
        {
            [PreserveSig] int Next(int n, [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr, SizeParamIndex = 0)] string[] s, IntPtr fetched);
            [PreserveSig] int Skip(int n);
            [PreserveSig] int Reset();
            void Clone(out IEnumString e);
        }

        [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpellingError
        {
            void get_StartIndex(out uint v);
            void get_Length(out uint v);
            void get_CorrectiveAction(out int v);
            void get_Replacement([MarshalAs(UnmanagedType.LPWStr)] out string v);
        }

        [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumSpellingError { [PreserveSig] int Next(out ISpellingError e); }

        [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpellChecker
        {
            void get_LanguageTag([MarshalAs(UnmanagedType.LPWStr)] out string v);
            void Check([MarshalAs(UnmanagedType.LPWStr)] string text, out IEnumSpellingError v);
            void Suggest([MarshalAs(UnmanagedType.LPWStr)] string word, out IEnumString v);
        }

        [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpellCheckerFactory
        {
            void get_SupportedLanguages(out IEnumString v);
            void IsSupported([MarshalAs(UnmanagedType.LPWStr)] string tag, out int v);
            void CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string tag, out ISpellChecker v);
        }
    }
}
