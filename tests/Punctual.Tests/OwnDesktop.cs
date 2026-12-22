// SPDX-License-Identifier: GPL-3.0-or-later
// Runs the tests again on a separate, hidden Windows desktop. Windows there can't be seen, and can't take the keyboard
// from whoever is using the computer.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class OwnDesktop
{
    const string Flag = "--on-own-desktop";
    public static bool Here(string[] args) => args.Contains(Flag);

    public static int Run(string[] args)
    {
        string name = "PunctualTests" + Environment.ProcessId;
        IntPtr desk = CreateDesktopW(name, null, IntPtr.Zero, 0, 0x10000000 /* GENERIC_ALL */, IntPtr.Zero);
        if (desk == IntPtr.Zero) { Console.WriteLine("  FAIL  couldn't make a separate desktop, so the tests didn't run"); return 1; }
        try
        {
            var si = new STARTUPINFO { lpDesktop = name, dwFlags = 0x100 /* USESTDHANDLES */, hStdInput = GetStdHandle(-10), hStdOutput = GetStdHandle(-11), hStdError = GetStdHandle(-12) };
            si.cb = Marshal.SizeOf(si);
            foreach (var h in new[] { si.hStdInput, si.hStdOutput, si.hStdError }) SetHandleInformation(h, 1, 1);
            var cmd = new StringBuilder("\"" + Environment.ProcessPath + "\" " + string.Join(" ", args.Append(Flag).Select(a => "\"" + a + "\"")));
            if (!CreateProcessW(null, cmd, IntPtr.Zero, IntPtr.Zero, true, 0, IntPtr.Zero, null, ref si, out var pi))
            { Console.WriteLine("  FAIL  couldn't start on the separate desktop: " + Marshal.GetLastWin32Error()); return 1; }
            WaitForSingleObject(pi.hProcess, uint.MaxValue);
            GetExitCodeProcess(pi.hProcess, out uint code);
            CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
            return (int)code;
        }
        finally { CloseDesktop(desk); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, string device, IntPtr devmode, int flags, uint access, IntPtr sa);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
