using System;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace RandomWall
{
    internal static class LoginStartup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "RandomWall";
        private const string Suffix = "\" --login";
        private static readonly string Command = "\"" + Assembly.GetExecutingAssembly().Location + Suffix;

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && string.Equals(ReadCommand(key), Command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Не удалось проверить автозапуск в реестре Windows.", ex);
            }
        }

        public static void SetEnabled(bool enabled)
        {
            if (enabled && Command.Length > 260)
                throw new InvalidOperationException("Путь слишком длинный для автозапуска. Переместите программу в папку с более коротким путём.");

            try
            {
                using (var key = enabled ? Registry.CurrentUser.CreateSubKey(RunKey)
                                         : Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null && !enabled) return;
                    if (key == null) throw new InvalidOperationException("Не удалось открыть автозапуск Windows.");

                    string previous = ReadCommand(key);
                    if (previous != null && !IsOurCommand(previous))
                    {
                        if (!enabled) return;
                        throw new InvalidOperationException("Имя RandomWall в автозапуске уже занято другой программой.");
                    }

                    if (enabled)
                        key.SetValue(Name, Command, RegistryValueKind.String);
                    else if (previous != null)
                        key.DeleteValue(Name, false);
                }
            }
            catch (InvalidOperationException) { throw; }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Не удалось изменить автозапуск. Проверьте права доступа к реестру Windows.", ex);
            }
        }

        private static string ReadCommand(RegistryKey key)
        {
            if (!key.GetValueNames().Contains(Name, StringComparer.OrdinalIgnoreCase)) return null;
            // Значение другого типа занято, даже если его нельзя прочитать как строку.
            if (key.GetValueKind(Name) != RegistryValueKind.String) return string.Empty;
            return key.GetValue(Name, string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
        }

        internal static bool IsOurCommand(string command)
        {
            if (string.Equals(command, Command, StringComparison.OrdinalIgnoreCase)) return true;
            // После переноса программы разрешаем заменить только запись в нашем формате.
            return command != null && command.StartsWith("\"", StringComparison.Ordinal)
                && command.EndsWith(@"\RandomWall.exe" + Suffix, StringComparison.OrdinalIgnoreCase)
                && command.IndexOf('"', 1) == command.Length - Suffix.Length
                && (command.Substring(1, 2) == @"\\" || command.Substring(2, 2) == @":\");
        }
    }
}
