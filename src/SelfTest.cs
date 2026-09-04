using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal static class SelfTest
    {
        public static bool RunSmokeTest()
        {
            AppSettings settings = new AppSettings();
            if (settings.BlurStrength != 1 ||
                settings.DimPercent != 0 ||
                settings.IdleSeconds != 60 ||
                settings.HasSeenStartupGuide)
            {
                return false;
            }
            settings.ClearRadius = -1;
            settings.BlurStrength = -1;
            settings.IdleSeconds = 1;
            settings.Normalize();
            if (settings.ClearRadius != 70 || settings.BlurStrength != 0 || settings.IdleSeconds != 30)
            {
                return false;
            }

            settings.BlurStrength = 900;
            settings.Normalize();
            if (settings.ClearRadius != 70 || settings.BlurStrength != 30)
            {
                return false;
            }

            ProtectionState protectedState = new ProtectionState(true);
            if (!protectedState.TryEnterAutomaticShield() ||
                !protectedState.AutomaticShield ||
                !protectedState.FullShield ||
                !protectedState.OverlayEnabled ||
                !protectedState.RestoreAutomaticShield() ||
                !protectedState.ProtectionEnabled ||
                protectedState.FullShield ||
                !protectedState.OverlayEnabled)
            {
                return false;
            }

            ProtectionState manualState = new ProtectionState(true);
            manualState.ToggleManualShield();
            if (!manualState.ManualShield || !manualState.FullShield || !manualState.OverlayEnabled)
            {
                return false;
            }
            manualState.ToggleManualShield();
            if (manualState.ManualShield || !manualState.ProtectionEnabled || !manualState.OverlayEnabled)
            {
                return false;
            }

            ProtectionState unprotectedState = new ProtectionState(false);
            if (!unprotectedState.TryEnterAutomaticShield() ||
                !unprotectedState.OverlayEnabled ||
                !unprotectedState.RestoreAutomaticShield() ||
                unprotectedState.ProtectionEnabled ||
                unprotectedState.OverlayEnabled)
            {
                return false;
            }

            string testFile = Path.Combine(Path.GetTempPath(), "privacy-aperture-settings-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                AppSettings expected = new AppSettings();
                expected.ClearRadius = 222;
                expected.IdleSeconds = 77;
                expected.HasSeenStartupGuide = true;
                expected.SaveTo(testFile);
                AppSettings actual = AppSettings.LoadFrom(testFile);
                bool currentSettingsPassed = actual.ClearRadius == 222 &&
                                             actual.IdleSeconds == 90 &&
                                             actual.HasSeenStartupGuide;

                string legacyXml = File.ReadAllText(testFile)
                    .Replace("HasSeenStartupGuide", "HasSeenSettingsGuide");
                File.WriteAllText(testFile, legacyXml);
                AppSettings upgradedSettings = AppSettings.LoadFrom(testFile);
                return currentSettingsPassed && !upgradedSettings.HasSeenStartupGuide;
            }
            finally
            {
                if (File.Exists(testFile))
                {
                    File.Delete(testFile);
                }
                if (File.Exists(testFile + ".tmp"))
                {
                    File.Delete(testFile + ".tmp");
                }
            }
        }

        public static bool GenerateEvidence(string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            AppSettings settings = new AppSettings();
            settings.ClearRadius = 180;
            settings.BlurStrength = 1;
            settings.DimPercent = 0;
            settings.IdleSeconds = 30;

            using (SettingsForm form = new SettingsForm(settings))
            {
                form.SetHotkeyStatus(true, true, null);
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-5000, -5000);
                form.Show();
                Application.DoEvents();
                using (Bitmap formImage = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
                {
                    form.DrawToBitmap(formImage, new Rectangle(0, 0, form.Width, form.Height));
                    formImage.Save(Path.Combine(outputDirectory, "settings-preview.png"), ImageFormat.Png);
                }
                form.Close();
            }

            using (SettingsGuideForm guide = new SettingsGuideForm())
            {
                guide.StartPosition = FormStartPosition.Manual;
                guide.Location = new Point(-5000, -5000);
                guide.Show();
                Application.DoEvents();
                using (Bitmap guideImage = new Bitmap(guide.Width, guide.Height, PixelFormat.Format32bppArgb))
                {
                    guide.DrawToBitmap(guideImage, new Rectangle(0, 0, guide.Width, guide.Height));
                    guideImage.Save(Path.Combine(outputDirectory, "settings-guide-preview.png"), ImageFormat.Png);
                }
                guide.Close();
            }

            bool passed = RunSmokeTest();
            File.WriteAllText(
                Path.Combine(outputDirectory, "self-test.txt"),
                passed ? "PASS\r\n" : "FAIL\r\n");
            return passed;
        }

        internal static Bitmap CreateSyntheticDesktop(int width, int height)
        {
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (LinearGradientBrush background = new LinearGradientBrush(
                new Rectangle(0, 0, width, height),
                Color.FromArgb(18, 27, 45),
                Color.FromArgb(55, 78, 117),
                25.0f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillRectangle(background, 0, 0, width, height);

                Rectangle window = new Rectangle(width / 12, height / 10, width * 5 / 6, height * 4 / 5);
                using (SolidBrush panel = new SolidBrush(Color.FromArgb(244, 247, 251)))
                using (Pen border = new Pen(Color.FromArgb(110, 130, 155), 2.0f))
                {
                    graphics.FillRectangle(panel, window);
                    graphics.DrawRectangle(border, window);
                }

                using (SolidBrush sidebar = new SolidBrush(Color.FromArgb(29, 41, 57)))
                {
                    graphics.FillRectangle(sidebar, window.X, window.Y, width / 5, window.Height);
                }

                using (Font title = new Font("Microsoft YaHei UI", Math.Max(13, width / 55), FontStyle.Bold, GraphicsUnit.Point))
                using (Font body = new Font("Consolas", Math.Max(8, width / 100), FontStyle.Regular, GraphicsUnit.Point))
                using (SolidBrush dark = new SolidBrush(Color.FromArgb(25, 36, 52)))
                using (SolidBrush light = new SolidBrush(Color.FromArgb(219, 230, 244)))
                {
                    graphics.DrawString("Agent 工作区 · 私密运行内容", title, dark, window.X + (width / 5) + 36, window.Y + 35);
                    graphics.DrawString("PROJECT\r\n\r\n  Task stream\r\n  Local files\r\n  Terminal\r\n  Notes", body, light, window.X + 24, window.Y + 34);

                    string lines =
                        "12:41:03  Inspecting local workspace\r\n" +
                        "12:41:06  Reading private draft...\r\n" +
                        "12:41:10  Applying changes\r\n\r\n" +
                        "The clear aperture should make this line readable.\r\n" +
                        "Everything outside it should be difficult to recognize.";
                    graphics.DrawString(lines, body, dark, new RectangleF(
                        window.X + (width / 5) + 38,
                        window.Y + 108,
                        window.Width - (width / 5) - 72,
                        window.Height - 140));
                }
            }
            return bitmap;
        }
    }
}
