using System;
using System.Threading;
using System.Windows.Forms;

namespace SnapPin
{
    internal static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--ocr-worker")
            {
                var worker = new Thread(LocalOcr.RunWorker);
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
                worker.Join();
                return;
            }

            bool created;
            _mutex = new Mutex(true, "SnapPin.SingleInstance.v1", out created);
            if (!created)
            {
                ShowError("SnapPin 已经在运行了，请在系统托盘里找它。", true);
                return;
            }

            try
            {
                using (var tray = new TrayHost())
                {
                    AppSettings.Current.EnsureAutoStart();
                    int first = tray.WaitForCommand();
                    if (first >= 0) RunUi(tray, first);
                }
            }
            catch (Exception ex)
            {
                ShowError("SnapPin 启动失败：" + ex.Message, false);
            }
        }

        private static void ShowError(string message, bool info)
        {
            MessageBox.Show(message, "SnapPin", MessageBoxButtons.OK,
                info ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }

        private static void RunUi(TrayHost tray, int first)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new MainForm(tray, first)) Application.Run(form);
        }
    }
}
