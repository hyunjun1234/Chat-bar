using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ChatBar
{
    internal enum ChatState
    {
        /// <summary>Signed out, or Google Chat could not be loaded.</summary>
        Offline,
        Read,
        Unread,
    }

    /// <summary>
    /// Combines the places where Google Chat shows that there is something unread.
    /// The badge is the main one. The title and the tab icon cover pages that do not set it.
    /// </summary>
    internal sealed class UnreadTracker
    {
        private static readonly Regex LeadingCount = new Regex(@"^\((\d{1,4})\+?\)\s", RegexOptions.CultureInvariant);

        public int Badge { get; set; }
        public string Title { get; set; } = "";
        public string Favicon { get; set; } = "";

        public bool HasUnread => Badge > 0 || CountInTitle(Title) > 0 || IsUnreadFavicon(Favicon);

        public void Reset()
        {
            Badge = 0;
            Title = "";
            Favicon = "";
        }

        /// <summary>"(3) Google Chat" is 3. Numbers elsewhere belong to the name of a conversation.</summary>
        public static int CountInTitle(string title)
        {
            var match = LeadingCount.Match(title);
            return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }

        /// <summary>Chat's icons are named "..._favicon_no_dot_16px.png" when everything is read.</summary>
        public static bool IsUnreadFavicon(string uri)
        {
            var name = FileName(uri);
            if (name.Contains("no_dot") || name.Contains("non_notif")) return false;
            return name.Contains("_dot") || name.Contains("_notif");
        }

        /// <summary>For the log: no titles, because they contain names.</summary>
        public override string ToString() =>
            $"badge={Badge} title={CountInTitle(Title)} favicon={FileName(Favicon)}";

        private static string FileName(string uri)
        {
            var path = uri.Split('?', '#')[0];
            return path.StartsWith("data:", StringComparison.Ordinal)
                ? "data"
                : path.Substring(path.LastIndexOf('/') + 1).ToLowerInvariant();
        }
    }
}
