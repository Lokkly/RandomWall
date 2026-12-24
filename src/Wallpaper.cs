using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    internal static class Wallpaper
    {
        public static void Apply(string sourcePath)
        {
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException("Изображение удалено или недоступно.", sourcePath);

            IDesktopWallpaper desktop = null;
            try
            {
                desktop = (IDesktopWallpaper)new DesktopWallpaper();
                string path = Path.GetFullPath(sourcePath);
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".gif":
                    case ".tif":
                    case ".tiff":
                        string current;
                        desktop.GetWallpaper(null, out current);
                        path = CacheFirstFrame(path, current);
                        break;
                }

                // null означает все мониторы. Режим размещения Windows сохраняется.
                int result = desktop.SetWallpaper(null, path);
                if (result < 0)
                    throw new InvalidOperationException(
                        "Windows не удалось установить обои (код 0x" + result.ToString("X8") + ").");
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException("Нет доступа к файлу или настройкам фона Windows.", ex);
            }
            catch (COMException ex)
            {
                throw new InvalidOperationException("Не удалось открыть настройки фона Windows.", ex);
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("Не удалось прочитать изображение или сохранить копию для обоев.", ex);
            }
            finally
            {
                if (desktop != null) Marshal.ReleaseComObject(desktop);
            }
        }

        private static string CacheFirstFrame(string sourcePath, string current)
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RandomWall", "Cache");
            Directory.CreateDirectory(directory);

            // Два файла позволяют подготовить новый фон, не перезаписывая действующий.
            string path = Path.Combine(directory, "frame-a.png");
            if (string.Equals(path, current, StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(directory, "frame-b.png");

            string temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                WriteFirstFrame(sourcePath, temporary);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return path;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        internal static void WriteFirstFrame(string sourcePath, string destination)
        {
            using (var input = File.OpenRead(sourcePath))
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
            {
                var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var pixels = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(pixels));
                encoder.Save(output);
            }
        }

        [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
        private class DesktopWallpaper { }

        // Первые два метода IDesktopWallpaper в порядке объявления в ShObjIdl_core.h.
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDesktopWallpaper
        {
            [PreserveSig]
            int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor,
                [MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor,
                [MarshalAs(UnmanagedType.LPWStr)] out string path);
        }
    }
}
