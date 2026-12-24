using System;
using System.IO;
using System.Windows.Input;
using System.Xml.Linq;

namespace RandomWall
{
    internal sealed class Settings
    {
        public static readonly string DefaultFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RandomWall", "settings.xml");

        public string Folder = "";
        public string LastPicture = "";
        public bool Recursive;
        public int Minutes;
        public bool HotkeyEnabled = true;
        public ModifierKeys Modifiers = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
        public Key Shortcut = Key.W;

        public static Settings Load(string file)
        {
            if (!File.Exists(file)) return new Settings();
            XElement root = XElement.Load(file);
            if (root.Name != "RandomWall") throw new InvalidDataException();
            var value = new Settings
            {
                Folder = (string)root.Element("Folder") ?? "",
                LastPicture = (string)root.Element("LastPicture") ?? "",
                Recursive = (bool?)root.Element("Recursive") ?? false,
                Minutes = (int?)root.Element("Minutes") ?? 0,
                HotkeyEnabled = (bool?)root.Element("HotkeyEnabled") ?? true
            };
            Key key;
            ModifierKeys modifiers;
            if (Enum.TryParse((string)root.Element("Modifiers"), out modifiers) &&
                Enum.TryParse((string)root.Element("Shortcut"), out key) && GlobalHotkey.IsValid(modifiers, key))
            {
                value.Modifiers = modifiers;
                value.Shortcut = key;
            }
            return value;
        }

        public void Save(string file)
        {
            string dir = Path.GetDirectoryName(file);
            Directory.CreateDirectory(dir);
            string temp = Path.Combine(dir, Path.GetRandomFileName());
            try
            {
                new XElement("RandomWall",
                    new XElement("Folder", Folder),
                    new XElement("LastPicture", LastPicture),
                    new XElement("Recursive", Recursive),
                    new XElement("Minutes", Minutes),
                    new XElement("HotkeyEnabled", HotkeyEnabled),
                    new XElement("Modifiers", Modifiers.ToString()),
                    new XElement("Shortcut", Shortcut.ToString())).Save(temp);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
