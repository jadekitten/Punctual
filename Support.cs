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
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Punctual
{
    public static class Links
    {
        /// <summary>Optional tip jar for people who want to thank the author. Opened only when the user clicks.</summary>
        public const string Donate = "https://ko-fi.com/saradrew847";
        public const string Website = "https://able-ware.com";
        public const string SupportEmail = "support@able-ware.com";

        public static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }

    public sealed class AppSettings
    {
        /// <summary>The switch for all of Punctual. Off: no shortcut, no Tidy as I type, no floating button. The other settings stay as they are.</summary>
        public bool On { get; set; } = true;
        /// <summary>Tidy as I type is on, and so is Punctual.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool AutoNow => On && Auto;
        /// <summary>Switches Punctual on and off from any app. J has no letter behind it on UK, US and most European keyboards, and no other Able-Ware app uses it.</summary>
        public int OnOffVk { get; set; } = 0x4A;
        public int OnOffMods { get; set; } = (int)(Native.MOD_CONTROL | Native.MOD_ALT);
        /// <summary>Suggest spellings too. Off until the user turns it on.</summary>
        public bool Spelling { get; set; }
        /// <summary>Finish the last sentence with a full stop.</summary>
        public bool EndStop { get; set; } = true;
        public bool UMeansI { get; set; }
        public bool StuckKeys { get; set; }
        /// <summary>The shortcut shows the offer window first. Off: it changes the text straight away, with Undo.</summary>
        public bool ShowFirst { get; set; }
        /// <summary>Tidy as I type: change the text after each pause, without a key press. Off until the user turns it on.</summary>
        public bool Auto { get; set; }
        /// <summary>…and after each word, when space is pressed.</summary>
        public bool AutoSpace { get; set; } = true;
        /// <summary>…and the paragraph that's already there when it's switched on.</summary>
        public bool AutoEarlier { get; set; } = true;
        public int AutoPauseMs { get; set; } = 2000;
        /// <summary>Programs where it stays out of the way. To begin with: ones for writing code.</summary>
        public List<string> AutoSkip { get; set; } = new List<string> { "Code", "devenv", "notepad++", "sublime_text", "idea64", "pycharm64", "rider64", "powershell_ise" };
        /// <summary>With nothing selected: false = the paragraph the cursor is in, true = everything in the box.</summary>
        public bool WholeBox { get; set; }
        /// <summary>Words to keep exactly as written here.</summary>
        [System.Text.Json.Serialization.JsonIgnore] public List<string> MyWords { get; set; } = new List<string>();
        /// <summary>The password that hides them in the window, as a salted hash, or null.</summary>
        public string WordsLock { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool WordsLocked => !string.IsNullOrEmpty(WordsLock);
        /// <summary>How they're stored: as they are, or encrypted by Windows while there's a password.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("MyWords")] public List<string> PlainWords { get => WordsLocked ? new List<string>() : MyWords; set => MyWords = value; }
        public string SealedWords { get => !WordsLocked ? null : MyWords.Count == 0 && _sealed != null ? _sealed : WordLock.Seal(MyWords); set => _sealed = value; }
        string _sealed;
        [System.Text.Json.Serialization.JsonIgnore] public bool WordsUnreadable => WordsLocked && _sealed != null && MyWords.Count == 0;
        /// <summary>After loading. Words that can't be read here (settings brought from another PC) stay as they were stored.</summary>
        internal void OpenWords() { if (!WordsLocked || _sealed == null) return; if (WordLock.Open(_sealed) is { } w) { MyWords = w; _sealed = null; } }
        /// <summary>Use the person's own examples. Off until they switch it on.</summary>
        public bool Learn { get; set; }
        /// <summary>The slips they taught it, "typed = meant". Never sentences.</summary>
        public List<string> Slips { get; set; } = new List<string>();
        IReadOnlyCollection<Slipped> _read; List<string> _readFrom;
        IReadOnlyCollection<Slipped> Taught() { if (!ReferenceEquals(_readFrom, Slips)) { _read = Learning.Read(Slips); _readFrom = Slips; } return _read; }
        /// <summary>Snow in the window on Christmas Day. The button that stops it is only there that day.</summary>
        public bool Snow { get; set; } = true;
        /// <summary>The small always-on-top button, for people who'd rather point than press keys.</summary>
        public bool FloatingButton { get; set; }
        public double FloatX { get; set; } = double.NaN;
        public double FloatY { get; set; } = double.NaN;
        /// <summary>How long the Undo message stays, in seconds.</summary>
        public int UndoSeconds { get; set; } = 10;
        /// <summary>Text size in the popup.</summary>
        public int TextSize { get; set; } = 18;
        public int HotkeyVk { get; set; } = 0x58;                          // X, for fix. P is ComboMaker's
        public int HotkeyMods { get; set; } = (int)(Native.MOD_CONTROL | Native.MOD_ALT);
        public bool CloseToTray { get; set; } = true;
        public bool SeenTrayTip { get; set; }
        public string Theme { get; set; } = "System";

        public TidyOptions Options() => new TidyOptions { Spelling = Spelling, EndStop = EndStop, UMeansI = UMeansI, StuckKeys = StuckKeys, MyWords = MyWords.ToArray(), Learned = Learn ? Taught() : Array.Empty<Slipped>() };
    }

    public static class Store
    {
        /// <summary>%AppData%\Punctual, unless PUNCTUAL_SETTINGS_DIR says otherwise (used by the tests, so they never touch real settings).</summary>
        public static string Folder =>
            Environment.GetEnvironmentVariable("PUNCTUAL_SETTINGS_DIR") is string d && d.Length > 0
                ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Punctual");

        static string FilePath => Path.Combine(Folder, "settings.json");
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
                    s.AutoSkip = (s.AutoSkip ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                    s.AutoPauseMs = Math.Clamp(s.AutoPauseMs, 500, 30000);
                    s.OpenWords();
                    s.MyWords = (s.MyWords ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                    s.Slips = Learning.Read(s.Slips).Take(Learning.MaxPairs).Select(x => x.ToString()).ToList();
                    s.UndoSeconds = Math.Clamp(s.UndoSeconds, 5, 120);
                    s.TextSize = Math.Clamp(s.TextSize, 14, 36);
                    return s;
                }
            }
            catch { }
            return new AppSettings();
        }

        public static void Save(AppSettings s)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options));
                File.Move(tmp, FilePath, true);   // never leave a half-written file behind
            }
            catch { }
        }
    }

    /// <summary>"Start with Windows" through the current user's Run key (no admin needed).</summary>
    public static class Autostart
    {
        public const string Flag = "--autostart";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        /// <summary>The registry key used: the real Run key, or a scratch key for the tests.</summary>
        public static string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string Name = "Punctual (Able-Ware)";

        public static string Command => $"\"{Environment.ProcessPath}\" {Flag}";

        static string Current
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(Name) as string; }
        }

        /// <summary>True when the Run entry exists and hasn't been switched off in Task Manager's Startup tab.</summary>
        public static bool IsEnabled
        {
            get
            {
                try
                {
                    if (Current == null) return false;
                    using var k = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                    return !(k?.GetValue(Name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1);
                }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, Command);
                else k.DeleteValue(Name, false);
            }
            using var a = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            a?.DeleteValue(Name, false);
        }

        /// <summary>If Punctual has been moved since "start with Windows" was switched on, point the entry at the new place.</summary>
        public static void RepairPath()
        {
            try
            {
                string cur = Current;
                if (cur == null || cur == Command) return;
                string exe = cur.StartsWith("\"") ? cur.Substring(1, Math.Max(0, cur.IndexOf('"', 1) - 1)) : cur.Split(' ')[0];
                if (!File.Exists(exe)) using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(Name, Command);
            }
            catch { }
        }
    }

    public static class Theme
    {
        public static bool IsDark { get; private set; } = true;

        public static bool SystemIsDark()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
            }
            catch { return true; }
        }

        public static void Apply(string mode)
        {
            bool dark = mode == "Light" ? false : mode == "System" ? SystemIsDark() : true;
            IsDark = dark;
            var r = Application.Current.Resources;
            void C(string key, string hex)
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                b.Freeze();
                r[key] = b;
            }
            // Able-Ware blue accent; white text on it passes WCAG AA in both themes.
            if (dark)
            {
                C("Bg", "#0E1014"); C("Surface", "#15181E"); C("Surface2", "#1C2028"); C("Surface3", "#262B35");
                C("Border", "#272C37"); C("Text", "#ECEEF3"); C("SubText", "#9AA2B5"); C("Faint", "#6B7387");
                C("Accent", "#2F6FE0"); C("AccentHover", "#4380EE"); C("AccentSoft", "#262F6FE0"); C("AccentText", "#7FB0FF");
                C("Success", "#2BD98F"); C("SuccessSoft", "#1F2BD98F"); C("Danger", "#FF5C7A"); C("DangerSoft", "#22FF5C7A");
                C("Warning", "#FFB547"); C("WarningSoft", "#22FFB547"); C("ScrollThumb", "#3A4150");
            }
            else
            {
                C("Bg", "#F3F4F8"); C("Surface", "#FFFFFF"); C("Surface2", "#F0F1F5"); C("Surface3", "#E3E6EC");
                C("Border", "#DDE0E7"); C("Text", "#151922"); C("SubText", "#545C6F"); C("Faint", "#8A91A3");
                C("Accent", "#0057B8"); C("AccentHover", "#004A9E"); C("AccentSoft", "#1A0057B8"); C("AccentText", "#0057B8");
                C("Success", "#0E8A57"); C("SuccessSoft", "#1A12A86B"); C("Danger", "#D42F50"); C("DangerSoft", "#18E5395A");
                C("Warning", "#9A5B00"); C("WarningSoft", "#1FC77A00"); C("ScrollThumb", "#C5CAD5");
            }
        }
    }

    public static class IconHelper
    {
        /// <summary>Draws Punctual's icon: "A" with a full stop, on a rounded square.</summary>
        public static System.Drawing.Bitmap Draw(int size, bool hat = false)
        {
            var bmp = new System.Drawing.Bitmap(size, size);
            using var g = System.Drawing.Graphics.FromImage(bmp);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            float s = size / 32f;
            if (hat) { g.TranslateTransform(3.2f * s, 6.4f * s); g.ScaleTransform(0.8f, 0.8f); }      // room for it
            using (var bg = new System.Drawing.Drawing2D.GraphicsPath())
            {
                float r = 7 * s, w = size - 1;
                bg.AddArc(0, 0, r * 2, r * 2, 180, 90); bg.AddArc(w - r * 2, 0, r * 2, r * 2, 270, 90);
                bg.AddArc(w - r * 2, w - r * 2, r * 2, r * 2, 0, 90); bg.AddArc(0, w - r * 2, r * 2, r * 2, 90, 90);
                bg.CloseFigure();
                using var br = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.RectangleF(0, 0, size, size),
                    System.Drawing.Color.FromArgb(124, 77, 230), System.Drawing.Color.FromArgb(47, 90, 214), 45f);
                g.FillPath(br, bg);
            }
            using var white = new System.Drawing.SolidBrush(System.Drawing.Color.White);
            using (var pen = new System.Drawing.Pen(white, 3.6f * s) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round, StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
            {
                g.DrawLines(pen, new[] { new System.Drawing.PointF(5.5f * s, 24 * s), new System.Drawing.PointF(12.5f * s, 7.5f * s), new System.Drawing.PointF(19.5f * s, 24 * s) });
                g.DrawLine(pen, 8.6f * s, 18.3f * s, 16.4f * s, 18.3f * s);
            }
            g.FillEllipse(white, 23 * s, 20.6f * s, 5 * s, 5 * s);
            if (hat) { g.ResetTransform(); Hat(g, s); }
            return bmp;
        }

        /// <summary>A Santa hat, for Christmas Day.</summary>
        static void Hat(System.Drawing.Graphics g, float s)
        {
            System.Drawing.PointF P(float x, float y) => new System.Drawing.PointF(x * s, y * s);
            g.TranslateTransform(11 * s, 10 * s); g.RotateTransform(-14);
            using (var red = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(214, 32, 44)))
            using (var cone = new System.Drawing.Drawing2D.GraphicsPath())
            {
                cone.AddBezier(P(-9, 0), P(-7, -7), P(0, -11), P(7, -8));
                cone.AddBezier(P(7, -8), P(12, -6), P(15, -2), P(16, 2));
                cone.AddBezier(P(16, 2), P(12, -2), P(10, -3), P(9, 0));
                cone.CloseFigure();
                g.FillPath(red, cone);
            }
            using var fur = new System.Drawing.SolidBrush(System.Drawing.Color.White);
            using var edge = new System.Drawing.Pen(System.Drawing.Color.FromArgb(150, 160, 185), Math.Max(0.5f, 0.6f * s));
            using (var band = new System.Drawing.Drawing2D.GraphicsPath())
            {
                band.AddArc(-11 * s, -2 * s, 5 * s, 5 * s, 90, 180); band.AddArc(6 * s, -2 * s, 5 * s, 5 * s, 270, 180);
                band.CloseFigure();
                g.FillPath(fur, band); g.DrawPath(edge, band);
            }
            g.FillEllipse(fur, 13.2f * s, 0.6f * s, 5.6f * s, 5.6f * s); g.DrawEllipse(edge, 13.2f * s, 0.6f * s, 5.6f * s, 5.6f * s);
            g.ResetTransform();
        }

        /// <summary>Grey while Punctual is off.</summary>
        public static System.Drawing.Icon MakeIcon(int size = 32, bool on = true)
        {
            using var bmp = Draw(size, Festive.Day);
            if (!on)
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        var c = bmp.GetPixel(x, y);
                        int g = (int)(c.R * 0.3 + c.G * 0.59 + c.B * 0.11);
                        bmp.SetPixel(x, y, System.Drawing.Color.FromArgb(c.A, g, g, g));
                    }
            IntPtr hIcon = bmp.GetHicon();
            var icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hIcon).Clone();
            Native.DestroyIcon(hIcon);
            return icon;
        }

        public static ImageSource ToImageSource(System.Drawing.Icon icon)
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }

        /// <summary>Writes a multi-size .ico (PNG inside) for the exe's own icon: Punctual.exe --make-icon Assets\mousepad.ico</summary>
        public static void WriteIco(string file)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var pngs = new List<byte[]>();
            foreach (int sz in sizes)
            {
                using var bmp = Draw(sz);
                using var ms = new MemoryStream();
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                pngs.Add(ms.ToArray());
            }
            using var f = File.Create(file);
            using var w = new BinaryWriter(f);
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (var p in pngs) w.Write(p);
        }
    }

    public static class KeyNames
    {
        public static string Combo(int vk, int mods)
        {
            if (vk == 0) return "None";
            var sb = new StringBuilder();
            if ((mods & Native.MOD_CONTROL) != 0) sb.Append("Ctrl+");
            if ((mods & Native.MOD_ALT) != 0) sb.Append("Alt+");
            if ((mods & Native.MOD_SHIFT) != 0) sb.Append("Shift+");
            if ((mods & Native.MOD_WIN) != 0) sb.Append("Win+");
            return sb.Append(Key(vk)).ToString();
        }

        public static string Key(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "Caps Lock";
                case 0x20: return "Space";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x91: return "Scroll Lock";
                case 0xA0: return "Left Shift";
                case 0xA1: return "Right Shift";
                case 0xA2: return "Left Ctrl";
                case 0xA3: return "Right Ctrl";
                case 0xA4: return "Left Alt";
                case 0xA5: return "Right Alt";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x25: return "Left arrow";
                case 0x26: return "Up arrow";
                case 0x27: return "Right arrow";
                case 0x28: return "Down arrow";
            }
            uint sc = Native.MapVirtualKey((uint)vk, 0);
            if (sc != 0)
            {
                var sb = new StringBuilder(64);
                if (Native.GetKeyNameText((int)(sc << 16), sb, sb.Capacity) > 0) return sb.ToString();
            }
            return $"Key 0x{vk:X2}";
        }

        /// <summary>Keys that are fine as a hotkey on their own, without Ctrl/Alt/Shift/Win.</summary>
        public static bool SafeAlone(int vk) => (vk >= 0x70 && vk <= 0x87) || vk == 0x13 || vk == 0x91 || vk == 0x2D;

    }

    // ---------------- Converters (used by the shared styles) ----------------

    public sealed class BoolVis : IValueConverter
    {
        public bool Invert { get; set; }
        public object Convert(object v, Type t, object p, CultureInfo c) => ((v is bool b && b) ^ Invert) ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }

    public sealed class InvertBool : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => !(v is bool b && b);
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => !(v is bool b && b);
    }
}
