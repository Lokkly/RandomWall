using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;

namespace RandomWall
{
    internal static class Pictures
    {
        private static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".jfif", ".jpe", ".png", ".bmp", ".gif", ".tif", ".tiff"
        };

        public static List<string> Scan(string folder, bool includeSubfolders, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("Папка не найдена или недоступна. Выберите другую папку.");

            var files = new List<string>();
            var root = new DirectoryInfo(folder);
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var current = pending.Pop();
                try
                {
                    foreach (var entry in current.EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        var child = entry as DirectoryInfo;
                        if (child != null)
                        {
                            // Ссылки и точки соединения могут вести обратно в родительскую папку.
                            if (includeSubfolders && (child.Attributes & FileAttributes.ReparsePoint) == 0)
                                pending.Push(child);
                        }
                        else if (Extensions.Contains(entry.Extension))
                        {
                            files.Add(entry.FullName);
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException))
                        throw;
                    if (current == root)
                        throw new IOException("Не удалось прочитать папку. Проверьте права доступа.", ex);
                }
            }

            // Перемешивание Фишера — Йетса. У соседних вызовов Scan может совпадать системное время.
            var random = new Random(Guid.NewGuid().GetHashCode());
            for (int i = files.Count - 1; i > 0; i--)
            {
                token.ThrowIfCancellationRequested();
                int j = random.Next(i + 1);
                string item = files[i];
                files[i] = files[j];
                files[j] = item;
            }
            return files;
        }
    }
}
