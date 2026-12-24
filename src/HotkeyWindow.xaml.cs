using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RandomWall
{
    public partial class HotkeyWindow : Window
    {
        private readonly Action<ModifierKeys, Key> save;
        private ModifierKeys modifiers;
        private Key key;

        internal HotkeyWindow(ModifierKeys currentModifiers, Key currentKey, Action<ModifierKeys, Key> save)
        {
            InitializeComponent();
            this.save = save;
            SetShortcut(currentModifiers, currentKey);
        }

        private void CaptureKey(object sender, KeyEventArgs e)
        {
            Key pressed = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys held = Keyboard.Modifiers;
            if (pressed == Key.Tab || (pressed == Key.F4 && held == ModifierKeys.Alt) ||
                (pressed == Key.Space && held == ModifierKeys.None && Keyboard.FocusedElement is Button))
                return;

            e.Handled = true;
            if (e.IsRepeat) return;
            switch (pressed)
            {
                case Key.Escape:
                    DialogResult = false;
                    return;
                case Key.Enter:
                    if (SaveButton.IsEnabled) SaveShortcut(sender, e);
                    return;
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                case Key.RightAlt:
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LWin:
                case Key.RWin:
                    return;
            }
            SetShortcut(held, pressed);
        }

        private void SetShortcut(ModifierKeys held, Key pressed)
        {
            modifiers = held;
            key = pressed;
            bool valid = GlobalHotkey.IsValid(modifiers, key);
            Shortcut.Text = valid ? GlobalHotkey.Display(modifiers, key) : "Попробуйте другое сочетание";
            SaveButton.IsEnabled = valid;
            Error.Visibility = Visibility.Collapsed;
        }

        private void RestoreDefault(object sender, RoutedEventArgs e)
        {
            SetShortcut(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.W);
        }

        private void SaveShortcut(object sender, RoutedEventArgs e)
        {
            try { save(modifiers, key); }
            catch (InvalidOperationException ex)
            {
                Error.Text = ex.Message;
                Error.Visibility = Visibility.Visible;
                return;
            }
            DialogResult = true;
        }
    }
}
