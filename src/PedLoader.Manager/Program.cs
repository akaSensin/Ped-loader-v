using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PedLoader.Installer;

namespace PedLoader.Manager
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            EmbeddedDeps.Register();
            Run();
        }

        // Keep MainForm in a separate non-inlined method so the CLR does not try
        // to resolve embedded dependencies before AssemblyResolve is registered.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Run()
        {
            try { SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ped Loader V stopped unexpectedly.\r\n\r\n" + ex,
                    "Ped Loader V", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
