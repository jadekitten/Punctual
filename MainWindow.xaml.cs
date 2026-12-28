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
        const int HotkeyId = 0x5001, OnOffId = 0x5002;
        static AppSettings S => App.Settings;

        readonly TextGrabber _grabber;
        readonly AutoRunner _auto;
        System.Windows.Forms.ToolStripMenuItem _trayAuto, _trayOn;
        System.Drawing.Icon _iconOn, _iconOff;
        HwndSource _src;
        System.Windows.Forms.NotifyIcon _tray;
        OfferWindow _offer;
        UndoBar _undoBar;
        FloatButton _float;
        LastChange _last;
        DateTime _finished;
        bool _capturingHotkey, _capturingOnOff, _onOffOk = true, _showing, _shuttingDown, _busy, _hotkeyOk = true;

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
            var desk = new WindowsDesk(Dispatcher);
            _grabber = new TextGrabber(desk);
            _auto = new AutoRunner(desk, () => S, () => App.Tidier);
            _auto.Changed += (win, typed, now) => Dispatcher.BeginInvoke(new Action(() => _last = new LastChange { Target = _grabber.Followed(win, typed, now), Original = typed, Used = now }));
            ShowDay(true);
            _day = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(App.TestMode ? 1 : 60) };
            _day.Tick += (_, __) => ShowDay();
            _day.Start();
            AbleWareLogo.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{(Theme.IsDark ? "able-ware-logo-dark-128.png" : "able-ware-logo-128.png")}"));

            MakeSegments(TakePanel, new (int, string)[] { (0, "The paragraph I'm in"), (1, "Everything in the box") }, "With nothing selected, take: ",
                v => v == 0 ? "Just the paragraph or message line the cursor is in" : "All the text in the box. Handy for short messages; Punctual takes up to 10,000 characters", v => S.WholeBox = v == 1);
            MakeSegments(HowPanel, new (int, string)[] { (0, "Change it straight away"), (1, "Show me first") }, "When I press it: ",
                v => v == 0 ? "The tidied text goes in at once, in the app you're typing in. Press the shortcut again, or click Undo, to get your own words back" : "A window shows the tidied text. Nothing changes until you press Enter or click Use this", v => S.ShowFirst = v == 1);
            MakeSegments(SizePanel, new (int, string)[] { (15, "Small"), (18, "Medium"), (24, "Large"), (32, "Very large") }, "Text size in the offer: ", v => "Text size in the offer window", v => S.TextSize = v);
            MakeSegments(UndoPanel, new (int, string)[] { (5, "5 s"), (10, "10 s"), (30, "30 s"), (120, "2 min") }, "Undo stays for: ", v => $"The Undo message stays for {(v == 120 ? "2 minutes" : v + " seconds")} after you use a suggestion", v => S.UndoSeconds = v);
            Help.AddCardButtons(this, HelpContent.Topics, OpenHelp);
            MakeSegments(PausePanel, new (int, string)[] { (1000, "1 s"), (2000, "2 s"), (4000, "4 s"), (8000, "8 s") }, "Finish the sentence after a pause of: ", v => $"Once you've stopped typing for {v / 1000} second{(v == 1000 ? "" : "s")}, Punctual takes the sentence as finished and adds its full stop or question mark", v => S.AutoPauseMs = v);
            ShowWords();
            IsVisibleChanged += (_, __) => { if (!IsVisible && _wordsOpen) { _wordsOpen = false; ShowWords(); } };      // hidden again once the window is closed
            _practice = new Random().Next(Learning.Practice.Length);
            PracticeText.Text = Learning.Practice[_practice];
            SlipsBox.Text = string.Join("\r\n", S.Slips);
            ShowHabits();
            SkipBox.Text = string.Join("\r\n", S.AutoSkip);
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
            if (!App.TestMode) _auto.Start(() => _shuttingDown, () => _busy || _offer != null);      // does nothing until Tidy as I type is on
            if (App.ScreenshotPath != null) Loaded += async (_, __) => await TakeScreenshot();
        }

        // ---------------- The offer ----------------

        /// <summary>Looks at the text in the app in front, and offers a tidier version. Started by the shortcut or the floating button.</summary>
        async void OfferFromApp()
        {
            if (_busy || !S.On) return;
            if (_offer != null) { _offer.Activate(); return; }
            // A shaky double press shouldn't undo what the first press just did.
            if (!S.ShowFirst && (DateTime.UtcNow - _finished).TotalMilliseconds < 700) return;
            // In Punctual's own box, no need to go round by Windows.
            if (IsActive) { if (TryBox.IsKeyboardFocused) Tidy_Click(null, null); return; }
            _busy = true;
            GrabResult g;
            try { g = await Task.Run(() => { lock (_auto.Gate) return _grabber.Grab(S.WholeBox); }); }
            catch (Exception ex) { g = new GrabResult { Problem = "Sorry, Punctual couldn't read the text here: " + ex.Message }; }
            finally { _busy = false; }
            if (S.ShowFirst) ShowOffer(g.Target, g.Problem);
            else if (g.Target == null) ShowBar(new StraightResult { Problem = true, Message = g.Problem });
            else ChangeNow(g.Target);
        }

        /// <summary>Puts the tidied text in without asking first. A small bar says what happened, and never takes the keyboard.</summary>
        async void ChangeNow(IOfferTarget target)
        {
            if (_busy) return;
            _busy = true;
            CloseUndoBar();
            var last = _last;
            var options = S.Options();
            StraightResult r;
            try
            {
                r = await Task.Run(() =>
                {
                    lock (_auto.Gate)
                    {
                        if (_auto.WhatWasTyped(target.Text) is string own) last = new LastChange { Original = own, Used = target.Text };
                        var x = Straight.Run(target, App.Tidier, options, last);
                        if (x.PutBack) _auto.PutBack(last.Original); else if (x.Tidied != null) _auto.Tidied(x.Tidied);
                        return x;
                    }
                });
            }
            catch (Exception ex) { r = new StraightResult { Problem = true, Message = "Sorry, that didn't work: " + ex.Message }; }
            finally { _busy = false; _finished = DateTime.UtcNow; }
            if (_shuttingDown) return;
            if (r.ShowOffer) { ShowOffer(target, null); return; }
            if (r.PutBack) _last = null;
            else if (r.Change != null) _last = r.Change;
            ShowBar(r);
        }

        void ShowBar(StraightResult r)
        {
            CloseUndoBar();
            var bar = _undoBar = new UndoBar(r);
            bar.Undone += () => { WordsBack(); TryNote.Text = "Your own words are back."; };
            bar.Closed += (_, __) => { if (_undoBar == bar) _undoBar = null; };
            bar.Show();
        }

        void ShowOffer(IOfferTarget target, string problem)
        {
            CloseUndoBar();
            var back = Native.GetForegroundWindow();
            _offer = new OfferWindow(target, problem, _last);
            _offer.HelpWanted += OpenHelp;
            _offer.SettingsChanged += ShowSettings;
            _offer.Undone += () => { WordsBack(); TryNote.Text = "Your own words are back."; };
            _offer.Used += c =>
            {
                _last = c;
                ShowBar(new StraightResult { Message = "Done.", Change = c });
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

        /// <summary>After an undo: forget the change, and don't tidy that paragraph again as you type.</summary>
        void WordsBack()
        {
            var c = _last; _last = null;
            if (c != null) Task.Run(() => { lock (_auto.Gate) _auto.PutBack(c.Original); });
        }

        void CloseUndoBar() { var b = _undoBar; _undoBar = null; b?.Close(); }

        /// <summary>The practice box in this window.</summary>
        sealed class TryTarget : IOfferTarget
        {
            readonly TextBox _box; string _now;
            public bool CanSwap => true;
            public string Swap(string now, string with) => _box.Dispatcher.Invoke(() =>
            {
                if (_box.Text != now) return "The text in the box has changed since, so it was left alone.";
                _now = with; _box.Text = with; _box.CaretIndex = with.Length;
                return null;
            });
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
            if (S.ShowFirst) ShowOffer(new TryTarget(TryBox), null); else ChangeNow(new TryTarget(TryBox));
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

        string OnOffText => S.OnOffVk == 0 ? "None" : KeyNames.Combo(S.OnOffVk, S.OnOffMods);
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
            Pick(TakePanel, S.WholeBox ? 1 : 0); Pick(HowPanel, S.ShowFirst ? 1 : 0); Pick(SizePanel, S.TextSize); Pick(UndoPanel, S.UndoSeconds);
            SpellingSwitch.IsChecked = S.Spelling;
            EndStopSwitch.IsChecked = S.EndStop;
            USwitch.IsChecked = S.UMeansI;
            StuckSwitch.IsChecked = S.StuckKeys;
            FloatSwitch.IsChecked = S.FloatingButton;
            LearnSwitch.IsChecked = S.Learn;
            LearnPanel.Visibility = S.Learn ? Visibility.Visible : Visibility.Collapsed;
            LearnSpellingNote.Visibility = S.Spelling ? Visibility.Collapsed : Visibility.Visible;
            AutoSwitch.IsChecked = S.Auto;
            SpaceSwitch.IsChecked = S.AutoSpace;
            EarlierSwitch.IsChecked = S.AutoEarlier;
            if (_trayAuto != null) { _trayAuto.Checked = S.Auto; _trayAuto.Enabled = S.On; }
            OnSwitch.IsChecked = S.On;
            string state = S.On ? "Punctual is on" : "Punctual is off";
            if (OnText.Text != state) OnText.Text = state;
            if (_tray != null)
            {
                _tray.Icon = S.On ? _iconOn ??= IconHelper.MakeIcon(32) : _iconOff ??= IconHelper.MakeIcon(32, false);
                _tray.Text = S.On ? "Punctual" : "Punctual (off)";
                _trayOn.Checked = S.On;
            }
            OnOffButton.Content = _capturingOnOff ? "Press the keys…" : OnOffText;
            Pick(PausePanel, S.AutoPauseMs);
            TraySwitch.IsChecked = S.CloseToTray;
            StartupSwitch.IsChecked = Autostart.IsEnabled;
            HotkeyButton.Content = _capturingHotkey ? "Press the keys…" : HotkeyText;
            SpellingNote.Text = App.Speller is WindowsSpeller w ? $"Uses Windows' own English spell checker ({string.Join(", ", w.Languages)}). British and American spellings are both fine."
                : "Windows has no English spell checker on this PC. You can add English in Settings > Time and language > Language. Names are recognised less well without it, too.";
            SpellingSwitch.IsEnabled = App.Speller.Available;
            string how = _hotkeyOk && S.HotkeyVk != 0 ? $"While typing in another app, press {HotkeyText}" + (S.FloatingButton ? ", or click the floating button." : ".")
                : S.FloatingButton ? "While typing in another app, click the floating button." : "Choose a shortcut or switch on the floating button below.";
            if (!S.On) how = "It won't look at or change anything in your other apps.";
            if (HowText.Text != how) HowText.Text = how;
            string more = "To switch it back on, click the switch above" + (_onOffOk && S.OnOffVk != 0 ? $" or press {OnOffText} in any app" : "") + ". Your settings are just as you left them. Tidy this still works in the box below.";
            HowMore.Text = !S.On ? more : (S.Auto ? "Tidy as I type is on, so your text is also tidied as you go. " : "") + (S.ShowFirst
                ? "A small window shows a tidier version. Press Enter to use it, or Esc to keep yours. Nothing changes unless you say so, and Undo brings your own words back."
                : "Your text is tidied right where it is. To get your own words back, press it again or click Undo. If you'd rather look before anything changes, choose Show me first below.");
            _showing = false;
        }

        void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            S.Spelling = SpellingSwitch.IsChecked == true;
            S.EndStop = EndStopSwitch.IsChecked == true;
            S.UMeansI = USwitch.IsChecked == true;
            S.StuckKeys = StuckSwitch.IsChecked == true;
            S.Learn = LearnSwitch.IsChecked == true;
            S.FloatingButton = FloatSwitch.IsChecked == true;
            S.CloseToTray = TraySwitch.IsChecked == true;
            if (AutoSwitch.IsChecked == true && !S.Auto) _auto.SwitchedOn(false);
            S.Auto = AutoSwitch.IsChecked == true;
            S.AutoSpace = SpaceSwitch.IsChecked == true;
            S.AutoEarlier = EarlierSwitch.IsChecked == true;
            Store.Save(S);
            ShowSettings();
            ShowFloat();
        }

        void On_Changed(object sender, RoutedEventArgs e) { if (!_showing) SetOn(OnSwitch.IsChecked == true, false); }

        /// <summary>Switches all of Punctual on or off. Off, it lets go of its shortcut, so other apps can use those keys.</summary>
        void SetOn(bool on, bool say)
        {
            if (S.On == on) return;
            if (on) _auto.SwitchedOn(say);          // before it starts looking
            S.On = on;
            Store.Save(S);
            if (!on) { _offer?.Close(); CloseUndoBar(); }
            RegisterHotkey();          // shows the settings too
            ShowFloat();
            if (say) ShowBar(new StraightResult { Message = on ? "Punctual is on." : "Punctual is off." + (_onOffOk && S.OnOffVk != 0 ? $" Press {OnOffText} to switch it back on." : "") });
        }

        void Words_Changed(object sender, TextChangedEventArgs e)
        {
            if (!WordsInView || _fillingWords) return;
            var words = WordsBox.Text.Split('\n').Select(w => w.Trim()).Where(w => w.Length > 0).Distinct().ToList();
            if (words.SequenceEqual(S.MyWords)) return;
            S.MyWords = words;
            Store.Save(S);
        }

        // ---------------- My words, behind a password ----------------

        enum Asking { Nothing, New, Unlock, Forgot }
        bool _wordsOpen, _fillingWords;
        Asking _asking;
        bool WordsInView => !S.WordsLocked || _wordsOpen;

        /// <summary>Shows the list, or only that there is one. While it's hidden, the words aren't in the window at all.</summary>
        void ShowWords(Asking asking = Asking.Nothing, string note = null)
        {
            bool seen = WordsInView;
            if (!seen && asking == Asking.Nothing) asking = Asking.Unlock;
            _asking = asking;
            _fillingWords = true;
            string text = seen ? string.Join("\r\n", S.MyWords) : "";
            if (!seen || WordsBox.Text.Length == 0) { WordsBox.IsUndoEnabled = false; WordsBox.Text = text; WordsBox.IsUndoEnabled = true; }      // Ctrl+Z mustn't bring them back
            _fillingWords = false;
            Visibility V(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
            WordsBox.Visibility = V(seen);
            WordsHidden.Visibility = V(!seen);
            WordsButtons.Visibility = V(seen && asking == Asking.Nothing);
            HideWordsButton.Content = S.WordsLocked ? "Hide them now" : "Hide behind a password";
            ChangePasswordButton.Visibility = NoPasswordButton.Visibility = V(S.WordsLocked);
            PasswordPanel.Visibility = V(asking is Asking.New or Asking.Unlock);
            ForgotPanel.Visibility = V(asking == Asking.Forgot);
            PasswordLabel.Text = asking == Asking.New ? "Choose a password. Any length will do. Punctual can't remind you of it, so keep a note of it somewhere safe if you might forget." : "Password";
            PasswordOkButton.Content = asking == Asking.New ? "Hide my words" : "Show my words";
            PasswordCancelButton.Visibility = V(asking == Asking.New);
            ForgotButton.Visibility = V(asking == Asking.Unlock);
            PasswordHidden.Password = ""; ClearShown();
            ShowPasswordSwitch.IsChecked = asking == Asking.New;          // so a slip shows before it matters
            ShowPassword_Changed(null, null);
            WordsNote.Text = note ?? ""; WordsNote.Visibility = V(note != null);
        }

        void ClearShown() { PasswordShown.IsUndoEnabled = false; PasswordShown.Text = ""; PasswordShown.IsUndoEnabled = true; }
        FrameworkElement PasswordField => ShowPasswordSwitch.IsChecked == true ? PasswordShown : PasswordHidden;

        void ShowPassword_Changed(object sender, RoutedEventArgs e)
        {
            if (PasswordShown == null || PasswordHidden == null) return;
            bool show = ShowPasswordSwitch.IsChecked == true;
            if (sender != null) { if (show) PasswordShown.Text = PasswordHidden.Password; else { PasswordHidden.Password = PasswordShown.Text; ClearShown(); } }
            PasswordShown.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            PasswordHidden.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        }

        void HideWords_Click(object sender, RoutedEventArgs e)
        {
            if (S.WordsLocked) { _wordsOpen = false; ShowWords(); return; }
            ShowWords(Asking.New); PasswordField.Focus();
        }
        void ChangePassword_Click(object sender, RoutedEventArgs e) { ShowWords(Asking.New); PasswordField.Focus(); }
        void NoPassword_Click(object sender, RoutedEventArgs e) { if (!WordsInView) return; S.WordsLock = null; _wordsOpen = false; Store.Save(S); ShowWords(note: "The password is off."); }
        void PasswordCancel_Click(object sender, RoutedEventArgs e) => ShowWords();
        void Forgot_Click(object sender, RoutedEventArgs e) => ShowWords(Asking.Forgot);
        void KeepWords_Click(object sender, RoutedEventArgs e) => ShowWords();
        void DeleteWords_Click(object sender, RoutedEventArgs e)
        {
            S.MyWords = new List<string>(); S.SealedWords = null; S.WordsLock = null; _wordsOpen = false;
            Store.Save(S);
            ShowWords(note: "The list is empty, and there's no password.");
        }
        void Password_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; PasswordOk_Click(null, null); }
            else if (e.Key == Key.Escape && _asking == Asking.New) { e.Handled = true; ShowWords(); }
        }

        void PasswordOk_Click(object sender, RoutedEventArgs e)
        {
            string typed = ShowPasswordSwitch.IsChecked == true ? PasswordShown.Text : PasswordHidden.Password;
            void Say(string s) { WordsNote.Text = s; WordsNote.Visibility = Visibility.Visible; PasswordField.Focus(); }
            if (typed.Length == 0) { Say("Type a password first."); return; }
            if (_asking == Asking.New)
            {
                S.WordsLock = WordLock.Make(typed); _wordsOpen = false;
                Store.Save(S);
                ShowWords(note: "Done. Your words are hidden.");
            }
            else if (WordLock.Fits(typed, S.WordsLock))
            {
                _wordsOpen = true;
                ShowWords(note: S.WordsUnreadable ? "These words were stored on another PC or Windows account, so Punctual can't read them here." : "They'll be hidden again when you close this window.");
                WordsBox.Focus();
            }
            else Say("That isn't the password." + (Keyboard.IsKeyToggled(Key.CapsLock) ? " Caps Lock is on." : " Capitals count. Switch on Show the password to check it."));
        }

        // ---------------- Learn my typing ----------------

        int _practice;

        void Teach_Click(object sender, RoutedEventArgs e) => Teach();
        void Meant_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { Teach(); e.Handled = true; } }
        void Practice_Click(object sender, RoutedEventArgs e) => LearnPractice();
        void Practice_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { LearnPractice(); e.Handled = true; } }
        void SkipSentence_Click(object sender, RoutedEventArgs e) { NextSentence(); LearnNote.Text = ""; }

        void Teach()
        {
            if (string.IsNullOrWhiteSpace(CameOutBox.Text) || string.IsNullOrWhiteSpace(MeantBox.Text)) { LearnNote.Text = "Fill in both boxes first: how it came out, and what you meant."; return; }
            if (!Learn(CameOutBox.Text, MeantBox.Text)) return;
            CameOutBox.Text = ""; MeantBox.Text = "";
            CameOutBox.Focus();
        }

        void LearnPractice()
        {
            if (string.IsNullOrWhiteSpace(PracticeBox.Text)) { LearnNote.Text = "Type the sentence in the box first."; return; }
            Learn(PracticeBox.Text, PracticeText.Text);
            NextSentence();
            PracticeBox.Focus();
        }

        void NextSentence()
        {
            _practice = (_practice + 1) % Learning.Practice.Length;
            PracticeText.Text = Learning.Practice[_practice];
            PracticeBox.Text = "";
        }

        /// <summary>Adds the slips between the two, says what was learned, and returns false if there was nothing in it.</summary>
        bool Learn(string typed, string meant)
        {
            // "The" typed with a capital in the box still means "the". "Tuesday" and "Ruby" keep theirs.
            var found = Learning.Compare(typed, meant).Select(p => p.Meant.Skip(1).All(c => !char.IsUpper(c)) && App.Speller.Knows(p.Meant.ToLowerInvariant()) ? p with { Meant = p.Meant.ToLowerInvariant() } : p).ToList();
            // In a sentence, "car" for "cat" may be a slip once, but "car" is mostly just "car". On its own, the person means it.
            bool one = typed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length == 1;
            var real = one ? new List<Slipped>() : found.Where(p => App.Speller.Knows(p.Typed)).ToList();
            var take = found.Except(real).ToList();
            string left = real.Count == 0 ? "" : $" Not learned, because it's a real word you may also mean: {string.Join(", ", real.Select(p => p.Typed))}. To be asked about one each time, teach it by itself.";
            if (take.Count == 0)
            {
                LearnNote.Text = real.Count > 0 ? left.Trim() : "No slips in that one, so there was nothing to learn.";
                return real.Count > 0;
            }
            var all = Learning.Read(S.Slips.Concat(take.Select(p => p.ToString()))).Select(p => p.ToString()).ToList();
            if (all.Count > Learning.MaxPairs) { LearnNote.Text = $"The list is full, at {Learning.MaxPairs:N0} lines. Delete some you don't need first."; return false; }
            SlipsBox.Text = string.Join("\r\n", all);      // saves it too
            SlipsBox.ScrollToEnd();
            LearnNote.Text = "Learned: " + string.Join(", ", take.Select(p => $"{p.Typed} means {p.Meant}")) + "." + left;
            return true;
        }

        void Slips_Changed(object sender, TextChangedEventArgs e)
        {
            var slips = Learning.Read(SlipsBox.Text.Split('\n')).Take(Learning.MaxPairs).Select(p => p.ToString()).ToList();
            if (slips.SequenceEqual(S.Slips)) return;
            S.Slips = slips;
            Store.Save(S);
            ShowHabits();
        }

        void ShowHabits()
        {
            string habits = new Habits(Learning.Read(S.Slips)).Describe();
            HabitsText.Text = S.Slips.Count == 0 ? "Nothing yet. Each line will show how a word came out, then what you meant: rge = the."
                : (S.Slips.Count == 1 ? "1 word." : $"{S.Slips.Count:N0} words.") + (habits.Length > 0 ? $" Habits it has noticed: {habits}." : " When the same slip turns up in a few of them, it learns the habit too.");
            ForgetButton.IsEnabled = S.Slips.Count > 0;
        }

        void Forget_Click(object sender, RoutedEventArgs e)
        {
            if (!App.TestMode && MessageBox.Show(this, "Forget everything Punctual has learned about your typing? This can't be undone.", "Punctual", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            SlipsBox.Text = "";
            LearnNote.Text = "Forgotten.";
        }

        void Skip_Changed(object sender, TextChangedEventArgs e)
        {
            var apps = SkipBox.Text.Split('\n').Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (apps.SequenceEqual(S.AutoSkip)) return;
            S.AutoSkip = apps;
            Store.Save(S);
        }

        /// <summary>A menu of the programs that have a window open, to add one to the list.</summary>
        void AddSkip_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = AddSkipButton, Placement = PlacementMode.Bottom };
            var names = System.Diagnostics.Process.GetProcesses().Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId; } catch { return false; } })
                .Select(p => p.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !AutoRunner.Skipped(n, S.AutoSkip)).OrderBy(n => n).ToList();
            foreach (var n in names)
            {
                var item = new MenuItem { Header = n.Replace("_", "__"), MinHeight = 36, ToolTip = $"Don't tidy as I type in {n}" };
                AutomationProperties.SetName(item, n);
                item.Click += (_, __) => SkipBox.Text = (SkipBox.Text.TrimEnd() + "\r\n" + n).Trim();
                menu.Items.Add(item);
            }
            if (names.Count == 0) menu.Items.Add(new MenuItem { Header = "No other apps are open", IsEnabled = false });
            menu.IsOpen = true;
        }

        void ShowFloat()
        {
            if (S.FloatingButton && S.On && _float == null)
            {
                _float = new FloatButton();
                _float.Clicked += OfferFromApp;
                _float.Show();
            }
            else if (!(S.FloatingButton && S.On) && _float != null) { _float.Close(); _float = null; }
        }

        // ---------------- Shortcut ----------------

        void Capture(bool onOff)
        {
            if (_capturingHotkey || _capturingOnOff) RegisterHotkey();
            _capturingHotkey = !onOff; _capturingOnOff = onOff;
            if (_src != null) { Native.UnregisterHotKey(_src.Handle, HotkeyId); Native.UnregisterHotKey(_src.Handle, OnOffId); }
        }

        void OnOff_Click(object sender, RoutedEventArgs e)
        {
            Capture(true);
            OnOffNote.Text = "Press the keys you want. Backspace removes it, Esc cancels.";
            ShowSettings();
        }

        void Hotkey_Click(object sender, RoutedEventArgs e)
        {
            Capture(false);
            HotkeyNote.Text = "Press the keys you want. Esc cancels.";
            ShowSettings();
        }

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool onOff = _capturingOnOff, capturing = _capturingHotkey || onOff;
            if (key == Key.F1 && !capturing) { e.Handled = true; OpenHelp(Help.ForFocus(this) ?? "start"); return; }
            if (!capturing) return;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            _capturingHotkey = _capturingOnOff = false;
            if (onOff && (key is Key.Back or Key.Delete) && Keyboard.Modifiers == ModifierKeys.None) { S.OnOffVk = 0; Store.Save(S); RegisterHotkey(); return; }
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
                (onOff ? OnOffNote : HotkeyNote).Text = $"{KeyNames.Combo(vk, mods)} would be taken away from your typing. Add Ctrl or Alt, or use an F key, Pause, Insert or Scroll Lock.";
                return;
            }
            if (onOff ? vk == S.HotkeyVk && mods == S.HotkeyMods : vk == S.OnOffVk && mods == S.OnOffMods)
            {
                RegisterHotkey();
                (onOff ? OnOffNote : HotkeyNote).Text = $"{KeyNames.Combo(vk, mods)} is Punctual's other shortcut. Please pick another.";
                return;
            }
            if (onOff) { S.OnOffVk = vk; S.OnOffMods = mods; } else { S.HotkeyVk = vk; S.HotkeyMods = mods; }
            Store.Save(S);
            RegisterHotkey();
        }

        void RegisterHotkey()
        {
            if (App.TestMode) OnOffNote.Text = HotkeyNote.Text = App.ScreenshotPath != null ? "Works in any app." : "(Test mode: shortcut not registered.)";
            else if (_src != null)
            {
                Native.UnregisterHotKey(_src.Handle, HotkeyId);
                Native.UnregisterHotKey(_src.Handle, OnOffId);
                _hotkeyOk = !S.On || S.HotkeyVk != 0 && Native.RegisterHotKey(_src.Handle, HotkeyId, (uint)S.HotkeyMods | Native.MOD_NOREPEAT, (uint)S.HotkeyVk);
                _onOffOk = S.OnOffVk == 0 || Native.RegisterHotKey(_src.Handle, OnOffId, (uint)S.OnOffMods | Native.MOD_NOREPEAT, (uint)S.OnOffVk);
                OnOffNote.Text = S.OnOffVk == 0 ? "Click to choose one." : _onOffOk ? "Works in any app." : "Another program already uses this shortcut. Please pick another.";
                HotkeyNote.Text = !S.On ? "Punctual is off, so this does nothing for now." : _hotkeyOk ? "Works in any app." : "Another program already uses this shortcut. Please pick another.";
            }
            ShowSettings();
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && w.ToInt32() == HotkeyId) { handled = true; OfferFromApp(); }
            if (msg == Native.WM_HOTKEY && w.ToInt32() == OnOffId) { handled = true; SetOn(!S.On, true); }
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
            _trayOn = new System.Windows.Forms.ToolStripMenuItem("Punctual is on", null, (_, __) => SetOn(!S.On, false)) { Checked = S.On };
            menu.Items.Add(_trayOn);
            _trayAuto = new System.Windows.Forms.ToolStripMenuItem("Tidy as I type", null, (_, __) => { S.Auto = !S.Auto; if (S.Auto) _auto.SwitchedOn(false); Store.Save(S); ShowSettings(); }) { Checked = S.Auto };
            menu.Items.Add(_trayAuto);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Quit Punctual", null, (_, __) => App.Quit()));
            _tray = new System.Windows.Forms.NotifyIcon { Icon = IconHelper.MakeIcon(32, S.On), Text = S.On ? "Punctual" : "Punctual (off)", ContextMenuStrip = menu, Visible = true };
            _tray.MouseClick += (_, ev) => { if (ev.Button == System.Windows.Forms.MouseButtons.Left) ShowFromTray(); };
        }

        System.Windows.Threading.DispatcherTimer _day;      // looks at the date once a minute

        /// <summary>Puts on the Christmas hat and snow, or takes them off again.</summary>
        void ShowDay(bool first = false)
        {
            bool was = Festive.Day, now = Festive.Look();
            if (first || was != now)
            {
                Icon = IconHelper.ToImageSource(IconHelper.MakeIcon(64));
                HeaderIcon.Source = IconHelper.ToImageSource(IconHelper.MakeIcon(128));
                HeaderIcon.Width = HeaderIcon.Height = now ? 44 : 34;
                _iconOn = _iconOff = null;
                if (!first) ShowSettings();      // the tray icon too
                if (now) Strapline.Text = "Merry Christmas! Type however is easiest, and Punctual puts in the punctuation and capitals.";
                else if (!first) Strapline.Text = "Type however is easiest. Punctual puts in the punctuation and capitals.";
            }
            bool moving = SystemParameters.ClientAreaAnimation;      // Windows' own setting for people who'd rather things kept still
            SnowButton.Visibility = now && moving ? Visibility.Visible : Visibility.Collapsed;
            SnowButton.Content = S.Snow ? "Stop the snow" : "Let it snow";
            SnowLayer.On = now && moving && S.Snow;
        }

        void Snow_Click(object sender, RoutedEventArgs e) { S.Snow = !S.Snow; Store.Save(S); ShowDay(); }

        public void ShowFromTray()
        {
            ShowDay();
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
                    _tray.ShowBalloonTip(6000, "Punctual is still running", $"{(_hotkeyOk && S.On ? HotkeyText + " still works. " : "")}Click the Punctual icon by the clock to open it, or right-click it to quit.", System.Windows.Forms.ToolTipIcon.Info);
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
            if (_src != null) { Native.UnregisterHotKey(_src.Handle, HotkeyId); Native.UnregisterHotKey(_src.Handle, OnOffId); }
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
                S.Spelling = S.ShowFirst = true;
                Tidy_Click(null, null);
                await Task.Delay(800);
                root = (FrameworkElement)_offer.Content;
            }
            else if (App.HelpShotTopic == "learn-card")
            {
                S.Learn = S.Spelling = true;
                S.Slips = new System.Collections.Generic.List<string> { "rge = the", "kittle = little", "peopke = people" };
                SlipsBox.Text = string.Join("\r\n", S.Slips);
                ShowSettings(); ShowHabits();
                await Task.Delay(500);
                root = (FrameworkElement)LearnPanel.Parent;
            }
            else if (App.HelpShotTopic == "undo-bar")
            {
                TryBox.Text = "she pwws at the door evry morning";
                S.Spelling = true;
                Tidy_Click(null, null);
                await Task.Delay(1500);
                root = (FrameworkElement)_undoBar.Content;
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
