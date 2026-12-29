using System;

namespace ChatBar
{
    internal enum Opens
    {
        /// <summary>A window of Chat Bar's own, signed in like the main window.</summary>
        Inside,
        /// <summary>The default browser.</summary>
        Browser,
        Nowhere,
    }

    /// <summary>Where a window that a page asks for should open.</summary>
    internal static class NewWindows
    {
        /// <summary>
        /// A page that is not Chat is on the way to signing in. It may pass through Google's pages or
        /// a school's or company's, and a window opened in the browser would sign in there and not here.
        /// So everything it opens stays inside. From Chat, only Chat and Google's account pages stay
        /// inside, and links in messages go to the browser.
        /// </summary>
        /// <param name="fromChat">The page asking is Chat.</param>
        /// <param name="target">Null for a window that gets its address later.</param>
        public static Opens Decide(ChatSite site, bool fromChat, Uri? target)
        {
            if (target == null || target.AbsoluteUri == "about:blank") return Opens.Inside;
            // A file that the page itself has just made, such as a preview.
            if (target.Scheme == "blob") return Opens.Inside;
            var web = target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps;
            if (web && (!fromChat || site.IsChatPage(target) || site.IsSignIn(target))) return Opens.Inside;
            return web || target.Scheme == Uri.UriSchemeMailto ? Opens.Browser : Opens.Nowhere;
        }
    }
}
