using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ChatBar
{
    /// <summary>
    /// The Google Chat window. Closing it only hides it, and the page keeps running,
    /// so new messages still arrive.
    /// </summary>
    internal sealed class ChatWindow : Form
    {
        private readonly ChatSite site;
        private readonly string dataFolder;
        private readonly Action<Uri> openExternal;
        private readonly UnreadTracker unread = new UnreadTracker();
        private readonly Timer retry;
        private readonly List<PopupWindow> popups = new List<PopupWindow>();
        private WebView2? webView;
        private bool pageLoaded;
        private int pagesShown;
        private bool quitting;
        private bool restarting;
        private bool closingPopups;

        public ChatWindow(ChatSite site, string dataFolder, Action<Uri> openExternal, int retryMilliseconds)
        {
            this.site = site;
            this.dataFolder = dataFolder;
            // A PC with no program for a link must not take Chat Bar down with it.
            this.openExternal = uri =>
            {
                try { openExternal(uri); }
                catch (Exception error) { Log.Write($"link not opened: {error.GetType().Name}"); }
            };

            Text = "Chat Bar";
            using (var icon = Resource("ChatBar.ico")) Icon = new Icon(icon);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            var scale = DeviceDpi / 96f;
            var screen = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size((int)(480 * scale), (int)(400 * scale));
            Size = new Size(Math.Min((int)(1100 * scale), screen.Width), Math.Min((int)(780 * scale), screen.Height));
            LoadBounds();

            // Chat Bar can start before the network is up, so keep trying after an error page.
            retry = new Timer { Interval = retryMilliseconds };
            retry.Tick += (_, _) => { retry.Stop(); Reload(); };
        }

        public ChatState State { get; private set; } = ChatState.Offline;
        public event Action? StateChanged;
        public event Action<ChatNotification>? Notified;

        internal CoreWebView2? Core => webView?.CoreWebView2;

        /// <summary>Windows that pages asked for.</summary>
        internal IReadOnlyList<PopupWindow> Popups => popups;

        /// <summary>Loads Google Chat. Works while the window is hidden.</summary>
        public async Task LoadAsync()
        {
            _ = Handle;
            var options = new CoreWebView2EnvironmentOptions { Language = CultureInfo.CurrentUICulture.Name };
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(dataFolder, "WebView2"), options);
            Log.Write($"Chat Bar {Application.ProductVersion}, WebView2 {environment.BrowserVersionString}");

            var view = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(view);
            webView = view;
            _ = view.Handle;
            await view.EnsureCoreWebView2Async(environment);
            view.KeyDown += OnKeyDown;

            var core = view.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.ContentLoading += OnContentLoading;
            core.SourceChanged += (_, _) => UpdateState();
            core.DocumentTitleChanged += (_, _) => { unread.Title = core.DocumentTitle; UpdateState(); };
            core.FaviconChanged += (_, _) => { unread.Favicon = core.FaviconUri; UpdateState(); };
            core.WebMessageReceived += OnMessage;
            core.FrameCreated += (_, e) => e.Frame.WebMessageReceived += OnMessage;
            core.NotificationReceived += OnNotificationReceived;
            core.NewWindowRequested += OnNewWindowRequested;
            core.ProcessFailed += OnProcessFailed;
            foreach (var origin in site.NotificationOrigins)
                await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, origin, CoreWebView2PermissionState.Allow);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(BridgeScript());
            core.Navigate(site.Start.AbsoluteUri);
        }

        public void ShowWindow()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
            webView?.Focus();
        }

        /// <summary>Back to Chat from wherever the window ended up.</summary>
        public void Reload()
        {
            if (restarting) return;
            // The browser part can be gone for a moment before its restart begins.
            try { Core?.Navigate(site.Start.AbsoluteUri); }
            catch (Exception error) when (error is InvalidOperationException || error is COMException) { Log.Write($"not reloaded: {error.GetType().Name}"); }
        }

        public void HideWindow()
        {
            SaveBounds();
            Hide();
        }

        public void Quit()
        {
            quitting = true;
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ClosePopups();
            base.OnFormClosed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!quitting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideWindow();
                return;
            }
            SaveBounds();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) retry.Dispose();
            base.Dispose(disposing);
        }

        // Page

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyData != (Keys.Control | Keys.W)) return;
            e.Handled = true;
            HideWindow();
        }

        /// <summary>
        /// A new page has replaced the old one. Navigation events would be wrong here:
        /// they also fire for downloads, which leave Chat open.
        /// </summary>
        private void OnContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
        {
            unread.Reset();
            pagesShown++;
            pageLoaded = !e.IsErrorPage;
            if (e.IsErrorPage) { Log.Write("page failed to load"); retry.Start(); } else retry.Stop();
            if (pageLoaded && Uri.TryCreate(Core?.Source, UriKind.Absolute, out var page)) Log.Write($"page: {Log.Place(page)}");
            UpdateState();
        }

        private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source) || !site.IsChatPage(source)) return;
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; }

            if (message == "worker notification") Log.Write(message);
            const string prefix = "badge:";
            if (message.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(message.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                unread.Badge = count;
                UpdateState();
            }
        }

        private void OnNotificationReceived(object? sender, CoreWebView2NotificationReceivedEventArgs e)
        {
            if (!site.NotificationOrigins.Contains(e.SenderOrigin.TrimEnd('/'))) return;
            e.Handled = true;
            var source = e.Notification;
            var notification = new ChatNotification(source.Title, source.Body, source.IsSilent, () =>
            {
                ShowWindow();
                // Chat opens the conversation. The page may have been reloaded since then.
                try { source.ReportClicked(); }
                catch (Exception error) { Log.Write($"click not reported: {error.Message}"); }
            });
            source.CloseRequested += (_, _) => notification.Close();
            source.ReportShown();
            Notified?.Invoke(notification);
        }

        /// <summary>
        /// A page asks for a new window. Left alone, WebView2 opens one of its own that Chat Bar
        /// cannot see or steer: signing in there leaves the main window signed out.
        /// </summary>
        private async void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            var opener = (CoreWebView2)sender!;
            var asker = popups.FirstOrDefault(window => window.Core == opener);
            Uri.TryCreate(opener.Source, UriKind.Absolute, out var asking);
            // A window that Chat opened empty and filled in itself, or one showing a file that Chat made,
            // has no address of its own and still speaks for Chat.
            var fromChat = asker != null && (!asker.HasAddress || asking?.Scheme == "blob") ? asker.FromChat : asking != null && site.IsChatPage(asking);
            Uri.TryCreate(e.Uri, UriKind.Absolute, out var target);
            var opens = target == null && !string.IsNullOrEmpty(e.Uri) ? Opens.Nowhere : NewWindows.Decide(site, fromChat, target);
            // Only pages on the way to signing in are named: a link in a message is nobody's business.
            Log.Write($"window from {(fromChat ? "Chat" : Log.Place(asking ?? site.Start))} -> {opens}{(opens == Opens.Inside && target != null ? " " + Log.Place(target) : "")}");
            if (opens != Opens.Inside)
            {
                e.Handled = true;
                if (opens == Opens.Browser) openExternal(target!);
                return;
            }

            var popup = new PopupWindow(site, openExternal, fromChat, target, Icon, e.WindowFeatures);
            var mainPage = pagesShown;
            popup.ReachedChat += OnPopupReachedChat;
            popup.FormClosed += (_, _) => OnPopupClosed(popup, mainPage);
            // Listed before it is ready, so that quitting or a restart closes it all the same.
            popups.Add(popup);
            // A window that opens the next one and closes itself has to last until the next one is handed over.
            asker?.Hold();
            // The page that asked waits until the window exists, and then gets it as the one it opened.
            var deferral = e.GetDeferral();
            try
            {
                // It has to come from the same environment as the page that asked, and must not load anything itself.
                var core = await popup.LoadAsync(opener.Environment, OnNewWindowRequested);
                if (quitting || IsDisposed || popup.IsDisposed || !IsOpen(opener)) throw new OperationCanceledException();
                e.NewWindow = core;
                e.Handled = true;
                popup.Show();
                popup.Activate();
            }
            catch (Exception error)
            {
                Log.Write($"window not opened: {error.GetType().Name}");
                popups.Remove(popup);
                popup.Dispose();
                // The page that asked may be gone by now, and then there is nobody left to tell.
                try { e.Handled = true; } catch (Exception) { }
            }
            finally
            {
                try { deferral.Complete(); } catch (Exception) { }
                asker?.Release();
            }
        }

        /// <summary>The main window's page or one of the open windows, and not one that has closed since.</summary>
        private bool IsOpen(CoreWebView2 core) => !restarting && (core == Core || popups.Any(window => window.Core == core));

        /// <summary>
        /// Signing in ended in a window of its own. The main window is still on the page it was
        /// left on, so bring it to Chat, which now opens signed in.
        /// </summary>
        private void OnPopupReachedChat(PopupWindow popup)
        {
            if (State != ChatState.Offline || restarting) return;
            Log.Write("signed in from a window");
            Reload();
            // A second Chat window stays. Windows opened on the way to signing in have done their work.
            if (popup.FromChat) return;
            foreach (var window in popups.ToArray())
                if (!window.FromChat) window.Dismiss();
            ShowWindow();
        }

        /// <summary>
        /// After the password Google asks about passkeys and recovery. Someone who closes the window
        /// there has signed in, and the main window is still on the page it was left on.
        /// </summary>
        /// <param name="mainPage">The count of pages in the main window when the popup was asked for.</param>
        private void OnPopupClosed(PopupWindow popup, int mainPage)
        {
            popups.Remove(popup);
            if (quitting || restarting || closingPopups || popup.Dismissed || popup.FromChat || !popup.SawSignIn) return;
            if (State != ChatState.Offline || !pageLoaded) return;
            // The main window has gone on by itself since, to a school's sign-in page perhaps. What is typed there stays.
            if (pagesShown != mainPage) return;
            Uri? page;
            try { Uri.TryCreate(Core?.Source, UriKind.Absolute, out page); }
            catch (Exception error) when (error is InvalidOperationException || error is COMException) { return; }
            // A sign-in page in the main window may be half filled in. Leave that one alone as well.
            if (page == null || site.IsSignIn(page)) return;
            Log.Write("sign-in window closed");
            Reload();
        }

        private void ClosePopups()
        {
            closingPopups = true;
            try { foreach (var popup in popups.ToArray()) popup.Close(); }
            finally { closingPopups = false; }
        }

        private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            Log.Write($"process failed: {e.ProcessFailedKind}");
            switch (e.ProcessFailedKind)
            {
                case CoreWebView2ProcessFailedKind.RenderProcessExited:
                    Core?.Reload();
                    break;
                case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                    // The control is dead now. Replace it once this event has returned.
                    restarting = true;
                    BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            pageLoaded = false;
                            UpdateState();
                            ClosePopups();
                            if (webView != null) { Controls.Remove(webView); webView.Dispose(); webView = null; }
                        }
                        finally
                        {
                            restarting = false;
                        }
                        try { await LoadAsync(); }
                        catch (Exception error) { Log.Write($"restart failed: {error.GetType().Name}"); }
                    }));
                    break;
            }
        }

        private void UpdateState()
        {
            var onChat = pageLoaded && Uri.TryCreate(Core?.Source, UriKind.Absolute, out var uri) && site.IsChatPage(uri);
            var state = !onChat ? ChatState.Offline : unread.HasUnread ? ChatState.Unread : ChatState.Read;
            if (state == State) return;
            State = state;
            Log.Write($"{state} {unread}");
            StateChanged?.Invoke();
        }

        private static string BridgeScript()
        {
            using var reader = new StreamReader(Resource("bridge.js"));
            return reader.ReadToEnd();
        }

        private static Stream Resource(string name) => typeof(ChatWindow).Assembly.GetManifestResourceStream(name)!;

        // Window position

        private string BoundsFile => Path.Combine(dataFolder, "window.txt");

        private void LoadBounds()
        {
            try
            {
                var n = File.ReadAllText(BoundsFile).Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                var bounds = new Rectangle(n[0], n[1], n[2], n[3]);
                // The monitor it was on may be gone.
                if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds))) return;
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
                if (n[4] == 1) WindowState = FormWindowState.Maximized;
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is IndexOutOfRangeException || e is UnauthorizedAccessException) { }
        }

        private void SaveBounds()
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Width <= 0 || b.Height <= 0) return;
            var maximized = WindowState == FormWindowState.Maximized ? 1 : 0;
            try { File.WriteAllText(BoundsFile, FormattableString.Invariant($"{b.X},{b.Y},{b.Width},{b.Height},{maximized}")); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }

    internal sealed class ChatNotification
    {
        public ChatNotification(string title, string body, bool silent, Action click)
        {
            Title = title;
            Body = body;
            Silent = silent;
            Click = click;
        }

        public string Title { get; }
        public string Body { get; }
        public bool Silent { get; }
        public Action Click { get; }

        /// <summary>Chat took it back, for example because the message was read on a phone.</summary>
        public event Action? Closed;

        public void Close() => Closed?.Invoke();
    }
}
