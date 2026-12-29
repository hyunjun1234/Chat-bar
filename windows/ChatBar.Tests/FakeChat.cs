using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace ChatBar.Tests
{
    /// <summary>
    /// A local site that behaves like Google Chat, and the addresses that go with it.
    /// /chat is Chat and /signin is Google's sign-in. Every other path stands for another site:
    /// /landing for Google's page about Chat, /sso for a school or company sign-in.
    /// Signing in is a cookie that /session and /passkey hand out.
    /// </summary>
    internal sealed class FakeChat : ChatSite, IDisposable
    {
        private const string ReadIcon = "/chat_2026_logo_favicon_no_dot_16px.png";
        private const string Page = @"<!doctype html><meta charset=utf-8><title>Google Chat</title>
<link rel=icon href='" + ReadIcon + @"'><h1>Fake chat</h1><iframe src='/chat/frame'></iframe>
<script>navigator.serviceWorker.register('/sw.js')</script>";

        private static readonly Dictionary<string, string> Pages = new Dictionary<string, string>
        {
            ["/chat"] = Page,
            ["/landing"] = "<a id=login target=_blank href='/signin'>로그인</a> <a id=help target=_blank href='/help'>도움말</a>",
            ["/signin"] = @"<a id=next href='/session'>다음</a> <button id=sso onclick=""window.open('/sso')"">학교 계정</button>
<script>addEventListener('message', e => { if (e.data === 'signed in') location.href = '/session'; })</script>",
            ["/sso"] = @"<button id=done onclick=""opener.postMessage('signed in', '*'); window.close()"">로그인</button>",
        };

        private readonly int port;
        private readonly List<string> asked = new List<string>();
        private HttpListener? listener;

        /// <summary>
        /// Chat sends a visitor without the cookie to the page about it, as Google does with one who is signed out.
        /// </summary>
        public volatile bool SignedOut;

        /// <summary>Some window loaded this path.</summary>
        public bool Asked(string path)
        {
            lock (asked) return asked.Any(line => line.StartsWith(path + " "));
        }

        public string About(string path)
        {
            lock (asked) return string.Join(" | ", asked.Where(line => line.StartsWith(path + " ")).DefaultIfEmpty("never"));
        }

        public FakeChat(int port)
        {
            this.port = port;
            Listen();
        }

        public override Uri Start => new Uri($"http://localhost:{port}/chat");
        public override string[] NotificationOrigins => new[] { $"http://localhost:{port}" };
        public override bool IsChatPage(Uri uri) => IsHere(uri) && uri.AbsolutePath.StartsWith("/chat");
        public override bool IsSignIn(Uri uri) => IsHere(uri) && uri.AbsolutePath == "/signin";

        private bool IsHere(Uri uri) => uri.IsLoopback && uri.Port == port;

        public void Listen()
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();
            var current = listener;
            new Thread(() =>
            {
                try { while (true) Answer(current.GetContext()); }
                catch (HttpListenerException) { }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true }.Start();
        }

        public void Dispose() => listener?.Close();

        private void Answer(HttpListenerContext context)
        {
            var path = context.Request.Url.AbsolutePath;
            var response = context.Response;
            var h = context.Request.Headers;
            lock (asked) asked.Add($"{path} at {Tests.Clock.ElapsedMilliseconds} ms dest={h["Sec-Fetch-Dest"]} mode={h["Sec-Fetch-Mode"]} site={h["Sec-Fetch-Site"]} user={h["Sec-Fetch-User"]} purpose={h["Sec-Purpose"]}{h["Purpose"]} referer={h["Referer"]}");
            if (path == "/session" || path == "/passkey") response.AddHeader("Set-Cookie", "session=1; Path=/");
            var away = path == "/session" ? "/chat" : path == "/chat" && SignedOut && context.Request.Cookies["session"] == null ? "/landing" : null;
            if (away != null)
            {
                response.StatusCode = 302;
                response.RedirectLocation = away;
                try { response.Close(); } catch (HttpListenerException) { }
                return;
            }
            byte[] body;
            if (path.EndsWith(".png"))
            {
                response.ContentType = "image/png";
                using var bitmap = new Bitmap(16, 16);
                using var stream = new MemoryStream();
                bitmap.SetPixel(path.Contains("no_dot") ? 1 : 2, 1, Color.Red);
                bitmap.Save(stream, ImageFormat.Png);
                body = stream.ToArray();
            }
            else if (path == "/sw.js")
            {
                response.ContentType = "text/javascript";
                body = Encoding.UTF8.GetBytes("self.addEventListener('install', () => self.skipWaiting());");
            }
            else if (path == "/chat/file")
            {
                response.ContentType = "application/octet-stream";
                response.AddHeader("Content-Disposition", "attachment; filename=chatbar-test.bin");
                body = new byte[] { 1, 2, 3 };
            }
            else
            {
                response.ContentType = "text/html; charset=utf-8";
                body = Encoding.UTF8.GetBytes(Pages.TryGetValue(path, out var page) ? page : path);
                if (path != "/chat") body = Encoding.UTF8.GetBytes($"<!doctype html><meta charset=utf-8><title>{path}</title>").Concat(body).ToArray();
            }
            try { response.Close(body, willBlock: false); } catch (HttpListenerException) { }
        }
    }
}
