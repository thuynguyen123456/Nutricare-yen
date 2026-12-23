using System;
using System.Collections.Concurrent;
using System.Data.SqlClient;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace NutricareQRcode
{
    enum LogLevel { Info, Warn, Error }

    class LogEntry
    {
        public DateTime Time;
        public LogLevel Level;
        public string Source;
        public string Message;
    }

    /// <summary>
    /// Ghi nhật ký ra file Logs\yyyy-MM-dd.log cạnh file exe và đưa vào hàng đợi cho tab "Nhật ký lỗi".
    /// Gọi được từ mọi luồng và không bao giờ ném lỗi ra ngoài.
    /// </summary>
    static class DebugLog
    {
        private const int KeepDays = 30;
        private const int MaxPending = 5000;

        private static readonly object fileLock = new object();
        private static bool fileErrorReported;

        public static readonly ConcurrentQueue<LogEntry> Pending = new ConcurrentQueue<LogEntry>();
        public static readonly string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");

        public static void Info(string source, string message) { Write(LogLevel.Info, source, message); }
        public static void Warn(string source, string message) { Write(LogLevel.Warn, source, message); }
        public static void Error(string source, string message) { Write(LogLevel.Error, source, message); }
        public static void Error(string source, string message, Exception ex)
        {
            Write(LogLevel.Error, source, message + " | " + Describe(ex));
            WriteFile(ex.ToString());
        }

        private static void Write(LogLevel level, string source, string message)
        {
            LogEntry entry = new LogEntry { Time = DateTime.Now, Level = level, Source = source, Message = message };
            Enqueue(entry);
            WriteFile(entry.Time.ToString("yyyy-MM-dd HH:mm:ss.fff") + "\t" + level.ToString().ToUpper() + "\t" + source + "\t" + message);
        }

        private static void Enqueue(LogEntry entry)
        {
            Pending.Enqueue(entry);
            LogEntry dropped;
            while (Pending.Count > MaxPending) Pending.TryDequeue(out dropped);
        }

        private static void WriteFile(string line)
        {
            try
            {
                lock (fileLock)
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd") + ".log"), line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                if (fileErrorReported) return;
                fileErrorReported = true;
                Enqueue(new LogEntry { Time = DateTime.Now, Level = LogLevel.Error, Source = "Log", Message = "Không ghi được file log tại " + Folder + ": " + ex.Message });
            }
        }

        /// <summary>Xóa các file log của phần mềm cũ hơn 30 ngày.</summary>
        public static void DeleteOldFiles()
        {
            try
            {
                if (!Directory.Exists(Folder)) return;
                foreach (string file in Directory.GetFiles(Folder, "????-??-??.log"))
                {
                    if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-KeepDays)) File.Delete(file);
                }
            }
            catch (Exception ex)
            {
                Warn("Log", "Không xóa được log cũ: " + ex.Message);
            }
        }

        public static string Describe(Exception ex)
        {
            SocketException socket = ex as SocketException;
            if (socket != null)
            {
                string cause = DeviceCheck.SocketHint(socket.SocketErrorCode);
                return "Mạng " + socket.SocketErrorCode + ": " + socket.Message + (cause == null ? "" : " => " + cause);
            }

            SqlException sql = ex as SqlException;
            if (sql == null) return ex.GetType().Name + ": " + ex.Message;

            string hint = SqlHint(sql.Number);
            return "SQL " + sql.Number + ": " + sql.Message.Replace("\r\n", " ") + (hint == null ? "" : " => " + hint);
        }

        public static string SqlHint(int number)
        {
            switch (number)
            {
                case -2: return "Quá thời gian chờ, bảng có thể đang bị khóa.";
                case -1:
                case 2:
                case 53: return "Không tới được SQL Server. Kiểm tra tên server ở dòng 1 Setting.csv, mạng và dịch vụ SQL.";
                case 207: return "Sai tên cột, cấu trúc bảng khác với phần mềm.";
                case 208: return "Không có bảng này. Kiểm tra tên database ở dòng 2 Setting.csv.";
                case 229: return "Tài khoản Windows chạy phần mềm thiếu quyền trên bảng này.";
                case 241:
                case 242: return "SQL không hiểu định dạng ngày. Kiểm tra ngôn ngữ (dateformat) của tài khoản đăng nhập SQL.";
                case 245: return "Giá trị không đổi được sang kiểu dữ liệu của cột.";
                case 515: return "Có cột bắt buộc nhập nhưng đang để trống.";
                case 547: return "Sai khóa ngoại: lô, vị trí, sản phẩm hoặc hàng chờ không tồn tại.";
                case 2601:
                case 2627: return "Dữ liệu bị trùng với dòng đã có.";
                case 2628:
                case 8152: return "Dữ liệu dài hơn độ rộng của cột.";
                case 4060: return "Không mở được database. Kiểm tra dòng 2 Setting.csv và quyền truy cập.";
                case 18452:
                case 18456: return "Đăng nhập SQL thất bại. Phần mềm dùng tài khoản Windows, không dùng tài khoản trong Setting.csv.";
                default: return null;
            }
        }
    }
}
