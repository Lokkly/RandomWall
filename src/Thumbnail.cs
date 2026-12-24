using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RandomWall
{
    internal static class Thumbnail
    {
        public static BitmapSource Load(string path, int size)
        {
            if (size <= 0) return null;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    var frame = decoder.Frames[0];
                    int w = frame.PixelWidth, h = frame.PixelHeight, side = Math.Min(w, h);
                    if (side <= 0) return null;

                    // Copy only the final tile so the cache retains neither the decoder nor its stream.
                    var crop = new CroppedBitmap(frame, new Int32Rect((w - side) / 2, (h - side) / 2, side, side));
                    double scale = (double)size / side;
                    var tile = new WriteableBitmap(new TransformedBitmap(crop, new ScaleTransform(scale, scale)));
                    tile.Freeze();
                    return tile;
                }
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException || ex is COMException ||
                    ex is ArgumentException || ex is FormatException || ex is NotSupportedException ||
                    ex is InvalidOperationException || ex is OverflowException) return null;
                throw;
            }
        }
    }
}
