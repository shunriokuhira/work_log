using System;
using System.Threading;
using System.Windows.Forms;

namespace WorkLog
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "WorkLog_SingleInstance_7f3a2c", out created))
            {
                if (!created)
                {
                    MessageBox.Show("WorkLog は既に起動しています。\nタスクトレイのアイコン、または Ctrl+Alt+L で表示できます。",
                        "WorkLog", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
