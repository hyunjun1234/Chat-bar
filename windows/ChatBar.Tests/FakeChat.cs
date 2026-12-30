using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace ChatBar.Tests
{
    /// <summary>A local page that behaves like Google Chat, and the addresses that go with it.</summary>
    internal sealed class FakeChat : ChatSite, IDisposable
    {
        private const string ReadIcon = "/chat_2026_logo_favicon_no_dot_16px.png";
        private const string Page = @"<!doctype html><meta charset=utf-8><title>Google Chat</title>
<link rel=icon href='" + ReadIcon + @"'><h1>Fake chat</h1><iframe src='/chat/frame'></iframe>
<script>navigator.serviceWorker.register('/sw.js')</script>";

        private readonly int port;
        private HttpListener? listener;

        public FakeChat(int port)
        {
            this.port = port;
            Listen();
        }

        public override Uri Start => new Uri($"http://localhost:{port}/chat");
        public override string[] NotificationOrigins => new[] { $"http://localhost:{port}" };
        public override bool IsChatPage(Uri uri) => OpensInApp(uri) && uri.AbsolutePath.StartsWith("/chat");
        public override bool IsSignInPage(Uri uri) => OpensInApp(uri) && uri.AbsolutePath == "/signin";
        public override bool OpensInApp(Uri uri) => uri.IsLoopback && uri.Port == port;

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

        private static void Answer(HttpListenerContext context)
        {
            var path = context.Request.Url.AbsolutePath;
            var response = context.Response;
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
                body = Encoding.UTF8.GetBytes(path == "/chat" ? Page : $"<!doctype html><title>{path}</title>{path}");
            }
            try { response.Close(body, willBlock: false); } catch (HttpListenerException) { }
        }
    }
}
