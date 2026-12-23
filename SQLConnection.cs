using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Net.Sockets;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.IO.Ports;
using System.Data.SqlClient;
using System.Globalization;
using System.Threading;

namespace NutricareQRcode
{
    class SQLConnection
    {
        public static string sqlServer;
        public static string sqlDatabase;
        public static string sqlUser;
        public static string sqlPass;
        //SQL
        public static SqlConnection connect;

        static void OpenConnection()
        {
            try
            {
                if (connect == null)
                {
                    connect = new SqlConnection(@"Server=" + sqlServer + ";Database=" + sqlDatabase + ";Trusted_Connection=True;MultipleActiveResultSets=true;");
                }
                if (connect.State != ConnectionState.Open)
                {
                    connect.Open();
                }
            }
            catch (Exception ex)
            {
                DebugLog.Error("SQL", "Không kết nối được database " + sqlDatabase + " trên " + sqlServer, ex);
                MessageBox.Show("Can not access to the database!\n" + ex.Message);
            }
        }

        static void CloseConnection()
        {
            if (connect.State == ConnectionState.Open)
            {
                connect.Close();
            }
        }

        public const int SqlFailed = -2;

        /// <summary>
        /// Trả về số dòng bị tác động, hoặc SqlFailed nếu lệnh bị lỗi (chi tiết nằm trong nhật ký).
        /// -1 nghĩa là lệnh thành công nhưng SQL Server bật NOCOUNT nên không báo số dòng.
        /// </summary>
        static int DoSQLCommad(string strSQL)
        {
            try
            {
                OpenConnection();
                SqlCommand sqlCmd = new SqlCommand(strSQL, connect);
                int rows = sqlCmd.ExecuteNonQuery();
                CloseConnection();
                if (rows == 0) DebugLog.Warn("SQL", "Lệnh chạy được nhưng không có dòng nào thay đổi: " + OneLine(strSQL));
                return rows;
            }
            catch (Exception ex)
            {
                DebugLog.Error("SQL", "Lệnh lỗi: " + OneLine(strSQL), ex);
                return SqlFailed;
            }
        }

