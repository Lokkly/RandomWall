using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    public partial class MainWindow
    {
        private async Task CheckNewFeatures(string folder, string a, string b, string file)
        {
            string sub = Directory.CreateDirectory(System.IO.Path.Combine(folder, "Вложенные")).FullName;
            string child = System.IO.Path.Combine(sub, "Пейзаж.jpg");
            File.Copy(b, child);
            var prior = Photo.Source;
            string status = Description.Text;
            await SetRecursive(true);
            Check(Photo.Source == prior && selection.Count == 3 && !previewing, "Toggling recursion replaced an applied image.");
            await SetRecursive(false);
            Check(Photo.Source == prior && Description.Text == status, "Status or preview changed.");
            await SetRecursive(true);
            Check(await Run(Operation.Tile, false, child, 3) && Settings.Load(file).LastPicture == child, "Wrong tile.");
            prior = Photo.Source;
            await SetRecursive(false);
            Check(Photo.Source == prior && selection.FileName == child && !selection.InFolder, "Nested preview replaced.");
            await Run(Operation.Preview);
            prior = Photo.Source;
            await SetRecursive(true);
            await SetRecursive(false);
            Check(Photo.Source == prior && previewing, "Preview lost after toggling recursion.");
            File.Delete(child);
            Check(!await Run(Operation.Tile, false, child, 3) && settings.LastPicture == child, "Deleted tile changed to a random file.");
            Check(await Run(Operation.Tile, false, a, 2), "Explicit tile failed.");

            var mods = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
            Check(GlobalHotkey.IsValid(mods, Key.W) && !GlobalHotkey.IsValid(mods, Key.F12) &&
                  !GlobalHotkey.IsValid(ModifierKeys.Control, Key.W), "Hotkey validation.");
            ConfigureShortcut(mods, Key.A);
            try { ConfigureShortcut(mods, Key.B); throw new Exception("Busy key accepted."); }
            catch (InvalidOperationException) { }
            Check(settings.Shortcut == Key.A && Settings.Load(file).Shortcut == Key.A && RunInTray, "Conflict replaced shortcut.");
            Render(this, "shortcut");
            editingShortcut = true;
            ShortcutPressed();
            Check(working == null, "Shortcut must not run while editing.");
            editingShortcut = false;
            ShortcutPressed();
            for (int i = 0; i < 250 && working != null; i++) await Task.Delay(20);
            Check(settings.LastPicture == b && !previewing, "Hidden hotkey must install a new random image immediately.");

            var picker = new HotkeyWindow(mods, Key.W, ConfigureShortcut);
            Check(picker.Shortcut.Text == "Ctrl + Alt + Shift + W", "Shortcut window label.");
            picker.Close();

            for (int n = 0; n < 180; n++)
                File.Copy(n % 2 == 0 ? a : b, System.IO.Path.Combine(sub, "Пейзаж-" + n.ToString("D3") + (n % 2 == 0 ? ".png" : ".jpg")));
            var g = new GalleryWindow(folder, true, b, (path, count) => Run(Operation.Tile, false, path, count));
            var view = (Grid)g.Content;
            view.Background = Brushes.White;
            view.Measure(new Size(866, 624));
            view.Arrange(new Rect(0, 0, 866, 624));
            view.UpdateLayout();
            await g.RefreshFiles();
            view.UpdateLayout();
            Check(g.Count.Text.StartsWith("182 ") && g.GridCanvas.Children.Count > 8 &&
                  g.GridCanvas.Children.Count < 60, "Gallery must virtualize. " + g.GridCanvas.Children.Count);
            for (int n = 0; n < 150 && g.GridCanvas.Children.Cast<Button>().Any(t => t.Background == null); n++)
                await Task.Delay(20);
            view.UpdateLayout();
            Check(g.GridCanvas.Children.Cast<Button>().All(t => t.Width == t.Height && t.Background is ImageBrush), "Missing thumbnails.");
            var target = new RenderTargetBitmap(866, 624, 96, 96, PixelFormats.Pbgra32);
            target.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using (var output = File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gallery.png")))
                png.Save(output);
            g.Scroll.ScrollToEnd();
            view.UpdateLayout();
            await Task.Delay(50);
            view.UpdateLayout();
            Check(g.Scroll.VerticalOffset > 0, "Scroll failed.");
            g.Search.Text = "уТро";
            view.UpdateLayout();
            await Task.Delay(50);
            view.UpdateLayout();
            Check(g.GridCanvas.Children.Count == 1, "Search could not find a tile.");
            var chosen = (Button)g.GridCanvas.Children[0];
            Check((string)chosen.DataContext == a, "Wrong tile path.");
            chosen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 250 && working != null; i++) await Task.Delay(20);
            Check(settings.LastPicture == a && !previewing && (string)chosen.Tag == "active", "Tile click did not apply.");
            g.Close();
            Console.WriteLine("Gallery, recursion, thumbnail, hotkey and conflict checks passed.");
        }
    }
}
