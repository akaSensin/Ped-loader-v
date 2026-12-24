using System;
using System.Windows.Forms;

namespace PedLoader.Manager
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // Keep default Windows DPI scaling so fixed-pixel custom controls never clip at 125%-200%.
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
