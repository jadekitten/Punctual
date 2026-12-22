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
using System.Threading;
using System.Windows;

namespace Punctual
{
    public partial class App : Application
    {
        const string MutexName = "AbleWare.Punctual.SingleInstance.v1";
        const string ShowEventName = "AbleWare.Punctual.Show.v1";

        Mutex _mutex;
        EventWaitHandle _showEvent;
        RegisteredWaitHandle _showWait;

        public static AppSettings Settings { get; private set; }
        /// <summary>The engine and the spell checker, made on first use and shared by every window.</summary>
        public static ISpeller Speller => LazySpeller.Value;
        public static Tidier Tidier => LazyTidier.Value;
        static readonly Lazy<ISpeller> LazySpeller = new Lazy<ISpeller>(() => { var s = new WindowsSpeller(); return s.Available ? s : new NoSpeller(); });
        static readonly Lazy<Tidier> LazyTidier = new Lazy<Tidier>(() => new Tidier(new PunctModel(), Speller));

        /// <summary>--autostart: started with Windows, so start quietly in the tray.</summary>
        public static bool StartHidden { get; private set; }
        /// <summary>--test: for the automated tests. No hotkey, no clipboard, no key presses, doesn't take the focus, settings from PUNCTUAL_SETTINGS_DIR.</summary>
        public static bool TestMode { get; private set; }
        /// <summary>--screenshot file.png: renders Punctual's own window (only) to a PNG for the README, then quits.</summary>
        public static string ScreenshotPath { get; private set; }
        /// <summary>--help-topic id (with --screenshot): renders the help window at that topic instead.</summary>
        public static string HelpShotTopic { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            var args = e.Args;
            if (args.Length == 2 && args[0] == "--make-icon") { IconHelper.WriteIco(args[1]); Shutdown(); return; }
            if (args.Length == 2 && args[0] == "--write-help")
            {
                System.IO.File.WriteAllText(args[1], Help.ToMarkdown(HelpContent.App, HelpContent.Intro, HelpContent.Topics));
                Shutdown(); return;
            }

            TestMode = args.Contains("--test");
            StartHidden = args.Contains(Autostart.Flag);
            int shot = Array.IndexOf(args, "--screenshot");
            if (shot >= 0 && shot + 1 < args.Length) { ScreenshotPath = System.IO.Path.GetFullPath(args[shot + 1]); TestMode = true; }
            int ht = Array.IndexOf(args, "--help-topic");
            if (ht >= 0 && ht + 1 < args.Length) HelpShotTopic = args[ht + 1];
            if (TestMode && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PUNCTUAL_SETTINGS_DIR")))
                Environment.SetEnvironmentVariable("PUNCTUAL_SETTINGS_DIR", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Punctual-test-settings"));

            if (!TestMode)
            {
                _mutex = new Mutex(true, MutexName, out bool created);
                if (!created)
                {
                    // Already running (perhaps hidden in the tray): ask it to show itself.
                    try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); }
                    catch { MessageBox.Show("Punctual is already running. Look for its icon by the clock.", "Punctual"); }
                    _mutex = null;
                    Shutdown();
                    return;
                }
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, __) =>
                    Dispatcher.BeginInvoke(new Action(() => (MainWindow as MainWindow)?.ShowFromTray())), null, -1, false);
            }

            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Settings = Store.Load();
            if (ScreenshotPath != null) Settings = new AppSettings { Theme = Settings.Theme };
            Theme.Apply(Settings.Theme);
            if (!TestMode) Autostart.RepairPath();

            DispatcherUnhandledException += (_, ex) =>
            {
                MessageBox.Show("Sorry, Punctual hit a problem it didn't expect:\n\n" + ex.Exception.Message +
                                "\n\nIf this keeps happening, please tell me at " + Links.SupportEmail + ".",
                                "Punctual", MessageBoxButton.OK, MessageBoxImage.Warning);
                ex.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, __) =>
            {
                (MainWindow as MainWindow)?.RemoveTray();
            };
            // Signing out or shutting down: take the tray icon away, so none is left behind.
            SessionEnding += (_, __) => (MainWindow as MainWindow)?.RemoveTray();
            AppDomain.CurrentDomain.ProcessExit += (_, __) =>
            {
                try { if (!Dispatcher.HasShutdownStarted) Dispatcher.Invoke(() => (MainWindow as MainWindow)?.RemoveTray()); } catch { }
            };

            System.Threading.Tasks.Task.Run(() => { try { _ = Tidier.Tidy("ready", new TidyOptions()); } catch { } });     // load the model now, so the first offer is quick

            var w = new MainWindow();
            MainWindow = w;
            if (TestMode) w.ShowActivated = false;
            if (!StartHidden) w.Show();
        }

        /// <summary>Closes Punctual for good (the window's close button only hides it to the tray).</summary>
        public static void Quit()
        {
            if (Current.MainWindow is MainWindow w) w.Shutdown();
            Current.Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            (MainWindow as MainWindow)?.RemoveTray();
            if (Settings != null && !TestMode) Store.Save(Settings);
            _showWait?.Unregister(null);
            _showEvent?.Dispose();
            _mutex?.ReleaseMutex();
            base.OnExit(e);
        }
    }
}
