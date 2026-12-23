using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NutricareQRcode
{
    // Tab "Nhật ký lỗi" và thanh trạng thái ở đáy màn hình.
    public partial class Form1
    {
        private const int MaxLogRows = 1000;

        private ListView listViewLog;
        private CheckBox checkBoxOnlyFault;
        private Button buttonSystemCheck;
        private TabPage tabPageLog;
        private Label labelLogCounter;
        private Label labelLastFault;
        private System.Windows.Forms.Timer timerLog;

        private int packSignalCount;
        private int packInsertedCount;
        private int packSkippedCount;
        private int packInsertFaultCount;

        private string lastBatchState;

        private System.Windows.Forms.Timer timerDevices;
        private bool watchingDevices;
        private bool packPortOpened;
        private bool cartonPortOpened;

        private void InitDebugLogUI()
        {
            Font font = new Font("Microsoft Sans Serif", 10F);

            listViewLog = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                ShowItemToolTips = true,
                Font = font
            };
            listViewLog.Columns.Add("Giờ", 120);
            listViewLog.Columns.Add("Mức", 110);
            listViewLog.Columns.Add("Nguồn", 140);
            listViewLog.Columns.Add("Nội dung", 1500);
            listViewLog.DoubleClick += (s, e) =>
            {
                if (listViewLog.SelectedItems.Count > 0) MessageBox.Show(listViewLog.SelectedItems[0].SubItems[3].Text, "Chi tiết");
            };

            buttonSystemCheck = MakeLogButton("Kiểm tra hệ thống", async (s, e) => await RunSystemCheck());
            Button buttonCopy = MakeLogButton("Copy nhật ký", (s, e) => CopyLog());
            Button buttonFolder = MakeLogButton("Mở thư mục log", (s, e) => OpenLogFolder());
            Button buttonClear = MakeLogButton("Xóa màn hình", (s, e) =>
            {
                listViewLog.Items.Clear();
                labelLastFault.Text = "";
            });
            checkBoxOnlyFault = new CheckBox { Text = "Chỉ hiện cảnh báo và lỗi (từ lúc tick)", AutoSize = true, Font = font, Margin = new Padding(12, 14, 4, 4) };

            FlowLayoutPanel toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56 };
            toolbar.Controls.AddRange(new Control[] { buttonSystemCheck, buttonCopy, buttonFolder, buttonClear, checkBoxOnlyFault });

            tabPageLog = new TabPage("Nhật ký lỗi");
            tabPageLog.Controls.Add(listViewLog);
            tabPageLog.Controls.Add(toolbar);
            tabControlAuto.TabPages.Add(tabPageLog);

            labelLogCounter = new Label { Dock = DockStyle.Left, Width = 760, Font = font, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft };
            labelLastFault = new Label { Dock = DockStyle.Fill, Font = font, ForeColor = Color.Orange, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Cursor = Cursors.Hand };
            labelLastFault.Click += (s, e) => tabControlAuto.SelectedTab = tabPageLog;

            Panel statusBar = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = Color.FromArgb(40, 40, 40) };
            statusBar.Controls.Add(labelLastFault);
            statusBar.Controls.Add(labelLogCounter);
            Controls.Add(statusBar);

            timerLog = new System.Windows.Forms.Timer { Interval = 300 };
            timerLog.Tick += (s, e) => ShowPendingLog();
            timerLog.Start();

            timerDevices = new System.Windows.Forms.Timer { Interval = 5000 };
            timerDevices.Tick += (s, e) => WatchDevices();
            timerDevices.Start();
            ShowPendingLog();
        }

        private static Button MakeLogButton(string text, EventHandler click)
        {
            Button button = new Button { Text = text, Size = new Size(180, 44), BackColor = Color.LightGray, Font = new Font("Microsoft Sans Serif", 10F) };
            button.Click += click;
            return button;
        }

        private void ShowPendingLog()
        {
            labelLogCounter.Text = "  Pack: tín hiệu in xong " + packSignalCount + "  |  đã ghi " + packInsertedCount +
                                   "  |  bỏ qua " + packSkippedCount + "  |  lỗi ghi " + packInsertFaultCount;

            if (DebugLog.Pending.IsEmpty) return;

            listViewLog.BeginUpdate();
            LogEntry entry;
            while (DebugLog.Pending.TryDequeue(out entry))
            {
                if (entry.Level != LogLevel.Info)
                {
                    labelLastFault.ForeColor = entry.Level == LogLevel.Error ? Color.Tomato : Color.Orange;
                    labelLastFault.Text = entry.Time.ToString("HH:mm:ss") + "  " + entry.Source + ": " + entry.Message;
                }
                else if (checkBoxOnlyFault.Checked)
                {
                    continue; // vẫn có trong file log
                }

                string level = entry.Level == LogLevel.Error ? "LỖI" : entry.Level == LogLevel.Warn ? "CẢNH BÁO" : "Tin";
                ListViewItem item = new ListViewItem(new[] { entry.Time.ToString("HH:mm:ss.fff"), level, entry.Source, entry.Message });
                item.ToolTipText = entry.Message;
                if (entry.Level == LogLevel.Error) item.BackColor = Color.MistyRose;
                if (entry.Level == LogLevel.Warn) item.BackColor = Color.LightYellow;
                listViewLog.Items.Insert(0, item); // mới nhất ở trên cùng
            }
            while (listViewLog.Items.Count > MaxLogRows) listViewLog.Items.RemoveAt(listViewLog.Items.Count - 1);
            listViewLog.EndUpdate();
        }

        private void CopyLog()
        {
            StringBuilder text = new StringBuilder();
            foreach (ListViewItem item in listViewLog.Items)
            {
                text.AppendLine(string.Join("\t", item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(x => x.Text)));
            }
            if (text.Length == 0) return;
            try { Clipboard.SetText(text.ToString()); }
            catch (Exception ex) { MessageBox.Show("Không copy được: " + ex.Message); }
        }

        private void OpenLogFolder()
        {
            try
            {
                Directory.CreateDirectory(DebugLog.Folder);
                Process.Start("explorer.exe", "\"" + DebugLog.Folder + "\"");
            }
            catch (Exception ex) { MessageBox.Show("Không mở được thư mục log: " + ex.Message); }
        }

        private async Task RunSystemCheck()
        {
            const string source = "Kiểm tra";
            buttonSystemCheck.Enabled = false;
            try
            {
                DebugLog.Info(source, "===== Bắt đầu kiểm tra hệ thống =====");
                if (onlyCarton) DebugLog.Warn(source, "OnlyCarton = 1: phần mềm không mở máy in lon nên không ghi Packs.");
                if (checkBox1Code.Checked) DebugLog.Warn(source, "\"Chế độ 1 code\" đang bật: mỗi mã chỉ ghi Packs một lần, các lon sau bị bỏ qua.");
                if (packCamEnabled) DebugLog.Warn(source, "Camera lon đang bật: Packs chỉ được ghi khi camera đọc được mã, không ghi lúc in xong.");
                if (duplicatefault) DebugLog.Error(source, "Đang kẹt lỗi trùng mã lon, mọi tín hiệu in xong bị bỏ qua. Bấm Reset.");
                if (duplicatefaultCarton) DebugLog.Error(source, "Đang kẹt lỗi trùng mã thùng, mọi tín hiệu in xong bị bỏ qua. Bấm Reset.");
                DebugLog.Info(source, "Số tín hiệu in xong của lon từ lúc mở phần mềm: " + packSignalCount);

                string code = printedPackcode;
                string now = GetrDateTimeNow();
                bool packCamConnected = clientPackcam != null && clientPackcam.Connected;
                bool cartonCamConnected = clientCartoncam != null && clientCartoncam.Connected;
                await Task.Run(() =>
                {
                    if (!onlyCarton) DeviceCheck.CheckPrinter("Máy in lon", packPrinterPort);
                    DeviceCheck.CheckPrinter("Máy in thùng", cartonPrinterPort);
                    DeviceCheck.CheckCamera("Camera lon", packCamEnabled, strPackCamIP, strPackCamPort, packCamConnected);
                    DeviceCheck.CheckCamera("Camera thùng", cartonCamEnabled, strCartonCamIP, strCartonCamPort, cartonCamConnected);
                    SQLConnection.SystemCheck(curFillingLine, code, now);
                });
                DebugLog.Info(source, "===== Kiểm tra xong =====");
            }
            catch (Exception ex)
            {
                DebugLog.Error(source, "Kiểm tra bị dừng giữa chừng", ex);
            }
            finally
            {
                buttonSystemCheck.Enabled = true;
            }
        }

        /// <summary>Cứ 5 giây kiểm tra các thiết bị đang kết nối có bị rút cáp hoặc mất nguồn không.</summary>
        private async void WatchDevices()
        {
            if (watchingDevices) return;
            watchingDevices = true;
            try
            {
                bool packCam = clientPackcam != null, cartonCam = clientCartoncam != null;
                await Task.Run(() =>
                {
                    if (packPortOpened) DeviceCheck.WatchPort("Máy in lon", strPackPrinterPortName);
                    if (cartonPortOpened) DeviceCheck.WatchPort("Máy in thùng", strCartonPrinterPortName);
                    if (packCam) DeviceCheck.WatchCamera("Camera lon", strPackCamIP);
                    if (cartonCam) DeviceCheck.WatchCamera("Camera thùng", strCartonCamIP);
                });
            }
            catch (Exception ex)
            {
                DebugLog.Error("Thiết bị", "Lỗi khi theo dõi thiết bị", ex);
            }
            finally
            {
                watchingDevices = false;
            }
        }

        /// <summary>Đếm và ghi nhật ký kết quả INSERT vào Packs. Xem SQLConnection.SqlFailed.</summary>
        private void ReportPackInsert(int rows, string code)
        {
            if (rows > 0 || rows == -1)
            {
                packInsertedCount++;
                DebugLog.Info("Pack", "Đã ghi Packs: " + code + " (lô " + curBatchID + ")");
            }
            else
            {
                packInsertFaultCount++;
                DebugLog.Error("Pack", "KHÔNG ghi được Packs: " + code + " (lô " + curBatchID + "). Lon đã in nhưng chưa có trong database, xem dòng lỗi SQL liền trước.");
            }
        }

        private void ReportCartonInsert(int rows, string code)
        {
            if (rows > 0 || rows == -1) DebugLog.Info("Carton", "Đã ghi Cartons: " + code + " (lô " + curBatchID + ")");
            else DebugLog.Error("Carton", "KHÔNG ghi được Cartons: " + code + " (lô " + curBatchID + "). Xem dòng lỗi SQL liền trước.");
        }

        private void ReportPacksIntoCarton(int rows, string cartonCode)
        {
            if (rows == SQLConnection.SqlFailed) DebugLog.Error("Carton", "Không gán được lon vào thùng " + cartonCode + ". Xem dòng lỗi SQL liền trước.");
            else if (rows == -1) DebugLog.Info("Carton", "Đã gán lon vào thùng " + cartonCode + " (SQL không báo số dòng)");
            else if (rows.ToString() != curPackPerCarton) DebugLog.Warn("Carton", "Thùng " + cartonCode + " chỉ gán được " + rows + "/" + curPackPerCarton + " lon.");
            else DebugLog.Info("Carton", "Đã gán " + rows + " lon vào thùng " + cartonCode);
        }

        /// <summary>Chỉ ghi khi thông tin lô thay đổi, vì PackCartonInfor được gọi nhiều lần cho mỗi lon.</summary>
        private void ReportBatchState()
        {
            string state = "lô=" + curBatchID + ", sản phẩm=" + curCommodityID + ", vị trí=" + curLocationID +
                           ", lon/thùng=" + curPackPerCarton + ", thùng/pallet=" + curCartonPerPallet;
            if (state == lastBatchState) return;
            lastBatchState = state;

            if (string.IsNullOrEmpty(curBatchID))
                DebugLog.Error("Lô", "Không có lô nào đang chạy (Batches.InActive = 1) cho chuyền " + curFillingLine + ".");
            else if (string.IsNullOrEmpty(curCommodityID) || string.IsNullOrEmpty(curLocationID) || string.IsNullOrEmpty(curPackPerCarton) || string.IsNullOrEmpty(curCartonPerPallet))
                DebugLog.Error("Lô", "Thông tin lô bị thiếu: " + state);
            else
                DebugLog.Info("Lô", "Đang chạy: " + state);
        }

        private static void ReportNextCode(string source, string codeID)
        {
            if (string.IsNullOrEmpty(codeID)) DebugLog.Error(source, "Hết mã: không còn mã nào có Printed = 0. Lần in tới sẽ thiếu mã.");
        }
    }
}
