using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    public partial class GalleryWindow : Window
    {
        private const int Gap = 12;
        private const int CacheSize = 96;
        private readonly string folder;
        private readonly bool recursive;
        private readonly Func<string, int, Task<bool>> choose;
        private readonly Dictionary<string, Button> visible = new Dictionary<string, Button>();
        private readonly Dictionary<string, ImageBrush> cache = new Dictionary<string, ImageBrush>();
        private readonly Queue<string> order = new Queue<string>();
        private readonly HashSet<string> pending = new HashSet<string>();
        private List<string> files = new List<string>(), filtered = new List<string>();
        private int columns, generation;
        private double step;
        private string selected;
        private bool applying, closed;
        private CancellationTokenSource scan;

        internal GalleryWindow(string folder, bool recursive, string selected, Func<string, int, Task<bool>> choose)
        {
            this.folder = folder;
            this.recursive = recursive;
            this.selected = selected;
            this.choose = choose;
            InitializeComponent();
            Width = Math.Min(Width, SystemParameters.WorkArea.Width - 24);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
            Folder.Text = new DirectoryInfo(folder).Name;
            Folder.ToolTip = folder;
        }

        private async void LoadFolder(object sender, RoutedEventArgs e)
        {
            await RefreshFiles();
        }

        internal async Task RefreshFiles()
        {
            if (scan != null) scan.Cancel();
            var job = scan = new CancellationTokenSource();
            generation++;
            ClearTiles();
            cache.Clear();
            order.Clear();
            files = filtered = new List<string>();
            Count.Text = "";
            Empty.Text = "Загрузка…";
            Empty.Visibility = Visibility.Visible;
            try
            {
                var result = await Task.Run(() =>
                {
                    var list = Pictures.Scan(folder, recursive, job.Token);
                    list.Sort(StringComparer.CurrentCultureIgnoreCase);
                    return list;
                }, job.Token);
                if (job.IsCancellationRequested) return;
                files = result;
                FilterChanged(null, null);
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (!job.IsCancellationRequested) Empty.Text = "Не удалось открыть папку. Проверьте доступ и обновите список.";
            }
            finally
            {
                if (scan == job) scan = null;
                job.Dispose();
            }
        }

        private void FilterChanged(object sender, TextChangedEventArgs e)
        {
            if (GridCanvas == null) return;
            string term = Search.Text.Trim();
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            filtered = term.Length == 0 ? files : files.FindAll(path =>
                System.IO.Path.GetFileName(path).IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0);
            Count.Text = (term.Length == 0 ? MainWindow.FileCount(files.Count) : filtered.Count + " из " + files.Count)
                + (recursive ? "  ·  С подпапками" : "");
            Empty.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Text = files.Count == 0 ? "В этой папке нет изображений." : "Ничего не найдено.";
            Scroll.ScrollToTop();
            ClearTiles();
            LayoutTiles();
        }

        private void ClearTiles()
        {
            visible.Clear();
            GridCanvas.Children.Clear();
        }

        private void ScrollChanged(object sender, ScrollChangedEventArgs e) { LayoutTiles(); }
        private void ViewportChanged(object sender, SizeChangedEventArgs e) { LayoutTiles(); }

        // Realize only the current rows plus a buffer above and below the viewport.
        private void LayoutTiles()
        {
            if (closed || Scroll.ViewportWidth <= 0 || Scroll.ViewportHeight <= 0) return;
            double width = Scroll.ViewportWidth;
            columns = Math.Max(1, (int)((width + Gap) / 142));
            step = (width + Gap) / columns;
            double size = Math.Max(1, Math.Floor(step - Gap));
            int rows = (filtered.Count + columns - 1) / columns;
            GridCanvas.Height = Math.Max(0, Math.Ceiling(rows * step - Gap));
            int start = Math.Max(0, (int)(Scroll.VerticalOffset / step) - 1) * columns;
            int end = Math.Min(filtered.Count, ((int)Math.Ceiling((Scroll.VerticalOffset + Scroll.ViewportHeight) / step) + 1) * columns);
            var needed = new HashSet<string>(filtered.Skip(start).Take(Math.Max(0, end - start)));
            foreach (var old in visible.Keys.Where(path => !needed.Contains(path)).ToArray())
            {
                GridCanvas.Children.Remove(visible[old]);
                visible.Remove(old);
            }
            for (int i = start; i < end; i++)
            {
                string path = filtered[i];
                Button tile;
                if (!visible.TryGetValue(path, out tile))
                {
                    string name = System.IO.Path.GetFileName(path);
                    tile = new Button { Style = (Style)FindResource("Tile"), Content = name, ToolTip = path,
                        Tag = IsSelected(path) ? "active" : null, Background = null, DataContext = path };
                    AutomationProperties.SetName(tile, "Установить " + name);
                    tile.Click += TileClick;
                    ImageBrush brush;
                    if (cache.TryGetValue(path, out brush)) Fill(tile, brush);
                    visible.Add(path, tile);
                    GridCanvas.Children.Add(tile);
                }
                tile.Width = tile.Height = size;
                Canvas.SetLeft(tile, Math.Round(i % columns * step));
                Canvas.SetTop(tile, Math.Round(i / columns * step));
                KeyboardNavigation.SetTabIndex(tile, i);
            }
            LoadVisible();
        }

        private static void Fill(Button button, ImageBrush brush)
        {
            button.Background = brush;
            button.IsEnabled = brush != null;
        }

        // Never queue the whole folder. After a fast scroll, the next worker picks a currently visible tile.
        private void LoadVisible()
        {
            if (closed) return;
            foreach (var pair in visible)
            {
                if (pending.Count >= 2) return;
                if (pair.Value.Background != null || !pair.Value.IsEnabled || !pending.Add(pair.Key)) continue;
                LoadImage(pair.Key, generation);
            }
        }

        private async void LoadImage(string path, int version)
        {
            try
            {
                BitmapSource image = await Task.Run(() => Thumbnail.Load(path, 240));
                if (closed || version != generation) return;
                ImageBrush brush = null;
                if (image != null)
                {
                    brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    brush.Freeze();
                }
                if (order.Count >= CacheSize) cache.Remove(order.Dequeue());
                order.Enqueue(path);
                cache[path] = brush;
                Button tile;
                if (visible.TryGetValue(path, out tile)) Fill(tile, brush);
            }
            catch (Exception)
            {
                Button tile;
                if (visible.TryGetValue(path, out tile)) Fill(tile, null);
            }
            finally
            {
                pending.Remove(path);
                if (!closed) ScheduleImages();
            }
        }

        private void ScheduleImages()
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(LoadVisible));
        }

        private bool IsSelected(string path)
        {
            return string.Equals(path, selected, StringComparison.OrdinalIgnoreCase);
        }

        private async void TileClick(object sender, RoutedEventArgs e)
        {
            if (applying) return;
            var tile = (Button)sender;
            string path = (string)tile.DataContext;
            applying = true;
            Status.Text = "Устанавливаем обои…";
            try
            {
                if (await choose(path, files.Count)) MarkApplied(path);
                else Status.Text = "Не удалось установить изображение. Обновите список и повторите попытку.";
            }
            finally { applying = false; }
        }

        internal void MarkApplied(string path)
        {
            selected = path;
            foreach (var pair in visible) pair.Value.Tag = IsSelected(pair.Key) ? "active" : null;
            Status.Text = "Обои установлены  ·  " + System.IO.Path.GetFileName(path);
            Status.TextTrimming = TextTrimming.CharacterEllipsis;
            Status.TextWrapping = TextWrapping.NoWrap;
        }

        private void Navigate(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Search.Focus();
                Search.SelectAll();
                e.Handled = true;
                return;
            }
            var tile = Keyboard.FocusedElement as Button;
            if (tile == null || !(tile.DataContext is string) || columns == 0) return;
            int offset;
            switch (e.Key)
            {
                case Key.Left: offset = -1; break;
                case Key.Right: offset = 1; break;
                case Key.Up: offset = -columns; break;
                case Key.Down: offset = columns; break;
                default: return;
            }
            int target = KeyboardNavigation.GetTabIndex(tile) + offset;
            if (target < 0 || target >= filtered.Count) return;
            Button next;
            if (visible.TryGetValue(filtered[target], out next))
            {
                next.BringIntoView();
                next.Focus();
                e.Handled = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            closed = true;
            if (scan != null) scan.Cancel();
            ClearTiles();
            cache.Clear();
            base.OnClosed(e);
        }
    }
}
