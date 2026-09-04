using System;
using System.Drawing;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class PrivacyApplicationContext : ApplicationContext
    {
        private AppSettings settings;
        private readonly OverlayForm overlay;
        private readonly ProtectionState protectionState;
        private readonly NotifyIcon notifyIcon;
        private readonly Icon applicationIcon;
        private readonly HotkeyWindow hotkeys;
        private readonly InputWakeMonitor wakeInput;
        private readonly Timer idleTimer;
        private readonly ToolStripMenuItem protectionItem;
        private readonly ToolStripMenuItem shieldItem;
        private bool fallbackWakeOnAnyInput;
        private bool suppressNextToggle;
        private uint automaticWakeTick;
        private bool exiting;

        public PrivacyApplicationContext()
        {
            settings = AppSettings.Load();
            protectionState = new ProtectionState(settings.StartProtected);
            overlay = new OverlayForm(settings);

            protectionItem = new ToolStripMenuItem();
            protectionItem.Click += delegate { ToggleProtection(); };
            shieldItem = new ToolStripMenuItem();
            shieldItem.Click += delegate { ToggleShield(); };

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…");
            settingsItem.Click += delegate { ShowSettings(); };
            ToolStripMenuItem aboutItem = new ToolStripMenuItem("关于与安全边界");
            aboutItem.Click += delegate { ShowAbout(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApplication(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(protectionItem);
            menu.Items.Add(shieldItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(aboutItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            notifyIcon = new NotifyIcon();
            notifyIcon.ContextMenuStrip = menu;
            applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            notifyIcon.Icon = applicationIcon ?? SystemIcons.Shield;
            notifyIcon.Text = "隐私光圈";
            notifyIcon.Visible = true;
            notifyIcon.DoubleClick += delegate { ToggleProtection(); };

            hotkeys = new HotkeyWindow();
            hotkeys.ToggleProtectionRequested += delegate { ToggleProtection(); };
            hotkeys.ToggleShieldRequested += delegate { ToggleShield(); };

            wakeInput = new InputWakeMonitor();
            wakeInput.WakeRequested += WakeFromAutomaticShield;

            idleTimer = new Timer();
            idleTimer.Interval = 500;
            idleTimer.Tick += CheckIdleState;

            ApplyOverlayState();
            UpdateUiState();
            ShowStartupGuideIfNeeded();
            idleTimer.Start();
        }

        private void ToggleProtection()
        {
            if (protectionState.AutomaticShield)
            {
                RestoreAutomaticShield(false);
                return;
            }
            if (ConsumeSuppressedToggle()) return;

            protectionState.ToggleProtection();
            ApplyOverlayState();
            UpdateUiState();
        }

        private void ToggleShield()
        {
            if (protectionState.AutomaticShield)
            {
                RestoreAutomaticShield(false);
                return;
            }
            if (ConsumeSuppressedToggle()) return;

            protectionState.ToggleManualShield();
            ApplyOverlayState();
            UpdateUiState();
        }

        private void CheckIdleState(object sender, EventArgs e)
        {
            if (protectionState.AutomaticShield)
            {
                if (fallbackWakeOnAnyInput && NativeMethods.GetIdleMilliseconds() < 1000U)
                {
                    RestoreAutomaticShield(true);
                }
                return;
            }

            if (!settings.AutoFullShield || protectionState.ManualShield)
            {
                return;
            }

            uint idleMilliseconds = NativeMethods.GetIdleMilliseconds();
            if (idleMilliseconds >= ((uint)settings.IdleSeconds * 1000U))
            {
                EnterAutomaticShield();
            }
        }

        private void EnterAutomaticShield()
        {
            if (!protectionState.TryEnterAutomaticShield()) return;
            fallbackWakeOnAnyInput = !wakeInput.Start();
            ApplyOverlayState();
            UpdateUiState();
        }

        private void WakeFromAutomaticShield(object sender, WakeInputEventArgs e)
        {
            RestoreAutomaticShield(true);
        }

        private void RestoreAutomaticShield(bool suppressFollowingToggle)
        {
            if (!protectionState.RestoreAutomaticShield()) return;
            wakeInput.StopAfterWake();
            fallbackWakeOnAnyInput = false;
            suppressNextToggle = suppressFollowingToggle;
            automaticWakeTick = unchecked((uint)Environment.TickCount);
            ApplyOverlayState();
            UpdateUiState();
        }

        private bool ConsumeSuppressedToggle()
        {
            if (!suppressNextToggle) return false;
            suppressNextToggle = false;
            uint elapsed = unchecked((uint)Environment.TickCount) - automaticWakeTick;
            return elapsed <= 750U;
        }

        private void ApplyOverlayState()
        {
            overlay.ApplyProtectionState(
                protectionState.OverlayEnabled,
                protectionState.FullShield);
        }

        private void ShowSettings()
        {
            using (SettingsForm form = new SettingsForm(settings))
            {
                form.SetHotkeyStatus(
                    hotkeys.ProtectionHotkeyRegistered,
                    hotkeys.ShieldHotkeyRegistered,
                    overlay.LastRendererError);
                form.PreviewChanged += delegate
                {
                    overlay.ApplySettings(form.ResultSettings);
                };

                DialogResult result = form.ShowDialog();
                if (result == DialogResult.OK)
                {
                    settings = form.ResultSettings;
                    try
                    {
                        settings.Save();
                    }
                    catch (Exception exception)
                    {
                        MessageBox.Show(
                            "设置暂时无法保存：\r\n" + exception.Message,
                            "隐私光圈",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                }
                overlay.ApplySettings(settings);
                ApplyOverlayState();
            }
        }

        private void ShowStartupGuideIfNeeded()
        {
            if (settings.HasSeenStartupGuide)
            {
                return;
            }

            using (SettingsGuideForm guide = new SettingsGuideForm())
            {
                guide.ShowDialog();
            }
            settings.HasSeenStartupGuide = true;
            try
            {
                settings.Save();
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    "新手引导状态暂时无法保存：\r\n" + exception.Message,
                    "隐私光圈",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private static void ShowAbout()
        {
            MessageBox.Show(
                "隐私光圈 1.0.1\r\n\r\n" +
                "用途：降低身边路人看到屏幕内容的概率。\r\n\r\n" +
                "边界：它不是访问控制，也不能替代 Windows 锁屏。" +
                "录屏、远程控制、管理员程序和外部摄像头可能绕过或记录原始内容。" +
                "长时间离开请使用 Win+L。\r\n\r\n" +
                "本程序不联网、不上传、不包含遥测。",
                "关于隐私光圈",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void UpdateUiState()
        {
            if (protectionState.AutomaticShield)
            {
                protectionItem.Text = protectionState.ProtectionEnabled
                    ? "自动遮罩中（原状态：保护中）"
                    : "自动遮罩中（原状态：未保护）";
                shieldItem.Text = "恢复自动遮罩前状态（Ctrl+Alt+F）";
                shieldItem.Enabled = true;
                notifyIcon.Text = "隐私光圈：自动全屏遮罩中";
                return;
            }

            protectionItem.Text = protectionState.ProtectionEnabled
                ? "✓ 保护已开启（Ctrl+Alt+B）"
                : "开启保护（Ctrl+Alt+B）";
            shieldItem.Text = protectionState.ManualShield
                ? "恢复鼠标光圈（Ctrl+Alt+F）"
                : "立即全遮蔽（Ctrl+Alt+F）";
            shieldItem.Enabled = true;
            if (!protectionState.ProtectionEnabled)
            {
                notifyIcon.Text = "隐私光圈：未开启";
            }
            else if (protectionState.ManualShield)
            {
                notifyIcon.Text = "隐私光圈：已全遮蔽";
            }
            else
            {
                notifyIcon.Text = "隐私光圈：保护中";
            }
        }

        private void ExitApplication()
        {
            if (exiting)
            {
                return;
            }
            exiting = true;
            idleTimer.Stop();
            wakeInput.Stop();
            overlay.ApplyProtectionState(false, false);
            notifyIcon.Visible = false;
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            if (!exiting)
            {
                exiting = true;
                idleTimer.Stop();
                wakeInput.Stop();
                overlay.ApplyProtectionState(false, false);
                notifyIcon.Visible = false;
            }

            idleTimer.Dispose();
            wakeInput.Dispose();
            hotkeys.Dispose();
            notifyIcon.Dispose();
            if (applicationIcon != null) applicationIcon.Dispose();
            overlay.Dispose();
            base.ExitThreadCore();
        }
    }
}
