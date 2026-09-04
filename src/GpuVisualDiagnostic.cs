using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal static class GpuVisualDiagnostic
    {
        public static bool Run(string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            Rectangle desktop = SystemInformation.VirtualScreen;
            string aperturePath = Path.Combine(outputDirectory, "gpu-aperture.png");
            string minimumBlurPath = Path.Combine(outputDirectory, "gpu-blur-0.png");
            string automaticShieldPath = Path.Combine(outputDirectory, "gpu-automatic-shield.png");
            string shieldPath = Path.Combine(outputDirectory, "gpu-full-shield.png");
            string backdropPath = Path.Combine(outputDirectory, "synthetic-backdrop.png");
            bool rendererActive = false;
            string error = null;
            int phase = 0;
            AppSettings visualSettings = new AppSettings();

            using (Bitmap synthetic = SelfTest.CreateSyntheticDesktop(desktop.Width, desktop.Height))
            using (Form backdrop = new Form())
            using (PictureBox picture = new PictureBox())
            using (OverlayForm overlay = new OverlayForm(visualSettings))
            using (System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer())
            {
                backdrop.AutoScaleMode = AutoScaleMode.None;
                backdrop.BackColor = Color.White;
                backdrop.Bounds = desktop;
                backdrop.FormBorderStyle = FormBorderStyle.None;
                backdrop.ShowInTaskbar = false;
                backdrop.StartPosition = FormStartPosition.Manual;
                backdrop.TopMost = true;
                picture.Dock = DockStyle.Fill;
                picture.Image = synthetic;
                picture.SizeMode = PictureBoxSizeMode.StretchImage;
                backdrop.Controls.Add(picture);
                backdrop.Show();
                backdrop.BringToFront();
                backdrop.Refresh();
                Application.DoEvents();
                CaptureDesktop(desktop, backdropPath);

                overlay.SetDiagnosticAperturePoint(new Point(desktop.Width * 52 / 100, desktop.Height * 34 / 100));
                overlay.SetProtectionEnabled(true);

                timer.Interval = 650;
                timer.Tick += delegate
                {
                    if (phase == 0)
                    {
                        rendererActive = overlay.RendererActive;
                        error = overlay.LastRendererError;
                        overlay.SetDiagnosticCaptureVisible(true);
                        phase = 1;
                        timer.Interval = 180;
                    }
                    else if (phase == 1)
                    {
                        CaptureDesktop(desktop, aperturePath);
                        visualSettings.BlurStrength = 0;
                        overlay.ApplySettings(visualSettings);
                        phase = 2;
                        timer.Interval = 180;
                    }
                    else if (phase == 2)
                    {
                        CaptureDesktop(desktop, minimumBlurPath);
                        visualSettings.BlurStrength = 6;
                        visualSettings.DimPercent = 25;
                        overlay.ApplySettings(visualSettings);
                        overlay.SetFullShield(true);
                        phase = 3;
                    }
                    else if (phase == 3)
                    {
                        CaptureDesktop(desktop, automaticShieldPath);
                        overlay.SetFullShield(false);
                        overlay.SetFullShield(true);
                        phase = 4;
                    }
                    else
                    {
                        CaptureDesktop(desktop, shieldPath);
                        timer.Stop();
                        overlay.SetDiagnosticCaptureVisible(false);
                        overlay.SetProtectionEnabled(false);
                        backdrop.Hide();
                        Application.ExitThread();
                    }
                };
                timer.Start();
                Application.Run();
            }

            bool shieldConfigurationMatches = FilesEqual(automaticShieldPath, shieldPath);
            bool passed = rendererActive &&
                          String.IsNullOrEmpty(error) &&
                          File.Exists(backdropPath) &&
                          File.Exists(aperturePath) &&
                          File.Exists(minimumBlurPath) &&
                          File.Exists(automaticShieldPath) &&
                          File.Exists(shieldPath) &&
                          shieldConfigurationMatches;
            File.WriteAllText(
                Path.Combine(outputDirectory, "gpu-visual-test.txt"),
                (passed ? "PASS" : "FAIL") + Environment.NewLine +
                "renderer_active=" + rendererActive + Environment.NewLine +
                "automatic_manual_shield_match=" + shieldConfigurationMatches + Environment.NewLine +
                "error=" + (error ?? "none") + Environment.NewLine);
            return passed;
        }

        private static bool FilesEqual(string firstPath, string secondPath)
        {
            if (!File.Exists(firstPath) || !File.Exists(secondPath))
            {
                return false;
            }

            byte[] first = File.ReadAllBytes(firstPath);
            byte[] second = File.ReadAllBytes(secondPath);
            if (first.Length != second.Length)
            {
                return false;
            }
            for (int index = 0; index < first.Length; index++)
            {
                if (first[index] != second[index])
                {
                    return false;
                }
            }
            return true;
        }

        private static void CaptureDesktop(Rectangle desktop, string path)
        {
            using (Bitmap capture = new Bitmap(desktop.Width, desktop.Height, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(capture))
            {
                graphics.CopyFromScreen(
                    desktop.Left,
                    desktop.Top,
                    0,
                    0,
                    desktop.Size,
                    CopyPixelOperation.SourceCopy);
                capture.Save(path, ImageFormat.Png);
            }
        }
    }
}
