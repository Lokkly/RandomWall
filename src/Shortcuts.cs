using System;
using System.Windows;
using System.Windows.Input;

namespace RandomWall
{
    public partial class MainWindow
    {
        private readonly GlobalHotkey hotkey;
        private readonly Action<ModifierKeys, Key> bindShortcut;
        private bool shortcutActive, editingShortcut;
        private bool RunInTray { get { return shortcutActive || settings.Minutes > 0; } }

        private void InitializeShortcut()
        {
            ShortcutButton.Content = GlobalHotkey.Display(settings.Modifiers, settings.Shortcut);
            if (HasFolder && settings.HotkeyEnabled)
            {
                try
                {
                    bindShortcut(settings.Modifiers, settings.Shortcut);
                    shortcutActive = true;
                }
                catch (InvalidOperationException ex) { ShortcutError(ex.Message); }
            }
            ShortcutSwitch.IsChecked = shortcutActive;
        }

        private void ShortcutError(string text)
        {
            ShortcutWarning.Text = text;
            ShortcutWarning.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ConfigureShortcut(ModifierKeys modifiers, Key key)
        {
            bindShortcut(modifiers, key);
            shortcutActive = settings.HotkeyEnabled = key != Key.None;
            if (shortcutActive)
            {
                settings.Modifiers = modifiers;
                settings.Shortcut = key;
                ShortcutButton.Content = GlobalHotkey.Display(modifiers, key);
            }
            ShortcutSwitch.IsChecked = shortcutActive;
            ShortcutError("");
            Save();
            if (settings.Minutes == 0) Schedule();
        }

        private void ToggleShortcut(object sender, RoutedEventArgs e)
        {
            try { ConfigureShortcut(settings.Modifiers, ShortcutSwitch.IsChecked == true ? settings.Shortcut : Key.None); }
            catch (InvalidOperationException ex)
            {
                ShortcutSwitch.IsChecked = shortcutActive;
                ShortcutError(ex.Message);
            }
        }

        private void EditShortcut(object sender, RoutedEventArgs e)
        {
            editingShortcut = true;
            try
            {
                var dialog = new HotkeyWindow(settings.Modifiers, settings.Shortcut, ConfigureShortcut);
                dialog.Owner = this;
                dialog.ShowDialog();
            }
            finally { editingShortcut = false; }
        }

        private async void ShortcutPressed()
        {
            if (shortcutActive && !editingShortcut && !changingFolder && !exiting && working == null)
                await Run(Operation.Automatic);
        }
    }
}
