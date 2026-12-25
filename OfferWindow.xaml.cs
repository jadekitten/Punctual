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
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Punctual
{
    /// <summary>What was last put in place, so it can be undone.</summary>
    public sealed class LastChange { public IOfferTarget Target; public string Original, Used; }

    /// <summary>The offer: the tidied text, what was typed, and an easy yes or no. Nothing changes until "Use this".</summary>
    public partial class OfferWindow : Window
    {
        static AppSettings S => App.Settings;
        readonly IOfferTarget _target;
        readonly string _problem;
        readonly LastChange _last;
        TidyResult _result;
        readonly Dictionary<string, string> _picks = new Dictionary<string, string>();
        bool _editing, _busy, _done, _setting;

        /// <summary>Raised after the suggestion went in.</summary>
        public event Action<LastChange> Used;
        public event Action<string> HelpWanted;
        /// <summary>Raised when "Put my words back" worked.</summary>
        public event Action Undone;
        /// <summary>Spelling was switched on or off here.</summary>
        public event Action SettingsChanged;

        /// <param name="problem">Set when there's nothing to offer; the window then says why.</param>
        public OfferWindow(IOfferTarget target, string problem, LastChange last)
        {
            InitializeComponent();
            _target = target; _problem = problem; _last = last;
            Suggestion.FontSize = Editor.FontSize = S.TextSize;
            Typed.FontSize = Math.Max(13, S.TextSize - 3);
            Suggestion.LineHeight = S.TextSize * 1.6;
            SpellingSwitch.Content = null;
            _setting = true; SpellingSwitch.IsChecked = S.Spelling; _setting = false;
            var label = new TextBlock { Text = "Suggest spellings too", Margin = new Thickness(54, -22, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            ((StackPanel)SpellingSwitch.Parent).Children.Insert(1, label);
            if (!App.Speller.Available) { SpellingSwitch.IsEnabled = false; label.Text = "Spelling needs English added in Windows' language settings"; }
            Show(target == null ? null : Tidied());
            SourceInitialized += (_, __) =>
            {
                int dark = Theme.IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4);
            };
            Loaded += (_, __) => { Place(); (UseButton.IsVisible ? UseButton : UndoButton.IsVisible ? UndoButton : KeepButton).Focus(); };
        }

        string Current => _editing ? TextGrabber.Breaks(Editor.Text, "\n") : _result?.Text;

        TidyResult Tidied()
        {
            var o = S.Options();
            o.Picks = _picks;
            return App.Tidier.Tidy(_target.Text, o);
        }

        /// <summary>One row for each word that could be several others, with a button for each.</summary>
        void ShowChoices(TidyResult r)
        {
            ChoicesPanel.Children.Clear();
            ChoicesPanel.Visibility = r != null && r.Unsure.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (r == null) return;
            foreach (var u in r.Unsure)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                row.Children.Add(new TextBlock { Text = u.RealWord ? $"“{u.Typed}” might be right, but did you mean:" : $"Not sure about “{u.Typed}”. Did you mean:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) });
                foreach (var c in u.Choices)
                {
                    var b = new Button { Content = c, Style = (Style)FindResource("BtnBase"), MinHeight = 38, Margin = new Thickness(0, 0, 6, 4), ToolTip = $"Use “{c}” in place of “{u.Typed}”. If none is right, use Edit first." };
                    AutomationProperties.SetName(b, $"{c}, in place of {u.Typed}");
                    b.Click += (_, __) => { _picks[u.Typed] = c; Show(Tidied()); (UseButton.IsVisible ? UseButton : KeepButton).Focus(); };
                    row.Children.Add(b);
                }
                ChoicesPanel.Children.Add(row);
            }
        }

        void Show(TidyResult r)
        {
            ShowChoices(r);
            _result = r;
            bool offer = r != null && r.Changed;
            bool canUndo = _last != null && r != null && TextGrabber.SameText(r.Original, _last.Used);
            Summary.Text = _problem ?? r.Summary() + (offer && !_target.CanReplace ? " This text can't be changed by other programs, so use Copy." : "") + (canUndo && !offer ? " Punctual tidied this already." : "");
            Summary.FontSize = _problem != null || !offer ? 15 : 13;
            SuggestCard.Visibility = r != null ? Visibility.Visible : Visibility.Collapsed;
            Legend.Visibility = TypedPanel.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
            UseButton.Visibility = offer && _target.CanReplace || _editing ? Visibility.Visible : Visibility.Collapsed;
            CopyButton.Visibility = offer || _editing ? Visibility.Visible : Visibility.Collapsed;
            EditButton.Visibility = r != null && !_editing ? Visibility.Visible : Visibility.Collapsed;
            UndoButton.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
            SpellingSwitch.Visibility = r != null ? Visibility.Visible : Visibility.Collapsed;
            ((FrameworkElement)((StackPanel)SpellingSwitch.Parent).Children[1]).Visibility = SpellingSwitch.Visibility;
            KeepButton.Content = offer || _editing ? "Keep mine  (Esc)" : "Close  (Esc)";
            AutomationProperties.SetName(KeepButton, offer || _editing ? "Keep mine" : "Close");
            Suggestion.Inlines.Clear();
            Typed.Text = r?.Original;
            if (r == null) return;
            foreach (var p in r.Pieces)
            {
                var run = new Run(p.Text);
                if (p.Kind != ChangeKind.None)
                {
                    run.FontWeight = FontWeights.Bold;
                    run.Foreground = (Brush)FindResource(p.Kind == ChangeKind.Spelling ? "Warning" : "AccentText");
                    run.TextDecorations = p.Kind == ChangeKind.Spelling ? Wavy(run.Foreground) : TextDecorations.Underline;
                }
                Suggestion.Inlines.Add(run);
            }
            AutomationProperties.SetName(Suggestion, "Suggestion: " + r.Text);
            AutomationProperties.SetHelpText(UseButton, "Suggestion: " + r.Text);      // read out when the window opens, as this button has the focus
        }

        static TextDecorationCollection Wavy(Brush b)
        {
            var g = Geometry.Parse("M0,2 Q1,0 2,2 T4,2");
            var brush = new DrawingBrush(new GeometryDrawing(null, new Pen(b, 1), g)) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 6, 4), ViewportUnits = BrushMappingMode.Absolute };
            return new TextDecorationCollection { new TextDecoration(TextDecorationLocation.Underline, new Pen(brush, 4), 1, TextDecorationUnit.FontRecommended, TextDecorationUnit.Pixel) };
        }

        /// <summary>Just under the text, or above it if there's no room; otherwise in the middle of the screen.</summary>
        void Place()
        {
            if (App.TestMode) { Left = -20000; Top = 0; return; }
            var src = PresentationSource.FromVisual(this);
            var toDip = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var where = _target?.Where ?? Rect.Empty;
            var mouse = System.Windows.Forms.Cursor.Position;
            var screen = where.IsEmpty ? System.Windows.Forms.Screen.FromPoint(mouse) : System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)where.X, (int)where.Y));
            var wa = screen.WorkingArea;
            Point a = toDip.Transform(new Point(wa.Left, wa.Top)), z = toDip.Transform(new Point(wa.Right, wa.Bottom));
            double left, top;
            if (where.IsEmpty) { left = (a.X + z.X - ActualWidth) / 2; top = (a.Y + z.Y - ActualHeight) / 2; }
            else
            {
                Point tl = toDip.Transform(where.TopLeft), br = toDip.Transform(where.BottomRight);
                left = tl.X; top = br.Y + 12;
                if (top + ActualHeight > z.Y) top = tl.Y - ActualHeight - 12;
            }
            Left = Math.Max(a.X + 4, Math.Min(left, z.X - ActualWidth - 4));
            Top = Math.Max(a.Y + 4, Math.Min(top, z.Y - ActualHeight - 4));
        }

        // ---------------- The choices ----------------

        async void Use_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _done || _target == null) return;
            string text = Current;
            if (_editing && TextGrabber.SameText(text, _target.Text)) { Close(); return; }
            _busy = true;
            Hide();
            string problem = await Task.Run(() => { try { return _target.Replace(text); } catch (Exception ex) { return "Sorry, that didn't work: " + ex.Message; } });
            _busy = false;
            if (problem == null)
            {
                _done = true;
                Used?.Invoke(new LastChange { Target = _target, Original = _target.Text, Used = text });
                Close();
                return;
            }
            Summary.Text = problem;
            Summary.FontSize = 15;
            CopyButton.Visibility = Visibility.Visible;
            Show();
            Activate();
            CopyButton.Focus();
        }

        void Keep_Click(object sender, RoutedEventArgs e) => Close();

        void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (_result == null || _editing) return;
            _editing = true;
            Editor.Text = TextGrabber.Breaks(_result.Text, "\r\n");
            Editor.Visibility = Visibility.Visible;
            Suggestion.Visibility = Legend.Visibility = ChoicesPanel.Visibility = Visibility.Collapsed;
            EditButton.Visibility = Visibility.Collapsed;
            SpellingSwitch.IsEnabled = false;
            UseButton.Visibility = _target.CanReplace ? Visibility.Visible : Visibility.Collapsed;
            CopyButton.Visibility = Visibility.Visible;
            Editor.Focus();
            Editor.CaretIndex = Editor.Text.Length;
        }

        void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (App.TestMode) return;
            try { Clipboard.SetText(TextGrabber.Breaks(Current ?? "", "\r\n")); Summary.Text = "Copied. Paste it with Ctrl+V wherever you like."; }
            catch { Summary.Text = "Another program is using the clipboard right now. Please try again."; }
        }

        async void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _last == null) return;
            _busy = true;
            Hide();
            string problem = await Task.Run(() => { try { return _last.Target.Undo(); } catch (Exception ex) { return "Sorry, that didn't work: " + ex.Message; } });
            _busy = false;
            if (problem == null) { Undone?.Invoke(); Close(); return; }
            Summary.Text = problem;
            Show(); Activate();
        }

        void Spelling_Changed(object sender, RoutedEventArgs e)
        {
            if (_setting || _target == null) return;
            S.Spelling = SpellingSwitch.IsChecked == true;
            Store.Save(S);
            SettingsChanged?.Invoke();
            Show(Tidied());
        }

        void Help_Click(object sender, RoutedEventArgs e) => HelpWanted?.Invoke("offer");

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (key == Key.Escape) { e.Handled = true; Close(); }
            else if (key == Key.F1) { e.Handled = true; HelpWanted?.Invoke("offer"); }
            else if (key == Key.Enter && _editing && Editor.IsKeyboardFocused)
            {
                e.Handled = true;
                if (shift) { int at = Editor.SelectionStart; Editor.SelectedText = "\r\n"; Editor.Select(at + 2, 0); }
                else if (UseButton.IsVisible) Use_Click(null, null);
            }
            else if (alt && key == Key.S && SpellingSwitch.IsEnabled && SpellingSwitch.IsVisible) { e.Handled = true; SpellingSwitch.IsChecked = SpellingSwitch.IsChecked != true; }
            else if (alt && key == Key.E) { e.Handled = true; Edit_Click(null, null); }
            else if (alt && key == Key.C && CopyButton.IsVisible) { e.Handled = true; Copy_Click(null, null); }
            else if (alt && key == Key.U && UndoButton.IsVisible) { e.Handled = true; Undo_Click(null, null); }
        }
    }

    /// <summary>A small window that never takes the keyboard focus, so typing carries on where it was.</summary>
    public abstract class QuietWindow : Window
    {
        protected QuietWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            if (App.TestMode) { Left = -20000; Top = 0; }
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            };
        }
    }

    /// <summary>"Done. Undo": shown for a few seconds after the text was changed. It also says why nothing happened, and asks about words Punctual wasn't sure of.</summary>
    public sealed class UndoBar : QuietWindow
    {
        readonly TextBlock _text;
        readonly Button _undo, _copy;
        readonly StackPanel _choices = new StackPanel();
        readonly System.Windows.Threading.DispatcherTimer _timer;
        readonly LastChange _change;
        readonly Dictionary<string, string> _picks = new Dictionary<string, string>();
        bool _busy;
        public event Action Undone;

        public UndoBar(StraightResult r)
        {
            _change = r.Change;
            Title = "Punctual: undo";
            _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Foreground = (Brush)FindResource("Text"), Margin = new Thickness(4, 0, 12, 0) };
            AutomationProperties.SetAutomationId(_text, "UndoText");
            AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
            _undo = new Button { Content = "Undo", Style = (Style)FindResource("PrimaryButton"), MinHeight = 40, MinWidth = 90, ToolTip = "Put back exactly what you typed" };
            _undo.Click += Undo_Click;
            _copy = new Button { Content = "Copy my words", Style = (Style)FindResource("BtnBase"), MinHeight = 40, Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed, ToolTip = "Copy what you typed, to paste back yourself" };
            _copy.Click += (_, __) => { if (!App.TestMode) try { Clipboard.SetText(TextGrabber.Breaks(_change.Original, "\r\n")); _text.Text = "Copied."; } catch { } };
            var close = new Button { Content = "✕", Style = (Style)FindResource("GhostButton"), MinHeight = 40, MinWidth = 40, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Close this message" };
            AutomationProperties.SetName(close, "Close");
            close.Click += (_, __) => Close();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { _text, _undo, _copy, close } };
            Content = new Border { Child = new StackPanel { Children = { row, _choices } }, Padding = new Thickness(12, 8, 8, 8), CornerRadius = new CornerRadius(12), Background = (Brush)FindResource("Surface"), BorderBrush = (Brush)FindResource("Accent"), BorderThickness = new Thickness(1.5) };
            // Longer when there's something to read or choose.
            int seconds = App.Settings.UndoSeconds;
            if (r.Problem) seconds = Math.Max(seconds, 10);
            if (r.Unsure.Count > 0) seconds = Math.Max(seconds, 20);
            _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _timer.Tick += (_, __) => { if (!IsMouseOver && !_busy) Close(); };
            _timer.Start();
            Closed += (_, __) => _timer.Stop();
            Loaded += (_, __) => Place();
            SizeChanged += (_, __) => Place();
            Fill(r);
        }

        void Place()
        {
            if (App.TestMode) return;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2; Top = wa.Bottom - ActualHeight - 24;
        }

        void Fill(StraightResult r)
        {
            _text.Text = r.Message;
            _undo.Visibility = _change != null && _change.Used != _change.Original ? Visibility.Visible : Visibility.Collapsed;
            _choices.Children.Clear();
            foreach (var u in r.Unsure)
            {
                bool can = _change.Target.CanSwap;
                var row = new WrapPanel { Margin = new Thickness(4, 6, 0, 0), MaxWidth = 560 };
                row.Children.Add(new TextBlock
                {
                    Text = !can ? $"Not sure about “{u.Typed}”, so it was left as you typed it." : u.RealWord ? $"“{u.Typed}” might be right, but did you mean:" : $"Not sure about “{u.Typed}”. Did you mean:",
                    Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4)
                });
                if (can) foreach (var c in u.Choices)
                {
                    var b = new Button { Content = c, Style = (Style)FindResource("BtnBase"), MinHeight = 40, Margin = new Thickness(0, 0, 6, 4), ToolTip = $"Put “{c}” in place of “{u.Typed}”" };
                    AutomationProperties.SetName(b, $"{c}, in place of {u.Typed}");
                    b.Click += (_, __) => Choose(u.Typed, c);
                    row.Children.Add(b);
                }
                _choices.Children.Add(row);
            }
        }

        async void Choose(string typed, string choice)
        {
            if (_busy) return;
            _busy = true;
            _timer.Stop(); _timer.Start();
            var o = App.Settings.Options();
            o.Picks = new Dictionary<string, string>(_picks) { [typed] = choice };
            StraightResult r;
            try { r = await Task.Run(() => Straight.Choose(_change, App.Tidier, o)); }
            catch (Exception ex) { r = new StraightResult { Problem = true, Message = "Sorry, that didn't work: " + ex.Message }; }
            _busy = false;
            if (r.Problem) { _text.Text = r.Message; return; }
            _picks[typed] = choice;
            Fill(r);
        }

        async void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            _undo.IsEnabled = false;
            _timer.Stop(); _timer.Start();
            string problem = await Task.Run(() => { try { return _change.Target.Undo(); } catch (Exception ex) { return "Sorry, that didn't work: " + ex.Message; } });
            _busy = false;
            if (problem == null) { Undone?.Invoke(); Close(); return; }
            _text.Text = problem;
            _choices.Children.Clear();
            _undo.Visibility = Visibility.Collapsed;
            _copy.Visibility = Visibility.Visible;
        }
    }

    /// <summary>The optional always-on-top button: a click tidies what you were typing, without a key press. Drag it anywhere.</summary>
    public sealed class FloatButton : QuietWindow
    {
        Point _down; bool _dragging, _pressed;
        public event Action Clicked;

        public FloatButton()
        {
            Title = "Punctual button";
            var img = new Image { Width = 44, Height = 44, Source = IconHelper.ToImageSource(IconHelper.MakeIcon(128)) };
            var b = new Border { Child = img, Padding = new Thickness(5), CornerRadius = new CornerRadius(14), Background = (Brush)FindResource("Surface"), BorderBrush = (Brush)FindResource("Border"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                ToolTip = "Click: Punctual tidies the text you're typing, the same way the shortcut does.\nDrag: move this button. Switch it off in Punctual's window." };
            AutomationProperties.SetName(b, "Tidy what I'm typing");
            Content = b;
            b.MouseLeftButtonDown += (_, e) => { _down = PointToScreen(e.GetPosition(this)); _pressed = true; _dragging = false; b.CaptureMouse(); };
            b.MouseMove += (_, e) =>
            {
                if (!_pressed) return;
                var p = PointToScreen(e.GetPosition(this));
                // 12 pixels of give, so a shaky click still counts as a click.
                if (!_dragging && (p - _down).Length < 12) return;
                _dragging = true;
                var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
                var d = m.Transform(p - _down);
                Left += d.X; Top += d.Y; _down = p;
            };
            b.MouseLeftButtonUp += (_, __) =>
            {
                b.ReleaseMouseCapture();
                bool click = _pressed && !_dragging; _pressed = false;
                if (click) Clicked?.Invoke();
                else { App.Settings.FloatX = Left; App.Settings.FloatY = Top; Store.Save(App.Settings); }
            };
            Loaded += (_, __) =>
            {
                if (App.TestMode) return;
                var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                double x = App.Settings.FloatX, y = App.Settings.FloatY;
                if (double.IsNaN(x) || double.IsNaN(y) || !v.Contains(new Point(x + 20, y + 20))) { var wa = SystemParameters.WorkArea; x = wa.Right - ActualWidth - 20; y = wa.Bottom - ActualHeight - 120; }
                Left = x; Top = y;
            };
        }
    }
}
