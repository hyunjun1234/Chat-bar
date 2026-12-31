using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ChatBar.Tests
{
    /// <summary>Runs the real window and tray icon against a fake Google Chat. Usage: ChatBar.Tests.exe [image folder]</summary>
    internal static class Tests
    {
        private static int failures;

        [STAThread]
        private static int Main(string[] args)
        {
            var images = args.Length > 0 ? Directory.CreateDirectory(args[0]).FullName : null;
            var folder = Path.Combine(Path.GetTempPath(), "ChatBarTests-" + Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(folder);
            Log.Open(folder);

            Rules();
            if (images != null) SaveIcons(images);

            new Thread(() =>
            {
                Thread.Sleep(90_000);
                Console.WriteLine("FAIL  timed out");
                Console.WriteLine($"process {RuntimeInformation.ProcessArchitecture}, Windows {RuntimeInformation.OSArchitecture}");
                try { Console.WriteLine(File.ReadAllText(Path.Combine(folder, "log.txt"))); } catch (IOException e) { Console.WriteLine(e.Message); }
                try { Console.WriteLine("WebView2 " + CoreWebView2Environment.GetAvailableBrowserVersionString()); } catch (Exception e) { Console.WriteLine(e); }
                if (images != null) Capture(Path.Combine(images, "timed-out.png"));
                Environment.Exit(1);
            }) { IsBackground = true }.Start();

            Application.EnableVisualStyles();
            var opened = new List<Uri>();
            using (var site = new FakeChat(48123))
            using (var app = new TrayApp(site, folder, opened.Add, retryMilliseconds: 1000))
            {
                _ = app.Window.Handle;
                app.Window.BeginInvoke(new Action(async () =>
                {
                    try { await Behaviour(app, site, opened, images); }
                    catch (Exception e) { Check(false, "unexpected error: " + e); }
                    app.Tray.ContextMenuStrip.Items[3].PerformClick();
                }));
                Application.Run(app);
            }
            Console.WriteLine("--- log");
            Console.WriteLine(File.ReadAllText(Path.Combine(folder, "log.txt")));
            Console.WriteLine(failures == 0 ? "all passed" : $"{failures} failed");
            return failures == 0 ? 0 : 1;
        }

        private static void Rules()
        {
            Check(UnreadTracker.CountInTitle("(3) Google Chat") == 3, "title with a count");
            Check(UnreadTracker.CountInTitle("(99+) Google Chat") == 99, "title with a capped count");
            Check(UnreadTracker.CountInTitle("Google Chat") == 0, "title without a count");
            Check(UnreadTracker.CountInTitle("워크숍 (2026) - Chat") == 0, "number in a conversation name");
            Check(!UnreadTracker.IsUnreadFavicon("https://ssl.gstatic.com/dynamite/images/favicons_20260501245/chat_2026_logo_favicon_no_dot_16px.png"), "icon without a dot");
            Check(UnreadTracker.IsUnreadFavicon("https://ssl.gstatic.com/x/chat_2026_logo_favicon_dot_16px.png"), "icon with a dot");
            Check(!UnreadTracker.IsUnreadFavicon("https://ssl.gstatic.com/x/favicon_chat_new_non_notif_r2.ico"), "older icon, read");
            Check(UnreadTracker.IsUnreadFavicon("https://ssl.gstatic.com/x/favicon_chat_new_notif_r2.ico"), "older icon, unread");
            Check(!UnreadTracker.IsUnreadFavicon(""), "no icon");

            var site = new ChatSite();
            Check(site.IsChatPage(new Uri("https://chat.google.com/u/0/app/home")), "chat page");
            Check(!site.IsChatPage(new Uri("https://accounts.google.com/v3/signin/identifier?continue=https://chat.google.com/")), "sign-in is not the chat page");
            Check(!site.IsChatPage(new Uri("http://chat.google.com/")), "insecure page is not trusted");
            Check(!site.IsChatPage(new Uri("https://chat.google.com.example.com/")), "look-alike address is not trusted");
            Check(site.OpensInApp(new Uri("https://accounts.google.com/AddSession")), "sign-in window stays in the app");
            Check(!site.OpensInApp(new Uri("https://www.google.com/url?q=https://example.com")), "links open in the browser");

            var about = new Uri("https://workspace.google.com/products/chat/");
            var signIn = new Uri("https://accounts.google.com/ServiceLogin?continue=https://chat.google.com/");
            Check(site.ReplacesPage(about, signIn), "sign-in from the page about Chat stays in the main window");
            Check(!site.ReplacesPage(signIn, new Uri("https://accounts.google.com/TOS")), "terms do not replace the sign-in");
            Check(!site.ReplacesPage(new Uri("https://chat.google.com/app/home"), signIn), "a new window does not replace Chat");
            Check(!site.ReplacesPage(about, new Uri("https://example.com/")), "outside links do not replace the page");
            Check(!site.ReplacesPage(about, new Uri("about:blank")), "an empty window does not replace the page");
        }

        private static async Task Behaviour(TrayApp app, FakeChat site, List<Uri> opened, string? images)
        {
            var window = app.Window;
            Check(window.State == ChatState.Offline, "starts offline");
            await app.StartAsync(hidden: true);
            await Expect(app, ChatState.Read, "loads while hidden");
            Check(!window.Visible, "window stays hidden at sign-in");
            Desktop.ShowInTaskbar();

            var autostart = app.Tray.ContextMenuStrip.Items[1];
            autostart.PerformClick();
            Check(Autostart.IsEnabled, "menu turns starting with Windows on");
            autostart.PerformClick();
            Check(!Autostart.IsEnabled, "and off again");

            await Run(window, "navigator.setAppBadge(3)");
            await Expect(app, ChatState.Unread, "badge with a number, window hidden");
            await Run(window, "navigator.clearAppBadge()");
            await Expect(app, ChatState.Read, "badge cleared");
            await Run(window, "navigator.setAppBadge()");
            await Expect(app, ChatState.Unread, "badge without a number");
            await Run(window, "navigator.setAppBadge(0)");
            await Expect(app, ChatState.Read, "badge set to zero");
            await Run(window, "document.querySelector('iframe').contentWindow.navigator.setAppBadge(1)");
            await Expect(app, ChatState.Unread, "badge set from a frame");
            await Run(window, "document.querySelector('iframe').contentWindow.navigator.clearAppBadge()");
            await Expect(app, ChatState.Read, "badge cleared from a frame");

            await Run(window, "document.title = '(2) Google Chat'");
            await Expect(app, ChatState.Unread, "count in the title");
            await Run(window, "document.title = 'Google Chat'");
            await Expect(app, ChatState.Read, "count gone from the title");
            await Run(window, "document.querySelector('link').href = '/chat_2026_logo_favicon_dot_16px.png'");
            await Expect(app, ChatState.Unread, "icon with a dot");
            await Run(window, "document.querySelector('link').href = '/chat_2026_logo_favicon_no_dot_16px.png'");
            await Expect(app, ChatState.Read, "icon without a dot");

            window.ShowWindow();
            await Until(() => window.Visible);
            Check(window.Visible, "window opens");
            if (images != null) { await Task.Delay(700); Capture(Path.Combine(images, "fake-chat.png")); }
            window.Close();
            await Task.Delay(300);
            Check(!window.Visible && !window.IsDisposed, "closing hides the window");
            await Run(window, "navigator.setAppBadge(1)");
            await Expect(app, ChatState.Unread, "still notices messages after closing");
            await Run(window, "navigator.clearAppBadge()");
            await Expect(app, ChatState.Read, "read again");

            window.ShowWindow();
            await Task.Delay(500);
            var canUseDesktop = Desktop.IsInFront(window);
            if (canUseDesktop)
            {
                SendKeys.SendWait("^w");
                await Until(() => !window.Visible);
                Check(!window.Visible && !window.IsDisposed, "Ctrl+W hides the window");
                Desktop.Click(app.Tray);
                await Until(() => window.Visible);
                Check(window.Visible, "clicking the tray icon opens the window");
                if (images != null) await CaptureStates(window, images);
            }
            else Console.WriteLine("skip  Ctrl+W and the tray icon: another program covers the desktop");
            window.Close();

            Check(await Run(window, "Notification.permission") == "\"granted\"", "notifications are allowed without asking");
            var shown = new List<ChatNotification>();
            window.Notified += shown.Add;
            await Run(window, "window.clicked = ''; window.receive = (who, text) => { const n = new Notification(who, { body: text }); n.onclick = () => clicked += who; return n; }");
            await Run(window, "navigator.setAppBadge(1)");
            await Run(window, "receive('홍길동', '회의 자료 올렸습니다. 확인 부탁드려요.')");
            await Until(() => shown.Count == 1);
            Check(shown.Count == 1 && shown[0].Title == "홍길동" && shown[0].Body == "회의 자료 올렸습니다. 확인 부탁드려요.", "popup with the sender and the message");
            await Until(() => Desktop.PopupCount() == 1);
            Check(Desktop.PopupCount() == 1, "Windows has the popup");
            if (canUseDesktop)
            {
                await Task.Delay(1500);
                if (images != null) Capture(Path.Combine(images, "popup.png"));
                // It can slide in late, and then the click misses. A popup that took a click is gone from the list.
                for (var attempt = 0; attempt < 6 && !window.Visible && Desktop.PopupCount() == 1; attempt++)
                {
                    Desktop.ClickPopup();
                    await Until(() => window.Visible, seconds: 1);
                }
                await Until(() => window.Visible);
                await Task.Delay(500);
                if (!window.Visible)
                {
                    Console.WriteLine($"popups still listed after the clicks: {Desktop.PopupCount()}");
                    if (images != null) Capture(Path.Combine(images, "popup-not-opened.png"));
                }
                Check(window.Visible && Desktop.IsInFront(window), "clicking the popup brings the window to the front");
                Check(await Run(window, "clicked") == "\"홍길동\"", "and opens its conversation");
                window.Close();
            }
            await Run(window, "navigator.clearAppBadge()");
            await Run(window, "clicked = ''; receive('김철수', '첫 번째'); window.last = receive('이영희', '두 번째'); 0");
            await Until(() => shown.Count == 3);
            shown[1].Click();
            await Until(() => window.Visible);
            Check(await Run(window, "clicked") == "\"김철수\"", "an earlier popup opens its own conversation");
            var before = Desktop.PopupCount();
            await Run(window, "last.close()");
            await Until(() => Desktop.PopupCount() < before);
            Check(Desktop.PopupCount() == before - 1, "a popup goes away when Chat closes it");
            await Run(window, "navigator.serviceWorker.ready.then(r => r.showNotification('서비스 워커', { body: '본문' }))");
            await Until(() => shown.Count == 4, seconds: 4);
            Check(shown.Count == 4 && shown[3].Title == "서비스 워커", "popup from a service worker registration");

            await Run(window, "window.open('https://example.com/')");
            await Until(() => opened.Count > 0);
            Check(opened.Select(u => u.AbsoluteUri).SequenceEqual(new[] { "https://example.com/" }), "outside links go to the browser");

            await Run(window, "navigator.setAppBadge(1)");
            await Expect(app, ChatState.Unread, "unread before a download");
            await Run(window, "location.href = '/chat/file'");
            await Task.Delay(1500);
            Check(window.State == ChatState.Unread, "a download changes nothing");

            window.Core!.Navigate(new Uri(site.Start, "/signin").AbsoluteUri);
            await Expect(app, ChatState.Offline, "sign-in page is offline");
            window.Core!.Navigate(site.Start.AbsoluteUri);
            await Expect(app, ChatState.Read, "a new page starts as read");

            window.Core!.Navigate(new Uri(site.Start, "/about").AbsoluteUri);
            await Expect(app, ChatState.Offline, "page about Chat is offline");
            await Until(() => window.Core!.DocumentTitle == "/about");
            await Run(window, "window.open('/chat')");
            await Expect(app, ChatState.Read, "signing in from there loads Chat in the main window");

            site.Dispose();
            window.Core!.Reload();
            await Expect(app, ChatState.Offline, "server gone");
            site.Listen();
            await Expect(app, ChatState.Read, "recovers by itself");

            Process.GetProcessById((int)window.Core!.BrowserProcessId).Kill();
            await Expect(app, ChatState.Offline, "browser process killed");
            await Expect(app, ChatState.Read, "restarts the browser process");
        }

        private static async Task CaptureStates(ChatWindow window, string images)
        {
            await Task.Delay(700);
            Capture(Path.Combine(images, "tray-read.png"));
            await Run(window, "navigator.setAppBadge(1)");
            await Task.Delay(700);
            Capture(Path.Combine(images, "tray-unread.png"));
            await Run(window, "navigator.clearAppBadge()");
        }

        private static Task<string> Run(ChatWindow window, string script) => window.Core!.ExecuteScriptAsync(script);

        private static async Task Expect(TrayApp app, ChatState state, string name)
        {
            await Until(() => app.Window.State == state);
            var text = state == ChatState.Unread ? "있음" : state == ChatState.Read ? "없음" : "로그인";
            Check(app.Window.State == state && app.Tray.Text.Contains(text), name);
        }

        private static async Task Until(Func<bool> condition, int seconds = 15)
        {
            for (var i = 0; i < seconds * 10 && !condition(); i++) await Task.Delay(100);
        }

        private static void Check(bool ok, string name)
        {
            if (!ok) failures++;
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + name);
        }

        private static void Capture(string path)
        {
            var area = Screen.PrimaryScreen.Bounds;
            using var bitmap = new Bitmap(area.Width, area.Height);
            using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            bitmap.Save(path, ImageFormat.Png);
        }

        private static void SaveIcons(string folder)
        {
            using var sheet = new Bitmap(16 + 3 * 208, 2 * 208);
            using (var g = Graphics.FromImage(sheet))
            {
                g.FillRectangle(Brushes.White, 0, 0, sheet.Width, 208);
                g.FillRectangle(Brushes.Black, 0, 208, sheet.Width, 208);
                var x = 16;
                foreach (ChatState state in Enum.GetValues(typeof(ChatState)))
                {
                    using var large = TrayIcons.Draw(state, 144);
                    using var icon = TrayIcons.Create(state, 16);
                    foreach (var y in new[] { 16, 224 }) { g.DrawImage(large, x, y); g.DrawIcon(icon, x + 160, y); }
                    x += 208;
                }
            }
            sheet.Save(Path.Combine(folder, "icons.png"), ImageFormat.Png);
        }
    }
}
