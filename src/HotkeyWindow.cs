using System;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int ToggleProtectionId = 0x5101;
        private const int ToggleShieldId = 0x5102;

        public HotkeyWindow()
        {
            CreateParams parameters = new CreateParams();
            parameters.Caption = "PrivacyApertureHotkeys";
            parameters.Parent = NativeMethods.HWND_MESSAGE;
            CreateHandle(parameters);

            uint modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT;
            ProtectionHotkeyRegistered = NativeMethods.RegisterHotKey(Handle, ToggleProtectionId, modifiers, 0x42);
            ShieldHotkeyRegistered = NativeMethods.RegisterHotKey(Handle, ToggleShieldId, modifiers, 0x46);
        }

        public event EventHandler ToggleProtectionRequested;
        public event EventHandler ToggleShieldRequested;

        public bool ProtectionHotkeyRegistered { get; private set; }

        public bool ShieldHotkeyRegistered { get; private set; }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NativeMethods.WM_HOTKEY)
            {
                int id = message.WParam.ToInt32();
                if (id == ToggleProtectionId && ToggleProtectionRequested != null)
                {
                    ToggleProtectionRequested(this, EventArgs.Empty);
                }
                else if (id == ToggleShieldId && ToggleShieldRequested != null)
                {
                    ToggleShieldRequested(this, EventArgs.Empty);
                }
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                if (ProtectionHotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, ToggleProtectionId);
                }
                if (ShieldHotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, ToggleShieldId);
                }
                DestroyHandle();
            }
        }
    }
}
