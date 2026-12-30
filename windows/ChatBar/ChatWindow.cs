using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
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
        private WebView2? webView;
        private bool pageLoaded;
        private bool quitting;

        public ChatWindow(ChatSite site, string dataFolder, Action<Uri> openExternal, int retryMilliseconds)
        {
            this.site = site;
            this.dataFolder = dataFolder;
            this.openExternal = openExternal;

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
            retry.Tick += (_, _) => { retry.Stop(); Core?.Navigate(site.Start.AbsoluteUri); };
        }

        public ChatState State { get; private set; } = ChatState.Offline;
        public event Action? StateChanged;
        public event Action<ChatNotification>? Notified;

        internal CoreWebView2? Core => webView?.CoreWebView2;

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
            pageLoaded = !e.IsErrorPage;
            if (e.IsErrorPage) { Log.Write("page failed to load"); retry.Start(); } else retry.Stop();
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

        private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) { e.Handled = true; return; }
            if (Uri.TryCreate(Core?.Source, UriKind.Absolute, out var current) && site.ReplacesPage(current, uri))
            {
                e.Handled = true;
                Log.Write("new window opened in the main window");
                Core!.Navigate(uri.AbsoluteUri);
                return;
            }
            if (site.OpensInApp(uri)) return;
            e.Handled = true;
            openExternal(uri);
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
                    BeginInvoke(new Action(async () =>
                    {
                        pageLoaded = false;
                        UpdateState();
                        if (webView != null) { Controls.Remove(webView); webView.Dispose(); webView = null; }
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
