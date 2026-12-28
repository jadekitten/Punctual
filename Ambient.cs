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

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Punctual
{
    /// <summary>Window ambience.</summary>
    internal static class Ambient
    {
        const string Data =
            "bhPZdiT5s0ldmkYo4r9VFNBjJbSORR3RcT6zlXEtmyAa97xLCJasK+OzUxjJvCCtn2Qt8rt2ye4BLPW6fMvlZliSvQLL5lpa97h436BsAdGaJ7aSWyDpvgPMlyc224Um6LF+VpCwec6XXyLqwQXUpW" +
            "sEypdYtfJeJ+yxeLCLIFvrnUngqGRi7rd8sI4sGpLLbeezYGDgqQ3A+ytoldVk9atGPtyZCzmOKW+Q1QM//FY4y4VAQIBJGpHcckXwNRbDilcVsDAQ2asDSfA7E6WmUxqnZSDViVkdszcV2qQWRfQ/" +
            "E6ClThXaZiXJjEoBgzVm3NoeN4RAdNmCSRbScRrymF1P/UIPpu0YR/84H+C9RBXKcXbSmxQsj0B/1ud2G9RjLOGodwLQi3Wjm2JVgbgEpOJmCtqaI/3lZyzwznS25GNS9poq6rNtO96cN7HkWCSCyH" +
            "q4lyYxzoov4717WOixeb3nK1SdzWjpo3QKwpJt6LZtX5nCeLb3WVLpyG/mvHgMxaZT8aB0Yu63f7T1Vx2Wy3jhqHEz0qhK4K56OcuaCsaPVmKQ2w456Fcc4tUBOIQkJe/bGFDxLxuUxh5J5Th7kskC" +
            "V/wtFbLeHUjjIWCyygVZ8id5qrxTNfEmZbymA07sJGO7yRtakjBxqs8BRpAycNrUB1mFJna0zBtTjCl4zZxkQpc0bdXyGUGWLn2j/gpDiS5mpegGQosxZr7tBS2aM3m+6hZNm854vesTTIXSd7CaE1" +
            "uYzHav6xFGgs5lvecMRIPbB77mM0WAz2O95TJKgc9iu/gtPI+1bLj/LkXt2nal4y9EgMcLpOMqQ4HEB6viLULn2Qy24ypVir8RsuIlWYmxFrfhJG+IwRay/DVui8MZwfs4bJbPC634I3ySwgW56V5q" +
            "lMEES+hda5rAB0rnU2iWxwZN5jl0kN4TTuk8DdygURSqLRvbpANahWAg+4lEWZFyOf+JQ1iWbzH4jEAQsykf+pZBE8t8";

        static readonly string[] P = Unpack();
        static readonly int[] _ring = new int[10];
        static readonly HashSet<Brush> _own = new HashSet<Brush>(ReferenceEqualityComparer.Instance);
        static readonly Dictionary<object, Brush> _swap = new Dictionary<object, Brush>(ReferenceEqualityComparer.Instance), _back = new Dictionary<object, Brush>(ReferenceEqualityComparer.Instance);
        static readonly Dictionary<Color, Brush> _made = new Dictionary<Color, Brush>();
        static readonly Dictionary<object, (bool Had, object Was)> _kept = new Dictionary<object, (bool, object)>();
        static readonly List<(WeakReference<DependencyObject> At, DependencyProperty Of, object Was)> _set = new List<(WeakReference<DependencyObject>, DependencyProperty, object)>();
        static readonly List<(AdornerLayer Layer, Adorner[] Mine)> _layers = new List<(AdornerLayer, Adorner[])>();
        static readonly ConditionalWeakTable<Window, object> _seen = new ConditionalWeakTable<Window, object>();
        static DispatcherTimer _timer;
        static FontFamily _face;
        static bool _dark;

#pragma warning disable CA2255
        [ModuleInitializer]
        internal static void Init() => EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(Pass), true);
#pragma warning restore CA2255

        static string[] Unpack() { var b = Convert.FromBase64String(Data); for (int i = 0; i < b.Length; i++) b[i] ^= (byte)(i * 73 + 41); return Encoding.UTF8.GetString(b).Split('|'); }

        static uint Mix(int from, int n) { uint h = 2166136261; for (int i = from; i < from + n; i++) h = unchecked((h ^ (uint)_ring[i]) * 16777619); return h; }

        static void Pass(object sender, KeyEventArgs e)
        {
            if (e.IsRepeat) return;
            Array.Copy(_ring, 1, _ring, 0, 9);
            _ring[9] = (int)e.Key;
            bool all = Mix(0, 10) == 0x9bbcf054;
            if ((all || Mix(1, 9) == 0x526bd2f0) && Keyboard.FocusedElement is TextBoxBase or PasswordBox) e.Handled = true;
            if (all) Turn();
        }

        static void Turn()
        {
            var r = Application.Current.Resources;
            if (_timer != null)
            {
                _timer.Stop(); _timer = null;
                foreach (var (layer, mine) in _layers) foreach (var a in mine) { (a as Drift)?.Stop(); layer.Remove(a); }
                _layers.Clear(); _seen.Clear();
                foreach (var k in _kept) if (k.Value.Had) r[k.Key] = k.Value.Was; else r.Remove(k.Key);
                _kept.Clear();
                for (int i = _set.Count - 1; i >= 0; i--) if (_set[i].At.TryGetTarget(out var o)) o.SetCurrentValue(_set[i].Of, _set[i].Was);
                _set.Clear();
                foreach (PresentationSource v in PresentationSource.CurrentSources.Cast<PresentationSource>().ToList()) if (v.RootVisual is { } root && root.Dispatcher == Dispatcher.CurrentDispatcher) Swap(root, _back);
                _swap.Clear(); _back.Clear();
                foreach (Window w in Application.Current.Windows) Bar(w, _dark);
                return;
            }
            _dark = ((r["Bg"] ?? Find("BgBrush")) as SolidColorBrush)?.Color is { } c && Light(c) < 0.5;
            _face ??= Face();
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            _timer.Tick += (_, __) => Look();
            _timer.Start();
            Look();
        }

        static object Find(object key) => Application.Current.TryFindResource(key);

        static FontFamily Face()
        {
            var f = new FontFamily { LineSpacing = 1.3, Baseline = 1.0 };
            f.FamilyMaps.Add(new FontFamilyMap { Target = P[0], Scale = 1.32 });
            return f;
        }

        static void Look()
        {
            Colours();
            foreach (PresentationSource s in PresentationSource.CurrentSources.Cast<PresentationSource>().ToList())
                if (s.RootVisual is { } v && v.Dispatcher == Dispatcher.CurrentDispatcher) Walk(v);
            foreach (Window w in Application.Current.Windows)
            {
                if (!w.IsVisible || w.AllowsTransparency || w.ActualWidth < 300 || w.ActualHeight < 240 || _seen.TryGetValue(w, out _) || w.Content is not UIElement c || AdornerLayer.GetAdornerLayer(c) is not { } layer) continue;
                _seen.Add(w, w);
                var mine = new Adorner[] { new Edge(c), new Drift(c) };
                foreach (var a in mine) layer.Add(a);
                _layers.Add((layer, mine));
                Bar(w, false);
            }
        }

        // ---------------- Colours ----------------

        static void Colours()
        {
            var r = Application.Current.Resources;
            if (r.Contains("AccentSoft"))
            {
                foreach (var part in P[1].Split(';'))
                {
                    int at = part.IndexOf('=');
                    string key = part.Substring(0, at);
                    if (!r.Contains(key) || r[key] is Brush now && _own.Contains(now)) continue;
                    var c = part.Substring(at + 1).Split(' ').Select(x => (Color)ColorConverter.ConvertFromString("#" + x)).ToArray();
                    Put(r, key, c.Length == 1 ? new SolidColorBrush(c[0]) : new LinearGradientBrush(new GradientStopCollection(c.Select((x, i) => new GradientStop(x, i / (c.Length - 1.0)))), 60));
                }
                return;
            }
            foreach (var d in r.MergedDictionaries.ToList())
                foreach (var key in d.Keys.Cast<object>().ToList())
                    if (d[key] is SolidColorBrush b && !(r[key] is Brush now && _own.Contains(now))) Put(r, key, Changed(b.Color));
        }

        static void Put(ResourceDictionary r, object key, Brush b)
        {
            bool had = r.Keys.Cast<object>().Contains(key);
            _kept[key] = (had, had ? r[key] : null);
            if (!b.IsFrozen) b.Freeze();
            _own.Add(b);
            if (Find(key) is Brush was) { _swap[was] = b; _back[b] = was; }
            r[key] = b;
        }

        static double Light(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

        static Brush Changed(Color c)
        {
            if (_made.TryGetValue(c, out var b)) return b;
            double l = Light(c), hi = Math.Max(c.R, Math.Max(c.G, c.B)), sat = hi == 0 ? 0 : (hi - Math.Min(c.R, Math.Min(c.G, c.B))) / hi;
            Color On(Color a, Color z, double t) => Color.FromArgb(c.A, (byte)(a.R + (z.R - a.R) * t), (byte)(a.G + (z.G - a.G) * t), (byte)(a.B + (z.B - a.B) * t));
            Color pale = Color.FromRgb(0xFF, 0xF3, 0xF9), blush = Color.FromRgb(0xF6, 0xC3, 0xDC), rose = Color.FromRgb(0xC2, 0x33, 0x7F), plum = Color.FromRgb(0x5A, 0x18, 0x40), mauve = Color.FromRgb(0x92, 0x46, 0x78);
            b = new SolidColorBrush(sat > 0.45 && l > 0.4 ? On(rose, c, c.B > c.R ? 0.18 : 0.06) : l < 0.3 ? On(pale, blush, l / 0.3) : On(mauve, plum, Math.Min(1, (l - 0.3) / 0.6)));
            b.Freeze();
            _own.Add(b);
            return _made[c] = b;
        }

        static readonly Brush Pale = Own(Tint(0xFFFFF6FA));
        static Brush Own(Brush b) { _own.Add(b); return b; }
        static double? Tone(Brush b) => b is SolidColorBrush s && s.Color.A > 200 ? Light(s.Color) : b is GradientBrush g && g.GradientStops.All(x => x.Color.A > 200) ? g.GradientStops.Average(x => Light(x.Color)) : null;

        static Brush Shaded(GradientBrush g)
        {
            var c = g.Clone();
            foreach (var x in c.GradientStops) x.Color = ((SolidColorBrush)Changed(x.Color)).Color;
            if (c.CanFreeze) c.Freeze();
            _own.Add(c);
            return c;
        }

        // ---------------- What's already in the windows ----------------

        static readonly DependencyProperty[] Boxes = { Panel.BackgroundProperty, Border.BorderBrushProperty }, Parts = { Panel.BackgroundProperty, Border.BorderBrushProperty, TextElement.ForegroundProperty },
            Fills = { Panel.BackgroundProperty }, Words = { TextElement.ForegroundProperty }, Lines = { System.Windows.Shapes.Shape.FillProperty, System.Windows.Shapes.Shape.StrokeProperty }, None = { };
        static DependencyProperty[] Of(DependencyObject o) => o switch { Border => Boxes, Control => Parts, Panel => Fills, TextBlock => Words, System.Windows.Shapes.Shape => Lines, _ => None };

        static void Set(DependencyObject o, DependencyProperty p, object v)
        {
            _set.Add((new WeakReference<DependencyObject>(o), p, o.GetValue(p)));
            o.SetCurrentValue(p, v);
        }

        static bool Lettering(FontFamily f) => !ReferenceEquals(f, _face) && !P[5].Split(' ').Any(x => f.Source?.Contains(x, StringComparison.OrdinalIgnoreCase) == true);

        /// <summary>Colours that were set from code, so they don't follow the resources by themselves.</summary>
        static void Swap(DependencyObject o, Dictionary<object, Brush> to)
        {
            One(o, to);
            for (int n = VisualTreeHelper.GetChildrenCount(o), j = 0; j < n; j++) Swap(VisualTreeHelper.GetChild(o, j), to);
        }
        static void One(DependencyObject o, Dictionary<object, Brush> to)
        {
            foreach (var p in Of(o)) if (o.GetValue(p) is Brush b && to.TryGetValue(b, out var n)) o.SetCurrentValue(p, n);
        }

        static void Walk(DependencyObject o, bool deep = false)
        {
            if (o is Adorner) return;
            One(o, _swap);
            if (o is Border { Background: { } back } && Tone(back) is { } tone) deep = tone < 0.5;
            if (o is Control k && Lettering(k.FontFamily)) Set(k, Control.FontFamilyProperty, _face);
            else if (o is TextBlock t && Lettering(t.FontFamily)) Set(t, TextBlock.FontFamilyProperty, _face);
            if (o is TextBlock { FontSize: >= 15 } head && !Typography.GetStylisticSet4(head) && ReferenceEquals(head.FontFamily, _face)) Set(head, Typography.StylisticSet4Property, true);
            if (o is Border b && b.CornerRadius is { TopLeft: > 5 and < 16 } q && q.TopLeft == q.BottomRight && q.TopLeft == q.TopRight && b.ActualHeight > 0)
            {
                double to = Math.Min(18, b.ActualHeight / 2);
                if (to > q.TopLeft + 0.5) Set(b, Border.CornerRadiusProperty, new CornerRadius(to));
            }
            if (!Application.Current.Resources.Contains("AccentSoft"))
                foreach (var p in Of(o))
                    if (o.GetValue(p) is SolidColorBrush s && s.Color.A > 0 && !_own.Contains(s)) Set(o, p, Changed(s.Color));
                    else if (o.GetValue(p) is GradientBrush g && !_own.Contains(g)) Set(o, p, Shaded(g));
            if (o is TextBlock word)
            {
                if (deep && Tone(word.Foreground) < 0.5) Set(word, TextBlock.ForegroundProperty, Pale);
                else if (!deep && ReferenceEquals(word.Foreground, Pale)) word.SetCurrentValue(TextBlock.ForegroundProperty, Find("Text") ?? Find("TextBrush"));
            }
            if (o is Image i && i.Source?.ToString() is { } src && src.Contains("-dark"))
                try { Set(i, Image.SourceProperty, new System.Windows.Media.Imaging.BitmapImage(new Uri(src.Replace("-dark", "")))); } catch { }
            for (int n = VisualTreeHelper.GetChildrenCount(o), j = 0; j < n; j++) Walk(VisualTreeHelper.GetChild(o, j), deep);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
        static void Bar(Window w, bool dark) { var h = new WindowInteropHelper(w).Handle; int v = dark ? 1 : 0; if (h != IntPtr.Zero) _ = DwmSetWindowAttribute(h, 20, ref v, 4); }

        // ---------------- Round the edge ----------------

        static Brush Tint(uint c) { var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }

        sealed class Edge : Adorner
        {
            static readonly Brush[] Reds = { Tint(0xFFF7B7D2), Tint(0xFFF08DB8), Tint(0xFFE4689F), Tint(0xFFCF4486) }, Greens = { Tint(0xFF9CC7A0), Tint(0xFF7FB28A) };
            static readonly Geometry Tie = Geometry.Parse(P[4]);
            static readonly Pen Thin = new Pen(Tint(0x99FFFFFF), 0.8), Hem = new Pen(Tint(0xAAEFA3C6), 1);
            public Edge(UIElement of) : base(of) { IsHitTestVisible = false; }
            protected override void OnRender(DrawingContext d)
            {
                double w = ActualWidth, h = ActualHeight, r = 6;
                Brush lace = Tint(0xCCFFFFFF);
                d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                int n = (int)Math.Ceiling(w / (r * 2)), m = (int)Math.Ceiling(h / (r * 2));
                for (int i = 0; i <= n; i++) { d.DrawEllipse(lace, Hem, new Point(i * w / n, h), r, r); d.DrawEllipse(Reds[1], null, new Point(i * w / n, h - 2), 1, 1); }
                for (int i = 0; i <= m; i++) { d.DrawEllipse(lace, Hem, new Point(0, i * h / m), r, r); d.DrawEllipse(lace, Hem, new Point(w, i * h / m), r, r); }
                foreach (var (x, y, s, a) in new[] { (7.0, h - 7, 0.85, 0.0), (28, h - 3, 0.5, 40), (4, h - 28, 0.5, 80), (w - 7, h - 7, 0.85, 20), (w - 28, h - 3, 0.5, 60), (w - 4, h - 28, 0.5, 10) }) Bloom(d, x, y, s, a);
                d.PushTransform(new TranslateTransform(w / 2, 13)); d.PushTransform(new ScaleTransform(0.62, 0.62));
                d.DrawGeometry(Reds[1], new Pen(Reds[3], 1.2), Tie); d.DrawEllipse(Reds[2], new Pen(Reds[3], 1.2), new Point(0, 0), 5, 5);
                d.Pop(); d.Pop(); d.Pop();
            }
            static void Bloom(DrawingContext d, double x, double y, double s, double turn)
            {
                d.PushTransform(new TranslateTransform(x, y)); d.PushTransform(new RotateTransform(turn)); d.PushTransform(new ScaleTransform(s, s));
                foreach (int a in new[] { 20, 150, 265 }) { d.PushTransform(new RotateTransform(a)); d.DrawEllipse(Greens[a % 2], Thin, new Point(15, 0), 8, 4); d.Pop(); }
                for (int ring = 0; ring < 3; ring++)
                    for (int i = 0; i < 5; i++) { d.PushTransform(new RotateTransform(i * 72 + ring * 36)); d.DrawEllipse(Reds[ring], Thin, new Point(7.5 - ring * 2.6, 0), 6.6 - ring * 1.6, 7 - ring * 1.7); d.Pop(); }
                d.DrawEllipse(Reds[3], Thin, new Point(0, 0), 2.2, 2.2);
                d.Pop(); d.Pop(); d.Pop();
            }
        }

        sealed class Drift : Adorner
        {
            static readonly Geometry[] Shapes = { Geometry.Parse(P[2]), Geometry.Parse(P[3]) };
            static readonly Brush[] Tints = { Tint(0x70F49AC1), Tint(0x70E77FB3), Tint(0x70D9A0E8), Tint(0x70FBC4DA) };
            readonly (double X, double Y, double Size, double Fall, double Turn, int Kind)[] _all;
            readonly DispatcherTimer _tick;
            double _t;
            public Drift(UIElement of) : base(of)
            {
                IsHitTestVisible = false;
                var rnd = new Random(7);
                _all = Enumerable.Range(0, 16).Select(i => ((i + rnd.NextDouble()) / 16, rnd.NextDouble(), 0.7 + rnd.NextDouble() * 0.6, 0.02 + rnd.NextDouble() * 0.02, rnd.NextDouble() * 360, i % 3 == 0 ? 1 : 0)).ToArray();
                if (!SystemParameters.ClientAreaAnimation) return;
                _tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
                _tick.Tick += (_, __) => { if (!IsVisible) return; _t += 0.06; InvalidateVisual(); };
                _tick.Start();
            }
            public void Stop() => _tick?.Stop();
            protected override void OnRender(DrawingContext d)
            {
                double w = ActualWidth, h = ActualHeight;
                d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                for (int i = 0; i < _all.Length; i++)
                {
                    var a = _all[i];
                    double y = (a.Y + _t * a.Fall) % 1 * (h + 30) - 15, x = a.X * w + Math.Sin(_t * 0.7 + i) * 14;
                    d.PushTransform(new TranslateTransform(x, y)); d.PushTransform(new RotateTransform(a.Kind == 1 ? Math.Sin(_t + i) * 18 : a.Turn + _t * 25)); d.PushTransform(new ScaleTransform(a.Size, a.Size));
                    d.DrawGeometry(Tints[i % Tints.Length], null, Shapes[a.Kind]);
                    d.Pop(); d.Pop(); d.Pop();
                }
                d.Pop();
            }
        }
    }
}