        private static string OneLine(string strSQL)
        {
            return string.Join(" ", strSQL.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        public static DataTable GetDataTable(string strSQL)
        {
            try
            {
                OpenConnection();
                DataTable dt = new DataTable();
                SqlDataAdapter sqlda = new SqlDataAdapter(strSQL, connect);
                if (sqlda != null)
                {
                    sqlda.Fill(dt);
                    CloseConnection();
                    return dt;
                }
                else
                {
                    CloseConnection();
                    return null;
                }
            }
            catch (Exception ex)
            {
                DebugLog.Error("SQL", "Không đọc được bảng: " + OneLine(strSQL), ex);
                MessageBox.Show("Get data table fault\n" + ex.Message);
                return null;
            }
        }

        private static string GetValue(string strSQL, int col)
        {
            try
            {
                string temp = null;
                OpenConnection();
                SqlCommand sqlcmd = new SqlCommand(strSQL, connect);
                SqlDataReader sqldr = sqlcmd.ExecuteReader();
                while (sqldr.Read())
                {
                    temp = sqldr[col].ToString();
                }
                CloseConnection();
                return temp;
            }
            catch (Exception ex)
            {
                DebugLog.Error("SQL", "Không đọc được dữ liệu: " + OneLine(strSQL), ex);
                throw;
            }
        }

        public static string GetPrintedCartonCode()
        {
            return GetValue("select top(1) * from CartonCodes where Printed=0",1);
        }

        public static string GetCurCartonCodeID()
        {
            return GetValue("select top(1) * from CartonCodes where Printed=0", 0);
        }

        public static string GetCartonIDWithCode(string code)
        {
            return GetValue("  select * from Cartons where Code = N'" + code + "'",0);
        }

        public static string GetCurCartonID()
        {
            return GetValue("select top(1) * from Cartons order by CartonID DESC", 0);
        }

        public static void TurnOnPrintedCartonCode(int cartonCodeID,int value, string datetime)
        {
            DoSQLCommad(@"UPDATE CartonCodes SET Printed =N'" + value + "', PrintedDate=N'"+datetime+"'  Where CartonCodeID=N'" + cartonCodeID + "'");
        }

        public static string GetPrintedPackCode()
        {
            return GetValue("select top(1) * from PackCodes where Printed=0", 1);
        }

        public static string GetCurPackCodeID()
        {
            return GetValue("select top(1) * from PackCodes where Printed=0", 0);
        }

        public static void TurnOnPrintedPackCode(int packID, int value,string dateTime)
        {
            DoSQLCommad(@"UPDATE PackCodes SET Printed =N'" + value + "',PrintedDate=N'"+dateTime+"' Where PackCodeID=N'" + packID + "'");
        }


        public static string GetCurBatchIDActive(string fillingLine)
        {
            return GetValue("select * from Batches where FillingLineID='" + fillingLine + "' and InActive=1", 0);
        }

        public static string GetCurCommodiy(string fillingLine)
        {
            return GetValue("select * from Batches where FillingLineID='" + fillingLine + "' and InActive=1", 8);
        }

        public static string GetPackPerCarton(string commodityID)
        {
            return GetValue("select * from Commodities where CommodityID='" + commodityID + "'", 16);
        }

        public static string GetLocationID(string curBatchID)
        {
            return GetValue("select * from Batches where BatchID='"+curBatchID+"'",10);
        }
        public static string CountPackCode(string code)
        {
            return GetValue("select count (*) from Packs where Code like '" + code + "'", 0);
        }

        public static string CountCartonCode(string code)
        {
            return GetValue("select count (*) from Cartons where Code like '" + code + "'", 0);
        }

        private static string InsertPackSql(string EntryDate, string fillingLine,string batchID,string locationID,string queueID,string commodityID,string code,string lineVolume,string entryStatus)
        {
            return @"INSERT INTO Packs (EntryDate, FillingLineID, BatchID, LocationID, QueueID, CommodityID, Code, LineVolume, EntryStatusID)
                        VALUES('" + EntryDate + "','"+fillingLine+ "', '"+batchID+ "', '"+locationID+ "', '"+queueID+ "', '"+commodityID+ "', '"+code+"','"+lineVolume+"','"+entryStatus+"')";
        }

        public static int InsertPack(string EntryDate, string fillingLine,string batchID,string locationID,string queueID,string commodityID,string code,string lineVolume,string entryStatus)
        {
            return DoSQLCommad(InsertPackSql(EntryDate, fillingLine, batchID, locationID, queueID, commodityID, code, lineVolume, entryStatus));
        }

        public static int InsertCarton(string entryDate,string EntryStatusID, string PackCounts, string LineVolume, string Quantity, string Code, string PalletID, string CommodityID, string LocationID, string BatchID, string FillingLineID)
        {
            return DoSQLCommad(@"INSERT INTO Cartons(EntryDate, EntryStatusID, PackCounts, LineVolume, Quantity, Code, PalletID, CommodityID, LocationID, BatchID, FillingLineID)
                VALUES('"+entryDate+ "','"+EntryStatusID+ "','"+PackCounts+ "','"+LineVolume+ "','"+Quantity+ "','"+Code+ "','"+PalletID+ "','"+CommodityID+ "','"+LocationID+ "','"+BatchID+ "','"+FillingLineID+"')");
        }

        public static string GetCartonPerPallet(string commodityID)
        {
            return GetValue("select * from Commodities where CommodityID='" + commodityID + "'", 17);
        }

        public static int UPdateCartonRowOfPackTbl(string packPerCarton,string newCartonID, string curDate, string curBatchID)
        {
            return DoSQLCommad(@"UPDATE Packs SET CartonID = N'"+newCartonID+"' WHERE PackID IN(SELECT TOP ("+packPerCarton+ @") PackID FROM Packs where CartonID is NULL and BatchID = '" + curBatchID + "')");
        }

        public static void SetNullPacksAtCartonID(string cartonID)
        {
            DoSQLCommad(@"UPDATE Packs SET CartonID = NULL Where CartonID =N'" + cartonID + "'");
        }

        public static void DeleteRowsViaCartonID(string cartonID)
        {
            DoSQLCommad(@"DELETE Packs Where CartonID =N'" + cartonID + "'");
        }

        public static void DeleteRowsViaPackcode(string code)
        {
            DoSQLCommad(@"DELETE Packs Where Code =N'" + code + "'");
        }

        public static void ChangeCartonToUnused(string code)
        {
            DoSQLCommad(@"UPDATE Cartons SET Code = N'" + "UNUSED"+ "',EntryStatusID=N'" + "9" + "' Where Code =N'" + code + "'");
        }

        // --- KIỂM TRA HỆ THỐNG (nút trong tab Nhật ký lỗi) ---

        /// <summary>
        /// Dùng kết nối riêng để không ảnh hưởng luồng in. Lệnh INSERT thử luôn được ROLLBACK.
        /// </summary>
        public static void SystemCheck(string fillingLine, string currentPackCode, string now)
        {
            const string source = "Kiểm tra";
            try
            {
                using (SqlConnection con = new SqlConnection(@"Server=" + sqlServer + ";Database=" + sqlDatabase + ";Trusted_Connection=True;Connect Timeout=5"))
                {
                    con.Open();
                    DataRow who = Query(con, "select @@SERVERNAME, DB_NAME(), SUSER_SNAME()").Rows[0];
                    DebugLog.Info(source, "Kết nối SQL tốt: server " + who[0] + ", database " + who[1] + ", tài khoản " + who[2]);

                    CheckStep("mã chưa in", () =>
                    {
                        ReportCodeLeft("PackCodes", Query(con, "select count(*) from PackCodes where Printed=0").Rows[0][0]);
                        ReportCodeLeft("CartonCodes", Query(con, "select count(*) from CartonCodes where Printed=0").Rows[0][0]);
                    });

                    CheckStep("dòng Packs mới nhất", () =>
                    {
                        DataTable last = Query(con, "select top(1) Code, EntryDate, BatchID from Packs order by PackID desc");
                        if (last.Rows.Count == 0) DebugLog.Warn(source, "Bảng Packs đang trống.");
                        else DebugLog.Info(source, "Dòng Packs mới nhất: " + last.Rows[0][0] + ", lúc " + last.Rows[0][1] + ", lô " + last.Rows[0][2]);

                        if (string.IsNullOrEmpty(currentPackCode)) return;
                        DataTable exist = Query(con, "select top(1) EntryDate, BatchID from Packs where Code like '" + currentPackCode + "'");
                        if (exist.Rows.Count > 0) DebugLog.Warn(source, "Mã đang chờ in " + currentPackCode + " đã có trong Packs (lúc " + exist.Rows[0][0] + ", lô " + exist.Rows[0][1] + "), in xong sẽ KHÔNG ghi thêm.");
                    });

                    CheckStep("ghi thử vào Packs", () =>
                    {
                        DataTable batches = Query(con, "select * from Batches where FillingLineID='" + fillingLine + "' and InActive=1");
                        if (batches.Rows.Count == 0)
                        {
                            DebugLog.Error(source, "Không có lô nào đang chạy (InActive = 1) cho chuyền " + fillingLine + ", không thể ghi thử Packs.");
                            return;
                        }
                        if (batches.Rows.Count > 1) DebugLog.Warn(source, "Có " + batches.Rows.Count + " lô cùng đang chạy, phần mềm lấy lô cuối cùng trong kết quả.");

                        // Cùng vị trí cột với GetCurBatchIDActive, GetCurCommodiy và GetLocationID
                        DataRow batch = batches.Rows[batches.Rows.Count - 1];
                        string sql = InsertPackSql(now, fillingLine, batch[0].ToString(), batch[10].ToString(), "0", batch[8].ToString(), "http://nits.vn/TEST" + DateTime.Now.ToString("HHmmss"), "900", "6");
                        using (SqlTransaction tran = con.BeginTransaction())
                        {
                            try
                            {
                                new SqlCommand(sql, con, tran) { CommandTimeout = 5 }.ExecuteNonQuery();
                                DebugLog.Info(source, "Ghi thử vào Packs THÀNH CÔNG (đã hủy dòng thử), lô " + batch[0]);
                            }
                            finally
                            {
                                if (tran.Connection != null) tran.Rollback();
                            }
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                DebugLog.Error(source, "Không kiểm tra được SQL (" + sqlServer + " / " + sqlDatabase + ")", ex);
            }
        }

        private static void CheckStep(string name, Action step)
        {
            try { step(); }
            catch (Exception ex) { DebugLog.Error("Kiểm tra", "Lỗi khi kiểm tra " + name, ex); }
        }

        private static void ReportCodeLeft(string table, object count)
        {
            if (Convert.ToInt32(count) == 0) DebugLog.Error("Kiểm tra", table + ": đã hết mã chưa in.");
            else DebugLog.Info("Kiểm tra", table + ": còn " + count + " mã chưa in.");
        }

        private static DataTable Query(SqlConnection con, string sql)
        {
            DataTable table = new DataTable();
            using (SqlDataAdapter adapter = new SqlDataAdapter(sql, con))
            {
                adapter.SelectCommand.CommandTimeout = 5;
                adapter.Fill(table);
            }
            return table;
        }
    }
}
