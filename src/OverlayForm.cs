using System;
using System.Drawing;

namespace PrivacyAperture
{
    internal sealed class OverlayForm : IDisposable
    {
        private AppSettings settings;
        private bool started;
        private bool protectionEnabled;
        private bool fullShield;
        private string startupError;

        public OverlayForm(AppSettings initialSettings)
        {
            settings = initialSettings.Clone();
            try
            {
                started = NativeGpuRenderer.RendererStart();
                if (!started)
                {
                    startupError = "Direct3D 11 GPU 渲染器初始化失败。";
                }
            }
            catch (Exception exception)
            {
                started = false;
                startupError = exception.Message;
            }
        }

        public string LastRendererError
        {
            get
            {
                NativeGpuRenderer.Stats stats = GetStats();
                if (!String.IsNullOrEmpty(startupError))
                {
                    return stats.LastError < 0
                        ? startupError + "（0x" + unchecked((uint)stats.LastError).ToString("X8") + "）"
                        : startupError;
                }
                return stats.LastError < 0
                    ? "GPU 渲染错误：0x" + unchecked((uint)stats.LastError).ToString("X8")
                    : null;
            }
        }

        public bool RendererActive
        {
            get
            {
                NativeGpuRenderer.Stats stats = GetStats();
                return started && stats.Initialized != 0;
            }
        }

        public bool CaptureExclusionActive
        {
            get { return GetStats().DisplayAffinityActive != 0; }
        }

        public string CaptureModeName
        {
            get { return GetStats().CaptureMode == 1 ? "windows_graphics_capture" : "direct3d11_dxgi"; }
        }

        public double AverageRenderMilliseconds
        {
            get { return GetStats().AverageRenderMilliseconds; }
        }

        public long RenderedFrameCount
        {
            get { return GetStats().Frames; }
        }

        public void ApplySettings(AppSettings newSettings)
        {
            settings = newSettings.Clone();
            settings.Normalize();
            ApplyState();
        }

        public void SetProtectionEnabled(bool enabled)
        {
            protectionEnabled = enabled;
            ApplyState();
        }

        public void SetFullShield(bool enabled)
        {
            fullShield = enabled;
            ApplyState();
        }

        public void ApplyProtectionState(bool enabled, bool shielded)
        {
            protectionEnabled = enabled;
            fullShield = shielded;
            ApplyState();
        }

        public void SetDiagnosticAperturePoint(Point? localPoint)
        {
            if (!started)
            {
                return;
            }
            if (localPoint.HasValue)
            {
                NativeGpuRenderer.RendererSetTestCursor(true, localPoint.Value.X, localPoint.Value.Y);
            }
            else
            {
                NativeGpuRenderer.RendererSetTestCursor(false, 0, 0);
            }
        }

        public void SetDiagnosticCaptureVisible(bool visible)
        {
            if (started)
            {
                NativeGpuRenderer.RendererSetDiagnosticCaptureVisible(visible);
            }
        }

        public void ResetPerformanceMetrics()
        {
            if (started)
            {
                NativeGpuRenderer.RendererResetStats();
            }
        }

        private void ApplyState()
        {
            if (!started)
            {
                return;
            }
            NativeGpuRenderer.RendererSetState(
                protectionEnabled,
                fullShield,
                settings.ClearRadius,
                settings.BlurStrength,
                settings.DimPercent);
        }

        private NativeGpuRenderer.Stats GetStats()
        {
            NativeGpuRenderer.Stats stats = new NativeGpuRenderer.Stats();
            if (!started)
            {
                return stats;
            }
            try
            {
                NativeGpuRenderer.RendererGetStats(out stats);
            }
            catch (Exception exception)
            {
                startupError = exception.Message;
                started = false;
            }
            return stats;
        }

        public void Dispose()
        {
            if (!started)
            {
                return;
            }
            try
            {
                NativeGpuRenderer.RendererSetState(
                    false,
                    fullShield,
                    settings.ClearRadius,
                    settings.BlurStrength,
                    settings.DimPercent);
                NativeGpuRenderer.RendererStop();
            }
            finally
            {
                started = false;
            }
        }
    }
}
