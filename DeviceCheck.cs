using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace NutricareQRcode
{
    /// <summary>Chẩn đoán máy in (cổng COM) và camera (TCP): lỗi gì, nguyên nhân có thể do đâu.</summary>
    static class DeviceCheck
    {
        private class PortStats
        {
            public int Sent;
            public int ReceivedBytes;
            public int Signals;
            public DateTime LastReceived;
        }

        private static readonly Dictionary<string, PortStats> stats = new Dictionary<string, PortStats>();
        private static readonly Dictionary<string, bool> lastState = new Dictionary<string, bool>();

        // --- THỐNG KÊ TRAO ĐỔI VỚI MÁY IN ---

        public static void ResetStats(string port) { lock (stats) stats[port] = new PortStats(); }
        public static void NoteSent(string port) { lock (stats) Stats(port).Sent++; }
        public static void NoteSignal(string port) { lock (stats) Stats(port).Signals++; }
        public static void NoteReceived(string port, int bytes)
        {
            lock (stats)
            {
                Stats(port).ReceivedBytes += bytes;
                Stats(port).LastReceived = DateTime.Now;
            }
        }

        private static PortStats Stats(string port)
        {
            PortStats s;
            if (!stats.TryGetValue(port, out s)) stats[port] = s = new PortStats();
            return s;
        }

        // --- MÁY IN ---

        public static bool PortExists(string port)
        {
            return SerialPort.GetPortNames().Contains(port, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Nguyên nhân có thể khi mở hoặc ghi cổng COM bị lỗi.</summary>
        public static string PortHint(string port, Exception ex)
        {
            if (!PortExists(port))
            {
                string[] ports = SerialPort.GetPortNames();
                return "Máy tính không có cổng " + port + " (đang có: " + (ports.Length == 0 ? "không cổng nào" : string.Join(", ", ports)) +
                       "). Kiểm tra cáp USB-COM, driver, số cổng trong Device Manager và Setting.csv.";
            }
            if (ex is UnauthorizedAccessException) return "Cổng " + port + " đang bị phần mềm khác chiếm (Hercules, phần mềm máy in, hoặc phần mềm này đang mở 2 lần).";
            if (ex is ArgumentException) return "Thông số cổng trong Setting.csv không hợp lệ (tên cổng, baud, data bits, stop bits).";
            if (ex is IOException) return "Cổng " + port + " có nhưng không dùng được: cáp USB-COM vừa bị rút, driver lỗi hoặc thông số không được hỗ trợ.";
            return "Kiểm tra cáp và thông số cổng " + port + ".";
        }

        public static void CheckPrinter(string name, SerialPort printer)
        {
            string port = printer.PortName;
            string setting = port + " (" + printer.BaudRate + ", " + printer.DataBits + ", " + printer.Parity + ", " + printer.StopBits + ")";

            if (!printer.IsOpen)
            {
                // Phần mềm chưa mở cổng: mở thử rồi đóng ngay, không gửi gì xuống máy in
                try
                {
                    using (SerialPort test = new SerialPort(port, printer.BaudRate, printer.Parity, printer.DataBits, printer.StopBits)) test.Open();
                    DebugLog.Warn(name, "Mở thử được cổng " + setting + " nhưng phần mềm chưa kết nối. Bấm Connect. (Mở được cổng chưa chứng tỏ máy in đang bật.)");
                }
                catch (Exception ex)
                {
                    DebugLog.Error(name, "Không mở được cổng " + setting + " => " + PortHint(port, ex), ex);
                }
                return;
            }

            if (!PortExists(port))
            {
                DebugLog.Error(name, "Cổng " + port + " đã biến mất khi đang chạy => Cáp USB-COM bị rút hoặc bộ chuyển đổi mất nguồn.");
                return;
            }

            PortStats s;
            lock (stats) s = Stats(port);
            string count = "đã gửi " + s.Sent + " mã, nhận " + s.ReceivedBytes + " byte, " + s.Signals + " tín hiệu in xong";
            if (s.ReceivedBytes == 0)
                DebugLog.Warn(name, "Cổng " + setting + " đang mở, " + count + ". Máy in CHƯA phản hồi lần nào => Nếu đã in rồi thì kiểm tra: máy in tắt, đứt cáp hoặc sai chân TX/RX, sai baud, hoặc máy in chưa bật gửi phản hồi khi in xong.");
            else if (s.Signals == 0)
                DebugLog.Warn(name, "Cổng " + setting + " đang mở, " + count + ". Có dữ liệu nhưng không đúng 1B 4F 4B 35 => Nếu đã in rồi thì kiểm tra: sai baud/parity (dữ liệu rác) hoặc máy in cài kiểu phản hồi khác. Xem chuỗi HEX trong nhật ký.");
            else
                DebugLog.Info(name, "Cổng " + setting + " hoạt động tốt, " + count + ", lần nhận cuối " + s.LastReceived.ToString("HH:mm:ss"));
        }

        public static void PortErrorReceived(object sender, SerialErrorReceivedEventArgs e)
        {
            string port = ((SerialPort)sender).PortName;
            string hint;
            switch (e.EventType)
            {
                case SerialError.Frame:
                case SerialError.RXParity: hint = "Sai baud/parity/stop bits giữa máy in và Setting.csv, hoặc cáp bị nhiễu."; break;
                case SerialError.Overrun:
                case SerialError.RXOver: hint = "Dữ liệu đến nhanh hơn máy tính đọc, một phần đã bị mất."; break;
                default: hint = "Bộ đệm gửi bị đầy, máy in có thể không nhận dữ liệu."; break;
            }
            DebugLog.Error("Máy in", "Lỗi đường truyền " + port + " (" + e.EventType + ") => " + hint);
        }

        // --- CAMERA ---

        public static string SocketHint(SocketError error)
        {
            switch (error)
            {
                case SocketError.ConnectionRefused: return "Thiết bị có mạng nhưng từ chối cổng này: sai port, camera chưa bật TCP server hoặc đang có phần mềm khác kết nối.";
                case SocketError.TimedOut: return "Không có phản hồi: camera tắt, đứt cáp mạng, sai IP hoặc bị tường lửa chặn.";
                case SocketError.HostUnreachable:
                case SocketError.NetworkUnreachable: return "Không có đường tới thiết bị: cáp mạng bị rút hoặc IP máy tính khác dải mạng với camera.";
                case SocketError.ConnectionReset:
                case SocketError.ConnectionAborted: return "Kết nối bị ngắt giữa chừng: camera khởi động lại, mất nguồn hoặc lỏng cáp mạng.";
                case SocketError.AccessDenied: return "Windows hoặc tường lửa chặn kết nối.";
                default: return null;
            }
        }

        public static void CheckCamera(string name, bool enabled, string ip, string portText, bool connected)
        {
            if (!enabled)
            {
                DebugLog.Info(name, "Đang tắt trong Setting.csv, không kiểm tra.");
                return;
            }

            IPAddress address;
            int port;
            if (!IPAddress.TryParse(ip.Trim(), out address) || !int.TryParse(portText, out port) || port < 1 || port > 32767)
            {
                DebugLog.Error(name, "IP hoặc port trong Setting.csv không hợp lệ: " + ip + ":" + portText);
                return;
            }

            bool alive = Ping(address);
            string pingText = alive ? "ping được" : "không ping được";
            if (connected)
            {
                // Không mở thêm kết nối vì nhiều camera chỉ cho một kết nối
                if (alive) DebugLog.Info(name, ip + ":" + port + " đang kết nối, " + pingText + ". Nếu không có mã, kiểm tra trigger, đèn và chương trình đọc trên camera.");
                else DebugLog.Error(name, ip + ":" + port + " từng kết nối nhưng giờ không ping được => Camera mất nguồn, đứt cáp mạng, hoặc camera chặn ping.");
                return;
            }

            try
            {
                using (TcpClient client = new TcpClient(AddressFamily.InterNetwork))
                {
                    IAsyncResult ar = client.BeginConnect(address, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(3000)) throw new SocketException((int)SocketError.TimedOut);
                    client.EndConnect(ar);
                }
                DebugLog.Warn(name, "Kết nối thử " + ip + ":" + port + " được nhưng phần mềm đang không kết nối camera. Bấm Disconnect rồi Connect.");
            }
            catch (SocketException ex)
            {
                string subnet = InLocalSubnet(address) ? "" : " Máy tính KHÔNG có card mạng nào cùng dải với " + ip + " (IP máy: " + LocalIPs() + ") => kiểm tra IP máy tính và cáp mạng trước.";
                DebugLog.Error(name, "Không kết nối được " + ip + ":" + port + ", " + pingText + "." + subnet, ex);
            }
        }

        private static bool Ping(IPAddress address)
        {
            try
            {
                using (Ping ping = new Ping()) return ping.Send(address, 1000).Status == IPStatus.Success;
            }
            catch (PingException) { return false; }
        }

        private static IEnumerable<UnicastIPAddressInformation> LocalAddresses()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        }

        private static string LocalIPs()
        {
            return string.Join(", ", LocalAddresses().Where(a => !IPAddress.IsLoopback(a.Address)).Select(a => a.Address.ToString()));
        }

        private static bool InLocalSubnet(IPAddress target)
        {
            uint t = ToUInt(target);
            return LocalAddresses().Any(a => (ToUInt(a.Address) & ToUInt(a.IPv4Mask)) == (t & ToUInt(a.IPv4Mask)));
        }

        private static uint ToUInt(IPAddress address)
        {
            return (uint)IPAddress.NetworkToHostOrder(BitConverter.ToInt32(address.GetAddressBytes(), 0));
        }

        // --- THEO DÕI KHI ĐANG CHẠY: chỉ ghi khi trạng thái thay đổi ---

        public static void WatchPort(string name, string port)
        {
            Report(name, PortExists(port),
                "Mất cổng " + port + " khi đang chạy => Cáp USB-COM bị rút hoặc bộ chuyển đổi mất nguồn. Cắm lại rồi bấm Disconnect, Connect.",
                "Cổng " + port + " đã có lại. Bấm Disconnect rồi Connect để dùng tiếp.");
        }

        public static void WatchCamera(string name, string ip)
        {
            IPAddress address;
            if (!IPAddress.TryParse(ip.Trim(), out address)) return;
            Report(name, Ping(address) || Ping(address),
                "Không ping được " + ip + " khi đang chạy => Camera mất nguồn, đứt cáp mạng, hoặc camera chặn ping.",
                "Đã ping lại được " + ip + ". Nếu không nhận mã, bấm Disconnect rồi Connect.");
        }

        private static void Report(string name, bool ok, string lost, string back)
        {
            lock (lastState)
            {
                bool before;
                if (!lastState.TryGetValue(name, out before)) before = true;
                lastState[name] = ok;
                if (before && !ok) DebugLog.Error(name, lost);
                if (!before && ok) DebugLog.Warn(name, back);
            }
        }
    }
}
