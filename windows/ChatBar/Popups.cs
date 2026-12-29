using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace ChatBar
{
    /// <summary>
    /// The Windows notification for a new message: who sent it and what it says.
    /// Every message gets its own, so clicking one opens the right conversation.
    /// </summary>
    internal sealed class Popups
    {
        internal const string AppId = "hyunjun1234.ChatBar";
        private const string Template =
            "<toast><visual><binding template='ToastGeneric'><text/><text/></binding></visual></toast>";

        // Windows does not keep these objects alive, and a collected one no longer reports clicks.
        private readonly Queue<ToastNotification> recent = new Queue<ToastNotification>();
        private readonly Control window;
        private readonly ToastNotifier notifier;

        public Popups(Control window)
        {
            this.window = window;
            // The name and icon on the notification and in Settings.
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
            {
                key.SetValue("DisplayName", "Chat Bar");
                key.SetValue("IconUri", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.png"));
            }
            notifier = ToastNotificationManager.CreateToastNotifier(AppId);
        }

        public void Show(ChatNotification notification)
        {
            try
            {
                var toast = new ToastNotification(Content(notification));
                toast.Activated += (_, _) => OnWindow(notification.Click);
                toast.Failed += (_, e) => Log.Write($"popup failed: {e.ErrorCode.Message}");
                notification.Closed += () => notifier.Hide(toast);
                recent.Enqueue(toast);
                if (recent.Count > 50) recent.Dequeue();
                notifier.Show(toast);
                Log.Write($"popup ({notifier.Setting})");
            }
            catch (Exception error)
            {
                // The red dot still shows that there is a message.
                Log.Write($"popup failed: {error.Message}");
            }
        }

        /// <summary>Old notifications do nothing once Chat Bar has quit.</summary>
        public void Clear()
        {
            try { ToastNotificationManager.History.Clear(AppId); }
            catch (Exception error) { Log.Write($"popups not cleared: {error.Message}"); }
        }

        private static XmlDocument Content(ChatNotification notification)
        {
            var xml = new XmlDocument();
            xml.LoadXml(Template);
            var texts = xml.GetElementsByTagName("text");
            texts[0].InnerText = Printable(notification.Title);
            texts[1].InnerText = Printable(notification.Body);
            if (notification.Silent)
            {
                var audio = xml.CreateElement("audio");
                audio.SetAttribute("silent", "true");
                xml.DocumentElement.AppendChild(audio);
            }
            return xml;
        }

        /// <summary>XML has no way to write control characters.</summary>
        private static string Printable(string text) =>
            new string(text.Where(c => !char.IsControl(c) || c == '\n').ToArray());

        /// <summary>Windows reports clicks on another thread.</summary>
        private void OnWindow(Action action)
        {
            try { window.BeginInvoke(action); }
            catch (InvalidOperationException) { /* already quitting */ }
        }
    }
}
