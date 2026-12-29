using System;
using System.IO;

namespace ChatBar
{
    /// <summary>A small log for finding out why the red dot is wrong. Holds no message text or names.</summary>
    internal static class Log
    {
        private const long MaxBytes = 200_000;
        private static string? path;

        public static void Open(string folder)
        {
            path = Path.Combine(folder, "log.txt");
            var file = new FileInfo(path);
            if (file.Exists && file.Length > MaxBytes) file.Delete();
        }

        /// <summary>A page's site and the first part of its path. The rest can name a conversation.</summary>
        public static string Place(Uri page) =>
            page.IsFile || page.Host.Length == 0 ? page.Scheme + ":" : page.Host + "/" + page.AbsolutePath.Trim('/').Split('/')[0];

        public static void Write(string line)
        {
            if (path == null) return;
            try { File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
