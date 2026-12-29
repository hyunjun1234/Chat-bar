using Microsoft.Win32;
using System.Windows.Forms;

namespace ChatBar
{
    /// <summary>Starts Chat Bar in the tray when the user signs in to Windows.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "ChatBar";

        public static bool IsEnabled
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(Name) != null;
            }
            set
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) key.SetValue(Name, $"\"{Application.ExecutablePath}\" --hidden");
                else key.DeleteValue(Name, throwOnMissingValue: false);
            }
        }
    }
}
