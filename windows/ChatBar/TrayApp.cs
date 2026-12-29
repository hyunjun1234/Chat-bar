using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ChatBar
{
    /// <summary>The tray icon and its menu. Runs until the user chooses 종료.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Dictionary<ChatState, Icon> icons = new Dictionary<ChatState, Icon>();
        private readonly Popups popups;

        public TrayApp(ChatSite site, string dataFolder, Action<Uri> openExternal, int retryMilliseconds = 15_000)
        {
            var size = SystemInformation.SmallIconSize.Width;
            foreach (ChatState state in Enum.GetValues(typeof(ChatState))) icons[state] = TrayIcons.Create(state, size);

            Window = new ChatWindow(site, dataFolder, openExternal, retryMilliseconds);
            Window.StateChanged += UpdateIcon;
            popups = new Popups(Window);
            Window.Notified += popups.Show;
            Window.FormClosed += (_, _) => ExitThread();

            tray.ContextMenuStrip = Menu();
            tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Window.ShowWindow(); };
            UpdateIcon();
            tray.Visible = true;
        }

        public ChatWindow Window { get; }
        internal NotifyIcon Tray => tray;

        /// <summary>Loads Google Chat, or explains what is missing and quits.</summary>
        public async Task StartAsync(bool hidden)
        {
            if (!hidden) Window.ShowWindow();
            try
            {
                await Window.LoadAsync();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show("Microsoft Edge WebView2 런타임이 필요합니다. 확인을 누르면 내려받는 페이지가 열립니다.", "Chat Bar");
                OpenInBrowser(new Uri("https://developer.microsoft.com/microsoft-edge/webview2/"));
                Window.Quit();
            }
            catch (Exception error)
            {
                Log.Write($"start failed: {error}");
                MessageBox.Show($"Google Chat을 열지 못했습니다.\n\n{error.Message}", "Chat Bar");
                Window.Quit();
            }
        }

        public static void OpenInBrowser(Uri uri)
        {
            // Only web and mail links: anything else could start a program.
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeMailto) return;
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                popups.Clear();
                // Otherwise the icon stays in the tray until the mouse passes over it.
                tray.Visible = false;
                tray.Dispose();
                foreach (var icon in icons.Values) icon.Dispose();
            }
            base.Dispose(disposing);
        }

        private ContextMenuStrip Menu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Google Chat 열기", null, (_, _) => Window.ShowWindow());
            menu.Items.Add("새로 고침", null, (_, _) => Window.Reload());
            var autostart = new ToolStripMenuItem("Windows 시작 시 자동 실행", null, (_, _) => Autostart.IsEnabled = !Autostart.IsEnabled);
            menu.Items.Add(autostart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("종료", null, (_, _) => Window.Quit());
            menu.Opening += (_, _) => autostart.Checked = Autostart.IsEnabled;
            return menu;
        }

        private void UpdateIcon()
        {
            tray.Icon = icons[Window.State];
            tray.Text = Window.State switch
            {
                ChatState.Offline => "Google Chat: 로그인이 필요하거나 연결되지 않음",
                ChatState.Unread => "Google Chat: 안 읽은 메시지 있음",
                _ => "Google Chat: 안 읽은 메시지 없음",
            };
        }
    }
}
