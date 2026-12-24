using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace RandomWall
{
    internal sealed class GlobalHotkey : IDisposable
    {
        private const int WmHotkey = 0x0312;
        private const uint ModNoRepeat = 0x4000;
        private const int AlreadyRegistered = 1409;
        private static readonly IntPtr HwndMessage = new IntPtr(-3);
        private readonly Action triggered;
        private HwndSource receiver;
        private int activeId;
        private bool disposed;

        public GlobalHotkey(Action triggered)
        {
            if (triggered == null) throw new ArgumentNullException("triggered");
            this.triggered = triggered;
        }

        public static bool IsValid(ModifierKeys modifiers, Key key)
        {
            const ModifierKeys ctrl = ModifierKeys.Control, alt = ModifierKeys.Alt, shift = ModifierKeys.Shift;
            bool validModifiers = modifiers == (ctrl | alt) || modifiers == (ctrl | shift)
                || modifiers == (alt | shift) || modifiers == (ctrl | alt | shift);
            return validModifiers && ((key >= Key.A && key <= Key.Z)
                || (key >= Key.D0 && key <= Key.D9)
                || (key >= Key.F1 && key <= Key.F24 && key != Key.F12));
        }

        public static string Display(ModifierKeys modifiers, Key key)
        {
            if (key == Key.None) return "Не назначено";
            string label = "";
            if ((modifiers & ModifierKeys.Control) != 0) label += "Ctrl + ";
            if ((modifiers & ModifierKeys.Alt) != 0) label += "Alt + ";
            if ((modifiers & ModifierKeys.Shift) != 0) label += "Shift + ";
            if ((modifiers & ModifierKeys.Windows) != 0) label += "Win + ";
            return label + (key >= Key.D0 && key <= Key.D9
                ? ((int)key - (int)Key.D0).ToString() : key.ToString());
        }

        public void Set(ModifierKeys modifiers, Key key)
        {
            if (disposed) throw new ObjectDisposedException("GlobalHotkey");
            if (key == Key.None)
            {
                if (activeId != 0 && !UnregisterHotKey(receiver.Handle, activeId))
                    throw new InvalidOperationException("Не удалось отключить сочетание клавиш.");
                activeId = 0;
                return;
            }
            if (key == Key.F12 || (modifiers & ModifierKeys.Windows) != 0)
                throw new InvalidOperationException("F12 и сочетания с Win зарезервированы Windows.");
            if (!IsValid(modifiers, key))
                throw new InvalidOperationException("Выберите хотя бы две клавиши из Ctrl, Alt, Shift и добавьте букву A–Z, цифру или F1–F24, кроме F12.");

            // Каждое сочетание имеет свой ID. Три младших бита — Alt, Ctrl, Shift.
            int vk = KeyInterop.VirtualKeyFromKey(key);
            int id = (vk << 3) | (int)modifiers;
            if (id == activeId) return;
            if (receiver == null)
            {
                try
                {
                    // Служебное окно принимает WM_HOTKEY, даже если главное окно ещё не показано.
                    receiver = new HwndSource(new HwndSourceParameters("RandomWall.Hotkey")
                    {
                        ParentWindow = HwndMessage,
                        WindowStyle = 0,
                        HwndSourceHook = ProcessMessage
                    });
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Не удалось включить обработку горячих клавиш.", ex);
                }
            }

            // Сначала регистрируем новое сочетание, чтобы при конфликте оставить старое.
            if (!RegisterHotKey(receiver.Handle, id, (uint)modifiers | ModNoRepeat, (uint)vk))
            {
                int error = Marshal.GetLastWin32Error();
                string text = Display(modifiers, key);
                if (error == AlreadyRegistered)
                    throw new InvalidOperationException(text + " уже используется. Выберите другое сочетание.");
                throw new InvalidOperationException("Windows не удалось назначить " + text
                    + " (код " + error + "). Выберите другое сочетание.");
            }
            if (activeId != 0 && !UnregisterHotKey(receiver.Handle, activeId))
            {
                UnregisterHotKey(receiver.Handle, id);
                throw new InvalidOperationException("Не удалось отключить прежнее сочетание клавиш.");
            }
            activeId = id;
        }

        private IntPtr ProcessMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            int id = activeId;
            if (message == WmHotkey && id != 0 && wParam == new IntPtr(id))
            {
                handled = true;
                receiver.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (activeId == id) triggered();
                }));
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (receiver == null) return;
            if (activeId != 0) UnregisterHotKey(receiver.Handle, activeId);
            activeId = 0;
            receiver.Dispose();
            receiver = null;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    }
}
