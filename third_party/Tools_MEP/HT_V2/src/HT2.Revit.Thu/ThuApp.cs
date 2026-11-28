using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.UI;
using HT2.Revit.Khung;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Nạp bộ thử. KHÔNG làm gì nếu Revit không được mở với HT2_THU=1 — lỡ để quên manifest thì Revit làm việc thật cũng không bị ảnh hưởng.
    /// </summary>
    public sealed class ThuApp : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication app)
        {
            if (Environment.GetEnvironmentVariable("HT2_THU") != "1") return Result.Succeeded;
            try
            {
                // FailureDefinition chỉ đăng ký được lúc khởi động → làm trước, lỗi riêng không chặn phần còn lại của bộ thử
                try { ThuGiaoDich.DangKyLoiThu(); }
                catch (Exception ex) { NhatKy.Loi("Khởi động bộ thử: đăng ký lỗi thử", ex); }
                try { app.CreateRibbonTab(App.TenTab); }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* tab HT2 đã có (HT2.Revit nạp trước) */ }
                var p = app.CreateRibbonPanel(App.TenTab, "HT2 THỬ");
                var dll = typeof(ThuApp).Assembly.Location;
                p.AddItem(new PushButtonData(typeof(ThuDoiKieuOng).FullName, "Thử\nĐổi kiểu ống", dll, typeof(ThuDoiKieuOng).FullName)
                {
                    ToolTip = "Chạy bộ thử Đổi kiểu ống trên file đang mở (tạo ống thử ở xa, chạy lệnh, kiểm, rồi HOÀN TÁC hết).",
                });
                p.AddItem(new PushButtonData(typeof(ThuHinhHoc).FullName, "Thử\nhình học tường", dll, typeof(ThuHinhHoc).FullName)
                {
                    ToolTip = "Đối chiếu chỉ mục tường HT2 với cách bắn 16 tia của v1 (khoảng cách + thời gian). Không sửa mô hình.",
                });
                p.AddItem(new PushButtonData(typeof(ThuGiaoDich).FullName, "Thử\ngiao dịch", dll, typeof(ThuGiaoDich).FullName)
                {
                    ToolTip = "Cố ý cho Revit báo lỗi / cảnh báo lúc lưu, kiểm khung tách phần tử lỗi (không hộp thoại, không xoá), rồi HOÀN TÁC hết.",
                });
                // Tự chạy: HT2_THU_CHAY=ThuDoiKieuOng,ThuHinhHoc → chạy khi file đầu tiên mở xong, ghi %APPDATA%\HT2\thu\XONG_*.txt
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HT2_THU_CHAY")))
                {
                    app.Idling += TuChay;
                    _suKienKiem = ExternalEvent.Create(new KiemSau());   // kiểm chọn bằng ExternalEvent: không phụ thuộc Idling (cần thao tác người dùng mới báo lại)
                    // anh 20/11 23:2x: "kiểm soát thông báo, có là xử lý ngay, không để chờ và treo" → mọi hộp thoại Revit trong lượt thử
                    // tự đóng NGAY (ưu tiên Cancel) và GHI LẠI thành dòng ROT (hộp thoại bật ra = lỗi trải nghiệm phải sửa)
                    app.DialogBoxShowing += KhiCoHopThoai;
                    _uca = app;
                }
            }
            catch (Exception ex) { NhatKy.Loi("Khởi động bộ thử", ex); }
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;

        /// <summary>Làn thử (L1/L2/L3) — chạy song song tối đa 3 Revit thử; tên tệp kết quả mang tên làn.</summary>
        internal static string Lan
        {
            get
            {
                var l = Environment.GetEnvironmentVariable("HT2_THU_LAN");
                return string.IsNullOrWhiteSpace(l) ? "L0" : l.Trim();
            }
        }

        /// <summary>
        /// Gốc thư mục tạm của làn thử: HT2_THU_TAM (thu-revit.ps1 đặt = HT_V2\kiem_thu\tam\&lt;làn&gt;), không có thì suy từ chỗ DLL thử
        /// (HT_V2\bin\&lt;năm&gt;_thu → HT_V2\kiem_thu\tam\&lt;làn&gt;). Luật của anh: tệp Claude tạo nằm trong CLAUDE_LAM_VIEC, không dùng %TEMP%.
        /// </summary>
        internal static string GocTam
        {
            get
            {
                var goc = Environment.GetEnvironmentVariable("HT2_THU_TAM");
                if (!string.IsNullOrWhiteSpace(goc)) return goc;
                var dll = Path.GetDirectoryName(typeof(ThuApp).Assembly.Location) ?? "";
                return Path.Combine(Path.GetFullPath(Path.Combine(dll, "..", "..")), "kiem_thu", "tam", Lan);
            }
        }

        /// <summary>Thư mục tạm MỚI cho một lượt thử (cài đặt thử…): &lt;GocTam&gt;\&lt;tên&gt;_&lt;giờ&gt; — mỗi lượt sạch, không xoá gì của lượt cũ.</summary>
        internal static string ThuMucTam(string ten)
        {
            var d = Path.Combine(GocTam, ten + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(d);
            return d;
        }

        static void TuChay(object sender, Autodesk.Revit.UI.Events.IdlingEventArgs e)
        {
            var app = sender as UIApplication;
            if (app?.ActiveUIDocument == null)
            {
                // Mặc định Revit chỉ báo Idling MỘT lần mỗi khi rảnh, rồi chờ người dùng thao tác mới báo lại.
                // File chưa mở xong mà không xin báo tiếp thì bộ thử không bao giờ chạy (lượt thử 20/11 22:56 đứng 9 phút).
                e.SetRaiseWithoutDelay();
                return;
            }
            app.Idling -= TuChay;                         // chạy một lần
            var dong = new List<string>();
            foreach (var ten in Environment.GetEnvironmentVariable("HT2_THU_CHAY").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string tep, tt = "";
                    SoThu so;
                    if (ten == nameof(ThuDoiKieuOng)) so = new ThuDoiKieuOng().ChayThu(app, out tep);
                    else if (ten == nameof(ThuHinhHoc)) so = new ThuHinhHoc().ChayThu(app, out tep, out tt);
                    else if (ten == nameof(ThuGiaoDien)) so = new ThuGiaoDien().ChayThu(app, out tep);
                    else if (ten == nameof(ThuTrungTam)) so = new ThuTrungTam().ChayThu(app, out tep);
                    else if (ten == nameof(ThuGiaoDich)) so = new ThuGiaoDich().ChayThu(app, out tep);
                    else if (ten == nameof(ThuChiaThat)) so = new ThuChiaThat().ChayThu(app, out tep);
                    else if (ten == nameof(ThuFamilyGiaDo)) so = new ThuFamilyGiaDo().ChayThu(app, out tep);
                    else if (ten == nameof(ThuGiaDo)) so = new ThuGiaDo().ChayThu(app, out tep);
                    else if (ten == nameof(ThuHopThoaiGiaDo)) so = new ThuHopThoaiGiaDo().ChayThu(app, out tep);
                    else if (ten == nameof(ThuSoatGiaDo)) so = new ThuSoatGiaDo().ChayThu(app, out tep);
                    else if (ten == nameof(ThuBocKL)) so = new ThuBocKL().ChayThu(app, out tep);
                    else if (ten == nameof(ThuDemHe)) so = new ThuDemHe().ChayThu(app, out tep);
                    else if (ten == nameof(ThuHoSoFamily)) so = new ThuHoSoFamily().ChayThu(app, out tep);
                    else if (ten == nameof(ThuNapDeGiaDo)) so = new ThuNapDeGiaDo().ChayThu(app, out tep);
                    else { dong.Add("BO  " + ten + ": không có bộ thử tên này"); continue; }
                    dong.Add((so.Rot == 0 ? "DAT " : "ROT ") + ten + ": " + so.TomTat + " " + tt + " -> " + tep);
                }
                catch (Exception ex)
                {
                    NhatKy.Loi("Tự chạy " + ten, ex);
                    dong.Add("ROT " + ten + ": ngoại lệ " + ex.Message);
                }
            }
            if (ThuGiaoDien.DangCho && _suKienKiem != null)
            {
                // ExternalEvent chọn phần tử chạy khi Revit rảnh → kiểm bằng ExternalEvent của bộ thử xếp SAU nó (tự gọi lại tới 20 s) rồi mới ghi XONG
                _dongXong = dong;
                _hetGio = DateTime.Now.AddSeconds(20);
                _suKienKiem.Raise();
                return;
            }
            GhiXong(dong);
        }

        static ExternalEvent _suKienKiem;
        static List<string> _dongXong;
        static DateTime _hetGio;

        sealed class KiemSau : IExternalEventHandler
        {
            public void Execute(UIApplication app)
            {
                string kq;
                try { kq = ThuGiaoDien.KiemChonSau(app, DateTime.Now >= _hetGio); }
                catch (Exception ex) { NhatKy.Loi("Thử chọn qua ExternalEvent", ex); kq = "ROT ThuGiaoDien chon qua ExternalEvent: ngoại lệ " + ex.Message; }
                if (kq == null) { _suKienKiem.Raise(); return; }   // chưa chọn xong → xếp lại
                _dongXong.Add(kq);
                GhiXong(_dongXong);
            }

            public string GetName() => "HT2 THỬ – kiểm chọn sau ExternalEvent";
        }

        static readonly List<string> _hopThoai = new List<string>();
        static readonly List<string> _ghiChu = new List<string>();
        static UIControlledApplication _uca;

        /// <summary>Hộp thoại DỰ KIẾN của môi trường thử (không phải do HT2): id → nút chọn. Ghi chú, không tính ROT.</summary>
        static readonly Dictionary<string, int> DuKien = new Dictionary<string, int>
        {
            ["TaskDialog_Unresolved_References"] = 1002,   // file thử thiếu link → "Ignore and continue opening the project"
        };

        static void KhiCoHopThoai(object sender, Autodesk.Revit.UI.Events.DialogBoxShowingEventArgs e)
        {
            string noiDung = e is Autodesk.Revit.UI.Events.TaskDialogShowingEventArgs td ? td.Message
                           : e is Autodesk.Revit.UI.Events.MessageBoxShowingEventArgs mb ? mb.Message : "";
            if (e.DialogId != null && DuKien.TryGetValue(e.DialogId, out var nutDuKien))
            {
                bool ok = e.OverrideResult(nutDuKien);
                lock (_hopThoai) _ghiChu.Add("du kien [" + e.DialogId + "] -> " + nutDuKien + (ok ? "" : " (Revit KHÔNG nhận)"));
                return;
            }
            int chon;
            if (e is Autodesk.Revit.UI.Events.MessageBoxShowingEventArgs m)
            {
                int kieu = m.DialogType & 0xF;   // bỏ cờ biểu tượng (MB_ICON*)
                chon = kieu == 0 ? 1 /*OK*/ : kieu == 3 || kieu == 4 ? 7 /*No*/ : 2 /*Cancel*/;
            }
            else chon = 2;   // TaskDialog / hộp khác: Cancel (đóng an toàn, không xác nhận gì)
            bool duoc = e.OverrideResult(chon);
            lock (_hopThoai) _hopThoai.Add("HOP THOAI [" + e.DialogId + "] " + (noiDung ?? "").Replace("\r", " ").Replace("\n", " ") + " -> tra " + chon + (duoc ? "" : " (Revit KHÔNG nhận)"));
        }

        static void GhiXong(List<string> dong)
        {
            // Bộ thử xong → gỡ bộ bắt hộp thoại: nếu để lại, hộp "đồng bộ với central?" lúc ĐÓNG Revit bị trả Cancel = huỷ đóng
            // (lượt L2 20/11 23:31 kẹt vì vậy). Hộp lúc đóng do script thu-revit.ps1 xử lý ("Do not save").
            if (_uca != null) { _uca.DialogBoxShowing -= KhiCoHopThoai; _uca = null; }
            lock (_hopThoai)
            {
                foreach (var h in _hopThoai) dong.Add("ROT " + h);   // hộp thoại bật ra trong lượt thử = lỗi phải sửa
                foreach (var g in _ghiChu) dong.Add("    hop thoai " + g);
                _hopThoai.Clear();
                _ghiChu.Clear();
            }
            var thuMuc = Path.Combine(NhatKy.ThuMuc, "thu");
            Directory.CreateDirectory(thuMuc);
            File.WriteAllLines(Path.Combine(thuMuc, "XONG_" + Lan + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".txt"), dong, new UTF8Encoding(false));
        }
    }

    /// <summary>Ghi kết quả thử: chỉ dòng ROT + dòng TONG (luật báo cáo gọn).</summary>
    internal sealed class SoThu
    {
        readonly string _ten;
        readonly List<string> _rot = new List<string>();
        int _dat, _bo;

        public SoThu(string ten) { _ten = ten; }

        public void Kiem(string ca, bool dat, string chiTiet)
        {
            if (dat) _dat++;
            else _rot.Add("ROT " + ca + ": " + chiTiet);
        }

        public void Bo(string ca, string lyDo) { _bo++; _rot.Add("BO  " + ca + ": " + lyDo); }

        /// <summary>Dòng ghi chú (không tính đạt / rớt), vd chi tiết điểm lệch.</summary>
        public void GhiChu(string dong) => _rot.Add("    " + dong);

        public int Rot => _rot.Count(s => s.StartsWith("ROT"));

        public string Ghi()
        {
            var thuMuc = Path.Combine(NhatKy.ThuMuc, "thu");
            Directory.CreateDirectory(thuMuc);
            var tep = Path.Combine(thuMuc, _ten + "_" + ThuApp.Lan + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".txt");
            var sb = new StringBuilder();
            foreach (var s in _rot) sb.AppendLine(s);
            sb.AppendLine("TONG " + _ten + ": " + _dat + " DAT / " + Rot + " ROT / " + _bo + " BO");
            File.WriteAllText(tep, sb.ToString(), new UTF8Encoding(false));
            return tep;
        }

        public string TomTat => _dat + " đạt / " + Rot + " rớt / " + _bo + " bỏ";
    }
}
