using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ChatBar
{
    /// <summary>
    /// ChatBar.exe           opens the window, also when Chat Bar is already in the tray
    /// ChatBar.exe --hidden  starts in the tray (used at sign-in)
    /// ChatBar.exe --quit    ends the running Chat Bar and waits for it (used by the installer)
    /// </summary>
    internal static class Program
    {
        private const string Name = @"Local\ChatBar";

        [STAThread]
        private static void Main(string[] args)
        {
            using var instance = new Mutex(initiallyOwned: true, Name, out var isFirst);
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Show");
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Quit");

            if (args.Contains("--quit"))
            {
                if (isFirst) return;
                quit.Set();
                try { instance.WaitOne(10_000); } catch (AbandonedMutexException) { }
                return;
            }
            if (!isFirst)
            {
                // Lets the running copy come to the front.
                AllowSetForegroundWindow(-1);
                show.Set();
                return;
            }

            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatBar");
            Directory.CreateDirectory(folder);
            Log.Open(folder);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var app = new TrayApp(new ChatSite(), folder, TrayApp.OpenInBrowser);
            _ = app.Window.Handle;
            Listen(show, app, app.Window.ShowWindow);
            Listen(quit, app, app.Window.Quit);
            app.Window.BeginInvoke(new Action(async () => await app.StartAsync(args.Contains("--hidden"))));
            Application.Run(app);
        }

        private static void Listen(WaitHandle signal, TrayApp app, Action action) =>
            ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            {
                try { app.Window.BeginInvoke(action); }
                catch (InvalidOperationException) { /* already quitting */ }
            }, null, Timeout.Infinite, executeOnlyOnce: false);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
