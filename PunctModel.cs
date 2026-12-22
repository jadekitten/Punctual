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
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Punctual
{
    public enum Mark { None, Comma, Period, Question }
    public enum Caps { Lower, Upper, Cap, Mixed }

    /// <summary>What the model thinks about one word: scores for the mark after it and for its capitals.</summary>
    public readonly struct WordHint
    {
        public readonly float[] Marks, Cases;   // indexed by Mark and Caps
        public WordHint(float[] marks, float[] cases) { Marks = marks; Cases = cases; }
        public Mark Mark => (Mark)ArgMax(Marks);
        public Caps Case => (Caps)ArgMax(Cases);
        static int ArgMax(float[] a) { int b = 0; for (int i = 1; i < a.Length; i++) if (a[i] > a[b]) b = i; return b; }
    }

    /// <summary>Gives a hint for each word. It can only point at words: it has no way to add, drop or change one.</summary>
    public interface IPunctModel 
    {
        WordHint[] Hints(IReadOnlyList<string> words);
        /// <summary>How rare a word is, from about 3 ("the") to 12 (not among the few thousand commonest).</summary>
        float Rarity(string word) => 12;
        /// <summary>The few thousand commonest words and pieces of words.</summary>
        IEnumerable<string> Common => Array.Empty<string>();
    }

    /// <summary>
    /// The Edge-Punct-Casing model (Apache-2.0, by Jian You and Xiangfeng Li), run on this PC with ONNX Runtime. It lives
    /// inside the exe: nothing is downloaded, and nothing is sent anywhere.
    /// </summary>
    public sealed class PunctModel : IPunctModel, IDisposable
    {
        const int MaxLen = 200;      // the length the model was built for, in word pieces
        const int Overlap = 12;      // words of overlap when a long text is done in parts

        readonly InferenceSession _session;
        readonly Dictionary<string, (int Id, float Score)> _vocab = new Dictionary<string, (int, float)>(StringComparer.Ordinal);
        readonly int _longest;
        readonly object _lock = new object();

        public float Rarity(string word) => _vocab.TryGetValue("▁" + word, out var v) ? -v.Score : 12;

        public IEnumerable<string> Common => _vocab.Keys.Where(k => k.Length > 1 && k[0] == '▁').Select(k => k.Substring(1));

        public PunctModel()
        {
            using (var r = new StreamReader(Resource("Punctual.bpe.vocab")))
            {
                string line; int id = 0;
                while ((line = r.ReadLine()) != null)
                {
                    int tab = line.LastIndexOf('\t');
                    string piece = line.Substring(0, tab);
                    _vocab[piece] = (id++, float.Parse(line.Substring(tab + 1), System.Globalization.CultureInfo.InvariantCulture));
                    _longest = Math.Max(_longest, piece.Length);
                }
            }
            using var ms = new MemoryStream();
            using (var s = Resource("Punctual.model.onnx")) s.CopyTo(ms);
            var opt = new SessionOptions { IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4), LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            // Microsoft's Windows builds of ONNX Runtime report usage through Windows unless told not to. Punctual has no telemetry.
            OrtEnv.Instance().DisableTelemetryEvents();
            _session = new InferenceSession(ms.ToArray(), opt);
        }

        static Stream Resource(string name) => typeof(PunctModel).Assembly.GetManifestResourceStream(name);

        /// <summary>Splits a word into the pieces the model knows, choosing the most likely split (Viterbi).</summary>
        internal List<int> Encode(string word)
        {
            string w = "\u2581" + word;
            int n = w.Length;
            var best = new float[n + 1]; var from = new int[n + 1]; var id = new int[n + 1];
            for (int e = 1; e <= n; e++)
            {
                best[e] = float.NegativeInfinity;
                for (int s = Math.Max(0, e - _longest); s < e; s++)
                {
                    float score; int piece;
                    if (_vocab.TryGetValue(w.Substring(s, e - s), out var v)) { score = v.Score; piece = v.Id; }
                    else if (e - s == 1) { score = -30; piece = 0; }   // unknown character
                    else continue;
                    if (best[s] + score > best[e]) { best[e] = best[s] + score; from[e] = s; id[e] = piece; }
                }
            }
            var r = new List<int>();
            for (int e = n; e > 0; e = from[e]) r.Add(id[e]);
            r.Reverse();
            return r;
        }

        public WordHint[] Hints(IReadOnlyList<string> words)
        {
            var result = new WordHint[words.Count];
            var pieces = words.Select(w => { var p = Encode(w.ToLowerInvariant()); return p.Count > 40 ? p.GetRange(0, 40) : p; }).ToList();
            int start = 0, keepFrom = 0;
            while (keepFrom < words.Count)
            {
                int end = start, len = 2;
                while (end < words.Count && len + pieces[end].Count <= MaxLen) len += pieces[end++].Count;
                var part = Run(pieces, start, end);
                bool last = end == words.Count;
                int keepTo = last ? end : Math.Max(keepFrom + 1, end - Overlap / 2);
                for (int i = keepFrom; i < keepTo; i++) result[i] = part[i - start];
                keepFrom = keepTo;
                start = Math.Max(start + 1, keepTo - Overlap / 2);
            }
            return result;
        }

        WordHint[] Run(List<List<int>> pieces, int start, int end)
        {
            var tokens = new DenseTensor<int>(new[] { 1, MaxLen });
            var valid = new DenseTensor<int>(new[] { 1, MaxLen });
            int k = 0;
            tokens[0, k] = 1; valid[0, k++] = 1;                    // <s>
            for (int w = start; w < end; w++)
                for (int j = 0; j < pieces[w].Count; j++) { tokens[0, k] = pieces[w][j]; valid[0, k++] = j == 0 ? 1 : 0; }
            tokens[0, k] = 2; valid[0, k] = 1;                      // </s>
            var lens = new DenseTensor<int>(new[] { 1 });
            lens[0] = end - start + 2;

            float[] cases, marks;
            lock (_lock)
            {
                using var o = _session.Run(new[]
                {
                    NamedOnnxValue.CreateFromTensor("token_ids", tokens),
                    NamedOnnxValue.CreateFromTensor("valid_ids", valid),
                    NamedOnnxValue.CreateFromTensor("label_lens", lens),
                });
                cases = o.First(x => x.Name == "active_case_logits").AsEnumerable<float>().ToArray();
                marks = o.First(x => x.Name == "active_punct_logits").AsEnumerable<float>().ToArray();
            }
            int off = cases.Length / 4 == end - start ? 0 : 1;      // the model may also answer for <s> and </s>
            var r = new WordHint[end - start];
            for (int i = 0; i < r.Length; i++)
                r[i] = new WordHint(marks.AsSpan((i + off) * 4, 4).ToArray(), cases.AsSpan((i + off) * 4, 4).ToArray());
            return r;
        }

        public void Dispose() => _session.Dispose();
    }
}
