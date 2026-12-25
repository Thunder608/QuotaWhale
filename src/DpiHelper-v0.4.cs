using System;
using System.Runtime.InteropServices;

namespace DeepSeekBadge
{
    public static class DpiHelper
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

        private static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);

        public static bool Configure()
        {
            try
            {
                SetProcessDpiAwarenessContext(PerMonitorAwareV2);
            }
            catch (EntryPointNotFoundException) { }

            try
            {
                SetProcessDPIAware();
            }
            catch (EntryPointNotFoundException) { }

            try
            {
                return SetThreadDpiAwarenessContext(PerMonitorAwareV2) != IntPtr.Zero;
            }
            catch (EntryPointNotFoundException) { }

            return false;
        }

        public static int ForegroundDpi()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi > 0) return (int)dpi;
                }
            }
            catch (EntryPointNotFoundException) { }
            return 96;
        }

        public static int Scale(int dip, int dpi)
        {
            return (int)Math.Round(dip * (dpi / 96.0));
        }
    }
}