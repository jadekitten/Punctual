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

namespace Punctual
{
    /// <summary>What happened when the shortcut was pressed with "Change it straight away" on.</summary>
    public sealed class StraightResult
    {
        /// <summary>What to tell the person, in a few words.</summary>
        public string Message;
        /// <summary>Set when the text was changed, or when there's a word to choose; what Undo needs.</summary>
        public LastChange Change;
        /// <summary>Words Punctual wasn't sure of, to offer as buttons.</summary>
        public IReadOnlyList<Unsure> Unsure = Array.Empty<Unsure>();
        /// <summary>What was put in, set when the text was changed.</summary>
        public TidyResult Tidied;
        /// <summary>The person's own words were put back, because they asked again straight after a change.</summary>
        public bool PutBack;
        /// <summary>The text can't be changed by other programs, so show the offer window, which has Copy.</summary>
        public bool ShowOffer;
        /// <summary>It went wrong, or there was nothing to work on.</summary>
        public bool Problem;
    }

    /// <summary>
    /// Puts the tidied text in place at once, without the offer window. Asking again in the text it has just changed
    /// brings the person's own words back.
    /// </summary>
    public static class Straight
    {
        public static StraightResult Run(IOfferTarget target, Tidier tidier, TidyOptions options, LastChange last)
        {
            if (last != null && last.Used != last.Original && TextGrabber.SameText(target.Text, last.Used))
            {
                // Through the text in front now, not the old one: the same words might be in another window.
                string p = target.Replace(last.Original);
                return p != null ? Bad(p) : new StraightResult { PutBack = true, Message = "Your own words are back." };
            }
            var r = tidier.Tidy(target.Text, options);
            if (!r.Changed && r.Unsure.Count == 0) return new StraightResult { Message = r.Summary() };
            if (!target.CanReplace) return new StraightResult { ShowOffer = true };
            if (r.Changed && target.Replace(r.Text) is string problem) return Bad(problem);
            return new StraightResult
            {
                Message = Describe(r),
                Change = new LastChange { Target = target, Original = target.Text, Used = r.Text },
                Unsure = r.Unsure,
                Tidied = r.Changed ? r : null
            };
        }

        /// <summary>The person clicked a word Punctual wasn't sure of: work it out again from what they typed, and swap it in.</summary>
        public static StraightResult Choose(LastChange c, Tidier tidier, TidyOptions options)
        {
            var r = tidier.Tidy(c.Original, options);
            if (!TextGrabber.SameText(r.Text, c.Used))
            {
                if (c.Target.Swap(c.Used, r.Text) is string problem) return Bad(problem);
                c.Used = r.Text;
            }
            return new StraightResult { Message = Describe(r), Change = c, Unsure = r.Unsure };
        }

        static StraightResult Bad(string why) => new StraightResult { Problem = true, Message = why };

        /// <summary>Names the spellings, since nobody has seen them yet: "Done. Spelling: realy → really."</summary>
        public static string Describe(TidyResult r)
        {
            if (!r.Changed) return "Left as it is.";
            var s = r.Pieces.Where(p => p.Kind == ChangeKind.Spelling && p.Text != p.Was).Select(p => $"{p.Was.Trim()} → {p.Text.Trim()}").Distinct().ToList();
            if (s.Count == 0) return "Done.";
            return "Done. Spelling: " + string.Join(", ", s.Take(4)) + (s.Count > 4 ? $", and {s.Count - 4} more" : "") + ".";
        }
    }
}
