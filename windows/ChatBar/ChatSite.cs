using System;

namespace ChatBar
{
    /// <summary>Which addresses belong to Google Chat.</summary>
    internal class ChatSite
    {
        public virtual Uri Start => new Uri("https://chat.google.com/");

        /// <summary>The signed-in Chat page, as opposed to the sign-in or an error page.</summary>
        public virtual bool IsChatPage(Uri uri) =>
            IsHost(uri, "chat.google.com")
            || (IsHost(uri, "mail.google.com") && uri.AbsolutePath.StartsWith("/chat", StringComparison.Ordinal));

        /// <summary>May show notifications without asking.</summary>
        public virtual string[] NotificationOrigins => new[] { "https://chat.google.com", "https://mail.google.com" };

        /// <summary>New windows that need the signed-in session. Every other link opens in the default browser.</summary>
        public virtual bool OpensInApp(Uri uri) =>
            IsChatPage(uri) || IsHost(uri, "accounts.google.com") || uri.AbsoluteUri == "about:blank";

        /// <summary>Google's own sign-in. Its links, such as the terms, must not replace a half-finished sign-in.</summary>
        public virtual bool IsSignInPage(Uri uri) => IsHost(uri, "accounts.google.com");

        /// <summary>
        /// Whether a new window should load in the main window instead. When signed out, Google can show
        /// a page about Chat whose sign-in button opens a new window. Chat would then run in that window,
        /// where Chat Bar does not see it.
        /// </summary>
        public bool ReplacesPage(Uri current, Uri next) =>
            OpensInApp(next) && next.AbsoluteUri != "about:blank" && !IsChatPage(current) && !IsSignInPage(current);

        private static bool IsHost(Uri uri, string host) =>
            uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase);
    }
}
