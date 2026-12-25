// Punctual - Copyright (C) 2026 Able-Ware. GPL-3.0-or-later; see LICENSE.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Punctual
{
    /// <summary>On Christmas Day, Punctual's icon wears a hat and snow falls in its window.</summary>
    public static class Festive
    {
        public static bool IsChristmas(DateTime d) => d.Month == 12 && d.Day == 25;

        static readonly DateTime Started = DateTime.Now;

        /// <summary>Kept up to date while Punctual runs, so it changes at midnight.</summary>
        public static bool Day { get; private set; }

        public static bool Look()
        {
            var now = DateTime.Now;
            // The tests choose their own date, and the clock runs on from there. The real app always uses the clock.
            if (App.TestMode && DateTime.TryParse(Environment.GetEnvironmentVariable("PUNCTUAL_DATE"), System.Globalization.CultureInfo.InvariantCulture, out var pretend)) now = pretend + (now - Started);
            return Day = IsChristmas(now);
        }
    }

    /// <summary>Falling snow. It can't be clicked, a screen reader doesn't see it, and it only moves while the window shows.</summary>
    public sealed class Snowfall : Canvas
    {
        const int Flakes = 55;
        bool _on;

        public Snowfall()
        {
            IsHitTestVisible = false; Focusable = false; ClipToBounds = true;
            SizeChanged += (_, __) => { if (_on) Fill(); };
            IsVisibleChanged += (_, __) => { if (_on && IsVisible) Fill(); else Children.Clear(); };
        }

        public bool On { get => _on; set { if (_on == value) return; _on = value; if (_on) Fill(); else Children.Clear(); } }

        void Fill()
        {
            Children.Clear();
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            var rnd = new Random(25);
            var brush = new SolidColorBrush(Theme.IsDark ? Colors.White : Color.FromRgb(120, 165, 225));
            brush.Freeze();
            for (int i = 0; i < Flakes; i++)
            {
                double size = 3 + rnd.NextDouble() * 5, secs = 9 + rnd.NextDouble() * 10, drift = 12 + rnd.NextDouble() * 26;
                var move = new TranslateTransform();
                var f = new Ellipse { Width = size, Height = size, Fill = brush, Opacity = 0.3 + rnd.NextDouble() * 0.4, RenderTransform = move };
                SetLeft(f, rnd.NextDouble() * w);
                Children.Add(f);
                var fall = new DoubleAnimation(-10, h + 10, TimeSpan.FromSeconds(secs)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-rnd.NextDouble() * secs) };
                var sway = new DoubleAnimation(-drift, drift, TimeSpan.FromSeconds(3 + rnd.NextDouble() * 3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(fall, 30); Timeline.SetDesiredFrameRate(sway, 30);
                move.BeginAnimation(TranslateTransform.YProperty, fall);
                move.BeginAnimation(TranslateTransform.XProperty, sway);
            }
        }
    }
}
