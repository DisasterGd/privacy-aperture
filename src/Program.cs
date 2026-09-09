using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length > 0 && String.Equals(args[0], "--smoke-test", StringComparison.OrdinalIgnoreCase))
            {
                return SelfTest.RunSmokeTest() ? 0 : 1;
            }

            if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                string directory = args.Length > 1
                    ? Path.GetFullPath(args[1])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "self-test-output");
                return SelfTest.GenerateEvidence(directory) ? 0 : 1;
            }

            if (args.Length > 1 && String.Equals(args[0], "--capture-recovery-test", StringComparison.OrdinalIgnoreCase))
            {
                return CaptureRecoveryDiagnostic.Run(Path.GetFullPath(args[1])) ? 0 : 1;
            }

            if (args.Length > 0 && String.Equals(args[0], "--runtime-diagnostic", StringComparison.OrdinalIgnoreCase))
            {
                string reportPath = args.Length > 1
                    ? Path.GetFullPath(args[1])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime-diagnostic.txt");
                return RuntimeDiagnostic.Run(reportPath) ? 0 : 1;
            }

            if (args.Length > 0 && String.Equals(args[0], "--interaction-diagnostic", StringComparison.OrdinalIgnoreCase))
            {
                string reportPath = args.Length > 1
                    ? Path.GetFullPath(args[1])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "interaction-diagnostic.txt");
                return InteractionDiagnostic.Run(reportPath) ? 0 : 1;
            }

            if (args.Length > 0 &&
                (String.Equals(args[0], "--gpu-visual-test", StringComparison.OrdinalIgnoreCase) ||
                 String.Equals(args[0], "--composition-visual-test", StringComparison.OrdinalIgnoreCase)))
            {
                string directory = args.Length > 1
                    ? Path.GetFullPath(args[1])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gpu-visual-test");
                return GpuVisualDiagnostic.Run(directory) ? 0 : 1;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\PrivacyAperture.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "隐私光圈已经在运行，请查看系统托盘。",
                        "隐私光圈",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return 2;
                }

                Application.Run(new PrivacyApplicationContext());
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
