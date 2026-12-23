using System;
using System.Runtime.InteropServices;

namespace PrivacyAperture
{
    internal static class NativeGpuRenderer
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Stats
        {
            public int Initialized;
            public int DisplayAffinityActive;
            public int LastError;
            public int Width;
            public int Height;
            public long Frames;
            public double AverageRenderMilliseconds;
            public int CaptureMode;
        }

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RendererStart();

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererStop();

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererSetState(
            [MarshalAs(UnmanagedType.Bool)] bool enabled,
            [MarshalAs(UnmanagedType.Bool)] bool fullShield,
            int radius,
            int blurStrength,
            int dimPercent);

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererSetTestCursor(
            [MarshalAs(UnmanagedType.Bool)] bool enabled,
            int x,
            int y);

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererSetDiagnosticCaptureVisible(
            [MarshalAs(UnmanagedType.Bool)] bool visible);

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererResetStats();

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererSimulateCaptureLoss(int failedRetries);

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern ulong RendererGetCapturedFrames();

        [DllImport("PrivacyAperture.Renderer.dll", CallingConvention = CallingConvention.StdCall)]
        internal static extern void RendererGetStats(out Stats stats);
    }
}
