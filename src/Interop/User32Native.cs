using System;
using System.Runtime.InteropServices;

namespace WindowsCleaner
{
    /// <summary>
    /// Win32 window functions used only to bring an already running instance to front.
    /// </summary>
    internal static class User32Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    }
}
