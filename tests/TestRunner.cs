using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    internal static class TestRunner
    {
        [STAThread]
        public static int Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate
            {
                try
                {
                    PicturesTest.Run();
                    LoginStartupTest.Run();
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RandomWall-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(dir);
                    try { await MainWindow.TestAsync(dir); }
                    finally { Directory.Delete(dir, true); }
                    Console.WriteLine("All checks passed.");
                    app.Shutdown(0);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    app.Shutdown(1);
                }
            };
            return app.Run();
        }
    }

    public partial class MainWindow
    {
        private static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        private static void Render(MainWindow window, string name)
        {
            var view = (ScrollViewer)window.Content;
            view.Background = window.Background;
            view.InvalidateMeasure();
            view.UpdateLayout();
            view.Measure(new System.Windows.Size(544, 800));
            int height = (int)Math.Ceiling(view.DesiredSize.Height);
            view.Arrange(new Rect(0, 0, 544, height));
            view.UpdateLayout();
            var target = new RenderTargetBitmap(544, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            target.Render(view);

            var frame = window.PreviewFrame;
            var origin = frame.TranslatePoint(new System.Windows.Point(), view);
            int left = (int)Math.Round(origin.X), top = (int)Math.Round(origin.Y);
            int right = (int)Math.Round(origin.X + frame.ActualWidth) - 1;
            int bottom = (int)Math.Round(origin.Y + frame.ActualHeight) - 1;
            var pixel = new int[1];
            foreach (int inset in new[] { 0, 10 })
            foreach (int x in new[] { left + inset, right - inset })
            foreach (int y in new[] { top + inset, bottom - inset })
            {
                target.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
                bool white = pixel[0] == Color.White.ToArgb();
                Check(white == (inset == 0), name + ": unexpected preview corner pixel at " + x + ", " + y);
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using (var output = File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png")))
                encoder.Save(output);
        }

        internal static async Task TestAsync(string dir)
        {
            string file = System.IO.Path.Combine(dir, "settings.xml");
            string folder = Directory.CreateDirectory(System.IO.Path.Combine(dir, "Фото & Лето")).FullName;
            bool registered = false;
            var applied = new List<string>();
            var w = new MainWindow(file, applied.Add, () => registered, value => registered = value,
                (modifiers, key) => { if (key == Key.B) throw new InvalidOperationException("Busy"); });
            Check(!w.ApplyButton.IsEnabled && !w.Login.IsEnabled, "Nothing should run on first launch.");
            Render(w, "empty");
            Check(!await w.OpenFolder(folder), "An empty folder was accepted.");
            Check(w.Warning.Visibility == Visibility.Visible, "Missing empty folder warning.");
            string broken = System.IO.Path.Combine(folder, "broken.jpg");
            File.WriteAllText(broken, "not a JPEG");
            Check(!await w.OpenFolder(folder), "Corrupt file was accepted.");
            string a = System.IO.Path.Combine(folder, "Утро.png");
            string b = System.IO.Path.Combine(folder, "Вечер.Jpg");
            using (var test = new Bitmap(256, 96))
            {
                using (var g = Graphics.FromImage(test)) g.Clear(Color.CadetBlue);
                test.Save(a, ImageFormat.Png);
                Check(await w.OpenFolder(folder), "A damaged file should be skipped.");
                Check(w.selection.FileName == a && applied.Count == 0, "Opening a folder must only preview.");
                Check(await w.Run(Operation.Manual) && applied[0] == a, "First manual change.");
                Check(await w.Run(Operation.Manual) && applied[1] == a, "Only one readable file.");
                test.Save(b, ImageFormat.Jpeg);
                foreach (var format in new[] { ImageFormat.Tiff, ImageFormat.Gif, ImageFormat.Bmp })
                {
                    string input = System.IO.Path.Combine(dir, "image." + format);
                    test.Save(input, format);
                    string png = input + ".png";
                    Wallpaper.WriteFirstFrame(input, png);
                    using (var converted = new Bitmap(png))
                        Check(converted.Width == test.Width && converted.Height == test.Height, "First frame size.");
                }
            }
            Check(await w.Run(Operation.Manual) && applied[2] == b, "New image should be detected.");
            File.Delete(broken);
            Check(await w.Run(Operation.Another) && w.selection.FileName == a, "Preview another.");
            Check(applied.Count == 3, "Preview should not change wallpaper.");
            Check(await w.Run(Operation.Manual) && applied[3] == a, "Must install the visible preview.");
            Check(Settings.Load(file).LastPicture == a, "Last picture must persist. " + w.Warning.Text);
            await w.CheckNewFeatures(folder, a, b, file);
            applied.RemoveRange(4, applied.Count - 4);
            w.ConfigureShortcut(ModifierKeys.None, Key.None);
            Check(!w.RunInTray && !Settings.Load(file).HotkeyEnabled, "Disabling hotkey must persist.");
            w.Login.IsChecked = true;
            w.ChangeLogin(null, null);
            Check(registered, "Login setting should be enabled.");
            w.SetInterval(5);
            Check(Settings.Load(file).Minutes == 5 && w.timer.IsEnabled, "Timer enabled.");
            Render(w, "active");
            w.timer.Interval = TimeSpan.FromMilliseconds(20);
            for (int i = 0; i < 250 && (applied.Count < 5 || w.working != null); i++)
                await Task.Delay(20);
            Check(applied.Count == 5 && applied[4] == b, "Timer should change the image exactly once.");
            Check(w.timer.Interval == TimeSpan.FromMinutes(5), "Timer must rearm.");
            w.SetInterval(0);
            Check(!w.timer.IsEnabled, "Timer disabled.");
            Check(w.Login.IsChecked == true && registered, "Timer should be independent of login.");
            w.Close();

            var login = new MainWindow(file, applied.Add, () => registered, value => registered = value, delegate { });
            await login.Start(true);
            Check(applied.Count == 6 && applied[5] == a, "Login must change the image once without repeating.");
            Check(login.exiting && !login.IsVisible, "A login without a timer should quit.");
            var denied = new MainWindow(file, path => { throw new InvalidOperationException("Denied"); },
                () => false, value => { throw new InvalidOperationException("Denied"); }, delegate { });
            Check(!await denied.Run(Operation.Automatic), "Shell failure should be reported.");
            Check(denied.Warning.Text == "Denied" && Settings.Load(file).LastPicture == a, "Failure state.");
            denied.Login.IsChecked = true;
            denied.ChangeLogin(null, null);
            Check(denied.Login.IsChecked == false, "Login failure should revert switch.");
            denied.Close();
            var quick = new MainWindow(file, applied.Add, () => false, value => { }, delegate { });
            Task<bool> change = quick.Run(Operation.Manual);
            quick.Close();
            Check(await change && quick.exiting && applied.Count == 7 && applied[6] == b,
                "Closing immediately after a manual change must allow it to finish.");
            File.Delete(a);
            File.Delete(b);
            Console.WriteLine("Window, settings, preview, timer, login, error handling and frame checks passed.");
        }
    }
}
