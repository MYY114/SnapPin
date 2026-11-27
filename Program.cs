using System;
using System.Threading;
using System.Windows.Forms;

namespace SnapPin
{
    internal static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        private static void Main()
        {
            bool created;
            _mutex = new Mutex(true, "SnapPin.SingleInstance.v1", out created);
            if (!created)
            {
                MessageBox.Show("SnapPin 已经在运行了，请在系统托盘里找它。", "SnapPin",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show("SnapPin 启动失败：" + ex.Message, "SnapPin",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
