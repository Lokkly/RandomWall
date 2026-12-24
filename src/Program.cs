using System;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("RandomWall")]
[assembly: AssemblyDescription("Случайные обои для рабочего стола")]
[assembly: AssemblyProduct("RandomWall")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace RandomWall
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool login = Array.Exists(args, a => a == "--login");
            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\RandomWall.Open.1D838DA8", out first))
            {
                if (!first)
                {
                    if (!login) show.Set();
                    return;
                }

                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var window = new MainWindow(Settings.DefaultFile, Wallpaper.Apply,
                    LoginStartup.IsEnabled, LoginStartup.SetEnabled);
                app.MainWindow = window;
                var listener = ThreadPool.RegisterWaitForSingleObject(show, delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(window.Restore));
                }, null, Timeout.Infinite, false);
                try
                {
                    app.Startup += async delegate { await window.Start(login); };
                    app.Run();
                }
                finally
                {
                    listener.Unregister(null);
                }
            }
        }
    }
}
