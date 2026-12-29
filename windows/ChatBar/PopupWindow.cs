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
        private bool hasAddress;

        /// <param name="fromChat">Chat opened it, and not a page on the way to signing in.</param>
        public PopupWindow(ChatSite site, Action<Uri> openExternal, bool fromChat, Icon icon, CoreWebView2WindowFeatures features)
        {
            this.site = site;
            this.openExternal = openExternal;
            FromChat = fromChat;

            Text = "Chat Bar";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            var scale = DeviceDpi / 96f;
            var screen = Screen.PrimaryScreen.WorkingArea;
            var asked = features.HasSize ? new Size((int)features.Width, (int)features.Height) : new Size(1000, 720);
            MinimumSize = new Size((int)(360 * scale), (int)(300 * scale));
            ClientSize = new Size(
                Math.Min((int)(asked.Width * scale), screen.Width - 40),
                Math.Min((int)(asked.Height * scale), screen.Height - 80));
            Controls.Add(view);
        }

        public bool FromChat { get; }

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
            BeginInvoke(new Action(Close));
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
        /// </summary>
        private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (hasAddress || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) || target.AbsoluteUri == "about:blank") return;
            hasAddress = true;
            var opens = NewWindows.Decide(site, FromChat, target);
            if (opens == Opens.Inside) return;
            e.Cancel = true;
            Log.Write($"window -> {opens}");
            if (opens == Opens.Browser) openExternal(target);
            CloseSoon();
        }

        private void OnContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
        {
            if (e.IsErrorPage || !Uri.TryCreate(Core?.Source, UriKind.Absolute, out var page)) return;
            Log.Write($"window page: {Log.Place(page)}");
            if (site.IsChatPage(page)) ReachedChat?.Invoke(this);
        }

        private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Core?.Reload();
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) CloseSoon();
        }
    }
}
