using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using HT2.Core.KetQua;
using HT2.Revit.Khung;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Bộ thử GIAO DIỆN của bản cài thật (chạy khi App HT2 được nạp cùng bộ thử — thu-revit.ps1 -CoApp):
    /// tab + panel + nút + icon; không lỗi khởi động; cửa sổ kết quả hiện / đóng được; ExternalEvent chọn + zoom phần tử
    /// (phần chọn kiểm ở các lần Idling SAU, vì ExternalEvent chỉ chạy khi Revit rảnh — xem <see cref="KiemChonSau"/>).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ThuGiaoDien : IExternalCommand
    {
        static List<long> _choChon;
        static string _baoChon;
        static DateTime _batDauRevit;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var so = ChayThu(data.Application, out var tep);
            TaskDialog.Show("HT2 THỬ", "Giao diện: " + so.TomTat + Environment.NewLine + tep);
            return Result.Succeeded;
        }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuGiaoDien");
            _batDauRevit = System.Diagnostics.Process.GetCurrentProcess().StartTime;

            // 1) ribbon
            List<RibbonPanel> panels = null;
            try { panels = app.GetRibbonPanels(App.TenTab); }
            catch (Autodesk.Revit.Exceptions.ArgumentException ex) { so.Kiem("tab HT2", false, "không có tab HT2: " + ex.Message); }
            if (panels != null)
            {
                var ten = panels.Select(p => p.Name).ToList();
                so.Kiem("panel 'Dựng & đổi kiểu' + 'HT2'", ten.Contains("Dựng & đổi kiểu") && ten.Contains("HT2"), string.Join(", ", ten));
                // chỉ nút của bản cài (bỏ panel "HT2 THỬ" của chính bộ thử)
                var nut = panels.Where(p => p.Name != "HT2 THỬ").SelectMany(p => p.GetItems()).OfType<PushButton>().ToList();
                var can = new[] { typeof(Lenh.DoiKieuOng), typeof(Lenh.KetQuaLanTruoc), typeof(Lenh.MoNhatKy) };
                so.Kiem("du 3 nut lenh, KHONG con nut Bang kieu ong rieng (anh 21/11: trung nut trong cua so chay)", can.All(t => nut.Any(b => b.Name == t.FullName)) && !nut.Any(b => b.Name == "HT2.Revit.Lenh.BangKieuOngLenh"), string.Join(", ", nut.Select(b => b.Name)));
                // ĐƯỜNG BẤM THẬT của Revit: lớp lệnh mà nút trỏ tới phải TỰ có [Transaction] (Revit không đọc kế thừa).
                // 21/11 anh bấm "Đổi kiểu ống gió" bị "No Transaction Attribute" — bộ thử gọi thẳng ChayTuBoThu nên không thấy.
                var thieuTx = nut.Where(b =>
                {
                    var lop = typeof(App).Assembly.GetType(b.ClassName ?? "");
                    return lop == null || !typeof(IExternalCommand).IsAssignableFrom(lop)
                           || lop.GetCustomAttributes(typeof(Autodesk.Revit.Attributes.TransactionAttribute), false).Length == 0;
                }).Select(b => b.ClassName).ToList();
                so.Kiem("moi nut: lop lenh tu co [Transaction] (Revit bam that chay duoc)", thieuTx.Count == 0, "thiếu: " + string.Join(", ", thieuTx));
                so.Kiem("nut co icon lon + nho", nut.All(b => b.LargeImage != null && b.Image != null), string.Join(", ", nut.Where(b => b.LargeImage == null || b.Image == null).Select(b => b.Name)));
                // icon gói ICON_REVIT gắn đúng lệnh: ảnh PNG nhúng (không phải icon chữ RenderTargetBitmap) + ảnh tooltip
                foreach (var t in new[] { typeof(Lenh.DoiKieuOng), typeof(Lenh.KetQuaLanTruoc), typeof(Lenh.MoNhatKy) })
                {
                    var b = nut.FirstOrDefault(x => x.Name == t.FullName);
                    bool png = b != null && b.LargeImage is BitmapSource lon && !(lon is RenderTargetBitmap)
                               && b.Image is BitmapSource nho && !(nho is RenderTargetBitmap) && b.ToolTipImage != null;
                    so.Kiem("icon PNG cho " + t.Name, png,
                        b == null ? "không có nút" : "lớn=" + b.LargeImage?.GetType().Name + " nhỏ=" + b.Image?.GetType().Name + " tooltip=" + (b.ToolTipImage != null));
                }
                // 1b) mọi icon nhúng đủ 5 cỡ, đúng cỡ DIP — bản _hd phải giữ 192 dpi, không hiện to gấp đôi; số icon = gói đã nhận
                {
                var tenAnh = typeof(App).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(BieuTuong.TienTo) && n.EndsWith(".png")).ToList();
                var cacIcon = tenAnh.Select(n => System.Text.RegularExpressions.Regex.Replace(n.Substring(BieuTuong.TienTo.Length, n.Length - BieuTuong.TienTo.Length - 4), "(_16_hd|_32_hd|_16|_32|_tooltip)$", "")).Distinct().ToList();
                var thieuCo = cacIcon.Where(t => new[] { "_16", "_16_hd", "_32", "_32_hd", "_tooltip" }.Any(c => !tenAnh.Contains(BieuTuong.TienTo + t + c + ".png"))).ToList();
                so.Kiem("moi icon du 5 co (>= 33 icon)", cacIcon.Count >= 33 && thieuCo.Count == 0, cacIcon.Count + " icon; thiếu cỡ: " + string.Join(", ", thieuCo));
                // icon gắn theo Icons\gan_lenh.txt: lệnh Đổi kiểu ống = nối bích TDC (anh chốt), icon gắn phải có thật trong DLL
                var ganDk = BieuTuong.IconChoLenh(typeof(Lenh.DoiKieuOng));
                var ganKq = BieuTuong.IconChoLenh(typeof(Lenh.KetQuaLanTruoc));
                var ganNk = BieuTuong.IconChoLenh(typeof(Lenh.MoNhatKy));
                so.Kiem("gan_lenh: Doi kieu ong = hvac_noi_tdc, Ket qua = he_ket_qua, Nhat ky = he_nhat_ky (anh duyet 21/11), co trong DLL",
                    ganDk == "hvac_noi_tdc" && ganKq == "he_ket_qua" && ganNk == "he_nhat_ky" && new[] { ganDk, ganKq, ganNk }.All(cacIcon.Contains),
                    "đổi kiểu=" + ganDk + " kết quả=" + ganKq + " nhật ký=" + ganNk);
                var sai = new List<string>();
                foreach (var n in tenAnh)
                {
                    var tenIcon = n.Substring(BieuTuong.TienTo.Length, n.Length - BieuTuong.TienTo.Length - ".png".Length);
                    var anh = BieuTuong.Nap(tenIcon);
                    double dip = tenIcon.EndsWith("_tooltip") ? 256 : tenIcon.Contains("_16") ? 16 : 32;
                    if (anh == null || Math.Abs(anh.Width - dip) > 0.5 || Math.Abs(anh.Height - dip) > 0.5)
                        sai.Add(tenIcon + " " + (anh == null ? "không đọc được" : anh.Width + "×" + anh.Height + " DIP"));
                }
                so.Kiem("anh icon nhung dung co DIP", sai.Count == 0, tenAnh.Count + " ảnh; sai: " + string.Join(", ", sai));
                }
                so.Kiem("nut bat duoc", nut.All(b => b.Enabled && b.Visible), string.Join(", ", nut.Where(b => !b.Enabled || !b.Visible).Select(b => b.Name)));
            }

            // 2) không lỗi khởi động
            var loi = Path.Combine(NhatKy.ThuMuc, "loi.txt");
            var dongLoi = File.Exists(loi)
                ? File.ReadAllLines(loi).Where(d => d.Contains("Khởi động") && DateTime.TryParse(d.Length >= 19 ? d.Substring(0, 19) : "", out var t) && t >= _batDauRevit).ToList()
                : new List<string>();
            so.Kiem("khong loi khoi dong", dongLoi.Count == 0, string.Join(" | ", dongLoi));
            so.Kiem("da tao ExternalEvent", ChonPhanTu.CoSuKien, "ChonPhanTu.TaoSuKien chưa chạy (App.OnStartup lỗi?)");

            // 3) cửa sổ kết quả
            var doc = app.ActiveUIDocument.Document;
            // ống ĐANG HIỆN trong view mở → đường chọn + zoom không đụng hộp "tìm view khác" của Revit
            var ong = new FilteredElementCollector(doc, app.ActiveUIDocument.ActiveView.Id).OfClass(typeof(Duct)).Select(e => Compat.Id(e.Id)).Take(3).ToList();
            var bc = new BaoCao("Thử cửa sổ");
            bc.DauVao(ong);
            if (ong.Count > 0) bc.Xong("Ống mẫu", ong.Take(1));
            bc.CanKiem("Dòng cần kiểm", "lý do thử", ong.Skip(1));
            bc.KhongLam("Dòng không làm", "lý do thử 2");
            bc.DongLai();
            try
            {
                CuaSoKetQua.Hien(bc, doc, app.MainWindowHandle);
                so.Kiem("cua so ket qua hien", CuaSoKetQua.DangHien && CuaSoKetQua.TieuDeDangHien == "Thử cửa sổ", "hiện=" + CuaSoKetQua.DangHien + " tiêu đề=" + CuaSoKetQua.TieuDeDangHien);
                so.Kiem("cua so loc mac dinh Can kiem + Khong lam", CuaSoKetQua.SoDongDangHien == 2, "số dòng hiện " + CuaSoKetQua.SoDongDangHien);
            }
            finally { CuaSoKetQua.DongNeuMo(); }
            so.Kiem("cua so ket qua dong duoc", !CuaSoKetQua.DangHien, "vẫn còn hiện");

            // 3a) ẢNH cửa sổ kết quả thật (sáng + tối) với báo cáo mẫu giống một lần Đổi kiểu ống — để xem giao diện không cần mở tay
            var anhDir = Path.Combine(ThuApp.GocTam, "anh");
            Directory.CreateDirectory(anhDir);
            var bcAnh = BaoCaoMau();
            foreach (var cap in new[] { ("ket_qua_sang", BangMau.MauSang), ("ket_qua_toi", BangMau.MauToi) })
            {
                System.Windows.Window wa = null;
                try
                {
                    wa = CuaSoKetQua.TaoChoThu(bcAnh, doc, cap.Item2);
                    wa.Show();
                    GiaoDien.ChupAnh(wa, Path.Combine(anhDir, cap.Item1 + ".png"), 1.5, 1500);   // chờ dòng hiện lần lượt + số đếm chạy xong
                }
                catch (Exception ex) { so.Kiem("chup anh " + cap.Item1, false, ex.ToString()); }
                finally { wa?.Close(); }
            }
            so.Kiem("anh cua so ket qua (sang + toi)", File.Exists(Path.Combine(anhDir, "ket_qua_sang.png")) && File.Exists(Path.Combine(anhDir, "ket_qua_toi.png")), anhDir);

            // 3a') BẢNG KẾT QUẢ GỌN + luồng Chọn → Sửa / Bỏ qua (anh 21/11) — kết quả sửa giả lập như SuaTuKetQua.ChayNgay áp xong
            //      (đường sửa THẬT trong Revit kiểm ở ThuDoiKieuOng ca L)
            SuaTuKetQua.DangKy(new CachSua { Ma = "Thu.Sua", TenViec = "Sửa: thử", MoTa = "Cách sửa thử của bộ thử", Lam = (n, i) => { } });
            var bcS = BaoCaoMau();
            var dSua = bcS.Dongs.First(d => d.Muc == Muc.KhongLam && d.LyDo.StartsWith("Revit báo"));
            var dSua2 = bcS.Dongs.First(d => d.Muc == Muc.CanKiem && d.NoiDung.Contains("ống tròn"));
            var dBo = bcS.Dongs.First(d => d.Muc == Muc.KhongLam && d.LyDo.Contains("đang giữ trên central"));
            bcS.DatMaSua(dSua, "Thu.Sua");
            bcS.DatMaSua(dSua2, "Thu.Sua");
            System.Windows.Window ws = null;
            try
            {
                ws = CuaSoKetQua.TaoChoThu(bcS, doc, BangMau.MauToi);
                var w = (CuaSoKetQua)ws;
                so.Kiem("ket qua gon: duoi ten lenh chi pham vi; cam xuc 'Con N viec can xem'",
                    w.PhuThu == "Cả view \"TẦNG 6\" · có phụ kiện" && w.CamXucThu == "Còn " + bcS.SoViecConLai() + " việc cần xem", w.PhuThu + " / " + w.CamXucThu);
                // anh 21/11: ô tổng "Không làm được 104" mà nhãn lọc "19" — mọi số giờ cùng đếm ĐỐI TƯỢNG
                int tongDt = bcS.SoLuong(Muc.Xong) + bcS.SoLuong(Muc.CanKiem) + bcS.SoLuong(Muc.KhongLam);
                so.Kiem("so tren nhan loc = o tong = dong cam xuc (deu dem doi tuong)",
                    w.NhanLocThu == "Cần xử lý " + bcS.SoViecConLai() + " | Không làm được " + bcS.SoLuong(Muc.KhongLam) + " | Xong " + bcS.SoLuong(Muc.Xong) + " | Tất cả " + tongDt,
                    w.NhanLocThu);
                var nut0 = w.NutThu(dSua);
                w.BamChonThu(dSua);
                var nut1 = w.NutThu(dSua);
                so.Kiem("Chon -> nut thanh 'Sua | Bo qua'", nut0 == "Chọn" && nut1 == "Sửa | Bỏ qua", nut0 + " → " + nut1);
                w.BamChonThu(dBo);
                so.Kiem("dong khong co cach sua: Chon -> chi 'Bo qua'", w.NutThu(dBo) == "Bỏ qua", w.NutThu(dBo));
                int con0 = bcS.SoViecConLai();
                w.BamBoQuaThu(dBo);
                so.Kiem("Bo qua -> nut 'Hoan lai', con N giam", w.NutThu(dBo) == "Hoàn lại" && bcS.SoViecConLai() == con0 - dBo.Ids.Count
                        && w.CamXucThu == "Còn " + bcS.SoViecConLai() + " việc cần xem", w.NutThu(dBo) + " / " + w.CamXucThu);
                bcS.ApKetQuaSua(dSua, dSua.Ids, "Đã sửa: thử (1)", null);
                w.SuaXongThu(dSua, new KetQuaSua { DaAp = true, TomTat = "Đã sửa 1 phần tử — Ctrl+Z để hoàn tác lần sửa này." });
                so.Kiem("Sua xong -> dong 'Da sua' (Xong), con N giam tiep", bcS.Dongs.Any(d => d.Muc == Muc.Xong && d.NoiDung.StartsWith("Đã sửa"))
                        && bcS.SoViecConLai() == con0 - dBo.Ids.Count - dSua.Ids.Count && w.CamXucThu == "Còn " + bcS.SoViecConLai() + " việc cần xem", w.CamXucThu);
                w.LocThu(3);   // Tất cả: thấy đủ "Đã sửa", dòng bỏ qua (mờ, Hoàn lại), dòng đang Sửa / Bỏ qua
                w.BamChonThu(dSua2);
                ws.Show();
                GiaoDien.ChupAnh(ws, Path.Combine(anhDir, "ket_qua_sua_bo_qua_toi.png"), 1.5, 900);
                so.Kiem("anh bang ket qua Sua / Bo qua", File.Exists(Path.Combine(anhDir, "ket_qua_sua_bo_qua_toi.png")) && w.NutThu(dSua2) == "Sửa | Bỏ qua", w.NutThu(dSua2));
                // anh 21/11: "Chọn tất cả đang hiện" sang TRÁI, PHẢI là "Xong" đóng hộp thoại; Đổi kiểu xong bấm Xong → trở lại hộp thoại ở vùng Chia đốt
                so.Kiem("chan bang ket qua: trai 'Chon tat ca dang hien', phai 'Xong'", w.ChanThu == "trái Chọn tất cả đang hiện (cột 0) · phải Xong (cột 2)", w.ChanThu);
                bool daChayTiep = false;
                w.DatTiepTheoThu(new BuocTiep { Ten = "Chia đốt", Chay = _ => daChayTiep = true });
                w.BamXongThu();
                so.Kiem("Xong: dong bang ket qua + gui buoc tiep 'Chia dot'", !ws.IsVisible && ChayBuocTiep.YeuCuoi == "Chia đốt" && !daChayTiep,
                    "hiện " + ws.IsVisible + " · bước " + ChayBuocTiep.YeuCuoi);
                Lenh.CuaSoChayDoiKieu.VungLanSau = Lenh.ViecOngGio.ChiaDot;
                var moDau = Lenh.CuaSoChayDoiKieu.TuyChonMoDau(new Lenh.TuyChonDoiKieu { Viec = Lenh.ViecOngGio.DoiKieu, CaView = true });
                so.Kiem("buoc tiep: hop thoai mo lai o vung Chia dot (mot lan), giu pham vi cu",
                    moDau.Viec == Lenh.ViecOngGio.ChiaDot && moDau.CaView && Lenh.CuaSoChayDoiKieu.VungLanSau == null, moDau.Viec + " / cả view " + moDau.CaView);
            }
            catch (Exception ex) { so.Kiem("bang ket qua Sua / Bo qua", false, ex.ToString()); }
            finally
            {
                try { ws?.Close(); }
                catch (InvalidOperationException) { /* đã đóng bằng nút Xong */ }
            }

            // 3c) cửa sổ tiến trình (LUỒNG RIÊNG, kiểu mới): mở thật, báo tiến độ, chụp ảnh, đóng — không lỗi luồng
            var tenLenh = new Lenh.DoiKieuOng().Ten;   // có ảnh lệnh (icon ống gió) như khi chạy thật
            foreach (var cap in new[] { ("tien_trinh_sang", BangMau.MauSang, 120), ("tien_trinh_toi", BangMau.MauToi, 171) })
            {
                try
                {
                    using (var tt = new TienTrinh(tenLenh, null, cap.Item2))
                    {
                        tt.Bao("Đổi type ống gió…", 1, 200, hienNgay: true);
                        tt.Bao("Đổi type ống gió…", cap.Item3, 200, hienNgay: true);
                        System.Threading.Thread.Sleep(650);   // chờ hiện + vòng trượt xong
                        tt.ChupAnhThu(Path.Combine(anhDir, cap.Item1 + ".png"));
                        so.Kiem("cua so tien trinh " + cap.Item1, tt.Hong == null && !tt.BamDung, "lỗi luồng: " + (tt.Hong ?? "") + " dừng=" + tt.BamDung);
                    }
                }
                catch (Exception ex) { so.Kiem("cua so tien trinh " + cap.Item1, false, ex.ToString()); }
            }
            // 3d) TIẾN TRÌNH KHỚP VIỆC THẬT (anh 21/11: "báo xong mà tool vẫn còn làm việc"): đủ tổng vẫn chưa "Xong rồi!" (≤ 95 %);
            //     trước lời gọi Revit chặn lâu hiện "Revit đang xử lý"; bước cuối (gộp Undo) ẩn nút Dừng; CHỈ khi khung báo xong mới 100 % + ✓
            try
            {
                using (var tt = new TienTrinh(tenLenh, null, BangMau.MauToi))
                {
                    tt.Bao("Đổi type phụ kiện: đang đổi 126 phần tử", 0, 126, hienNgay: true);
                    tt.Bao("Đổi type phụ kiện: Revit đang lưu 126 phần tử…", 0, 126, tiLe: 0.5, sapChan: true);
                    System.Threading.Thread.Sleep(550);
                    var dangLuu = tt.DangHienThu() ?? "";
                    tt.ChupAnhThu(Path.Combine(anhDir, "tien_trinh_dang_luu.png"));
                    so.Kiem("tien trinh: truoc khi Revit luu -> 'Revit dang xu ly', chua xong", dangLuu.Contains("Revit đang xử lý") && dangLuu.Contains("Revit đang lưu")
                            && !dangLuu.Contains("Xong rồi") && dangLuu.Contains("| 50% |"), dangLuu);
                    tt.Bao("Đổi type phụ kiện: xong chặng — lưu được 126/126", 126, 126, tiLe: 1.0);   // dù khai 100 % vẫn chỉ 95 % khi lệnh chưa xong
                    System.Threading.Thread.Sleep(160);
                    tt.Bao("lùi không được", 3, 126, tiLe: 0.1);   // vòng không lùi
                    System.Threading.Thread.Sleep(450);
                    var duTong = tt.DangHienThu() ?? "";
                    so.Kiem("tien trinh: du tong van chua 'Xong roi', 95%, khong lui", !duTong.Contains("Xong rồi") && duTong.Contains("| 95% |"), duTong);
                    tt.BuocCuoi("Đang gộp thay đổi thành 1 bước Undo…", false);
                    tt.Bao("không được đè chữ bước cuối", 1, 2);
                    System.Threading.Thread.Sleep(450);
                    var cuoi = tt.DangHienThu() ?? "";
                    tt.ChupAnhThu(Path.Combine(anhDir, "tien_trinh_buoc_cuoi.png"));
                    so.Kiem("tien trinh: buoc cuoi -> an nut Dung, chua 'Xong roi'", cuoi.Contains("gộp thay đổi") && cuoi.Contains("dừng=False") && !cuoi.Contains("Xong rồi"), cuoi);
                    tt.KetThucThu();   // như Runner báo lệnh xong thật
                    System.Threading.Thread.Sleep(420);
                    var xongThat = tt.DangHienThu() ?? "";
                    tt.ChupAnhThu(Path.Combine(anhDir, "tien_trinh_xong.png"));
                    so.Kiem("tien trinh: khung bao xong that -> 'Xong roi!' (an mung), het chu 'dang gop'", xongThat.StartsWith("Xong rồi!") && !xongThat.Contains("gộp") && tt.Hong == null,
                            xongThat + " / lỗi luồng: " + (tt.Hong ?? ""));
                }
            }
            catch (Exception ex) { so.Kiem("tien trinh khop viec that", false, ex.ToString()); }

            // 3b) HỘP THOẠI ĐỔI KIỂU có bảng kiểu nối gộp vào (anh 21/11: "đưa bảng quy định vào hộp thoại đầu tiên") + nền A + B.
            //     Bảng giống bảng thật của anh: 0–600 C / 601–2500 TDC, TDC ghi type dự án không có.
            var typesMau = new List<string> { "Tap_C Flanged", "Tap_TDC Flanged", "GIÓ CẤP LẠNH" };
            var bichMau = new List<string> { "01.REC_Union(C Flanged) : Standard", "02.REC Union (TDC Flanged) : Standard" };
            foreach (var cap in new[] { ("chay_doi_kieu_toi", BangMau.MauToi), ("chay_doi_kieu_sang", BangMau.MauSang) })
            {
                Lenh.CuaSoChayDoiKieu wc = null;
                HT2.Core.Luat.BangKieuOng daLuu = null;
                bool toi = cap.Item1.EndsWith("toi");
                try
                {
                    wc = new Lenh.CuaSoChayDoiKieu(new Lenh.TuyChonDoiKieu(), 24, "TẦNG 7", NguonMau(), typesMau, bichMau,
                        b => { daLuu = b; return "thu_du_an.xml"; }, b => "thu_mac_dinh.xml", cap.Item2);
                    var bs = wc.BangSua;
                    // a) mở: khe 600–601 tự nối liền (600 theo C); type TDC dự án không có + chưa có dòng trên 2500 → cần sửa, nút "Lưu bảng và chạy"
                    so.Kiem(cap.Item1 + ": noi lien moc 600-601", bs.NhanCanh(0) == "< 601" && bs.NhanCanh(1) == "601 – 2500", bs.NhanCanh(0) + " | " + bs.NhanCanh(1));
                    so.Kiem(cap.Item1 + ": can sua 2 cho + nut luu", bs.TrangThai == Muc.CanKiem && bs.SoCanSua == 2 && wc.ChuNutChay == "Lưu bảng và chạy"
                            && bs.VanDeChu.Contains("Dòng TDC: dự án không có type này") && bs.VanDeChu.Contains("Trên 2500 mm"),
                            wc.CamXucHienTai + " / " + wc.ChuNutChay + " / " + bs.VanDeChu);
                    wc.Show();
                    GiaoDien.ChupAnh(wc, Path.Combine(anhDir, cap.Item1 + ".png"), 1.5, 700);

                    // b) danh sách thả Duct Type: nền + chữ cùng giao diện HT2, tương phản đủ đọc (anh 21/11: danh sách trắng chữ sáng, không đọc được)
                    var cb = bs.OType(1);
                    cb.IsDropDownOpen = true;
                    ChoGiaoDien(wc, 450);
                    var popup = cb.Template.FindName("PART_Popup", cb) as System.Windows.Controls.Primitives.Popup;
                    var khung = popup?.Child as System.Windows.Controls.Border;
                    var muc = cb.ItemContainerGenerator.ContainerFromIndex(2) as System.Windows.Controls.ComboBoxItem;
                    double tp = TuongPhan(khung?.Background, muc?.Foreground);
                    so.Kiem(cap.Item1 + ": danh sach tha doc duoc (tuong phan >= 4.5)", popup != null && popup.IsOpen && muc != null && tp >= 4.5,
                            "tương phản " + tp.ToString("0.0") + " popup=" + (popup != null) + " mục=" + (muc != null));
                    if (khung != null) ChupPhanTu(khung, Path.Combine(anhDir, cap.Item1 + "_danh_sach.png"));
                    cb.IsDropDownOpen = false;
                    ChoGiaoDien(wc, 150);

                    // c) Gợi ý type → TDC = Tap_TDC Flanged; bỏ mốc trên dòng cuối (∞) → sẵn sàng (ánh xanh ngọc)
                    bs.BamGoiYThu();
                    bs.NhapMoc(1, "");
                    so.Kiem(cap.Item1 + ": goi y + bo moc tren -> san sang", bs.TrangThai == Muc.Xong && wc.CamXucHienTai.Contains("sẵn sàng") && bs.NhanCanh(1) == "≥ 601 ∞",
                            wc.CamXucHienTai + " / " + bs.NhanCanh(1) + " / " + bs.VanDeChu);
                    if (toi) GiaoDien.ChupAnh(wc, Path.Combine(anhDir, "chay_doi_kieu_xong_toi.png"), 1.5, 900);

                    // d) mốc gõ sai → lỗi chặn (ánh hồng đỏ): bấm chạy KHÔNG đóng, KHÔNG lưu
                    bs.NhapMoc(0, "abc");
                    wc.ChayThu();
                    so.Kiem(cap.Item1 + ": moc sai chan chay", bs.TrangThai == Muc.KhongLam && wc.KetQua == null && daLuu == null && wc.IsVisible, bs.VanDeChu);
                    if (toi) GiaoDien.ChupAnh(wc, Path.Combine(anhDir, "chay_doi_kieu_loi_toi.png"), 1.5, 900);

                    // e) gõ "1.180" kiểu Việt → 1180; chạy → lưu bảng cho dự án (dài đốt giữ nguyên) + đóng với chế độ Tự chọn, đổi cả phụ kiện
                    bs.NhapMoc(0, "1.180");
                    wc.ChayThu();
                    bool luuDung = daLuu != null && daLuu.Dong.Count == 2 && daLuu.Dong[0].Den == 1180 && daLuu.Dong[1].Tu == 1180 && daLuu.Dong[1].Den == 0
                                   && daLuu.Dong[1].DuctType == "Tap_TDC Flanged" && daLuu.Dong[0].DaiDot == 1180 && daLuu.Dong[1].DaiDot == 1110;
                    so.Kiem(cap.Item1 + ": chay -> luu bang du an + dong", luuDung && wc.KetQua != null && !wc.KetQua.CaView && wc.KetQua.DoiPhuKien,
                            daLuu == null ? "chưa lưu" : string.Join(" | ", daLuu.Dong.Select(d => d.Tu + "-" + d.Den + " " + d.Kieu + " " + d.DuctType + " " + d.DaiDot)));
                }
                catch (Exception ex) { so.Kiem("hop thoai doi kieu " + cap.Item1, false, ex.ToString()); }
                finally { try { wc?.Close(); } catch (InvalidOperationException) { /* đã đóng sau khi chạy */ } }
            }
            so.Kiem("anh hop thoai doi kieu (toi + sang + danh sach + xong + loi)",
                new[] { "chay_doi_kieu_toi", "chay_doi_kieu_sang", "chay_doi_kieu_toi_danh_sach", "chay_doi_kieu_xong_toi", "chay_doi_kieu_loi_toi" }
                    .All(t => File.Exists(Path.Combine(anhDir, t + ".png"))), anhDir);

            // 3b') HỘP THOẠI 2 VÙNG (anh 21/11: một nút, trên đỉnh Đổi kiểu | Chia đốt; bấm vùng nào hiện việc vùng đó) — vùng Chia: cột Dài đốt,
            //      ô L nhỏ nhất, nút "Chia N mối"; KHÔNG hiện chi tiết từng đốt (anh: "để tool tự hiểu"); số dự kiến lấy từ hàm giả
            //      (đường thật thử ở ThuDoiKieuOng ca N)
            {
                Lenh.CuaSoChayDoiKieu wc = null;
                HT2.Core.Luat.BangKieuOng daLuu = null;
                double lNhan = 0;
                Lenh.XemTruocChia XemMau(Lenh.TuyChonDoiKieu tc, HT2.Core.Luat.BangKieuOng b) { lNhan = tc.LNhoNhat; return new Lenh.XemTruocChia { SoTuyen = 41, SoMoi = 186 }; }
                try
                {
                    wc = new Lenh.CuaSoChayDoiKieu(new Lenh.TuyChonDoiKieu { Viec = Lenh.ViecOngGio.ChiaDot }, 24, "TẦNG 7", NguonMau(), typesMau, bichMau,
                        b => { daLuu = b; return "thu_du_an.xml"; }, b => "thu_mac_dinh.xml", BangMau.MauToi, XemMau);
                    var bs = wc.BangSua;
                    bs.BamGoiYThu();
                    bs.NhapMoc(1, "");
                    so.Kiem("2 vung: mo vung Chia dot -> cot Dai dot, o L nho nhat 300, nut 'Chia 186 moi'",
                        bs.CheDoChia && bs.ODaiDot(0).Visibility == System.Windows.Visibility.Visible && bs.OType(0).Visibility != System.Windows.Visibility.Visible
                        && wc.HienHangChia && wc.OLNhoNhat.Text == "300" && lNhan == 300 && wc.ChuNutChay.Contains("186 mối") && wc.CamXucHienTai.Contains("186 mối"),
                        wc.CamXucHienTai + " / " + wc.ChuNutChay + " / L " + wc.OLNhoNhat.Text + " (hàm nhận " + lNhan + ")");
                    wc.Show();
                    // anh 21/11: "chỉ nửa dưới thẻ bấm được" — thẻ nằm một phần trong dải kéo cửa sổ 44 px → phải bật bấm trong dải đó
                    so.Kiem("2 vung: bam duoc ca the (ke ca phan trong dai keo cua so)", wc.HaiTheBamDuocCaThe, "");
                    GiaoDien.ChupAnh(wc, Path.Combine(anhDir, "chay_chia_dot_toi.png"), 1.5, 900);
                    // bấm vùng Đổi kiểu: cột Duct Type quay lại, không còn thanh chia, nút không còn chữ "Chia"
                    wc.ChonVungThu(Lenh.ViecOngGio.DoiKieu);
                    so.Kiem("2 vung: bam vung Doi kieu -> cot Duct Type, an hang chia, nut chay doi kieu",
                        !bs.CheDoChia && bs.OType(0).Visibility == System.Windows.Visibility.Visible && bs.ODaiDot(0).Visibility != System.Windows.Visibility.Visible
                        && !wc.HienHangChia && !wc.ChuNutChay.Contains("Chia") && wc.CamXucHienTai.Contains("sẵn sàng"), wc.ChuNutChay + " / " + wc.CamXucHienTai);
                    GiaoDien.ChupAnh(wc, Path.Combine(anhDir, "chay_2_vung_doi_kieu_toi.png"), 1.5, 600);
                    wc.ChonVungThu(Lenh.ViecOngGio.ChiaDot);
                    // L nhỏ nhất gõ sai → chặn chạy; gõ 250 + sửa dài đốt C → 1200 + dư ở đầu, chạy: lưu bảng + kết quả vùng Chia mang L 250
                    wc.OLNhoNhat.Text = "abc";
                    wc.ChayThu();
                    bool chanL = wc.KetQua == null && daLuu == null && wc.CamXucHienTai.Contains("L nhỏ nhất");
                    wc.OLNhoNhat.Text = "250";
                    bs.ODaiDot(0).Text = "1200";
                    wc.ChonDuODauThu(true);
                    wc.ChayThu();
                    so.Kiem("2 vung: L sai chan chay; sua L 250 + dai dot C 1200 + chay -> luu bang, Viec = ChiaDot, du o dau, L 250",
                        chanL && daLuu != null && daLuu.Dong[0].DaiDot == 1200 && wc.KetQua != null && wc.KetQua.Viec == Lenh.ViecOngGio.ChiaDot && wc.KetQua.DuODau
                        && wc.KetQua.LNhoNhat == 250,
                        "chặn L sai=" + chanL + " / " + (daLuu == null ? "chưa lưu" : string.Join(" | ", daLuu.Dong.Select(d => d.Kieu + " " + d.DaiDot)))
                        + " / " + (wc.KetQua == null ? "null" : wc.KetQua.Viec + " L " + wc.KetQua.LNhoNhat));
                }
                catch (Exception ex) { so.Kiem("hop thoai 2 vung", false, ex.ToString()); }
                finally { try { wc?.Close(); } catch (InvalidOperationException) { /* đã đóng sau khi chạy */ } }
            }

            // 4) chọn qua ExternalEvent: gửi yêu cầu bây giờ, kiểm ở Idling sau
            if (ong.Count == 0) so.Bo("chon qua ExternalEvent", "file không có ống gió");
            else
            {
                app.ActiveUIDocument.Selection.SetElementIds(new List<ElementId>());
                _baoChon = null;
                var kq = ChonPhanTu.Yeu(doc, ong, s => _baoChon = s);
                so.Kiem("gui yeu cau chon", kq == ExternalEventRequest.Accepted || kq == ExternalEventRequest.Pending, "Raise = " + kq);
                _choChon = ong;
            }
            tep = so.Ghi();
            return so;
        }

        /// <summary>Có việc kiểm chọn đang chờ ExternalEvent chạy.</summary>
        internal static bool DangCho => _choChon != null;

        /// <summary>Báo cáo mẫu giống một lần Đổi kiểu ống thật (200 ống, đủ 3 mức, ghi chú chung) — chỉ để chụp ảnh giao diện.</summary>
        static BaoCao BaoCaoMau()
        {
            var bc = new BaoCao(new Lenh.DoiKieuOng().Ten);
            var ids = Enumerable.Range(1, 200).Select(i => 1042100L + i).ToList();
            bc.DauVao(ids);
            bc.PhamVi = "Cả view \"TẦNG 6\" · có phụ kiện";
            bc.GhiChiNhatKy("Bảng kiểu nối: dự án (BangKieuOng@Phu_Quoc_Central.xml)");
            bc.Xong("Đổi sang TDC (cạnh lớn 600–2500 mm)", ids.Take(120));
            bc.Xong("Đổi sang C (cạnh lớn < 600 mm)", ids.Skip(120).Take(74));
            bc.Xong("Đã đúng kiểu — giữ nguyên", ids.Skip(194).Take(2));
            // chữ NGẮN, không Id — đúng kiểu lệnh ghi thật (anh 21/11)
            bc.CanKiem("2 ống tròn", "Ống tròn — chỉ đổi ống chữ nhật", ids.Skip(196).Take(2));
            bc.CanKiem("2 phụ kiện nối với ống vừa đổi", "Còn family cũ — chạy lại có phụ kiện", null, new[] { 1043001L, 1043002L });
            bc.CanKiem("Bảng kiểu nối có vấn đề", "Cạnh lớn 500–601 mm chưa có dòng nào");
            bc.KhongLam("Ống 400x250", "\"Minh\" đang giữ trên central", ids.Skip(198).Take(1));
            bc.KhongLam("Côn", "Revit báo: tap rời ống", ids.Skip(199).Take(1));
            bc.ThoiGian = TimeSpan.FromMilliseconds(520);
            bc.DongLai();
            return bc;
        }

        /// <summary>Nguồn bảng giống bảng thật của anh 21/11 (đã lưu cho dự án): 0–600 C, 601–2500 TDC ghi type dự án không có.</summary>
        static Lenh.NguonBangKieuOng.KetQua NguonMau()
        {
            var b = new HT2.Core.Luat.BangKieuOng();
            b.Dong.Add(new HT2.Core.Luat.DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DuctType = "Tap_C Flanged", MoiNoi = "01.REC_Union(C Flanged) : Standard", DaiDot = 1180 });
            b.Dong.Add(new HT2.Core.Luat.DongKieuOng { Tu = 601, Den = 2500, Kieu = "TDC", DuctType = "Radius Elbows / Taps_TDC", MoiNoi = "02.REC Union (TDC Flanged) : Standard", DaiDot = 1110 });
            b.ChuanHoa();
            return new Lenh.NguonBangKieuOng.KetQua { Bang = b, Nguon = "dự án (bộ thử)", LaDuAn = true };
        }

        /// <summary>Bơm vòng thông điệp WPF <paramref name="ms"/> ms (popup mở / hiệu ứng chạy).</summary>
        static void ChoGiaoDien(System.Windows.Window w, int ms)
        {
            var khung = new System.Windows.Threading.DispatcherFrame();
            var hen = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, w.Dispatcher) { Interval = TimeSpan.FromMilliseconds(ms) };
            hen.Tick += (s, e) => { hen.Stop(); khung.Continue = false; };
            hen.Start();
            System.Windows.Threading.Dispatcher.PushFrame(khung);
        }

        /// <summary>Tỉ lệ tương phản WCAG giữa nền và chữ (màu đặc); 0 nếu không phải màu đặc.</summary>
        static double TuongPhan(System.Windows.Media.Brush nen, System.Windows.Media.Brush chu)
        {
            if (!(nen is System.Windows.Media.SolidColorBrush a) || !(chu is System.Windows.Media.SolidColorBrush b)) return 0;
            double Kenh(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            double Sang(System.Windows.Media.Color c) => 0.2126 * Kenh(c.R) + 0.7152 * Kenh(c.G) + 0.0722 * Kenh(c.B);
            double l1 = Sang(a.Color), l2 = Sang(b.Color);
            return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
        }

        /// <summary>Lưu ảnh PNG một phần tử đang hiện (vd khung danh sách thả trong popup — RenderTargetBitmap của cửa sổ không gồm popup).</summary>
        static void ChupPhanTu(System.Windows.FrameworkElement fe, string tep, double tiLe = 1.5)
        {
            double rong = fe.ActualWidth, cao = fe.ActualHeight;
            if (rong <= 0 || cao <= 0) return;
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(new System.Windows.Media.VisualBrush(fe), null, new System.Windows.Rect(0, 0, rong, cao));
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(rong * tiLe), (int)Math.Ceiling(cao * tiLe), 96 * tiLe, 96 * tiLe, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(tep)) enc.Save(f);
        }

        /// <summary>Gọi ở các lần Idling sau: null = chưa xong (chờ tiếp); khác null = dòng kết quả.</summary>
        internal static string KiemChonSau(UIApplication app, bool hetGio)
        {
            if (_choChon == null) return null;
            var dang = app.ActiveUIDocument.Selection.GetElementIds().Select(Compat.Id).OrderBy(i => i).ToList();
            bool dung = dang.SequenceEqual(_choChon.OrderBy(i => i));
            if (!dung && !hetGio) return null;
            // zoom phải đi hết đường UIView.ZoomAndCenterRectangle (không lỗi); hộp thoại nếu có đã bị ThuApp ghi ROT
            if (dung && (_baoChon == null || _baoChon.Contains("không zoom được") || _baoChon.Contains("không tìm thấy ô nhìn"))) dung = false;
            var kq = (dung ? "DAT " : "ROT ") + "ThuGiaoDien chon qua ExternalEvent: chọn " + dang.Count + "/" + _choChon.Count + " — báo: " + (_baoChon ?? "(chưa có)");
            _choChon = null;
            return kq;
        }
    }
}
