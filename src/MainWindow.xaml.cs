using System;
using System.IO;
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
        private enum Operation { Preview, Another, Manual, Automatic }

        private readonly string settingsFile;
        private readonly Action<string> apply;
        private readonly Action<bool> setStartup;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private static readonly int[] Intervals = { 0, 1, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440 };
        private Settings settings;
        private Selection selection;
        private CancellationTokenSource working;
        private bool committing, previewing, changingFolder, startupAvailable = true;

        internal MainWindow(string settingsFile, Action<string> apply, Func<bool> getStartup, Action<bool> setStartup)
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
            RefreshFolder();
            RefreshControls();
            Schedule();
        }

        private bool HasFolder { get { return !string.IsNullOrWhiteSpace(settings.Folder); } }

        internal async Task Start(bool atLogin)
        {
            // A login launch runs once, unless the timer also needs to keep running.
            if (!atLogin || !HasFolder) Restore();
            if (!HasFolder) return;
            if (atLogin && settings.Minutes > 0) MinimizeToTray();
            bool success = await Run(atLogin ? Operation.Automatic : Operation.Preview);
            if (atLogin && !IsVisible && !exiting && settings.Minutes == 0)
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
            BrowseButton.Background = new SolidColorBrush(Color.FromRgb(235, 242, 255));
            BrowseButton.Foreground = (Brush)FindResource("Blue");
        }

        private void RefreshControls()
        {
            BrowseButton.IsEnabled = Recursive.IsEnabled = !committing;
            ApplyButton.IsEnabled = HasFolder && working == null;
            PreviewButton.Visibility = selection != null && selection.Count > 1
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

        internal Task<bool> OpenFolder(string path)
        {
            settings.Folder = path;
            RefreshFolder();
            selection = null;
            return Run(Operation.Preview, true);
        }

        private async void ChangeRecursion(object sender, RoutedEventArgs e)
        {
            settings.Recursive = Recursive.IsChecked == true;
            if (HasFolder) await Run(Operation.Preview, true);
            else Save();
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

        private static string FileCount(int n)
        {
            int digit = n % 10;
            if (n % 100 >= 11 && n % 100 <= 14) return n + " файлов";
            return n + (digit == 1 ? " файл" : digit >= 2 && digit <= 4 ? " файла" : " файлов");
        }

        private async Task<bool> Run(Operation operation, bool saveFolder = false)
        {
            if (exiting || committing || changingFolder || !HasFolder) return false;
            if (working != null) working.Cancel();
            bool applied = false;
            var job = new CancellationTokenSource();
            working = job;
            timer.Stop();
            committing = operation == Operation.Manual || operation == Operation.Automatic;
            string avoid = operation == Operation.Another && selection != null ? selection.FileName : settings.LastPicture;
            string preferred = operation == Operation.Manual && previewing && selection != null ? selection.FileName : null;
            string folder = settings.Folder;
            bool recursive = settings.Recursive;
            Warn("");
            if (saveFolder) Save();
            RefreshControls();
            try
            {
                Selection next = await Task.Run(() => Selection.Next(folder, recursive, avoid, preferred, job.Token), job.Token);
                job.Token.ThrowIfCancellationRequested();
                selection = next;
                previewing = true;
                Photo.Source = next.Preview;
                Cover.Visibility = Visibility.Collapsed;
                Caption.Text = System.IO.Path.GetFileName(next.FileName);
                Caption.ToolTip = next.FileName;
                Caption.FontSize = 22;
                Description.Text = "Предпросмотр  ·  " + FileCount(next.Count);
                if (committing)
                {
                    await Task.Run(() => apply(next.FileName));
                    applied = true;
                    previewing = false;
                    settings.LastPicture = next.FileName;
                    Save();
                    Description.Text = "Обои установлены в " + DateTime.Now.ToString("HH:mm") + "  ·  " + FileCount(next.Count);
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
                    bool finish = closeAfterApply && applied && settings.Minutes == 0;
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

        private void ChooseInterval(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu
            {
                PlacementTarget = IntervalButton,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                MinWidth = IntervalButton.ActualWidth,
                FontSize = 14
            };
            foreach (int minutes in Intervals)
            {
                var item = new MenuItem { Header = IntervalName(minutes), IsChecked = minutes == settings.Minutes };
                item.Click += delegate { SetInterval(minutes); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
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
            TimerInfo.Visibility = settings.Minutes == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (settings.Minutes == 0 || !HasFolder || working != null) return;
            timer.Interval = TimeSpan.FromMinutes(settings.Minutes);
            TimerInfo.Text = "Следующая смена в " + DateTime.Now.Add(timer.Interval).ToString("HH:mm") +
                ". При закрытии окна таймер продолжит работу в области уведомлений.";
            timer.Start();
        }

        private async void TimerTick(object sender, EventArgs e)
        {
            await Run(Operation.Automatic);
        }
    }
}
