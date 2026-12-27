using System;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int ToggleProtectionId = 0x5101;
        private const int ToggleShieldId = 0x5102;

        // =====================================================================
        // 全局快捷键配置：想换快捷键只需改下面两个键码，改完重新构建即可。
        // 托盘菜单、设置窗口、新手引导的文案都会自动跟随，无需改其他文件。
        //
        // 虚拟键码对照：0x41-0x5A = A-Z，0x30-0x39 = 0-9，0x70-0x7B = F1-F12。
        // 若设置页提示“快捷键被其他程序占用”，说明该组合被别的软件抢先注册，
        // 换一个键码再试即可。已知常见的占用：
        //   Ctrl+Alt+A 截图、Ctrl+Alt+S 录屏、Ctrl+Alt+Z 提取消息（QQ 系）
        //   Ctrl+Alt+Y 百度网盘锁定、Ctrl+Alt+W 微信类工具
        //   Ctrl+Alt+M 音乐播放器静音类热键
        //   Ctrl+Alt+K KeePass 显示主窗口（本机实测被占用）
        // =====================================================================
        private const uint ProtectionVirtualKey = 0x50; // P —— 开关保护（P = protect；K 被 KeePass 占用，2026-12-27 实测 Ctrl+Alt+P 空闲）
        private const uint ShieldVirtualKey = 0x48;     // H —— 全屏遮蔽（M 在本机被占用，H = hide）

        // 界面显示用文本，由上面的键码自动生成，不要手改。
        public static string ProtectionHotkeyDisplay
        {
            get { return "Ctrl+Alt+" + (char)ProtectionVirtualKey; }
        }

        public static string ShieldHotkeyDisplay
        {
            get { return "Ctrl+Alt+" + (char)ShieldVirtualKey; }
        }

        public HotkeyWindow()
        {
            CreateParams parameters = new CreateParams();
            parameters.Caption = "PrivacyApertureHotkeys";
            parameters.Parent = NativeMethods.HWND_MESSAGE;
            CreateHandle(parameters);

            uint modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT;
            ProtectionHotkeyRegistered = NativeMethods.RegisterHotKey(Handle, ToggleProtectionId, modifiers, ProtectionVirtualKey);
            ShieldHotkeyRegistered = NativeMethods.RegisterHotKey(Handle, ToggleShieldId, modifiers, ShieldVirtualKey);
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
