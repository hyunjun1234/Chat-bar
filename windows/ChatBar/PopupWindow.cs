using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ChatBar
{
    /// <summary>
    /// A window that a page asked for: Google's sign-in, a school's or company's, a second Chat window.
    /// It shares the main window's sign-in, so signing in here signs the main window in as well.
    /// </summary>
    internal sealed class PopupWindow : Form
    {
        private readonly ChatSite site;
        private readonly Action<Uri> openExternal;
        private readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
        private int opening;
        private bool closeWanted;

        /// <param name="fromChat">Chat opened it, and not a page on the way to signing in.</param>
        /// <param name="target">The address it was asked for, or null when that comes later.</param>
        public PopupWindow(ChatSite site, Action<Uri> openExternal, bool fromChat, Uri? target, Icon icon, CoreWebView2WindowFeatures features)
        {
            this.site = site;
            this.openExternal = openExternal;
            FromChat = fromChat;
            HasAddress = target != null && target.AbsoluteUri != "about:blank";

            Text = "Chat Bar";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            var scale = DeviceDpi / 96.0;
            var screen = Screen.PrimaryScreen.WorkingArea;
            // A page may ask for any size, from nothing up to the largest number there is.
            int Fit(uint asked, int usual, int least, int most) =>
                (int)Math.Max(least, Math.Min((features.HasSize && asked > 0 ? (double)asked : usual) * scale, most));
            MinimumSize = new Size((int)(360 * scale), (int)(300 * scale));
            ClientSize = new Size(
                Fit(features.Width, 1000, MinimumSize.Width, screen.Width - 40),
                Fit(features.Height, 720, MinimumSize.Height, screen.Height - 80));
            Controls.Add(view);
        }

        public bool FromChat { get; }

        /// <summary>False for a window that opened empty and has not been sent anywhere yet.</summary>
        public bool HasAddress { get; private set; }

        /// <summary>It has shown one of Google's account pages, so someone may have signed in here.</summary>
        public bool SawSignIn { get; private set; }

        /// <summary>The main window has taken over and closed this one.</summary>
        public bool Dismissed { get; private set; }

        /// <summary>Chat is on screen in this window.</summary>
        public event Action<PopupWindow>? ReachedChat;

        internal CoreWebView2? Core => IsDisposed ? null : view.CoreWebView2;

        /// <summary>Makes the browser part. The page arrives once this is given to the page that asked.</summary>
        public async Task<CoreWebView2> LoadAsync(CoreWebView2Environment environment, EventHandler<CoreWebView2NewWindowRequestedEventArgs> newWindow)
        {
            _ = Handle;
            _ = view.Handle;
            await view.EnsureCoreWebView2Async(environment);
            view.KeyDown += OnKeyDown;

            var core = view.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.NavigationStarting += OnNavigationStarting;
            core.ContentLoading += OnContentLoading;
            core.DocumentTitleChanged += (_, _) => Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Chat Bar" : core.DocumentTitle;
            core.WindowCloseRequested += (_, _) => CloseSoon();
            core.NewWindowRequested += newWindow;
            core.NotificationReceived += (_, e) => e.Handled = true;
            core.ProcessFailed += OnProcessFailed;
            return core;
        }

        /// <summary>
        /// Closing destroys the browser part, which must not happen inside one of its own events.
        /// </summary>
        public void CloseSoon()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (opening > 0) { closeWanted = true; return; }
            BeginInvoke(new Action(Close));
        }

        /// <summary>
        /// A window that this one asked for is being made. Until it is handed over this one stays,
        /// even if its page closes it in the same breath.
        /// </summary>
        public void Hold() => opening++;

        public void Release()
        {
            if (--opening == 0 && closeWanted) CloseSoon();
        }

        public void Dismiss()
        {
            Dismissed = true;
            CloseSoon();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyData != (Keys.Control | Keys.W)) return;
            e.Handled = true;
            CloseSoon();
        }

        /// <summary>
        /// A window can open empty and get its address afterwards. That address is judged like any
        /// other new window: from Chat, a link to another site belongs in the browser.
        /// WebView2 may have asked the site for the page already. It says so for cancelling, and it
        /// does: the request leaves within a few milliseconds either side of this. The page is not shown.
        /// </summary>
        private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (HasAddress || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) || target.AbsoluteUri == "about:blank") return;
            HasAddress = true;
            var opens = NewWindows.Decide(site, FromChat, target);
            if (opens == Opens.Inside) return;
            e.Cancel = true;
            Log.Write($"window -> {opens}");
            if (opens == Opens.Browser) openExternal(target);
            CloseSoon();
        }

        private void OnContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
        {
            if (Dismissed || e.IsErrorPage || !Uri.TryCreate(Core?.Source, UriKind.Absolute, out var page)) return;
            var chat = site.IsChatPage(page);
            if (site.IsSignIn(page)) SawSignIn = true;
            // Of a window that Chat opened, only Chat and account pages are named.
            if (!FromChat || chat || site.IsSignIn(page)) Log.Write($"window page: {Log.Place(page)}");
            if (chat) ReachedChat?.Invoke(this);
        }

        private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Core?.Reload();
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) CloseSoon();
        }
    }
}
