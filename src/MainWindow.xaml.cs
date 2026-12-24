using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RandomWall
{
    public partial class MainWindow : Window
    {
        private enum Operation { Preview, Another, Manual, Automatic, Tile }

        private readonly string settingsFile;
        private readonly Action<string> apply;
        private readonly Action<bool> setStartup;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private static readonly int[] Intervals = { 0, 1, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440 };
        private Settings settings;
        private Selection selection;
        private CancellationTokenSource working;
        private CancellationTokenSource counting;
        private GalleryWindow gallery;
        private string pictureStatus;
        private bool committing, previewing, changingFolder, startupAvailable = true;

        internal MainWindow(string settingsFile, Action<string> apply, Func<bool> getStartup, Action<bool> setStartup,
            Action<System.Windows.Input.ModifierKeys, System.Windows.Input.Key> register = null)
        {
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
            this.settingsFile = settingsFile;
            this.apply = apply;
            this.setStartup = setStartup;
            try { settings = Settings.Load(settingsFile); }
            catch (Exception)
            {
                settings = new Settings();
                Warn("Не удалось прочитать настройки. Выберите папку заново.");
            }
            try { Login.IsChecked = getStartup(); }
            catch (InvalidOperationException ex)
            {
                startupAvailable = false;
                Warn(ex.Message);
            }

            if (!HasFolder || Array.IndexOf(Intervals, settings.Minutes) < 0) settings.Minutes = 0;
            Recursive.IsChecked = settings.Recursive;
            timer.Tick += TimerTick;
            if (register == null)
            {
                hotkey = new GlobalHotkey(ShortcutPressed);
                register = hotkey.Set;
            }
            bindShortcut = register;
            InitializeShortcut();
            RefreshFolder();
            RefreshControls();
            Schedule();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref uint color, int size);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (SystemParameters.HighContrast) return;

            // Keep the native frame and buttons. Older Windows versions ignore these attributes.
            const int captionColor = 35, textColor = 36;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            uint white = 0x00FFFFFF, black = 0x00000000;
            if (DwmSetWindowAttribute(hwnd, captionColor, ref white, sizeof(uint)) >= 0)
                DwmSetWindowAttribute(hwnd, textColor, ref black, sizeof(uint));
        }

        private void ResizePreview(object sender, SizeChangedEventArgs e)
        {
            PreviewFrame.Clip = new RectangleGeometry(new Rect(e.NewSize), 16, 16);
        }

        private bool HasFolder { get { return !string.IsNullOrWhiteSpace(settings.Folder); } }

        internal async Task Start(bool atLogin)
        {
            // A login launch runs once, unless the timer also needs to keep running.
            if (!atLogin || !HasFolder) Restore();
            if (!HasFolder) return;
            if (atLogin && RunInTray) MinimizeToTray();
            bool success = await Run(atLogin ? Operation.Automatic : Operation.Preview);
            if (atLogin && !IsVisible && !exiting && !RunInTray)
            {
                if (success) Close();
                else Restore();
            }
        }

        private void RefreshFolder()
        {
            if (!HasFolder) return;
            string name = System.IO.Path.GetFileName(settings.Folder.TrimEnd('\\', '/'));
            FolderName.Text = string.IsNullOrEmpty(name) ? settings.Folder : name;
            FolderPath.Text = settings.Folder;
            FolderPath.ToolTip = settings.Folder;
            FolderName.ToolTip = settings.Folder;
            BrowseButton.Content = "Изменить";
            BrowseButton.ClearValue(BackgroundProperty);
            BrowseButton.ClearValue(ForegroundProperty);
            GalleryButton.Visibility = Visibility.Visible;
        }

        private void RefreshControls()
        {
            BrowseButton.IsEnabled = !committing;
            Recursive.IsEnabled = working == null;
            GalleryButton.IsEnabled = HasFolder && working == null;
            ShortcutSwitch.IsEnabled = ShortcutButton.IsEnabled = HasFolder && !committing;
            ApplyButton.IsEnabled = HasFolder && working == null;
            PreviewButton.Visibility = selection != null && selection.Count > (selection.InFolder ? 1 : 0)
                ? Visibility.Visible : Visibility.Collapsed;
            PreviewButton.IsEnabled = working == null;
            Login.IsEnabled = startupAvailable && (Login.IsChecked == true || (HasFolder && selection != null));
            IntervalButton.IsEnabled = settings.Minutes != 0 || (HasFolder && selection != null);
            if (trayChange != null) trayChange.Enabled = HasFolder && working == null;
            ActionLabel.Text = working != null ? (committing ? "Устанавливаем обои…" : "Ищем изображения…")
                : previewing ? "Установить обои"
                : HasFolder && selection == null ? "Проверить папку" : "Сменить обои";
        }

        private void Warn(string message)
        {
            Warning.Text = message;
            Warning.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool Save()
        {
            try
            {
                settings.Save(settingsFile);
                return true;
            }
            catch (Exception)
            {
                Warn("Не удалось сохранить настройки. Проверьте доступ к папке %LOCALAPPDATA%\\RandomWall.");
                return false;
            }
        }

        private async void Browse(object sender, RoutedEventArgs e)
        {
            string path;
            changingFolder = true;
            try { path = FolderPicker.Choose(new WindowInteropHelper(this).Handle, settings.Folder); }
            catch (Exception)
            {
                Warn("Не удалось открыть окно выбора. Перетащите папку в окно программы.");
                return;
            }
            finally { changingFolder = false; }
            if (path != null) await OpenFolder(path);
        }

        private void DragFolder(object sender, DragEventArgs e)
        {
            e.Effects = !committing && e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void DropFolder(object sender, DragEventArgs e)
        {
            if (committing) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1 || !Directory.Exists(files[0]))
            {
                Warn("Перетащите одну папку с изображениями.");
                return;
            }
            await OpenFolder(files[0]);
        }

        internal async Task<bool> OpenFolder(string path)
        {
            bool firstFolder = !HasFolder;
            settings.Folder = path;
            RefreshFolder();
            selection = null;
            bool ok = await Run(Operation.Preview, true);
            if (firstFolder && !exiting) { InitializeShortcut(); Schedule(); }
            return ok;
        }

        private async void ChangeRecursion(object sender, RoutedEventArgs e)
        {
            await SetRecursive(Recursive.IsChecked == true);
        }

        private async Task SetRecursive(bool enabled)
        {
            settings.Recursive = enabled;
            if (!HasFolder) { Save(); return; }
            if (selection == null) { await Run(Operation.Preview, true); return; }

            // Recursion changes the candidate list, never the displayed image or timer.
            if (counting != null) counting.Cancel();
            var job = counting = new CancellationTokenSource();
            string folder = settings.Folder;
            Warn("");
            Save();
            try
            {
                var files = await Task.Run(() => Pictures.Scan(folder, enabled, job.Token), job.Token);
                if (job.IsCancellationRequested) return;
                selection.Count = files.Count;
                selection.InFolder = files.Exists(f => string.Equals(f, selection.FileName, StringComparison.OrdinalIgnoreCase));
                Description.Text = pictureStatus + "  ·  " + FileCount(files.Count);
                RefreshControls();
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (!job.IsCancellationRequested) Warn("Не удалось обновить список файлов."); }
            finally
            {
                if (counting == job) counting = null;
                job.Dispose();
            }
        }

        private void OpenGallery(object sender, RoutedEventArgs e)
        {
            if (!HasFolder || working != null || gallery != null) return;
            gallery = new GalleryWindow(settings.Folder, settings.Recursive, settings.LastPicture,
                (path, count) => Run(Operation.Tile, false, path, count)) { Owner = this };
            try { gallery.ShowDialog(); }
            finally { gallery = null; }
        }

        private void ChangeLogin(object sender, RoutedEventArgs e)
        {
            bool enabled = Login.IsChecked == true;
            try
            {
                Warn("");
                if (enabled && !Save()) { Login.IsChecked = false; return; }
                setStartup(enabled);
            }
            catch (InvalidOperationException ex)
            {
                Login.IsChecked = !enabled;
                Warn(ex.Message);
            }
            RefreshControls();
        }

        private async void AnotherPreview(object sender, RoutedEventArgs e)
        {
            await Run(Operation.Another);
        }

        private async void ChangeNow(object sender, RoutedEventArgs e)
        {
            await Run(selection == null ? Operation.Preview : Operation.Manual);
        }

        internal static string FileCount(int n)
        {
            int digit = n % 10;
            if (n % 100 >= 11 && n % 100 <= 14) return n + " файлов";
            return n + (digit == 1 ? " файл" : digit >= 2 && digit <= 4 ? " файла" : " файлов");
        }

        private async Task<bool> Run(Operation operation, bool saveFolder = false, string tile = null, int tileCount = 0)
        {
            if (exiting || committing || changingFolder || !HasFolder) return false;
            if (working != null) working.Cancel();
            if (counting != null) counting.Cancel();
            bool applied = false;
            var job = new CancellationTokenSource();
            working = job;
            timer.Stop();
            committing = operation == Operation.Manual || operation == Operation.Automatic || operation == Operation.Tile;
            string avoid = operation == Operation.Another && selection != null ? selection.FileName : settings.LastPicture;
            var explicitPreview = operation == Operation.Manual && previewing ? selection : null;
            string folder = settings.Folder;
            bool recursive = settings.Recursive;
            Warn("");
            if (saveFolder) Save();
            RefreshControls();
            try
            {
                Selection next = await Task.Run(() =>
                {
                    if (operation == Operation.Tile) return Selection.FromFile(tile, tileCount);
                    if (explicitPreview != null)
                    {
                        var current = Selection.FromFile(explicitPreview.FileName, explicitPreview.Count);
                        current.InFolder = explicitPreview.InFolder;
                        return current;
                    }
                    return Selection.Next(folder, recursive, avoid, job.Token);
                }, job.Token);
                job.Token.ThrowIfCancellationRequested();
                selection = next;
                previewing = true;
                Photo.Source = next.Preview;
                Cover.Visibility = Visibility.Collapsed;
                Caption.Text = System.IO.Path.GetFileName(next.FileName);
                Caption.ToolTip = next.FileName;
                Caption.FontSize = 22;
                pictureStatus = "Предпросмотр";
                Description.Text = pictureStatus + "  ·  " + FileCount(next.Count);
                if (committing)
                {
                    await Task.Run(() => apply(next.FileName));
                    applied = true;
                    previewing = false;
                    settings.LastPicture = next.FileName;
                    Save();
                    pictureStatus = "Обои установлены в " + DateTime.Now.ToString("HH:mm");
                    Description.Text = pictureStatus + "  ·  " + FileCount(next.Count);
                    if (gallery != null && operation != Operation.Tile) gallery.MarkApplied(next.FileName);
                }
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception ex)
            {
                if (job.IsCancellationRequested) return false;
                string message = ex is IOException || ex is InvalidDataException || ex is InvalidOperationException
                    ? ex.Message : "Не удалось открыть изображение. Проверьте файлы в папке.";
                if (!committing || selection == null)
                {
                    selection = null;
                    previewing = false;
                    Photo.Source = null;
                    Cover.Visibility = Visibility.Visible;
                    Caption.FontSize = 24;
                    Caption.Text = "Нет доступных изображений";
                    Caption.ToolTip = null;
                    Description.Text = "Проверьте папку или выберите другую.";
                }
                Warn(message);
                if (!IsVisible && tray != null)
                    tray.ShowBalloonTip(5000, "Не удалось сменить обои", message, System.Windows.Forms.ToolTipIcon.Warning);
                return false;
            }
            finally
            {
                if (job == working)
                {
                    working = null;
                    committing = false;
                    RefreshControls();
                    bool finish = closeAfterApply && applied && !RunInTray;
                    closeAfterApply = false;
                    if (!exiting && finish) Close();
                    else if (!exiting) Schedule();
                }
                job.Dispose();
            }
        }

        private static string IntervalName(int minutes)
        {
            if (minutes == 0) return "Выключено";
            if (minutes == 1) return "1 минута";
            if (minutes < 60) return minutes + " минут";
            int hours = minutes / 60;
            return hours + (hours == 1 ? " час" : hours < 5 || hours == 24 ? " часа" : " часов");
        }

        internal void SetInterval(int minutes)
        {
            settings.Minutes = minutes;
            Save();
            Schedule();
            RefreshControls();
        }

        private void Schedule()
        {
            timer.Stop();
            IntervalLabel.Text = IntervalName(settings.Minutes);
            TimerInfo.Visibility = RunInTray ? Visibility.Visible : Visibility.Collapsed;
            TimerInfo.Text = "При закрытии окна программа останется в области уведомлений.";
            if (settings.Minutes == 0 || !HasFolder || working != null) return;
            timer.Interval = TimeSpan.FromMinutes(settings.Minutes);
            TimerInfo.Text = "Следующая смена в " + DateTime.Now.Add(timer.Interval).ToString("HH:mm") +
                ". " + TimerInfo.Text;
            timer.Start();
        }

        private async void TimerTick(object sender, EventArgs e)
        {
            await Run(Operation.Automatic);
        }
    }
}
