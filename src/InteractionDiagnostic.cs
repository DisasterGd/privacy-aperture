using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal static class InteractionDiagnostic
    {
        private const uint MouseEventLeftDown = 0x0002;
        private const uint MouseEventLeftUp = 0x0004;
        private const uint MouseEventRightDown = 0x0008;
        private const uint MouseEventRightUp = 0x0010;
        private const uint KeyboardEventKeyUp = 0x0002;
        private const byte VirtualKeyControl = 0x11;
        private const byte VirtualKeyMenu = 0x12;
        private const byte VirtualKeyH = 0x48;

        public static bool Run(string reportPath)
        {
            int leftDownReceived = 0;
            int leftUpReceived = 0;
            int rightDownReceived = 0;
            int rightUpReceived = 0;
            int keyboardDownReceived = 0;
            int keyboardUpReceived = 0;
            int mouseWakeCount = 0;
            bool keyboardWakeReceived = false;
            int manualWakeRestoredCount = 0;
            bool wakeMonitorStarted = false;
            bool rendererActive = false;
            string rendererError = null;
            Point originalCursor = Cursor.Position;
            int phase = 0;
            ProtectionState manualState = new ProtectionState(true);

            AppSettings settings = new AppSettings();
            settings.AutoFullShield = false;

            using (Form target = new Form())
            using (Panel inputSurface = new Panel())
            using (OverlayForm overlay = new OverlayForm(settings))
            using (InputWakeMonitor wakeMonitor = new InputWakeMonitor())
            using (Timer timer = new Timer())
            {
                target.Text = "Privacy Aperture Interaction Diagnostic";
                target.StartPosition = FormStartPosition.CenterScreen;
                target.ClientSize = new Size(520, 320);
                target.TopMost = true;
                target.ShowInTaskbar = false;
                target.KeyPreview = true;
                target.KeyDown += delegate { keyboardDownReceived++; };
                target.KeyUp += delegate { keyboardUpReceived++; };

                inputSurface.Dock = DockStyle.Fill;
                inputSurface.BackColor = Color.FromArgb(37, 99, 235);
                inputSurface.TabStop = true;
                inputSurface.MouseDown += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) leftDownReceived++;
                    if (e.Button == MouseButtons.Right) rightDownReceived++;
                };
                inputSurface.MouseUp += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) leftUpReceived++;
                    if (e.Button == MouseButtons.Right) rightUpReceived++;
                };
                target.Controls.Add(inputSurface);
                target.Show();
                target.Activate();
                inputSurface.Focus();
                Application.DoEvents();

                wakeMonitor.WakeRequested += delegate(object sender, WakeInputEventArgs e)
                {
                    if (manualState.ManualShield)
                    {
                        manualState.ToggleManualShield();
                        manualWakeRestoredCount++;
                    }
                    if (e.Kind == WakeInputKind.MouseButton)
                    {
                        mouseWakeCount++;
                        wakeMonitor.StopAfterWake();
                    }
                    if (e.Kind == WakeInputKind.Keyboard)
                    {
                        keyboardWakeReceived = true;
                        wakeMonitor.StopAfterWake();
                    }
                    overlay.ApplyProtectionState(
                        manualState.OverlayEnabled,
                        manualState.FullShield);
                };

                overlay.ApplyProtectionState(
                    manualState.OverlayEnabled,
                    manualState.FullShield);
                timer.Interval = 650;
                timer.Tick += delegate
                {
                    Point center = inputSurface.PointToScreen(new Point(inputSurface.Width / 2, inputSurface.Height / 2));
                    if (phase == 0)
                    {
                        rendererActive = overlay.RendererActive;
                        rendererError = overlay.LastRendererError;
                        SetCursorPos(center.X, center.Y);
                        phase = 1;
                        timer.Interval = 100;
                    }
                    else if (phase == 1)
                    {
                        mouse_event(MouseEventLeftDown | MouseEventLeftUp, 0, 0, 0, UIntPtr.Zero);
                        phase = 2;
                        timer.Interval = 180;
                    }
                    else if (phase == 2)
                    {
                        mouse_event(MouseEventRightDown | MouseEventRightUp, 0, 0, 0, UIntPtr.Zero);
                        phase = 3;
                    }
                    else if (phase == 3)
                    {
                        manualState.ToggleManualShield();
                        overlay.ApplyProtectionState(
                            manualState.OverlayEnabled,
                            manualState.FullShield);
                        wakeMonitorStarted = wakeMonitor.Start();
                        mouse_event(MouseEventLeftDown, 0, 0, 0, UIntPtr.Zero);
                        phase = 4;
                    }
                    else if (phase == 4)
                    {
                        mouse_event(MouseEventLeftUp, 0, 0, 0, UIntPtr.Zero);
                        phase = 5;
                    }
                    else if (phase == 5)
                    {
                        manualState.ToggleManualShield();
                        overlay.ApplyProtectionState(
                            manualState.OverlayEnabled,
                            manualState.FullShield);
                        wakeMonitorStarted = wakeMonitor.Start() && wakeMonitorStarted;
                        mouse_event(MouseEventRightDown | MouseEventRightUp, 0, 0, 0, UIntPtr.Zero);
                        phase = 6;
                    }
                    else if (phase == 6)
                    {
                        manualState.ToggleManualShield();
                        overlay.ApplyProtectionState(
                            manualState.OverlayEnabled,
                            manualState.FullShield);
                        wakeMonitorStarted = wakeMonitor.Start() && wakeMonitorStarted;
                        keybd_event(VirtualKeyControl, 0, 0, UIntPtr.Zero);
                        phase = 7;
                    }
                    else if (phase == 7)
                    {
                        // Continue the Ctrl+Alt+H combination after the wake
                        // message has had a chance to run. Every key must still
                        // be swallowed as part of the deferred hook lifetime.
                        keybd_event(VirtualKeyMenu, 0, 0, UIntPtr.Zero);
                        phase = 8;
                    }
                    else if (phase == 8)
                    {
                        keybd_event(VirtualKeyH, 0, 0, UIntPtr.Zero);
                        phase = 9;
                    }
                    else if (phase == 9)
                    {
                        keybd_event(VirtualKeyH, 0, KeyboardEventKeyUp, UIntPtr.Zero);
                        phase = 10;
                    }
                    else if (phase == 10)
                    {
                        keybd_event(VirtualKeyMenu, 0, KeyboardEventKeyUp, UIntPtr.Zero);
                        phase = 11;
                    }
                    else if (phase == 11)
                    {
                        keybd_event(VirtualKeyControl, 0, KeyboardEventKeyUp, UIntPtr.Zero);
                        phase = 12;
                    }
                    else
                    {
                        timer.Stop();
                        overlay.SetProtectionEnabled(false);
                        target.Hide();
                        Application.ExitThread();
                    }
                };
                timer.Start();
                Application.Run();
            }

            SetCursorPos(originalCursor.X, originalCursor.Y);
            bool normalLeftClickPassed = leftDownReceived == 1 && leftUpReceived == 1;
            bool normalRightClickPassed = rightDownReceived == 1 && rightUpReceived == 1;
            bool automaticWakeClicksBlocked = normalLeftClickPassed && normalRightClickPassed;
            bool automaticWakeKeyboardBlocked = keyboardDownReceived == 0 && keyboardUpReceived == 0;
            bool manualFullShieldWakeRestored = manualWakeRestoredCount == 3 && !manualState.ManualShield;
            bool passed = rendererActive &&
                          String.IsNullOrEmpty(rendererError) &&
                          normalLeftClickPassed &&
                          normalRightClickPassed &&
                          automaticWakeClicksBlocked &&
                          automaticWakeKeyboardBlocked &&
                          manualFullShieldWakeRestored &&
                          wakeMonitorStarted &&
                          mouseWakeCount == 2 &&
                          keyboardWakeReceived;
            string directory = Path.GetDirectoryName(reportPath);
            if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            StringBuilder report = new StringBuilder();
            report.AppendLine(passed ? "PASS" : "FAIL");
            report.AppendLine("renderer_active=" + rendererActive);
            report.AppendLine("normal_left_click_passed=" + normalLeftClickPassed);
            report.AppendLine("normal_right_click_passed=" + normalRightClickPassed);
            report.AppendLine("automatic_wake_left_click_blocked=" + (leftDownReceived == 1 && leftUpReceived == 1));
            report.AppendLine("automatic_wake_right_click_blocked=" + (rightDownReceived == 1 && rightUpReceived == 1));
            report.AppendLine("automatic_wake_keyboard_blocked=" + automaticWakeKeyboardBlocked);
            report.AppendLine("manual_full_shield_wake_restored=" + manualFullShieldWakeRestored);
            report.AppendLine("manual_wake_restored_count=" + manualWakeRestoredCount);
            report.AppendLine("keyboard_down_received=" + keyboardDownReceived);
            report.AppendLine("keyboard_up_received=" + keyboardUpReceived);
            report.AppendLine("wake_monitor_started=" + wakeMonitorStarted);
            report.AppendLine("mouse_button_wake_count=" + mouseWakeCount);
            report.AppendLine("keyboard_wake_received=" + keyboardWakeReceived);
            report.AppendLine("error=" + (rendererError ?? "none"));
            File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8);
            return passed;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);
    }
}
