using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WorkTimeTracker.Interop
{
    public static class NativeMethods
    {
        private const int WhKeyboardLl = 13;
        private const int WhMouseLl = 14;
        private const int WmKeydown = 0x0100;
        private const int WmLbuttondown = 0x0201;
        private const int WmRbuttondown = 0x0204;
        private const int WmMbuttondown = 0x0207;

        private static IntPtr _keyboardHookId = IntPtr.Zero;
        private static IntPtr _mouseHookId = IntPtr.Zero;

        private static LowLevelProc? _keyboardProc;
        private static LowLevelProc? _mouseProc;

        public delegate void GlobalInputEventHandler();
        public static event GlobalInputEventHandler? GlobalInput;

        private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public static void InstallGlobalHooks()
        {
            if (_keyboardHookId != IntPtr.Zero || _mouseHookId != IntPtr.Zero)
            {
                return;
            }

            _keyboardProc = KeyboardProc;
            _mouseProc = MouseProc;

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;

            var moduleHandle = GetModuleHandle(curModule?.ModuleName ?? string.Empty);

            _keyboardHookId = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, moduleHandle, 0);
            _mouseHookId = SetWindowsHookEx(WhMouseLl, _mouseProc, moduleHandle, 0);
        }

        public static void UninstallGlobalHooks()
        {
            if (_keyboardHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyboardHookId);
                _keyboardHookId = IntPtr.Zero;
            }

            if (_mouseHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHookId);
                _mouseHookId = IntPtr.Zero;
            }
        }

        private static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (int)wParam == WmKeydown)
            {
                GlobalInput?.Invoke();
            }

            return CallNextHookEx(_keyboardHookId, nCode, wParam, lParam);
        }

        private static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var msg = (int)wParam;

                if (msg == WmLbuttondown || msg == WmRbuttondown || msg == WmMbuttondown)
                {
                    GlobalInput?.Invoke();
                }
            }

            return CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
        }

        public static (string AppId, string WindowTitle) GetActiveWindowInfo()
        {
            var handle = GetForegroundWindow();
            if (handle == IntPtr.Zero)
            {
                return (string.Empty, string.Empty);
            }

            var length = GetWindowTextLength(handle);
            var sb = new StringBuilder(length + 1);

            GetWindowText(handle, sb, sb.Capacity);
            var title = sb.ToString();

            GetWindowThreadProcessId(handle, out var pid);

            try
            {
                var proc = Process.GetProcessById((int)pid);
                var appId = proc.ProcessName;

                // Ignore our own process (main window + overlay)
                var currentProc = Process.GetCurrentProcess().ProcessName;
                if (string.Equals(appId, currentProc, StringComparison.OrdinalIgnoreCase))
                {
                    // Returning empty tells the logger "don't track this"
                    return (string.Empty, string.Empty);
                }

                return (appId, title);
            }
            catch
            {
                return (string.Empty, title);
            }
        }
    }
}