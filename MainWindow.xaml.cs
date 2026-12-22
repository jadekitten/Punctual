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
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Punctual
{
    public partial class MainWindow : Window
    {
        const int HotkeyId = 0x5001;
        static AppSettings S => App.Settings;

        readonly TextGrabber _grabber;
        HwndSource _src;
        System.Windows.Forms.NotifyIcon _tray;
        OfferWindow _offer;
        UndoBar _undoBar;
        FloatButton _float;
        LastChange _last;
        bool _capturingHotkey, _showing, _shuttingDown, _busy, _hotkeyOk = true;

        static readonly string[] Examples =
        {
            "hi sam thanks for the lift yesterday it really helped are you free on friday",
            "i dont think i can make it tonight my back is bad can we do tuesday instead",
            "we need bread milk and eggs could you get them on your way home",
        };
        int _example;

        public MainWindow()
        {
            InitializeComponent();
            if (App.TestMode)
            {
                // Tests and screenshots: keep the window off the visible desktop, so it never gets in the user's way.
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = -20000; Top = 0;
            }
            _grabber = new TextGrabber(new WindowsDesk(Dispatcher));
            Icon = IconHelper.ToImageSource(IconHelper.MakeIcon(64));
            HeaderIcon.Source = IconHelper.ToImageSource(IconHelper.MakeIcon(128));
            AbleWareLogo.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{(Theme.IsDark ? "able-ware-logo-dark-128.png" : "able-ware-logo-128.png")}"));

            MakeSegments(TakePanel, new (int, string)[] { (0, "The paragraph I'm in"), (1, "Everything in the box") }, "With nothing selected, take: ",
                v => v == 0 ? "Just the paragraph or message line the cursor is in" : "All the text in the box. Handy for short messages; Punctual takes up to 10,000 characters", v => S.WholeBox = v == 1);
            MakeSegments(SizePanel, new (int, string)[] { (15, "Small"), (18, "Medium"), (24, "Large"), (32, "Very large") }, "Text size in the offer: ", v => "Text size in the offer window", v => S.TextSize = v);
            MakeSegments(UndoPanel, new (int, string)[] { (5, "5 s"), (10, "10 s"), (30, "30 s"), (120, "2 min") }, "Undo stays for: ", v => $"The Undo message stays for {(v == 120 ? "2 minutes" : v + " seconds")} after you use a suggestion", v => S.UndoSeconds = v);
            Help.AddCardButtons(this, HelpContent.Topics, OpenHelp);
            WordsBox.Text = string.Join("\r\n", S.MyWords);
            ShowSettings();
            TryBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Tidy_Click(null, null); } };

            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int dark = Theme.IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(h, 20, ref dark, 4);
                _src = HwndSource.FromHwnd(h);
                _src.AddHook(WndProc);
                RegisterHotkey();
            };
            // The window may start hidden (with Windows): make its handle now so the shortcut works straight away.
            new WindowInteropHelper(this).EnsureHandle();
            MakeTray();
            ShowFloat();
            if (App.ScreenshotPath != null) Loaded += async (_, __) => await TakeScreenshot();
        }

        // ---------------- The offer ----------------

        /// <summary>Looks at the text in the app in front, and offers a tidier version. Started by the shortcut or the floating button.</summary>
        async void OfferFromApp()
        {
            if (_busy) return;
            if (_offer != null) { _offer.Activate(); return; }
            // In Punctual's own box, no need to go round by Windows.
            if (IsActive) { if (TryBox.IsKeyboardFocused) Tidy_Click(null, null); return; }
            _busy = true;
            GrabResult g;
            try { g = await Task.Run(() => _grabber.Grab(S.WholeBox)); }
            catch (Exception ex) { g = new GrabResult { Problem = "Sorry, Punctual couldn't read the text here: " + ex.Message }; }
            finally { _busy = false; }
            ShowOffer(g.Target, g.Problem);
        }

        void ShowOffer(IOfferTarget target, string problem)
        {
            CloseUndoBar();
            var back = Native.GetForegroundWindow();
            _offer = new OfferWindow(target, problem, _last);
            _offer.HelpWanted += OpenHelp;
            _offer.SettingsChanged += ShowSettings;
            _offer.Undone += () => { _last = null; TryNote.Text = "Your own words are back."; };
            _offer.Used += c =>
            {
                _last = c;
                _undoBar = new UndoBar(c);
                _undoBar.Undone += () => { _last = null; TryNote.Text = "Your own words are back."; };
                _undoBar.Closed += (_, __) => _undoBar = null;
                _undoBar.Show();
            };
            _offer.Closed += (_, __) =>
            {
                bool mine = target is TryTarget;
                _offer = null;
                // Give the keyboard back to where it was, so typing carries on.
                if (App.TestMode || _shuttingDown) return;
                if (mine) { Activate(); TryBox.Focus(); }
                else if (back != IntPtr.Zero && Native.IsWindow(back)) Native.SetForegroundWindow(back);
            };
            if (App.TestMode) _offer.ShowActivated = false;
            _offer.Show();
            if (!App.TestMode) _offer.Activate();
        }

        void CloseUndoBar() { var b = _undoBar; _undoBar = null; b?.Close(); }

        /// <summary>The practice box in this window.</summary>
        sealed class TryTarget : IOfferTarget
        {
            readonly TextBox _box; string _now;
            public TryTarget(TextBox box)
            {
                _box = box; Text = box.Text;
                if (!App.TestMode && box.IsVisible) Where = new Rect(box.PointToScreen(new Point(0, 0)), box.PointToScreen(new Point(box.ActualWidth, box.ActualHeight)));
            }
            public string Text { get; }
            public Rect Where { get; } = Rect.Empty;
            public bool CanReplace => true;
            public string Replace(string text) => _box.Dispatcher.Invoke(() => { _now = text; _box.Text = text; _box.CaretIndex = text.Length; return (string)null; });
            public string Undo() => _box.Dispatcher.Invoke(() =>
            {
                if (_box.Text != _now) return "The text in the box has changed since, so it was left alone.";
                _box.Text = Text; _box.CaretIndex = Text.Length;
                return null;
            });
        }

        void Tidy_Click(object sender, RoutedEventArgs e)
        {
            if (_offer != null) { _offer.Activate(); return; }
            if (string.IsNullOrWhiteSpace(TryBox.Text)) { TryNote.Text = "Type something in the box first, or click Put in an example."; return; }
            if (TryBox.Text.Length > Tidier.MaxLength) { TryNote.Text = $"That's a lot of text. Punctual takes up to {Tidier.MaxLength:N0} characters at a time."; return; }
            TryNote.Text = "";
            ShowOffer(new TryTarget(TryBox), null);
        }

        void Example_Click(object sender, RoutedEventArgs e)
        {
            TryBox.Text = Examples[_example++ % Examples.Length];
            TryNote.Text = "Now click Tidy this.";
        }

        void TryCopy_Click(object sender, RoutedEventArgs e)
        {
            if (App.TestMode || TryBox.Text.Length == 0) return;
            try { Clipboard.SetText(TryBox.Text); TryNote.Text = "Copied."; } catch { TryNote.Text = "Another program is using the clipboard right now. Please try again."; }
        }

        // ---------------- Settings ----------------

        string HotkeyText => KeyNames.Combo(S.HotkeyVk, S.HotkeyMods);

        void MakeSegments(Panel panel, (int Value, string Label)[] choices, string prefix, Func<int, string> tip, Action<int> set)
        {
            foreach (var (value, label) in choices)
            {
                var b = new ToggleButton { Content = label, Tag = value, Style = (Style)FindResource("Segment"), ToolTip = tip(value) };
                AutomationProperties.SetName(b, prefix + label);
                b.Checked += (_, __) => { if (_showing) return; set(value); Store.Save(S); ShowSettings(); };
                b.Unchecked += (_, __) => { if (!_showing) ShowSettings(); };      // like radio buttons: the chosen one can't be switched off directly
                panel.Children.Add(b);
            }
        }

        void ShowSettings()
        {
            _showing = true;
            void Pick(Panel p, int v) { foreach (ToggleButton b in p.Children) b.IsChecked = (int)b.Tag == v; }
            Pick(TakePanel, S.WholeBox ? 1 : 0); Pick(SizePanel, S.TextSize); Pick(UndoPanel, S.UndoSeconds);
            SpellingSwitch.IsChecked = S.Spelling;
            EndStopSwitch.IsChecked = S.EndStop;
            USwitch.IsChecked = S.UMeansI;
            FloatSwitch.IsChecked = S.FloatingButton;
            TraySwitch.IsChecked = S.CloseToTray;
            StartupSwitch.IsChecked = Autostart.IsEnabled;
            HotkeyButton.Content = _capturingHotkey ? "Press the keys…" : HotkeyText;
            SpellingNote.Text = App.Speller is WindowsSpeller w ? $"Uses Windows' own English spell checker ({string.Join(", ", w.Languages)}). British and American spellings are both fine."
                : "Windows has no English spell checker on this PC. You can add English in Settings > Time and language > Language. Names are recognised less well without it, too.";
            SpellingSwitch.IsEnabled = App.Speller.Available;
            string how = _hotkeyOk && S.HotkeyVk != 0 ? $"While typing in another app, press {HotkeyText}" + (S.FloatingButton ? ", or click the floating button." : ".")
                : S.FloatingButton ? "While typing in another app, click the floating button." : "Choose a shortcut or switch on the floating button below.";
            if (HowText.Text != how) HowText.Text = how;
            _showing = false;
        }

        void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            S.Spelling = SpellingSwitch.IsChecked == true;
            S.EndStop = EndStopSwitch.IsChecked == true;
            S.UMeansI = USwitch.IsChecked == true;
            S.FloatingButton = FloatSwitch.IsChecked == true;
            S.CloseToTray = TraySwitch.IsChecked == true;
            Store.Save(S);
            ShowSettings();
            ShowFloat();
        }

        void Words_Changed(object sender, TextChangedEventArgs e)
        {
            var words = WordsBox.Text.Split('\n').Select(w => w.Trim()).Where(w => w.Length > 0).Distinct().ToList();
            if (words.SequenceEqual(S.MyWords)) return;
            S.MyWords = words;
            Store.Save(S);
        }

        void ShowFloat()
        {
            if (S.FloatingButton && _float == null)
            {
                _float = new FloatButton();
                _float.Clicked += OfferFromApp;
                _float.Show();
            }
            else if (!S.FloatingButton && _float != null) { _float.Close(); _float = null; }
        }

        // ---------------- Shortcut ----------------

        void Hotkey_Click(object sender, RoutedEventArgs e)
        {
            _capturingHotkey = true;
            if (_src != null) Native.UnregisterHotKey(_src.Handle, HotkeyId);
            HotkeyNote.Text = "Press the keys you want. Esc cancels.";
            ShowSettings();
        }

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F1 && !_capturingHotkey) { e.Handled = true; OpenHelp(Help.ForFocus(this) ?? "start"); return; }
            if (!_capturingHotkey) return;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            _capturingHotkey = false;
            if (key == Key.Escape) { RegisterHotkey(); return; }
            int vk = KeyInterop.VirtualKeyFromKey(key), mods = 0;
            var m = Keyboard.Modifiers;
            if (m.HasFlag(ModifierKeys.Control)) mods |= (int)Native.MOD_CONTROL;
            if (m.HasFlag(ModifierKeys.Alt)) mods |= (int)Native.MOD_ALT;
            if (m.HasFlag(ModifierKeys.Shift)) mods |= (int)Native.MOD_SHIFT;
            if (m.HasFlag(ModifierKeys.Windows)) mods |= (int)Native.MOD_WIN;
            if ((mods == 0 || mods == (int)Native.MOD_SHIFT) && !KeyNames.SafeAlone(vk))
            {
                RegisterHotkey();
                HotkeyNote.Text = $"{KeyNames.Combo(vk, mods)} would be taken away from your typing. Add Ctrl or Alt, or use an F key, Pause, Insert or Scroll Lock.";
                return;
            }
            S.HotkeyVk = vk; S.HotkeyMods = mods;
            Store.Save(S);
            RegisterHotkey();
        }

        void RegisterHotkey()
        {
            if (App.TestMode) HotkeyNote.Text = App.ScreenshotPath != null ? "Works in any app." : "(Test mode: shortcut not registered.)";
            else if (_src != null)
            {
                Native.UnregisterHotKey(_src.Handle, HotkeyId);
                _hotkeyOk = S.HotkeyVk != 0 && Native.RegisterHotKey(_src.Handle, HotkeyId, (uint)S.HotkeyMods | Native.MOD_NOREPEAT, (uint)S.HotkeyVk);
                HotkeyNote.Text = _hotkeyOk ? "Works in any app." : "Another program already uses this shortcut. Please pick another.";
            }
            ShowSettings();
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && w.ToInt32() == HotkeyId) { handled = true; OfferFromApp(); }
            return IntPtr.Zero;
        }

        // ---------------- Help, start-up and closing ----------------

        void OpenHelp(string topic) => HelpWindow.Open(this, HelpContent.App, HelpContent.Topics, topic, HelpContent.GuideUrl);
        void Help_Click(object sender, RoutedEventArgs e) => OpenHelp("start");

        void Startup_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            try { Autostart.Set(StartupSwitch.IsChecked == true); }
            catch (Exception ex) { MessageBox.Show(this, "Sorry, Punctual couldn't change this: " + ex.Message, "Punctual"); }
            ShowSettings();
        }

        void MakeTray()
        {
            // No tray icon in test or screenshot mode: a test run must never leave an icon behind.
            if (App.TestMode) return;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Open Punctual", null, (_, __) => ShowFromTray()));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Quit Punctual", null, (_, __) => App.Quit()));
            _tray = new System.Windows.Forms.NotifyIcon { Icon = IconHelper.MakeIcon(32), Text = "Punctual", ContextMenuStrip = menu, Visible = true };
            _tray.MouseClick += (_, ev) => { if (ev.Button == System.Windows.Forms.MouseButtons.Left) ShowFromTray(); };
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_shuttingDown && S.CloseToTray && _tray != null)
            {
                e.Cancel = true;
                Hide();
                if (!S.SeenTrayTip)
                {
                    S.SeenTrayTip = true;
                    Store.Save(S);
                    _tray.ShowBalloonTip(6000, "Punctual is still running", $"{(_hotkeyOk ? HotkeyText + " still works. " : "")}Click the Punctual icon by the clock to open it, or right-click it to quit.", System.Windows.Forms.ToolTipIcon.Info);
                }
                return;
            }
            base.OnClosing(e);
            if (!_shuttingDown)
            {
                Cleanup();
                Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
            }
        }

        public void Shutdown()
        {
            if (_shuttingDown) return;
            Cleanup();
            Close();
        }

        void Cleanup()
        {
            _shuttingDown = true;
            if (_src != null) Native.UnregisterHotKey(_src.Handle, HotkeyId);
            RemoveTray();
            if (!App.TestMode) Store.Save(S);
        }

        /// <summary>Takes the icon out of the tray, so none is left behind.</summary>
        public void RemoveTray()
        {
            var t = _tray;
            _tray = null;
            if (t == null) return;
            try { t.Visible = false; t.Dispose(); } catch { }
        }

        void Quit_Click(object sender, RoutedEventArgs e) => App.Quit();

        // ---------------- Screenshot for the README ----------------

        /// <summary>Renders one of Punctual's own windows (never the screen) to a PNG.</summary>
        async Task TakeScreenshot()
        {
            Height = Math.Min(1700, SystemParameters.VirtualScreenHeight * 2);
            await Task.Delay(800);
            var root = (FrameworkElement)Content;
            if (App.HelpShotTopic is "offer-window" or "offer-window-ask")
            {
                TryBox.Text = "hi sam thanks for the lift yesterday it realy helped are you free on friday i dont have to be home til six";
                if (App.HelpShotTopic == "offer-window-ask") TryBox.Text = "is rge kettle on, my tea wasn't dine";
                S.Spelling = true;
                Tidy_Click(null, null);
                await Task.Delay(800);
                root = (FrameworkElement)_offer.Content;
            }
            else if (App.HelpShotTopic != null)
            {
                OpenHelp(App.HelpShotTopic);
                await Task.Delay(800);
                root = (FrameworkElement)HelpWindow.Current.Content;
            }
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, pad = root.Margin.Left;
            double w = root.ActualWidth + pad * 2, h = root.ActualHeight + root.Margin.Top + root.Margin.Bottom;
            var bmp = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle((Brush)FindResource("Bg"), null, new Rect(0, 0, w, h));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(pad, root.Margin.Top, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(App.ScreenshotPath)) enc.Save(f);
            App.Quit();
        }

        // ---------------- Footer ----------------

        void Website_Click(object sender, RoutedEventArgs e) => Links.Open(Links.Website);
        void Donate_Click(object sender, RoutedEventArgs e) => Links.Open(Links.Donate);

        static string Embedded(string name)
        {
            using var r = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream(name));
            return r.ReadToEnd();
        }

        void Licence_Click(object sender, RoutedEventArgs e)
        {
            var box = new TextBox
            {
                Text = "Punctual © 2026 Sara Drew (jadekitten). Free software under the GNU GPL, version 3 or later.\n" +
                       "It comes with ABSOLUTELY NO WARRANTY.\n\n" + Embedded("Punctual.THIRDPARTY") + "\n\n# Punctual's own licence\n\n" + Embedded("Punctual.LICENSE") + "\n\n# ONNX Runtime: Microsoft's list of other people's work inside it\n\n" + Embedded("Punctual.ORTNOTICES"),
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Style = (Style)FindResource("MonoBox"), Margin = new Thickness(12)
            };
            AutomationProperties.SetName(box, "Licence");
            new Window
            {
                Title = "Punctual licence", Owner = this, Width = 720, Height = 640, Content = box,
                Background = (Brush)FindResource("Bg"), WindowStartupLocation = WindowStartupLocation.CenterOwner
            }.ShowDialog();
        }
    }
}
