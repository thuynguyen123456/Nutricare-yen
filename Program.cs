using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NutricareQRcode
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Application.ThreadException += (s, e) =>
            {
                DebugLog.Error("Phần mềm", "Lỗi chưa được xử lý", e.Exception);
                MessageBox.Show("Lỗi phần mềm: " + e.Exception.Message + "\n\nXem tab \"Nhật ký lỗi\".", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Exception ex = e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject));
                DebugLog.Error("Phần mềm", "Lỗi nghiêm trọng, phần mềm phải đóng", ex);
                MessageBox.Show("Lỗi nghiêm trọng, phần mềm phải đóng: " + ex.Message + "\n\nXem file log tại " + DebugLog.Folder, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }
}
