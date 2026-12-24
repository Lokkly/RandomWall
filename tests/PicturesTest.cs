using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace RandomWall
{
    internal static class PicturesTest
    {
        private static void CheckFiles(string folder, bool recursive, List<string> expected)
        {
            var actual = Pictures.Scan(folder, recursive, CancellationToken.None);
            if (actual.Count != expected.Count || !new HashSet<string>(actual).SetEquals(expected))
                throw new Exception("Unexpected files: " + string.Join(", ", actual));
        }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "RandomWall-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var expected = new List<string>();
                CheckFiles(root, true, expected);

                string nested = Path.Combine(root, "Фото 1.jpg", "Лето");
                Directory.CreateDirectory(nested);
                File.WriteAllText(Path.Combine(root, "skip.jpg.txt"), "");
                File.WriteAllText(Path.Combine(root, "skip"), "");
                File.WriteAllText(Path.Combine(root, "skip.jpeg2"), "");
                string extra = Path.Combine(nested, "Пейзаж.PnG");
                File.WriteAllText(extra, "");
                foreach (string ext in new[] { "JPG", "jpeg", "JFiF", "jpe", "png", "Bmp", "gif", "tif", "TIFF" })
                {
                    string path = Path.Combine(root, "Изображение." + ext);
                    File.WriteAllText(path, "");
                    expected.Add(path);
                }

                CheckFiles(Path.Combine(root, "."), false, expected);
                expected.Add(extra);
                CheckFiles(root, true, expected);
                File.Delete(extra);
                expected.Remove(extra);
                CheckFiles(root, true, expected);

                try
                {
                    Pictures.Scan(Path.Combine(root, "missing"), true, CancellationToken.None);
                    throw new Exception("Missing folder did not cause an error.");
                }
                catch (DirectoryNotFoundException) { }

                try
                {
                    Pictures.Scan(root, true, new CancellationToken(true));
                    throw new Exception("Cancellation was ignored.");
                }
                catch (OperationCanceledException) { }
            }
            finally
            {
                Directory.Delete(root, true);
            }
            Console.WriteLine("PicturesTest passed.");
        }
    }
}
