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
using System.Runtime.InteropServices;
using System.Text;

namespace Punctual
{
    internal static class Native
    {
        // ---- Hotkey (Punctual has no keyboard hook: it only hears its own shortcut) ----
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetKeyNameText(int lParam, StringBuilder sb, int size);

        // ---- Sending Ctrl+C and Ctrl+V ----
        public const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x02, KEYEVENTF_UNICODE = 0x04;
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public InputUnion u; }
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
        /// <summary>When a key or the mouse was last used, but not which.</summary>
        [StructLayout(LayoutKind.Sequential)] public struct CURSORAT { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out CURSORAT p);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();

        // ---- Classic Windows text boxes ("Edit"), asked directly. Windows carries these between programs. ----
        public const uint WM_GETTEXT = 0x0D, WM_GETTEXTLENGTH = 0x0E, EM_GETSEL = 0xB0, EM_SETSEL = 0xB1;
        public const int GWL_STYLE = -16, ES_PASSWORD = 0x20, ES_READONLY = 0x800;
        const uint SMTO_ABORTIFHUNG = 2;
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)] public static extern IntPtr AskText(IntPtr h, uint msg, IntPtr w, StringBuilder l, uint flags, uint ms, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr AskSel(IntPtr h, uint msg, out int start, out int end, uint flags, uint ms, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr Ask(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);

        public static string EditText(IntPtr h)
        {
            if (Ask(h, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 1000, out var n) == IntPtr.Zero) return null;
            var sb = new StringBuilder((int)n + 2);
            return AskText(h, WM_GETTEXT, (IntPtr)sb.Capacity, sb, SMTO_ABORTIFHUNG, 1000, out _) == IntPtr.Zero ? null : sb.ToString();
        }
        public static bool EditSelection(IntPtr h, out int start, out int end) => AskSel(h, EM_GETSEL, out start, out end, SMTO_ABORTIFHUNG, 1000, out _) != IntPtr.Zero;
        public static void EditSelect(IntPtr h, int start, int end) => Ask(h, EM_SETSEL, (IntPtr)start, (IntPtr)end, SMTO_ABORTIFHUNG, 1000, out _);

        // ---- Windows and processes ----
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

        /// <summary>The window belongs to a program with more rights than Punctual (run as administrator), so Windows won't let Punctual work in it.</summary>
        public static bool AboveUs(IntPtr hwnd)
        {
            if (Environment.IsPrivilegedProcess || hwnd == IntPtr.Zero) return false;
            GetWindowThreadProcessId(hwnd, out int pid);
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return true;
            try
            {
                if (!OpenProcessToken(h, 8, out IntPtr token)) return true;
                bool up = GetTokenInformation(token, 20, out int elevated, 4, out _) && elevated != 0;
                CloseHandle(token);
                return up;
            }
            finally { CloseHandle(h); }
        }
    }
}
