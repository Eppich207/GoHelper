using System;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    // Invisible window that receives the global shortcut (RegisterHotKey).
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        const int Id = 1;
        bool registered;
        public event Action Pressed;

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        public bool Set(string shortcut)
        {
            Clear();
            if (string.IsNullOrWhiteSpace(shortcut)) return true;
            if (!Hotkey.TryParse(shortcut, out var mods, out var vk)) return false;
            registered = Native.RegisterHotKey(Handle, Id, mods | Hotkey.MOD_NOREPEAT, vk);
            return registered;
        }

        void Clear()
        {
            if (registered) Native.UnregisterHotKey(Handle, Id);
            registered = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == Id) Pressed?.Invoke();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Clear();
            DestroyHandle();
        }
    }
}
