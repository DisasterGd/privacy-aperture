using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace PrivacyAperture
{
    internal static class CaptureRecoveryDiagnostic
    {
        private static bool WaitFor(Func<bool> condition, int timeout)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeout)
            {
                if (condition()) return true;
                Thread.Sleep(30);
            }
            return false;
        }

        public static bool Run(string reportPath)
        {
            bool passed = true;
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            using (OverlayForm overlay = new OverlayForm(new AppSettings()))
            {
                overlay.SetProtectionEnabled(true);
                passed &= WaitFor(delegate { return NativeGpuRenderer.RendererGetCapturedFrames() > 0; }, 5000);
                for (int cycle = 0; cycle < 3; cycle++)
                {
                    overlay.SetFullShield(cycle == 1);
                    NativeGpuRenderer.RendererSimulateCaptureLoss(4);
                    bool failed = WaitFor(delegate { return !String.IsNullOrEmpty(overlay.LastRendererError); }, 2000);
                    ulong before = NativeGpuRenderer.RendererGetCapturedFrames();
                    Thread.Sleep(600);
                    bool paused = NativeGpuRenderer.RendererGetCapturedFrames() == before;
                    bool recovered = WaitFor(delegate {
                        return NativeGpuRenderer.RendererGetCapturedFrames() > before &&
                            String.IsNullOrEmpty(overlay.LastRendererError);
                    }, 6000);
                    bool active = overlay.RendererActive;
                    passed &= failed && paused && recovered && active;
                    report.AppendLine("cycle=" + cycle + " failure_observed=" + failed +
                        " capture_paused=" + paused + " fresh_capture_recovered=" + recovered + " active=" + active);
                }
                overlay.SetProtectionEnabled(false);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, (passed ? "PASS\r\n" : "FAIL\r\n") + report);
            return passed;
        }
    }
}
