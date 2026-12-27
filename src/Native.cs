using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MultiClipboard
{
    internal static class Native
    {
        internal const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312;
        internal const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")] internal static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] internal static extern bool OpenClipboard(IntPtr hWnd);
        [DllImport("user32.dll")] internal static extern bool CloseClipboard();
        [DllImport("user32.dll")] internal static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] internal static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll")] internal static extern UIntPtr GlobalSize(IntPtr hMem);
        internal static bool IsDown(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        // Respect applications that explicitly mark content as excluded from
        // clipboard-history monitoring. Fail closed on unreadable flags.
        internal static bool IsHistoryExcluded(IntPtr owner)
        {
            uint exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            if (exclude != 0 && IsClipboardFormatAvailable(exclude)) return true;
            uint canInclude = RegisterClipboardFormat("CanIncludeInClipboardHistory");
            if (canInclude == 0 || !IsClipboardFormatAvailable(canInclude)) return false;
            if (!OpenClipboard(owner)) throw new ExternalException("Clipboard is busy.");
            try
            {
                IntPtr h = GetClipboardData(canInclude);
                if (h == IntPtr.Zero || GlobalSize(h).ToUInt64() < 4) return true;
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero) return true;
                try { return Marshal.ReadInt32(p) == 0; }
                finally { GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
        }
    }

    internal sealed class ListenerWindow : NativeWindow, IDisposable
    {
        public event Action ClipboardChanged;
        public event Action HotkeyPressed;
        private bool listening;
        public ListenerWindow()
        {
            CreateHandle(new CreateParams { Caption = "MultiClipboardListener" });
            listening = Native.AddClipboardFormatListener(Handle);
            if (!listening)
            {
                int error = Marshal.GetLastWin32Error();
                DestroyHandle();
                throw new System.ComponentModel.Win32Exception(error, "Unable to monitor the clipboard.");
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_CLIPBOARDUPDATE)
            {
                Action handler = ClipboardChanged;
                if (handler != null) handler();
                return;
            }
            if (m.Msg == Native.WM_HOTKEY)
            {
                Action handler = HotkeyPressed;
                if (handler != null) handler();
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                if (listening) Native.RemoveClipboardFormatListener(Handle);
                Native.UnregisterHotKey(Handle, 1);
                DestroyHandle();
            }
        }
    }
}
