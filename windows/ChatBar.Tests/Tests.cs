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
    /// <summary>
    /// Runs the real window and tray icon against a fake Google Chat. Usage: ChatBar.Tests.exe [image folder]
    /// "ChatBar.Tests.exe real [image folder]" checks Google's own signed-out pages instead. It needs the internet.
    /// </summary>
    internal static class Tests
    {
        private static int failures;
        private static PopupWindow? leftOpen;

        [STAThread]
        private static int Main(string[] args)
        {
            var real = args.FirstOrDefault() == "real";
            var imageFolder = args.Skip(real ? 1 : 0).FirstOrDefault();
            var images = imageFolder != null ? Directory.CreateDirectory(imageFolder).FullName : null;
            var folder = Path.Combine(Path.GetTempPath(), "ChatBarTests-" + Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(folder);
            Log.Open(folder);

            if (!real) Rules();
            if (!real && images != null) SaveIcons(images);

            new Thread(() =>
            {
                Thread.Sleep(150_000);
                Console.WriteLine("FAIL  timed out");
                Console.WriteLine($"process {RuntimeInformation.ProcessArchitecture}, Windows {RuntimeInformation.OSArchitecture}");
                try { Console.WriteLine(File.ReadAllText(Path.Combine(folder, "log.txt"))); } catch (IOException e) { Console.WriteLine(e.Message); }
                try { Console.WriteLine("WebView2 " + CoreWebView2Environment.GetAvailableBrowserVersionString()); } catch (Exception e) { Console.WriteLine(e); }
                if (images != null) Capture(Path.Combine(images, "timed-out.png"));
                Environment.Exit(1);
            }) { IsBackground = true }.Start();

            Application.EnableVisualStyles();
            var opened = new List<Uri>();
            using (var fake = real ? null : new FakeChat(48123))
            using (var app = new TrayApp((ChatSite?)fake ?? new ChatSite(), folder, opened.Add, retryMilliseconds: 1000))
            {
                _ = app.Window.Handle;
                app.Window.BeginInvoke(new Action(async () =>
                {
                    try { await (fake == null ? GooglePages(app, opened, images) : Behaviour(app, fake, opened, images)); }
                    catch (Exception e) { Check(false, "unexpected error: " + e); }
                    Menu(app, "종료").PerformClick();
                }));
                Application.Run(app);
            }
            if (leftOpen != null) Check(leftOpen.IsDisposed, "quitting closes a window that is still open");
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

            Opens From(bool chat, string? address) => NewWindows.Decide(site, chat, address == null ? null : new Uri(address));
            Check(From(chat: true, "https://www.google.com/url?q=https://example.com") == Opens.Browser, "a link in a message opens in the browser");
            Check(From(chat: true, "mailto:someone@example.com") == Opens.Browser, "a mail link opens in the mail program");
            Check(From(chat: true, "https://accounts.google.com/AddSession") == Opens.Inside, "adding an account stays inside");
            Check(From(chat: true, "https://chat.google.com/u/0/app/chat/abc") == Opens.Inside, "a conversation in its own window stays inside");
            Check(From(chat: true, "https://accounts.google.com.example.com/") == Opens.Browser, "a look-alike account page does not");
            Check(From(chat: true, null) == Opens.Inside && From(chat: true, "about:blank") == Opens.Inside, "a window without an address yet stays inside");
            Check(From(chat: true, "file:///C:/Windows/win.ini") == Opens.Nowhere && From(chat: false, "ms-settings:") == Opens.Nowhere, "other kinds of address open nowhere");
            Check(From(chat: false, "https://accounts.google.com/ServiceLogin?continue=https://chat.google.com/") == Opens.Inside, "Google's sign-in from another page stays inside");
            Check(From(chat: false, "https://login.example.ac.kr/sso") == Opens.Inside, "a school's sign-in stays inside");
            Check(From(chat: false, "https://support.google.com/accounts") == Opens.Inside, "so does help while signing in");
            Check(From(chat: false, "mailto:someone@example.com") == Opens.Browser, "a mail link while signing in opens in the mail program");
        }

        private static async Task Behaviour(TrayApp app, FakeChat site, List<Uri> opened, string? images)
        {
            var window = app.Window;
            Check(window.State == ChatState.Offline, "starts offline");
            await app.StartAsync(hidden: true);
            await Expect(app, ChatState.Read, "loads while hidden");
            Check(!window.Visible, "window stays hidden at sign-in");
            Desktop.ShowInTaskbar();

            var autostart = Menu(app, "Windows 시작 시 자동 실행");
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
            await Until(() => Run(window, "document.querySelector('iframe').contentDocument.title === '/chat/frame'"));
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
                Desktop.ClickPopup();
                await Until(() => window.Visible);
                await Task.Delay(500);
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

            await SigningIn(app, site, opened);

            site.Dispose();
            window.Core!.Reload();
            await Expect(app, ChatState.Offline, "server gone");
            site.Listen();
            await Expect(app, ChatState.Read, "recovers by itself");

            await Run(window, "window.open('/signin'); 0");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            var doomed = window.Popups.FirstOrDefault();
            Process.GetProcessById((int)window.Core!.BrowserProcessId).Kill();
            await Expect(app, ChatState.Offline, "browser process killed");
            await Expect(app, ChatState.Read, "restarts the browser process");
            Check(doomed != null && doomed.IsDisposed && window.Popups.Count == 0, "and closes the windows that died with it");

            await Until(() => Run(window, "document.readyState === 'complete'"), seconds: 5);
            await Run(window, "window.open('/signin'); 0");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            leftOpen = window.Popups.FirstOrDefault();
            Check(leftOpen != null, "a window opens after the restart");
        }

        private static ToolStripItem Menu(TrayApp app, string text) =>
            app.Tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(item => item.Text == text);

        /// <summary>Sign-in pages open windows. Whatever they open, the main window has to end up on Chat.</summary>
        private static async Task SigningIn(TrayApp app, FakeChat site, List<Uri> opened)
        {
            var window = app.Window;
            string Address(string path) => new Uri(site.Start, path).AbsoluteUri;
            async Task SignedOutAt(string path)
            {
                window.Core!.Navigate(Address(path));
                await Until(() => window.State == ChatState.Offline && Where(window.Core) == path, seconds: 5);
            }
            opened.Clear();
            // The download above left WebView2's own download list open. Nothing else of its own may show.
            window.Core!.CloseDefaultDownloadDialog();
            Check(await NoBrowserWindows(window), "WebView2 shows no window of its own to begin with");

            // Google's page about Chat: its sign-in link opens a new window.
            await SignedOutAt("/landing");
            Check(window.State == ChatState.Offline, "a page about Chat is offline");
            window.Close();
            await Run(window, "document.querySelector('#login').click()");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            Check(window.Popups.Count == 1, "a sign-in link that opens a new window opens one of Chat Bar's own");
            Check(await NoBrowserWindows(window), "and none that WebView2 made by itself");
            if (window.Popups.Count == 1)
            {
                var popup = window.Popups[0];
                await Until(() => Where(popup.Core) == "/signin", seconds: 5);
                Check(popup.Visible && popup.Text == "/signin", "showing the sign-in page");
                await popup.Core!.ExecuteScriptAsync("document.querySelector('#next').click()");
            }
            await Until(() => window.State == ChatState.Read, seconds: 5);
            Check(window.State == ChatState.Read && Where(window.Core) == "/chat", "signing in there turns the icon green");
            await Until(() => window.Popups.Count == 0 && window.Visible, seconds: 5);
            Check(window.Popups.Count == 0 && window.Visible, "and leaves the main window open on Chat");

            // A school or company account: the sign-in page opens another site, which reports back.
            await SignedOutAt("/signin");
            await Run(window, "document.querySelector('#sso').click()");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            Check(window.Popups.Count == 1 && opened.Count == 0, "a sign-in window on another site stays in Chat Bar");
            if (window.Popups.Count == 1)
            {
                var popup = window.Popups[0];
                await Until(() => Where(popup.Core) == "/sso", seconds: 5);
                await popup.Core!.ExecuteScriptAsync("document.querySelector('#done').click()");
            }
            await Until(() => window.State == ChatState.Read, seconds: 5);
            Check(window.State == ChatState.Read, "it can report back to the page that opened it");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "and close itself");

            // Sign-in that ends inside the window it opened.
            await SignedOutAt("/signin");
            await Run(window, "window.open('/sso'); 0");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            if (window.Popups.Count == 1)
            {
                var popup = window.Popups[0];
                await Until(() => Where(popup.Core) == "/sso", seconds: 5);
                await popup.Core!.ExecuteScriptAsync("location.href = '/chat'");
            }
            await Until(() => window.State == ChatState.Read, seconds: 5);
            Check(window.State == ChatState.Read && Where(window.Core) == "/chat", "signing in inside another window brings the main window to Chat");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0, "and closes that window");
            Check(opened.Count == 0, "nothing went to the browser while signing in");

            // Signed in: windows that Chat needs stay inside, links still leave.
            window.Core!.Navigate(Address("/chat"));
            await Until(() => window.State == ChatState.Read && Where(window.Core) == "/chat", seconds: 5);
            await Run(window, "window.account = window.open('/signin'); 0");
            await Until(() => window.Popups.Count == 1, seconds: 5);
            Check(window.Popups.Count == 1 && opened.Count == 0, "an account window opens inside Chat Bar");
            if (window.Popups.Count == 1)
            {
                var popup = window.Popups[0];
                await Until(() => Where(popup.Core) == "/signin", seconds: 5);
                Check(await popup.Core!.ExecuteScriptAsync("opener !== null") == "true", "and can talk to Chat");
                await popup.Core.ExecuteScriptAsync("document.querySelector('#next').click()");
                await Until(() => Where(popup.Core) == "/chat", seconds: 5);
                await Task.Delay(500);
                Check(window.Popups.Count == 1 && Where(window.Core) == "/chat", "a second Chat window stays open");
            }
            await Run(window, "account.close()");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0, "Chat can close the window it opened");

            await Run(window, "const later = window.open(''); later.location = 'https://example.com/later'; 0");
            await Until(() => opened.Count == 1, seconds: 5);
            Check(opened.Select(u => u.AbsoluteUri).SequenceEqual(new[] { "https://example.com/later" }), "a blank window that turns into a link goes to the browser");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "and leaves no empty window");
            Check(window.State == ChatState.Read, "Chat stays as it was");
            opened.Clear();

            // Stuck on some other page: the menu leads back.
            await SignedOutAt("/landing");
            Menu(app, "새로 고침").PerformClick();
            await Until(() => window.State == ChatState.Read, seconds: 5);
            Check(window.State == ChatState.Read && Where(window.Core) == "/chat", "the menu brings a stray page back to Chat");
        }

        /// <summary>Google's signed-out pages, without signing in: where the sign-in link on the page about Chat ends up.</summary>
        private static async Task GooglePages(TrayApp app, List<Uri> opened, string? images)
        {
            var window = app.Window;
            string Now() => $"main={Host(window.Core)}{Where(window.Core)} state={window.State} popups={window.Popups.Count} browser windows={Desktop.BrowserWindows(window)} sent to browser={opened.Count}";
            async Task Settle()
            {
                var last = "";
                for (var same = 0; same < 6;)
                {
                    await Task.Delay(500);
                    var now = window.Core!.Source + await Run(window, "document.readyState");
                    same = now == last && now.EndsWith("\"complete\"") ? same + 1 : 0;
                    last = now;
                }
            }
            const string newWindowLinks = "JSON.stringify([...document.querySelectorAll('a[target=_blank]')].map(a => a.host + a.pathname + ' ' + a.textContent.trim().slice(0, 20)))";

            await app.StartAsync(hidden: false);
            await Settle();
            Console.WriteLine("start: " + Now());
            Check(window.State == ChatState.Offline, "signed out is offline");
            Console.WriteLine("links that open a window: " + await Run(window, newWindowLinks));
            if (images != null) Capture(Path.Combine(images, "google-start.png"));

            window.Core!.Navigate("https://workspace.google.com/products/chat/");
            await Settle();
            Console.WriteLine("page about Chat: " + Now());
            const string signIn = "[...document.querySelectorAll('a[target=_blank]')].filter(a => a.host === 'accounts.google.com')";
            Console.WriteLine("sign-in links that open a window: " + await Run(window, signIn + ".length"));
            if (images != null) Capture(Path.Combine(images, "google-about-chat.png"));
            await Run(window, signIn + "[0].click()");
            await Task.Delay(3000);
            await Settle();
            Console.WriteLine("after its sign-in link: " + Now());
            if (images != null) Capture(Path.Combine(images, "google-after-sign-in-link.png"));
            var popup = window.Popups.FirstOrDefault();
            Check(window.Popups.Count == 1 && Host(popup?.Core) == "accounts.google.com", "the sign-in link on Google's page about Chat opens Google's sign-in in a window of Chat Bar's own");
            Check(Desktop.BrowserWindows(window) == 0 && opened.Count == 0, "and nowhere else");
            Console.WriteLine("its window: " + Host(popup?.Core) + Where(popup?.Core) + " \"" + popup?.Text + "\"");
        }

        private static async Task<bool> NoBrowserWindows(ChatWindow window)
        {
            await Until(() => Desktop.BrowserWindows(window) == 0, seconds: 3);
            var names = Desktop.BrowserWindowNames(window);
            if (names.Count > 0) Console.WriteLine("      windows of the browser process: " + string.Join(", ", names));
            return names.Count == 0;
        }

        private static string Host(CoreWebView2? core) =>
            Uri.TryCreate(core?.Source, UriKind.Absolute, out var uri) ? uri.Host : "";

        private static string Where(CoreWebView2? core) =>
            Uri.TryCreate(core?.Source, UriKind.Absolute, out var uri) ? uri.AbsolutePath : "";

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

        /// <summary>Waits for a script to answer true.</summary>
        private static async Task Until(Func<Task<string>> script, int seconds = 15)
        {
            for (var i = 0; i < seconds * 10 && await script() != "true"; i++) await Task.Delay(100);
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
