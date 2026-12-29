using System;
using System.Windows.Forms;

namespace BdmIde
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), "BL2000 IDE 启动失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
