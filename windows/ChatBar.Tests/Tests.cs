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
        private static int unhandled;
        private static bool failOpening;
        private static int browserProcess;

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
            // An error that escapes Chat Bar's own code would put up a dialog on a real PC. Here it fails the run.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => { unhandled++; Check(false, "unhandled error: " + e.Exception); };
            var opened = new List<Uri>();
            void Open(Uri uri)
            {
                opened.Add(uri);
                if (failOpening) throw new System.ComponentModel.Win32Exception(1155);
            }
            var google = new ChatSite();
            using (var fake = real ? null : new FakeChat(48123))
            using (var app = new TrayApp((ChatSite?)fake ?? google, folder, Open, retryMilliseconds: 1000))
            {
                _ = app.Window.Handle;
                app.Window.BeginInvoke(new Action(async () =>
                {
                    try { await (fake == null ? GooglePages(app, google, opened, images) : Behaviour(app, fake, opened, images)); }
                    catch (Exception e) { Check(false, "unexpected error: " + e); }
                    Menu(app, "종료").PerformClick();
                }));
                Application.Run(app);
            }
            if (browserProcess != 0)
            {
                bool gone;
                try { using var process = Process.GetProcessById(browserProcess); gone = process.WaitForExit(20_000); }
                catch (ArgumentException) { gone = true; }
                Check(gone, "quitting with a window still open leaves no browser process behind");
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
            Check(From(chat: true, "blob:https://chat.google.com/0b6c1f0e-1111-2222-3333-444455556666") == Opens.Inside, "a file that Chat made itself stays inside");

            Check(Log.Place(new Uri("https://chat.google.com/u/0/app/chat/AAAAconversation?cls=7")) == "chat.google.com/u", "the log names a site and the first part of the path");
            Check(Log.Place(new Uri("https://accounts.google.com/v3/signin/identifier?continue=https://chat.google.com/&Email=someone")) == "accounts.google.com/v3", "and nothing typed into a sign-in address");
            Check(Log.Place(new Uri("about:blank")) == "about:" && Log.Place(new Uri("https://login.example.ac.kr/")) == "login.example.ac.kr/", "also for addresses without a path");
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

            await SigningIn(app, site, opened, () => shown.Count);

            site.Dispose();
            window.Core!.Reload();
            await Expect(app, ChatState.Offline, "server gone");
            site.Listen();
            await Expect(app, ChatState.Read, "recovers by itself");

            await At(window, "/chat");
            await Run(window, "window.open('/signin'); 0");
            await Until(() => window.Popups.Count == 1 && window.Popups[0].Visible, seconds: 5);
            var doomed = window.Popups.FirstOrDefault();
            Process.GetProcessById((int)window.Core!.BrowserProcessId).Kill();
            await Expect(app, ChatState.Offline, "browser process killed");
            await Expect(app, ChatState.Read, "restarts the browser process");
            Check(doomed != null && doomed.IsDisposed && window.Popups.Count == 0, "and closes the windows that died with it");

            await At(window, "/chat");
            await Run(window, "window.open('/signin'); 0");
            await Until(() => window.Popups.Count == 1 && window.Popups[0].Visible, seconds: 5);
            Check(window.Popups.Count == 1 && window.Popups[0].Visible, "a window opens after the restart");
            browserProcess = (int)window.Core!.BrowserProcessId;
        }

        private static ToolStripItem Menu(TrayApp app, string text) =>
            app.Tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(item => item.Text == text);

        /// <summary>Sign-in pages open windows. Whatever they open, the main window has to end up on Chat.</summary>
        private static async Task SigningIn(TrayApp app, FakeChat site, List<Uri> opened, Func<int> notified)
        {
            var window = app.Window;
            string Address(string path) => new Uri(site.Start, path).AbsoluteUri;
            async Task<PopupWindow?> Opened(int count = 1)
            {
                await Until(() => window.Popups.Count == count, seconds: 5);
                return window.Popups.Count == count ? window.Popups[count - 1] : null;
            }
            async Task Go(string path, ChatState state)
            {
                window.Core!.Navigate(Address(path));
                await At(window, path);
                await Until(() => window.State == state, seconds: 5);
            }
            async Task SignOut()
            {
                site.SignedOut = true;
                window.Core!.CookieManager.DeleteAllCookies();
                window.Core.Navigate(site.Start.AbsoluteUri);
                await At(window, "/landing");
                await Until(() => window.State == ChatState.Offline, seconds: 5);
            }
            async Task<PopupWindow?> SignInWindow()
            {
                await Run(window, "document.querySelector('#login').click()");
                var popup = await Opened();
                if (popup != null) await At(popup, "/signin");
                return popup;
            }
            async Task<bool> OnChat()
            {
                await Until(() => window.State == ChatState.Read, seconds: 8);
                return window.State == ChatState.Read && Where(window.Core) == "/chat";
            }
            opened.Clear();
            // The download above left WebView2's own download list open. Nothing else of its own may show.
            window.Core!.CloseDefaultDownloadDialog();
            Check(await NoBrowserWindows(window), "WebView2 shows no window of its own to begin with");

            // Signed out, Chat leads to Google's page about it. The sign-in link there opens a new window.
            await SignOut();
            Check(window.State == ChatState.Offline && Where(window.Core) == "/landing", "signed out, Chat leads to a page about it, which is offline");
            var loads = 0;
            window.Core.NavigationCompleted += (_, _) => loads++;
            await Task.Delay(300);
            loads = 0;
            Menu(app, "새로 고침").PerformClick();
            await Until(() => loads > 0, seconds: 5);
            await At(window, "/landing");
            Check(loads > 0 && window.State == ChatState.Offline, "loading Chat again does not sign in");
            window.Close();
            var signIn = await SignInWindow();
            Check(signIn != null, "a sign-in link that opens a new window opens one of Chat Bar's own");
            Check(await NoBrowserWindows(window), "and none that WebView2 made by itself");
            if (signIn != null)
            {
                Check(signIn.Visible && signIn.Text == "/signin" && !signIn.FromChat, "showing the sign-in page");
                // Asking for Chat is not signing in: without the cookie the window is sent away again.
                await signIn.Core!.ExecuteScriptAsync("location.href = '/chat'");
                await At(signIn, "/landing");
                await Task.Delay(300);
                Check(window.Popups.Count == 1 && window.State == ChatState.Offline && Where(window.Core) == "/landing", "a window that Chat sends away has not signed in");
                await signIn.Core.ExecuteScriptAsync("location.href = '/signin'");
                await At(signIn, "/signin");
                await signIn.Core.ExecuteScriptAsync("document.querySelector('#next').click()");
            }
            Check(await OnChat(), "signing in there signs the main window in and turns the icon green");
            await Until(() => window.Popups.Count == 0 && window.Visible, seconds: 5);
            Check(window.Popups.Count == 0 && window.Visible, "and leaves the main window open on Chat");

            // After the password Google asks about passkeys and recovery. Closing the window there is still signing in.
            await SignOut();
            signIn = await SignInWindow();
            if (signIn != null)
            {
                await signIn.Core!.ExecuteScriptAsync("location.href = '/passkey'");
                await At(signIn, "/passkey");
                signIn.Close();
            }
            Check(signIn != null && await OnChat(), "closing the sign-in window once signed in brings the main window to Chat too");

            // A school or company account: the sign-in window opens the school's site in one more window.
            await SignOut();
            signIn = await SignInWindow();
            if (signIn != null)
            {
                await signIn.Core!.ExecuteScriptAsync("document.querySelector('#sso').click()");
                var school = await Opened(2);
                Check(school != null && opened.Count == 0, "a window that a sign-in window opens is Chat Bar's own as well");
                Check(await NoBrowserWindows(window), "and again none that WebView2 made by itself");
                if (school != null)
                {
                    await At(school, "/sso");
                    await school.Core!.ExecuteScriptAsync("document.querySelector('#done').click()");
                }
            }
            Check(await OnChat(), "it reports back to the sign-in window, and the main window ends up on Chat");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "with both windows closed");

            // Other windows opened on the way are closed with the one that signed in.
            await SignOut();
            await Run(window, "document.querySelector('#help').click()");
            var help = await Opened();
            signIn = null;
            if (help != null)
            {
                await At(help, "/help");
                await Run(window, "document.querySelector('#login').click()");
                signIn = await Opened(2);
            }
            if (signIn != null)
            {
                await At(signIn, "/signin");
                await signIn.Core!.ExecuteScriptAsync("document.querySelector('#next').click()");
            }
            Check(signIn != null && await OnChat(), "signing in with a help window open works the same");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0, "and closes the help window as well");
            site.SignedOut = false;

            // The sign-in page in the main window opens the school's site, which reports back to it.
            await Go("/signin", ChatState.Offline);
            await Run(window, "document.querySelector('#sso').click()");
            var sso = await Opened();
            Check(sso != null && opened.Count == 0, "a sign-in window on another site stays in Chat Bar");
            if (sso != null)
            {
                await At(sso, "/sso");
                await sso.Core!.ExecuteScriptAsync("document.querySelector('#done').click()");
            }
            Check(await OnChat(), "it can report back to the page that opened it");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "and close itself");

            // Sign-in that ends inside the window it opened.
            await Go("/signin", ChatState.Offline);
            await Run(window, "window.open('/sso'); 0");
            sso = await Opened();
            if (sso != null)
            {
                await At(sso, "/sso");
                await sso.Core!.ExecuteScriptAsync("location.href = '/chat'");
            }
            Check(sso != null && await OnChat(), "signing in inside another window brings the main window to Chat");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0, "and closes that window");
            Check(opened.Count == 0, "nothing went to the browser while signing in");

            // A sign-in page in the main window may be half filled in. Closing some other window leaves it alone.
            await Go("/signin", ChatState.Offline);
            await Run(window, "window.typed = 1; window.open('/signin', 'terms', 'width=5,height=4000000000'); 0");
            var terms = await Opened();
            if (terms != null)
            {
                await At(terms, "/signin");
                var screen = Screen.PrimaryScreen.WorkingArea;
                Console.WriteLine($"      asked for 5 by 4000000000, got {terms.Width} by {terms.Height} on a screen of {screen.Width} by {screen.Height}");
                Check(terms.Width >= terms.MinimumSize.Width && terms.Height <= screen.Height, "a window asked for at an absurd size still fits the screen");
                terms.Close();
            }
            await Until(() => window.Popups.Count == 0, seconds: 5);
            await Task.Delay(700);
            Check(terms != null && await Run(window, "window.typed") == "1" && window.State == ChatState.Offline, "closing a window leaves a sign-in page in the main window as it was");

            // The main window has gone on to the school's page by itself. Closing the sign-in window leaves that too.
            await Go("/landing", ChatState.Offline);
            signIn = await SignInWindow();
            await Go("/sso", ChatState.Offline);
            await Run(window, "window.typed = 1");
            signIn?.Close();
            await Until(() => window.Popups.Count == 0, seconds: 5);
            await Task.Delay(700);
            Check(signIn != null && await Run(window, "window.typed") == "1" && Where(window.Core) == "/sso", "and a page that the main window went on to by itself");

            // A window that opens the next one and closes itself.
            await Run(window, "window.open('/hop'); 0");
            await Until(() => window.Popups.Count == 1 && Where(window.Popups[0].Core) == "/sso", seconds: 8);
            var next = window.Popups.FirstOrDefault();
            Check(window.Popups.Count == 1 && next != null && await At(next, "/sso") && next.Visible, "a window that opens the next one and closes itself leaves the next one open");
            foreach (var left in window.Popups.ToArray()) left.Close();
            await Until(() => window.Popups.Count == 0, seconds: 5);

            // A window that is closed again at once.
            await Run(window, "window.open('').close(); 0");
            await Task.Delay(1500);
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "a window that its opener closes at once does not stay");
            foreach (var left in window.Popups.ToArray()) left.Close();

            // Signed in: windows that Chat needs stay inside, links still leave.
            await Go("/chat", ChatState.Read);
            var toasts = notified();
            await Run(window, "window.account = window.open('/signin'); 0");
            var account = await Opened();
            Check(account != null && opened.Count == 0, "an account window opens inside Chat Bar");
            if (account != null)
            {
                await At(account, "/signin");
                Check(account.FromChat && await account.Core!.ExecuteScriptAsync("opener !== null") == "true", "and can talk to Chat");
                await account.Core!.ExecuteScriptAsync("document.querySelector('#next').click()");
                Check(await At(account, "/chat"), "it can go on to Chat");
                await Task.Delay(500);
                Check(window.Popups.Count == 1 && Where(window.Core) == "/chat" && window.State == ChatState.Read, "a second Chat window stays open");
                await account.Core.ExecuteScriptAsync("window.open('https://example.com/second'); 0");
                await Until(() => opened.Count == 1, seconds: 5);
                Check(opened.Select(u => u.AbsoluteUri).SequenceEqual(new[] { "https://example.com/second" }) && window.Popups.Count == 1, "a link in a second Chat window goes to the browser");
                opened.Clear();
                await account.Core.ExecuteScriptAsync("new Notification('둘째 창', { body: '본문' }); 0");
                await Task.Delay(700);
                Check(notified() == toasts && await NoBrowserWindows(window), "a second Chat window shows no popups of its own");
            }
            await Run(window, "account.close()");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0, "Chat can close the window it opened");

            // The main window gets signed out while a second Chat window is open.
            await Run(window, "window.open('/chat'); 0");
            var second = await Opened();
            if (second != null)
            {
                await At(second, "/chat");
                await Go("/signin", ChatState.Offline);
                await second.Core!.ExecuteScriptAsync("location.reload()");
            }
            Check(second != null && await OnChat(), "Chat loading in a second window brings the main window back to Chat");
            await Task.Delay(300);
            Check(window.Popups.Count == 1, "and that window stays open");
            if (second != null && !second.IsDisposed) await second.Core!.ExecuteScriptAsync("window.close()");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            await At(window, "/chat");

            await Run(window, "const later = window.open(''); later.location = '/outside'; 0");
            await Until(() => opened.Count == 1, seconds: 5);
            Check(opened.Select(u => u.AbsoluteUri).SequenceEqual(new[] { Address("/outside") }), "a blank window that turns into a link goes to the browser");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(window.Popups.Count == 0 && await NoBrowserWindows(window), "and leaves no empty window");
            Check(window.State == ChatState.Read, "Chat stays as it was");
            opened.Clear();

            await Run(window, "window.slow = window.open(''); 0");
            var slow = await Opened();
            if (slow != null)
            {
                await Until(() => slow.Visible && slow.Core != null, seconds: 5);
                await Task.Delay(700);
            }
            await Run(window, "slow.location = '/outside-later'; 0");
            await Until(() => opened.Count == 1, seconds: 5);
            await Until(() => window.Popups.Count == 0, seconds: 5);
            Check(opened.Count == 1 && window.Popups.Count == 0, "the same for a window that waited before it got its link");
            opened.Clear();

            // A window that Chat opens empty and fills in itself still speaks for Chat.
            await Run(window, "window.blank = window.open(''); 0");
            var blank = await Opened();
            if (blank != null)
            {
                await Until(() => blank.Visible && blank.Core != null, seconds: 5);
                await blank.Core!.ExecuteScriptAsync("window.open('https://example.com/from-blank'); 0");
                await Until(() => opened.Count == 1, seconds: 5);
                await Task.Delay(300);
            }
            Check(blank != null && opened.Count == 1 && window.Popups.Count == 1, "a link in a window that Chat opened empty goes to the browser too");
            await Run(window, "blank.close()");
            await Until(() => window.Popups.Count == 0, seconds: 5);
            opened.Clear();

            // No program for a link: nothing opens, and nothing breaks.
            failOpening = true;
            await Run(window, "window.open('https://example.com/no-program'); 0");
            await Until(() => opened.Count == 1, seconds: 5);
            await Task.Delay(300);
            failOpening = false;
            Check(opened.Count == 1 && unhandled == 0 && window.State == ChatState.Read, "a link that nothing can open is passed over");
            opened.Clear();

            // Stuck on some other page: the menu leads back.
            await Go("/landing", ChatState.Offline);
            Menu(app, "새로 고침").PerformClick();
            Check(await OnChat(), "the menu brings a stray page back to Chat");
        }

        /// <summary>Google's signed-out pages, without signing in: where the sign-in link on the page about Chat ends up.</summary>
        private static async Task GooglePages(TrayApp app, ChatSite site, List<Uri> opened, string? images)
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
            Console.WriteLine("sign-in links that open a window: " + await Run(window, signIn + ".length")
                + ", on screen at this width: " + await Run(window, signIn + ".filter(a => a.getClientRects().length > 0).length"));
            // The main window follows a sign-in window once that window gets to Chat. Without an account
            // this is as far as it can be checked: where the link says it goes on to after signing in.
            var onward = (await Run(window, "(() => { try { const u = new URL(new URL(" + signIn + "[0].href).searchParams.get('continue')); return u.origin + u.pathname; } catch (e) { return ''; } })()")).Trim('"');
            Console.WriteLine("it goes on to: " + onward);
            Check(Uri.TryCreate(onward, UriKind.Absolute, out var after) && site.IsChatPage(after), "the sign-in link on Google's page about Chat goes on to Chat once signed in");
            if (images != null) Capture(Path.Combine(images, "google-about-chat.png"));
            await Run(window, signIn + "[0].click()");
            await Task.Delay(3000);
            await Settle();
            Console.WriteLine("after its sign-in link: " + Now());
            if (images != null) Capture(Path.Combine(images, "google-after-sign-in-link.png"));
            var popup = window.Popups.FirstOrDefault();
            Check(window.Popups.Count == 1 && Host(popup?.Core) == "accounts.google.com", "it opens Google's sign-in in a window of Chat Bar's own");
            Check(popup?.Core != null && await popup.Core.ExecuteScriptAsync("document.querySelector('input') !== null") == "true", "with the form to sign in");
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

        /// <summary>Waits until a page has loaded at this path, so that its elements and scripts are there.</summary>
        private static async Task<bool> At(Func<CoreWebView2?> core, string path)
        {
            for (var i = 0; i < 80; i++)
            {
                try
                {
                    var now = core();
                    if (now != null && await now.ExecuteScriptAsync($"location.pathname === '{path}' && document.readyState === 'complete'") == "true") return true;
                }
                catch (Exception e) when (e is InvalidOperationException || e is COMException || e is ObjectDisposedException) { }
                await Task.Delay(100);
            }
            return false;
        }

        private static Task<bool> At(ChatWindow window, string path) => At(() => window.Core, path);
        private static Task<bool> At(PopupWindow popup, string path) => At(() => popup.Core, path);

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
