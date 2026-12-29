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

        private static bool IsHost(Uri uri, string host) =>
            uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase);
    }
}
