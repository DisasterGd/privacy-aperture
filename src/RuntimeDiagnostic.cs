using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal static class RuntimeDiagnostic
    {
        public static bool Run(string reportPath)
        {
            AppSettings settings = new AppSettings();
            settings.BlurStrength = 18;
            settings.DimPercent = 18;
            settings.AutoFullShield = false;

            bool rendererActive;
            bool captureExclusionActive;
            string error;
            string captureModeName = "direct3d11_dxgi";
            double averageRenderMilliseconds;
            long renderedFrames;
            double wallMilliseconds;
            double cpuMilliseconds;

            Process process = Process.GetCurrentProcess();
            TimeSpan cpuBefore = process.TotalProcessorTime;
            Stopwatch wall = Stopwatch.StartNew();

            using (OverlayForm overlay = new OverlayForm(settings))
            using (System.Windows.Forms.Timer motionTimer = new System.Windows.Forms.Timer())
            using (System.Windows.Forms.Timer warmupTimer = new System.Windows.Forms.Timer())
            using (System.Windows.Forms.Timer stopTimer = new System.Windows.Forms.Timer())
            {
                Rectangle desktop = SystemInformation.VirtualScreen;
                double angle = 0;
                overlay.SetDiagnosticAperturePoint(new Point(desktop.Width / 2, desktop.Height / 2));
                overlay.SetProtectionEnabled(true);

                motionTimer.Interval = 16;
                motionTimer.Tick += delegate
                {
                    angle += 0.11;
                    int x = (desktop.Width / 2) + (int)(Math.Cos(angle) * Math.Min(320, desktop.Width / 4));
                    int y = (desktop.Height / 2) + (int)(Math.Sin(angle * 0.73) * Math.Min(180, desktop.Height / 5));
                    overlay.SetDiagnosticAperturePoint(new Point(x, y));
                };

                warmupTimer.Interval = 300;
                warmupTimer.Tick += delegate
                {
                    warmupTimer.Stop();
                    overlay.ResetPerformanceMetrics();
                    process.Refresh();
                    cpuBefore = process.TotalProcessorTime;
                    wall.Restart();
                    motionTimer.Start();
                };

                stopTimer.Interval = 2500;
                stopTimer.Tick += delegate
                {
                    stopTimer.Stop();
                    motionTimer.Stop();
                    Application.ExitThread();
                };
                warmupTimer.Start();
                stopTimer.Start();
                Application.Run();

                rendererActive = overlay.RendererActive;
                captureExclusionActive = overlay.CaptureExclusionActive;
                error = overlay.LastRendererError;
                captureModeName = overlay.CaptureModeName;
                averageRenderMilliseconds = overlay.AverageRenderMilliseconds;
                renderedFrames = overlay.RenderedFrameCount;
                overlay.SetProtectionEnabled(false);
            }

            wall.Stop();
            process.Refresh();
            cpuMilliseconds = (process.TotalProcessorTime - cpuBefore).TotalMilliseconds;
            wallMilliseconds = wall.Elapsed.TotalMilliseconds;
            double oneCorePercent = wallMilliseconds <= 0 ? 100 : (cpuMilliseconds / wallMilliseconds) * 100.0;
            double overallPercent = oneCorePercent / Math.Max(1, Environment.ProcessorCount);

            bool passed = rendererActive &&
                          captureExclusionActive &&
                          String.IsNullOrEmpty(error) &&
                          renderedFrames >= 30 &&
                          averageRenderMilliseconds < 25.0 &&
                          overallPercent < 5.0;

            string directory = Path.GetDirectoryName(reportPath);
            if (!String.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            StringBuilder report = new StringBuilder();
            report.AppendLine(passed ? "PASS" : "FAIL");
            report.AppendLine("renderer=" + captureModeName);
            report.AppendLine("renderer_active=" + rendererActive);
            report.AppendLine("capture_exclusion=" + captureExclusionActive);
            report.AppendLine("frames=" + renderedFrames);
            report.AppendLine("average_render_ms=" + averageRenderMilliseconds.ToString("0.000"));
            report.AppendLine("wall_ms=" + wallMilliseconds.ToString("0"));
            report.AppendLine("cpu_ms=" + cpuMilliseconds.ToString("0"));
            report.AppendLine("cpu_one_core_percent=" + oneCorePercent.ToString("0.0"));
            report.AppendLine("cpu_overall_percent=" + overallPercent.ToString("0.00"));
            report.AppendLine("error=" + (error ?? "none"));
            File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8);
            return passed;
        }
    }
}
