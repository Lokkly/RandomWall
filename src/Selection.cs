using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    internal sealed class Selection
    {
        public readonly string FileName;
        public readonly int Count;
        public readonly BitmapSource Preview;

        private Selection(string path, int count, BitmapSource preview)
        {
            FileName = path;
            Count = count;
            Preview = preview;
        }

        // Scan again on each change so additions and deletions take effect immediately.
        public static Selection Next(string folder, bool recursive, string avoid, string preferred,
                                     CancellationToken token)
        {
            var files = Pictures.Scan(folder, recursive, token);
            if (files.Count == 0)
                throw new InvalidDataException("Нет изображений. Добавьте файлы JPG, PNG, BMP, GIF или TIFF.");

            // Keep the previous image as a fallback if all alternatives are unreadable.
            int previous = files.FindIndex(p => string.Equals(p, avoid, StringComparison.OrdinalIgnoreCase));
            if (previous >= 0)
            {
                string last = files[previous];
                files.RemoveAt(previous);
                files.Add(last);
            }
            int first = files.FindIndex(p => string.Equals(p, preferred, StringComparison.OrdinalIgnoreCase));
            if (first > 0)
            {
                string choice = files[first];
                files.RemoveAt(first);
                files.Insert(0, choice);
            }
            foreach (string path in files)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    return new Selection(path, files.Count, Decode(path));
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is NotSupportedException || ex is FileFormatException ||
                          ex is UnauthorizedAccessException || ex is COMException || ex is ArgumentException))
                        throw;
                }
            }
            throw new InvalidDataException("Не удалось открыть изображения. Проверьте файлы и права доступа к ним.");
        }

        private static BitmapSource Decode(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                // Inspect dimensions first, then decode a bounded preview and release the file.
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                BitmapFrame frame = decoder.Frames[0];
                int width = frame.PixelWidth, height = frame.PixelHeight;
                if (width <= 0 || height <= 0) throw new FileFormatException();
                stream.Position = 0;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (width >= height && width > 1440) bitmap.DecodePixelWidth = 1440;
                if (height > width && height > 1440) bitmap.DecodePixelHeight = 1440;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }
    }
}
