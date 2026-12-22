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
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Punctual
{
    /// <summary>One page of help. A paragraph starting "• " is shown as a bullet; "Q: " as a question in bold.</summary>
    public sealed class HelpTopic
    {
        public string Id { get; }
        public string Title { get; }
        public string[] Paragraphs { get; }
        public HelpTopic(string id, string title, params string[] paragraphs) { Id = id; Title = title; Paragraphs = paragraphs; }
        public override string ToString() => Title;
    }

    /// <summary>
    /// Context-sensitive help. Mark a part of the window with Help.Topic="id"; children inherit it, so F1 on any
    /// control opens the topic for the part it's in. Cards marked this way also get a small "?" button.
    /// </summary>
    public static class Help
    {
        public static readonly DependencyProperty TopicProperty = DependencyProperty.RegisterAttached(
            "Topic", typeof(string), typeof(Help), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        public static string GetTopic(DependencyObject d) => (string)d.GetValue(TopicProperty);
        public static void SetTopic(DependencyObject d, string value) => d.SetValue(TopicProperty, value);

        /// <summary>The topic for whatever has the keyboard focus (or the first topic if it's in none).</summary>
        public static string ForFocus(Window w) => Keyboard.FocusedElement is DependencyObject d && IsInside(d, w) ? GetTopic(d) : null;

        static bool IsInside(DependencyObject d, Window w)
        {
            for (var p = d; p != null; p = VisualTreeHelper.GetParent(p) ?? LogicalTreeHelper.GetParent(p))
                if (p == w) return true;
            return false;
        }

        /// <summary>
        /// Gives every card that has its own Help.Topic a small "?" button in its top-right corner, which opens that
        /// topic. A card whose heading has a switch on the right gets the button just left of it.
        /// </summary>
        public static void AddCardButtons(Window w, IReadOnlyList<HelpTopic> topics, Action<string> open)
        {
            var cardStyle = w.TryFindResource("Card") as Style;
            foreach (var card in Descendants(w).OfType<Border>().ToList())
            {
                // Only cards get a button; smaller parts can still have their own topic, for F1.
                if (card.Style != cardStyle || card.ReadLocalValue(TopicProperty) is not string id || card.Child == null) continue;
                var topic = topics.FirstOrDefault(t => t.Id == id);
                if (topic == null) continue;
                double right = 0;
                if (card.Child is Panel sp && sp.Children.Count > 0 && sp.Children[0] is DockPanel head &&
                    head.Children.OfType<FrameworkElement>().Any(c => DockPanel.GetDock(c) == Dock.Right))
                    right = 56;
                var b = new Button
                {
                    Content = "?", Width = 24, Height = 24, Padding = new Thickness(0), FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -4, right - 4, 0), ToolTip = $"Help: {topic.Title} (or press F1 here)",
                    Style = (Style)w.FindResource("GhostButton")
                };
                AutomationProperties.SetName(b, "Help: " + topic.Title);
                b.Click += (_, __) => open(id);
                var old = card.Child;
                card.Child = null;
                var g = new Grid();
                g.Children.Add(old);
                g.Children.Add(b);
                card.Child = g;
            }
        }

        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            {
                yield return c;
                foreach (var x in Descendants(c)) yield return x;
            }
        }

        /// <summary>The same help as a Markdown user guide (docs/HELP.md), so the guide and the app never disagree.</summary>
        public static string ToMarkdown(string app, string intro, IReadOnlyList<HelpTopic> topics)
        {
            var sb = new StringBuilder();
            sb.Append("# ").Append(app).Append(" user guide\n\n");
            sb.Append(intro).Append("\n\n");
            sb.Append("This guide is the same as the help inside ").Append(app).Append(": click **Help** at the bottom of its window, press **F1**, or click the **?** on any part of the window.\n\n");
            sb.Append("## Contents\n\n");
            foreach (var t in topics) sb.Append("- [").Append(t.Title).Append("](#").Append(Anchor(t.Title)).Append(")\n");
            foreach (var t in topics)
            {
                sb.Append("\n## ").Append(t.Title).Append("\n\n");
                bool inList = false;
                foreach (var p in t.Paragraphs)
                {
                    if (p.StartsWith("• ")) { sb.Append("- ").Append(p.Substring(2)).Append('\n'); inList = true; continue; }
                    if (inList) { sb.Append('\n'); inList = false; }
                    if (p.StartsWith("Q: ")) sb.Append("**").Append(p.Substring(3)).Append("**\n\n");
                    else sb.Append(p).Append("\n\n");
                }
                if (inList) sb.Append('\n');
            }
            return sb.ToString().TrimEnd() + "\n";
        }

        static string Anchor(string title) =>
            new string(title.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-').ToArray()).Replace(' ', '-');
    }

    /// <summary>The help window: topics on the left, the chosen topic on the right.</summary>
    public sealed class HelpWindow : Window
    {
        static HelpWindow _open;
        /// <summary>The open help window, if any (for the README screenshot).</summary>
        public static Window Current => _open;
        readonly ListBox _list;
        readonly StackPanel _page;
        readonly ScrollViewer _scroll;

        public static void Open(Window owner, string app, IReadOnlyList<HelpTopic> topics, string topicId, string guideUrl)
        {
            if (_open == null)
            {
                _open = new HelpWindow(owner, app, topics, guideUrl);
                _open.Closed += (_, __) => _open = null;
                _open.Show();
            }
            _open.ShowTopic(topicId);
            if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
            _open.Activate();
        }

        HelpWindow(Window owner, string app, IReadOnlyList<HelpTopic> topics, string guideUrl)
        {
            Title = app + " help";
            Owner = owner;
            Width = 820; Height = 600; MinWidth = 520; MinHeight = 360;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = (Brush)owner.FindResource("Bg");
            Foreground = (Brush)owner.FindResource("Text");
            FontFamily = owner.FontFamily; FontSize = 14;
            ShowInTaskbar = false;
            if (owner.Left < -10000) { WindowStartupLocation = WindowStartupLocation.Manual; Left = owner.Left; Top = owner.Top; }   // tests: stay off-screen

            _list = new ListBox
            {
                ItemsSource = topics, Style = (Style)owner.FindResource("PlainList"), Margin = new Thickness(8),
                ItemContainerStyle = (Style)owner.FindResource("SideItem")
            };
            AutomationProperties.SetName(_list, "Help topics");
            _list.SelectionChanged += (_, __) => { if (_list.SelectedItem is HelpTopic t) Render(t); };

            _page = new StackPanel { Margin = new Thickness(22, 16, 22, 22), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _page, Focusable = true };
            AutomationProperties.SetName(_scroll, "Help page");

            var guide = new Button { Content = "Full guide online", Style = (Style)owner.FindResource("GhostButton"), Margin = new Thickness(0, 0, 6, 0), ToolTip = "Opens this guide on GitHub, to read or print" };
            guide.Click += (_, __) => Links.Open(guideUrl);
            var mail = new Button { Content = "Email support", Style = (Style)owner.FindResource("GhostButton"), Margin = new Thickness(0, 0, 6, 0), ToolTip = "Write to " + Links.SupportEmail + ": say which app, which game, and what happened" };
            mail.Click += (_, __) => Links.Open("mailto:" + Links.SupportEmail + "?subject=" + Uri.EscapeDataString(app));
            var close = new Button { Content = "Close", Style = (Style)owner.FindResource("PrimaryButton"), IsCancel = true, ToolTip = "Close help (Esc)" };
            close.Click += (_, __) => Close();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 8, 12, 10) };
            buttons.Children.Add(guide); buttons.Children.Add(mail); buttons.Children.Add(close);

            var side = new Border { Background = (Brush)owner.FindResource("Surface"), BorderBrush = (Brush)owner.FindResource("Border"), BorderThickness = new Thickness(0, 0, 1, 0), Child = _list };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(side);
            Grid.SetColumn(_scroll, 1); grid.Children.Add(_scroll);
            var foot = new Border { BorderBrush = (Brush)owner.FindResource("Border"), BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons };
            Grid.SetRow(foot, 1); Grid.SetColumnSpan(foot, 2); grid.Children.Add(foot);
            Content = grid;
        }

        void ShowTopic(string id)
        {
            var topics = (IReadOnlyList<HelpTopic>)_list.ItemsSource;
            var t = topics.FirstOrDefault(x => x.Id == id) ?? topics[0];
            _list.SelectedItem = t;
            _list.ScrollIntoView(t);
            Render(t);
        }

        void Render(HelpTopic t)
        {
            _page.Children.Clear();
            _page.Children.Add(new TextBlock { Text = t.Title, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });
            foreach (var p in t.Paragraphs)
            {
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), LineHeight = 21 };
                if (p.StartsWith("• ")) { tb.Text = "•  " + p.Substring(2); tb.Margin = new Thickness(12, 0, 0, 6); }
                else if (p.StartsWith("Q: ")) { tb.Inlines.Add(new Bold(new Run(p.Substring(3)))); tb.Margin = new Thickness(0, 6, 0, 4); }
                else tb.Text = p;
                _page.Children.Add(tb);
            }
            _scroll.ScrollToTop();
            Title = $"{t.Title} – help";
        }
    }
}
