using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Notifications;

namespace ChatBar.Tests
{
    /// <summary>Uses the taskbar the way a person does.</summary>
    internal static class Desktop
    {
        public static bool IsInFront(Form window) => GetForegroundWindow() == window.Handle;

        /// <summary>Windows 11 keeps new tray icons behind the arrow. This is the switch in Settings that shows them.</summary>
        public static void ShowInTaskbar()
        {
            using var icons = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
            if (icons == null) return;
            foreach (var name in icons.GetSubKeyNames())
            {
                using var icon = icons.OpenSubKey(name, writable: true);
                if (icon?.GetValue("ExecutablePath") is string path && path.EndsWith("ChatBar.Tests.exe", StringComparison.OrdinalIgnoreCase))
                    icon.SetValue("IsPromoted", 1);
            }
        }

        public static void Click(NotifyIcon icon)
        {
            const BindingFlags field = BindingFlags.Instance | BindingFlags.NonPublic;
            var window = (NativeWindow)typeof(NotifyIcon).GetField("window", field)!.GetValue(icon);
            var id = new NotifyIconIdentifier
            {
                Size = Marshal.SizeOf<NotifyIconIdentifier>(),
                Window = window.Handle,
                Id = Convert.ToInt32(typeof(NotifyIcon).GetField("id", field)!.GetValue(icon)),
            };
            var result = Shell_NotifyIconGetRect(ref id, out var rect);
            if (result != 0) throw new Win32Exception(result, "the tray icon has no position");
            ClickAt((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
        }

        /// <summary>Windows that WebView2 opened by itself, outside Chat Bar.</summary>
        public static int BrowserWindows(ChatWindow window)
        {
            var browser = window.Core!.BrowserProcessId;
            var count = 0;
            EnumWindows((handle, _) =>
            {
                GetWindowThreadProcessId(handle, out var process);
                if (process == browser && IsWindowVisible(handle)) count++;
                return true;
            }, IntPtr.Zero);
            return count;
        }

        public static int PopupCount() => ToastNotificationManager.History.GetHistory(Popups.AppId).Count;

        /// <summary>Windows shows it in the bottom right corner.</summary>
        public static void ClickPopup()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            ClickAt(area.Right - 190, area.Bottom - 60);
        }

        private static void ClickAt(int x, int y)
        {
            SetCursorPos(x, y);
            mouse_event(2, 0, 0, 0, IntPtr.Zero);
            mouse_event(4, 0, 0, 0, IntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NotifyIconIdentifier { public int Size; public IntPtr Window; public int Id; public Guid Guid; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        private delegate bool EachWindow(IntPtr handle, IntPtr state);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
        [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier id, out Rect rect);
    }
}
