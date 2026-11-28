using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using HT2.Core.KetQua;
using HT2.Core.Luat;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Đặt giá đỡ ống gió trên bản chép (cả view mặt bằng): có giá, ty &gt; 0, gốc family đúng đáy ống (đo hộp bao), chạy lại không trùng, thời gian.
    /// </summary>
    public sealed class ThuGiaDo
    {
        internal static List<FamilyInstance> Gia(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
            .Where(f => (f.Symbol?.FamilyName ?? "").StartsWith("HT2_GD_", StringComparison.Ordinal)).ToList();

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuGiaDo");
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            Runner.HienKetQua = false;
            try
            {
                var tenView = Environment.GetEnvironmentVariable("HT2_THU_VIEW") ?? "TẦNG 7";
                var view = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
                    .OrderBy(v => v.Name == tenView ? 0 : v.Name.Contains("7") ? 1 : 2).ThenBy(v => Compat.Id(v.Id)).FirstOrDefault();
                if (view == null) { so.Bo("giá đỡ", "không có mặt bằng"); tep = so.Ghi(); return so; }
                if (!uidoc.ActiveView.Id.Equals(view.Id)) uidoc.ActiveView = view;
                so.GhiChu("file " + doc.Title + " · view " + uidoc.ActiveView.Name);
                ThuHopThoai(doc, so);
                NapLink(doc, so);
                int truoc = Gia(doc).Count;

                DatGiaDo.CaViewThu = true;
                DatGiaDo.KhongDoTyThu = Environment.GetEnvironmentVariable("HT2_THU_KHONG_KHO") == "1";
                if (DatGiaDo.KhongDoTyThu) so.GhiChu("   (bỏ đọc kết cấu — đo lần lưu đầu)");
                // lần 1: chỉ Dispose đối tượng hình học (HT2_THU_GOM=0); lần 3 (tầng khác): Dispose + gom rác — so lần lưu (nhật ký Σ lưu)
                KhoKetCau.GomRacSauDoc = Environment.GetEnvironmentVariable("HT2_THU_GOM") != "0";
                so.GhiChu("   lần 1 gom rác sau đọc: " + KhoKetCau.GomRacSauDoc);
                // so A/B cách tạo (HT2_THU_AB=1): lần 1 tạo "có hướng", lần 3 (tầng khác) tạo theo level
                DatGiaDo.TaoCoHuongThu = Environment.GetEnvironmentVariable("HT2_THU_AB") == "1";
                if (DatGiaDo.TaoCoHuongThu) so.GhiChu("   A/B: lần 1 tạo CÓ HƯỚNG, lần 3 theo LEVEL");
                // bước làm tròn ty: lần 1 HT2_THU_BUOC1, lần 3 HT2_THU_BUOC3 (0 / trống = mặc định của bảng)
                DatGiaDo.BuocTyThu = double.TryParse(Environment.GetEnvironmentVariable("HT2_THU_BUOC1"), out var b1) ? b1 : 0;
                so.GhiChu("   bước ty lần 1: " + (DatGiaDo.BuocTyThu > 0 ? DatGiaDo.BuocTyThu.ToString() : "mặc định"));
                var sw = Stopwatch.StartNew();
                new DatGiaDo().ChayTuBoThu(app);
                sw.Stop();
                var bc = Runner.LanTruoc;
                var sau = Gia(doc);
                int moi = sau.Count - truoc;
                so.GhiChu("LẦN 1: " + bc?.TomTat() + " · " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s · giá mới " + moi);
                if (bc != null)
                {
                    foreach (var d in bc.Dongs) so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "/" + d.IdsLienQuan.Count + "] " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
                    so.GhiChu("   đo giờ: " + bc.LoiNhatKy.Count + " lỗi nhật ký");
                }
                so.Kiem("có giá mới", moi > 0, "giá mới " + moi);
                // ống đứng (khung V) đo riêng — giá ngang giữ mốc 15 s như trước
                double dung1 = GiayBuoc(DoGioCuoi(), "ống đứng", "đọc tường", "nạp family khung", "đặt khung");
                // như ống nước: trừ nạp family LẦN ĐẦU của dự án (một lần / dự án) — 23/11 bản sửa khoảng giá đặt thêm ~57 giá trước bị bỏ sót
                double nap1 = GiayBuoc(DoGioCuoi(), "nạp family");
                so.Kiem("cả view, giá ngang ≤ 15 s (trừ nạp family lần đầu)", sw.Elapsed.TotalSeconds - dung1 - nap1 <= 15,
                    (sw.Elapsed.TotalSeconds - dung1 - nap1).ToString("0.0") + " s (ống đứng " + dung1.ToString("0.0") + " s, nạp family " + nap1.ToString("0.0") + " s)");
                // khung V ống đứng (ống gió đứng của view xuyên sàn) — soát riêng; các kiểm ty / thanh / tim dưới đây chỉ cho giá ngang
                var khungT7 = sau.Where(LaKhung).ToList();
                so.GhiChu("   khung ống đứng (ống gió T7): " + khungT7.Count + " · ê ke: " + sau.Count(LaEke));
                KiemKhung(doc, so, khungT7, "ống gió đứng T7", BuiltInCategory.OST_DuctAccessory, 20, 10);
                KiemEke(doc, so, sau.Where(LaEke).ToList(), "ê ke ống gió T7", BuiltInCategory.OST_DuctAccessory);
                sau = sau.Where(f => !LaOngDung(f)).ToList();

                // ty > 0, hệ ghi đủ; gốc: đáy hộp bao giá ≈ đáy ống (trapeze) — in 6 mẫu để soát quy ước gốc family
                int tyAm = 0, thieuHe = 0;
                foreach (var f in sau)
                {
                    var ty = f.LookupParameter("Chieu_dai_ty")?.AsDouble() ?? 0;
                    if (ty <= 0) tyAm++;
                    if (string.IsNullOrEmpty(f.LookupParameter("HT_He")?.AsString())) thieuHe++;
                }
                so.Kiem("ty > 0", tyAm == 0, tyAm + " giá ty ≤ 0");
                so.Kiem("ghi hệ HT_He", thieuHe == 0, thieuHe + " giá thiếu hệ");
                // ty: thống kê + số giá ty mặc định 500 (không thấy sàn / dầm)
                var dsTy = sau.Select(f => (f.LookupParameter("Chieu_dai_ty")?.AsDouble() ?? 0) * 304.8).ToList();
                if (dsTy.Count > 0)
                    so.GhiChu("   ty: min " + Math.Round(dsTy.Min()) + " · max " + Math.Round(dsTy.Max()) + " · tb " + Math.Round(dsTy.Average()) + " · ty 500 mặc định " + dsTy.Count(x => Math.Abs(x - 500) < 0.5));
                // thanh (trục X family) phải VUÔNG GÓC ống; đai tròn cũng theo trục X ngang ống
                int lechHuong = 0;
                foreach (var f in sau)
                {
                    var o = doc.GetElement(f.LookupParameter("HT_Ong")?.AsString() ?? "") as Duct;
                    if (!(o?.Location is LocationCurve olc) || !(olc.Curve is Line oln)) continue;
                    if (Math.Abs(f.HandOrientation.DotProduct(oln.Direction)) > 0.01) lechHuong++;
                }
                so.Kiem("thanh vuông góc ống", lechHuong == 0, lechHuong + " giá lệch hướng");
                // gốc giá nằm TRÊN tim ống của nó (mặt bằng, ≤ 5 mm) và trong chiều dài ống — bắt sai vị trí khi xoay theo lô quanh trục chung
                int lechTim = 0;
                string mauLech = null;
                foreach (var f in sau)
                {
                    var o = doc.GetElement(f.LookupParameter("HT_Ong")?.AsString() ?? "") as Duct;
                    if (!(o?.Location is LocationCurve olc) || !(olc.Curve is Line oln) || !(f.Location is LocationPoint flp)) continue;
                    XYZ a = oln.GetEndPoint(0), b = oln.GetEndPoint(1), p = flp.Point;
                    var u = new XYZ(b.X - a.X, b.Y - a.Y, 0);
                    double L = u.GetLength();
                    if (L < 1e-9) continue;
                    u = u / L;
                    var w = new XYZ(p.X - a.X, p.Y - a.Y, 0);
                    double doc_ = w.DotProduct(u), ngang = Math.Abs(w.X * u.Y - w.Y * u.X);
                    if (ngang * 304.8 > 5 || doc_ < -0.01 || doc_ > L + 0.01) { lechTim++; if (mauLech == null) mauLech = Compat.Id(f.Id) + ": lệch tim " + Math.Round(ngang * 304.8) + " mm"; }
                }
                so.Kiem("gốc giá trên tim ống", lechTim == 0, lechTim + " giá lệch" + (mauLech == null ? "" : " · " + mauLech));
                // tầng: giá tạo có hướng không thuộc level → phải có Schedule Level (= level ống) để bảng KL theo tầng gom được
                int khongTang = sau.Count(f => f.LevelId == ElementId.InvalidElementId
                    && (f.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId) == ElementId.InvalidElementId);
                var tangMau = sau.FirstOrDefault();
                so.Kiem("giá có tầng (Level / Schedule Level)", khongTang == 0, khongTang + " giá không tầng"
                    + (tangMau == null ? "" : " · mẫu: LevelId " + Compat.Id(tangMau.LevelId) + ", Schedule Level " + (doc.GetElement(tangMau.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId)?.Name ?? "-")));
                foreach (var f in sau.Where(x => x.Symbol.FamilyName.Contains("Tron")).Take(3).Concat(sau.Where(x => !x.Symbol.FamilyName.Contains("Tron")).Take(6)))
                {
                    var lp = (f.Location as LocationPoint)?.Point;
                    var bb = f.get_BoundingBox(null);
                    var ong = doc.GetElement(f.LookupParameter("HT_Ong")?.AsString() ?? "") as Duct;
                    var obb = ong?.get_BoundingBox(null);
                    so.GhiChu("   mẫu " + Compat.Id(f.Id) + " " + f.Symbol.FamilyName + ":" + f.Symbol.Name
                        + " · gốc Z " + Mm(lp?.Z) + " · hộp giá Z " + Mm(bb?.Min.Z) + "→" + Mm(bb?.Max.Z)
                        + " · ống Z " + Mm(obb?.Min.Z) + "→" + Mm(obb?.Max.Z)
                        + " · ty " + Mm(f.LookupParameter("Chieu_dai_ty")?.AsDouble()) + " · thanh " + Mm(f.LookupParameter("Chieu_dai_thanh")?.AsDouble())
                        + " · hệ " + f.LookupParameter("HT_He")?.AsString() + " · nhóm " + f.Category?.Name);
                }

                // giá 2 lớp trên TTXN: mọi giá dưới (tắc kê tắt) có giá trên cùng tâm + cùng thanh, ty dưới chạm thanh trên, 2 ty NGOÀI cả 2 ống
                KiemHaiLop(doc, so, sau, "TTXN");
                // ty không đâm ống gió nào (trừ ống của chính giá + ống cặp 2 lớp) — đếm, in mẫu (ống đứng / ống không chọn có thể còn)
                KiemDamOng(doc, so, sau, new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)).Cast<MEPCurve>().ToList(), "TTXN", chiGhi: true);

                // chạy lại: không đặt trùng (cả khung ống đứng)
                int truoc2 = Gia(doc).Count;
                var sw2 = Stopwatch.StartNew();
                new DatGiaDo().ChayTuBoThu(app);
                sw2.Stop();
                int lan2 = Gia(doc).Count - truoc2;
                so.GhiChu("LẦN 2: " + Runner.LanTruoc?.TomTat() + " · " + sw2.Elapsed.TotalSeconds.ToString("0.0") + " s · giá mới " + lan2);
                so.Kiem("chạy lại không trùng", lan2 == 0, "lần 2 thêm " + lan2);

                // 2 tình huống anh thử 22/11 (ống chồng: trên nhỏ / dưới nhỏ lệch ngang) dựng ở chỗ trống, chạy Tự chọn 4 ống
                if (Environment.GetEnvironmentVariable("HT2_THU_2LOP") == "1") ThuHaiLopDung(app, doc, so, view);

                // tầng khác (family đã nạp sẵn = tốc độ anh gặp từ tầng thứ 2): cả view ≤ 15 s
                var view2 = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan && !v.Id.Equals(view.Id) && new FilteredElementCollector(doc, v.Id).OfClass(typeof(Duct)).GetElementCount() > 50)
                    .OrderBy(v => v.Name == "TẦNG 6" ? 0 : 1).ThenBy(v => Compat.Id(v.Id)).FirstOrDefault();
                if (view2 != null)
                {
                    DatGiaDo.ViewThu = view2.Id;
                    DatGiaDo.TaoCoHuongThu = false;
                    DatGiaDo.BuocTyThu = double.TryParse(Environment.GetEnvironmentVariable("HT2_THU_BUOC3"), out var b3) ? b3 : 0;
                    so.GhiChu("   bước ty lần 3: " + (DatGiaDo.BuocTyThu > 0 ? DatGiaDo.BuocTyThu.ToString() : "mặc định"));
                    KhoKetCau.GomRacSauDoc = true;
                    int truoc3 = Gia(doc).Count;
                    var sw3 = Stopwatch.StartNew();
                    new DatGiaDo().ChayTuBoThu(app);
                    sw3.Stop();
                    DatGiaDo.ViewThu = null;
                    so.GhiChu("LẦN 3 (" + view2.Name + "): " + Runner.LanTruoc?.TomTat() + " · " + sw3.Elapsed.TotalSeconds.ToString("0.0") + " s · giá mới " + (Gia(doc).Count - truoc3));
                    so.Kiem("tầng sau (family đã nạp) ≤ 15 s", sw3.Elapsed.TotalSeconds <= 15, sw3.Elapsed.TotalSeconds.ToString("0.0") + " s");
                }

                // đo tốc độ tạo giá (HT2_THU_GD_DO=1): Revit lưu 385 giá mất 15,9 s — cách tạo nào nhanh nhất? (cả nhóm giao dịch hoàn tác)
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "1") DoDuongLenh(doc, so, sau);
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "2") DoDocKetCau(doc, so, sau);
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "3") DoMatPhang(doc, so, sau);
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "4") DoLink(doc, so, sau);
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "5") DoFamilyNhe(doc, so, sau);
                if (Environment.GetEnvironmentVariable("HT2_THU_GD_DO") == "6") DoTyRen(doc, so, sau);

                // CÁC HỆ (22/11, THIET_KE mục 6): ống nước + máng cáp trên TẦNG 7 (cả view, móc thử) + dựng giả ở chỗ trống — SAU phần ống gió
                // (số giá ống gió không bị giá ống nước làm đổi). HT2_THU_HE=0: bỏ phần này.
                if (Environment.GetEnvironmentVariable("HT2_THU_HE") != "0") ThuCacHe(app, doc, so, view);
            }
            catch (Exception ex)
            {
                so.Kiem("giá đỡ", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
            }
            finally
            {
                DatGiaDo.CaViewThu = null;
                DatGiaDo.ViewThu = null;
                DatGiaDo.KhongDoTyThu = false;
                DatGiaDo.TaoCoHuongThu = false;
                DatGiaDo.BuocTyThu = 0;
                DatGiaDo.VungThu = null;
                DatGiaDo.NhomOngThu = null;
                KhoKetCau.GomRacSauDoc = false;
                Runner.HienKetQua = true;
            }
            tep = so.Ghi();
            return so;
        }

        static string Mm(double? ft) => ft == null ? "-" : Math.Round(ft.Value * 304.8).ToString();

        /// <summary>Link kết cấu / kiến trúc: bản chép nằm ở kiem_thu nên Revit không thấy link → nạp từ HT2_THU_LINK_DIR (CHỈ ĐỌC tệp link).</summary>
        internal static void NapLink(Document doc, SoThu so)
        {
            var thuMucLink = Environment.GetEnvironmentVariable("HT2_THU_LINK_DIR");
            if (string.IsNullOrEmpty(thuMucLink) || !System.IO.Directory.Exists(thuMucLink)) return;
            foreach (var lt in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType)).Cast<RevitLinkType>().ToList())
            {
                if (RevitLinkType.IsLoaded(doc, lt.Id)) { so.GhiChu("   link " + lt.Name + ": đã nạp"); continue; }
                var ten = lt.Name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? lt.Name : lt.Name + ".rvt";
                var tepLink = System.IO.Path.Combine(thuMucLink, ten);
                if (!System.IO.File.Exists(tepLink)) { so.GhiChu("   link " + lt.Name + ": không thấy " + tepLink); continue; }
                var dhL = Stopwatch.StartNew();
                try
                {
                    var kqL = lt.LoadFrom(ModelPathUtils.ConvertUserVisiblePathToModelPath(tepLink), new WorksetConfiguration());
                    so.GhiChu("   nạp link " + lt.Name + ": " + kqL.LoadResult + " · " + dhL.Elapsed.TotalSeconds.ToString("0.0") + " s");
                }
                catch (Exception ex) { so.GhiChu("   nạp link " + lt.Name + " lỗi: " + ex.Message); }
            }
        }

        /// <summary>
        /// Soát giá 2 lớp: mỗi giá DƯỚI (Co_tac_ke = 0) phải có giá TRÊN cùng tâm (±5 mm), cùng thanh, cao hơn; ty dưới chạm đúng thanh trên
        /// (±2 mm); 2 ty nằm NGOÀI mặt bằng của cả ống trên lẫn ống dưới (không đâm ống — lỗi anh bắt 22/11).
        /// </summary>
        /// <summary>
        /// Hộp thoại Đặt giá (anh 22/11: "chưa làm icon, giao diện, bảng điều kiện, bảng chọn loại support"): ảnh sáng / tối, bảng mặc định sẵn sàng,
        /// gõ sai → khoá Chạy (không đóng), sửa xong → kết quả đúng (số kiểu Việt "1.500", tự chọn, thông số), lưu / đọc bảng theo dự án.
        /// </summary>
        static void ThuHopThoai(Document doc, SoThu so)
        {
            var anhDir = System.IO.Path.Combine(ThuApp.GocTam, "anh");
            System.IO.Directory.CreateDirectory(anhDir);
            var thieu = DatGiaDo.HoCua(VungGiaDo.OngGio)
                .Where(h => !new FilteredElementCollector(doc).OfClass(typeof(Family)).Any(f => f.Name == h)).ToList();
            // hộp thoại mở ở phần Ngang (anh 23/11 tách Ngang / Đứng): hiện chỉ dòng ngang; bảng kết quả / lưu vẫn ĐỦ dòng
            int soMd = HT2.Core.Luat.BangGiaDo.MacDinh().Dong.Count;
            int soNgang = HT2.Core.Luat.BangGiaDo.MacDinh().Dong.Count(d => d.Loai != LoaiGiaDo.KhungDung && d.Loai != LoaiGiaDo.EkeTuong);
            var ds = DatGiaDo.DanhSachGia(doc, thieu);
            so.GhiChu("hộp thoại: " + ds.Count + " giá trong danh sách" + (thieu.Count > 0 ? " · sẽ nạp " + string.Join(", ", thieu) : ""));
            so.Kiem("hộp thoại: danh sách có đủ giá mặc định HT2", HT2.Core.Luat.BangGiaDo.MacDinh().Dong.All(d => ds.Contains(d.Gia)),
                string.Join(" | ", ds.Where(x => x.StartsWith("HT", StringComparison.Ordinal)).Distinct().Take(12)));
            foreach (var toi in new[] { false, true })
            {
                var nhan = toi ? "toi" : "sang";
                CuaSoGiaDo.CuaSo w = null;
                try
                {
                    w = (CuaSoGiaDo.CuaSo)CuaSoGiaDo.TaoThu(HT2.Core.Luat.BangGiaDo.MacDinh(), ds, thieu, "TẦNG 7", toi);
                    w.Show();
                    so.Kiem("hộp thoại " + nhan + ": bảng mặc định sẵn sàng (phần Ngang)", w.ChayDuoc && w.SoCanSua == 0 && w.SoDong == soNgang, w.CamXuc + " / " + w.VanDeChu);
                    GiaoDien.ChupAnh(w, System.IO.Path.Combine(anhDir, "gia_do_hop_thoai_" + nhan + ".png"), 1.5, 700);
                    if (!toi) continue;

                    // gõ sai: khoảng là chữ + cỡ 2 dòng chữ nhật chồng nhau → khoá Chạy, bấm Chạy không đóng
                    w.OKhoang(0).Text = "abc";
                    w.ODen(0).Text = "2000";
                    w.ChayThu();
                    so.Kiem("hộp thoại: gõ sai → khoá Chạy, không đóng", !w.ChayDuoc && w.KetQua == null && w.IsVisible && w.VanDeChu.Contains("chồng nhau"),
                        w.CamXuc + " / " + w.VanDeChu);
                    GiaoDien.ChupAnh(w, System.IO.Path.Combine(anhDir, "gia_do_hop_thoai_loi_toi.png"), 1.5, 500);

                    // sửa: "1.500" kiểu Việt → 1500, Đến về 1500, Tự chọn, làm tròn ty 50 → Chạy
                    w.OKhoang(0).Text = "1.500";
                    w.ODen(0).Text = "1500";
                    w.ChonTuChonThu();
                    w.OThongSo("Làm tròn ty").Text = "50";
                    w.ChayThu();
                    var kq = w.KetQua;
                    so.Kiem("hộp thoại: sửa xong → Chạy, kết quả đúng", kq != null && !kq.CaView && kq.Bang.Dong.Count == soMd
                        && Math.Abs(kq.Bang.Dong[0].KhoangMaxMm - 1500) < 1e-6 && Math.Abs(kq.Bang.Dong[0].DenMm - 1500) < 1e-6
                        && Math.Abs(kq.Bang.TyLamTronMm - 50) < 1e-6 && Math.Abs(kq.Bang.Dong[1].DkTyMm - 12) < 1e-6,
                        kq == null ? w.VanDeChu : string.Join(" ; ", kq.Bang.Dong.Select(d => d.ToString())) + " · ty " + kq.Bang.TyLamTronMm);
                    if (kq == null) continue;

                    // lưu / đọc theo dự án — thư mục cài đặt TẠM của bộ thử (không đụng bảng anh đã lưu)
                    var cu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
                    try
                    {
                        Environment.SetEnvironmentVariable("HT2_CAI_DAT", System.IO.Path.Combine(ThuApp.GocTam, "cai_dat_gia_do"));
                        CaiDat.Luu(DatGiaDo.KhoaBang, kq.Bang, doc, true);
                        var lai = DatGiaDo.DocBang(doc, out var loi);
                        so.Kiem("bảng giá lưu theo dự án → đọc lại đúng", loi == null && lai.Dong.Count == soMd && Math.Abs(lai.Dong[0].KhoangMaxMm - 1500) < 1e-6
                            && Math.Abs(lai.TyLamTronMm - 50) < 1e-6 && lai.Dong[2].Loai == HT2.Core.Luat.LoaiGiaDo.OngGioTron,
                            loi ?? string.Join(" ; ", lai.Dong.Select(d => d.ToString())));
                    }
                    finally { Environment.SetEnvironmentVariable("HT2_CAI_DAT", cu); }
                }
                catch (Exception ex) { so.Kiem("hộp thoại giá đỡ " + nhan, false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                finally
                {
                    try { if (w != null && w.IsLoaded) w.Close(); }
                    catch (InvalidOperationException) { }
                }
            }
        }

        static void KiemHaiLop(Document doc, SoThu so, List<FamilyInstance> gia, string nhan)
        {
            var duoi = gia.Where(f => f.LookupParameter("Co_tac_ke")?.AsInteger() == 0).ToList();
            so.GhiChu("   2 lớp (" + nhan + "): " + duoi.Count + " cặp");
            int loi = 0;
            string mau = null;
            foreach (var fd in duoi)
            {
                var pd = ((LocationPoint)fd.Location).Point;
                var ft = gia.FirstOrDefault(f => f.Id != fd.Id && ((LocationPoint)f.Location).Point is XYZ p && Math.Abs(p.X - pd.X) < 5 / 304.8 && Math.Abs(p.Y - pd.Y) < 5 / 304.8 && p.Z > pd.Z);
                string ly = null;
                if (ft == null) ly = "không có giá trên cùng tâm";
                else
                {
                    var pt = ((LocationPoint)ft.Location).Point;
                    double thD = fd.LookupParameter("Chieu_dai_thanh").AsDouble(), thT = ft.LookupParameter("Chieu_dai_thanh").AsDouble();
                    double tyD = fd.LookupParameter("Chieu_dai_ty").AsDouble();
                    if (Math.Abs(thD - thT) > 1 / 304.8) ly = "thanh khác nhau " + Mm(thD) + "/" + Mm(thT);
                    else if (Math.Abs(pd.Z + tyD - pt.Z) > 2 / 304.8) ly = "ty dưới không chạm thanh trên (lệch " + Mm(pd.Z + tyD - pt.Z) + ")";
                    else
                    {
                        // 2 ty (tâm ± (thanh/2 − ty cách đầu) theo trục X family) phải nằm ngoài mặt bằng 2 ống
                        double nuaTy = thD / 2 - TyCachDau(fd);
                        foreach (var ong in new[] { fd, ft }.Select(f => doc.GetElement(f.LookupParameter("HT_Ong")?.AsString() ?? "") as Duct).Where(o => o != null))
                        {
                            var ln = (Line)((LocationCurve)ong.Location).Curve;
                            var u = new XYZ(ln.Direction.X, ln.Direction.Y, 0).Normalize();
                            double r = (ong.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.AsDouble() ?? 0) / 2;
                            foreach (var dau in new[] { -1, 1 })
                            {
                                var ty = pd + fd.HandOrientation * (dau * nuaTy);
                                var w = new XYZ(ty.X - ln.GetEndPoint(0).X, ty.Y - ln.GetEndPoint(0).Y, 0);
                                double ngang = Math.Abs(w.X * u.Y - w.Y * u.X);
                                if (ngang < r - 1 / 304.8) ly = "ty đâm ống " + Math.Round(ong.Width * 304.8) + "x" + Math.Round(ong.Height * 304.8) + " (cách tim " + Mm(ngang) + " < nửa rộng " + Mm(r) + ")";
                            }
                        }
                    }
                }
                if (ly != null) { loi++; if (mau == null) mau = Compat.Id(fd.Id) + ": " + ly; }
            }
            so.Kiem("giá 2 lớp đúng (" + nhan + ")", loi == 0, duoi.Count + " cặp, " + loi + " lỗi" + (mau == null ? "" : " · " + mau));
        }

        /// <summary>Ty cách đầu thanh (feet) của giá — tham số lệnh ghi theo bảng (trước 22/11 cứng 40 mm); không có thì 40.</summary>
        internal static double TyCachDau(FamilyInstance f)
        {
            var p = f.LookupParameter("Ty_cach_dau");
            return p != null && p.StorageType == StorageType.Double && p.AsDouble() > 0 ? p.AsDouble() : 40 / 304.8;
        }

        /// <summary>Giá 1 ty ở tâm (đai ống gió tròn, quang treo ống nước — gốc TÂM ống) hay giá V 2 ty.</summary>
        internal static bool MotTy(FamilyInstance f) => f.Symbol.FamilyName.Contains("Tron") || f.Symbol.FamilyName.Contains("Dai_Treo");

        /// <summary>Các ống (UniqueId) giá đỡ: HT_Ong một mã, giá chung nhiều mã nối ";".</summary>
        internal static string[] OngCua(FamilyInstance f) => (f.LookupParameter("HT_Ong")?.AsString() ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Nửa bề rộng NGOÀI (feet) theo lớp: ống gió rộng / Ø; ống nước OD + bảo ôn; máng rộng; ống luồn Ø ngoài.</summary>
        static double NuaRong(MEPCurve o)
        {
            switch (o)
            {
                case Duct _:
                    return (o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.AsDouble() ?? o.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.AsDouble() ?? 0) / 2;
                case Pipe _:
                    double od = o.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER)?.AsDouble() ?? 0;
                    if (!(od > 0)) od = o.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.AsDouble() ?? 0;
                    return od / 2 + Math.Max(0, o.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS)?.AsDouble() ?? 0);
                case CableTray _:
                    return (o.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM)?.AsDouble() ?? 0) / 2;
                case Conduit _:
                    double dk = o.get_Parameter(BuiltInParameter.RBS_CONDUIT_OUTER_DIAM_PARAM)?.AsDouble() ?? 0;
                    return (dk > 0 ? dk : o.get_Parameter(BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM)?.AsDouble() ?? 0) / 2;
                default:
                    return 0;
            }
        }

        /// <summary>Cỡ ghi mẫu: ống gió / máng W×H, ống tròn / ống nước Ø.</summary>
        static string CoChu(MEPCurve o)
        {
            if (o is Duct d) return d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM) != null ? Math.Round(d.Width * 304.8) + "x" + Math.Round(d.Height * 304.8) : "Ø" + Math.Round(d.Diameter * 304.8);
            if (o is CableTray m) return Math.Round(m.Width * 304.8) + "x" + Math.Round(m.Height * 304.8);
            return "Ø" + Math.Round(2 * NuaRong(o) * 304.8);
        }

        /// <summary>
        /// Ty không ĐÂM ống: với mỗi giá, mỗi ty (tâm ± (thanh/2 − ty cách đầu) theo trục X family; đai / quang treo: 1 ty ở tâm) — đoạn đứng từ gốc
        /// lên đỉnh ty không được cắt ống / máng nào trong <paramref name="ongs"/> (trừ ống của chính giá — giá chung: mọi ống của nó — và ống cùng
        /// tâm giá 2 lớp). <paramref name="chiGhi"/>: chỉ ghi số (mô hình thật còn ống đứng / ống anh chưa chọn), không tính rớt.
        /// </summary>
        static void KiemDamOng(Document doc, SoThu so, List<FamilyInstance> gia, List<MEPCurve> ongs, string nhan, bool chiGhi = false)
        {
            var ngang = ongs.Where(o => o.Location is LocationCurve lc && lc.Curve is Line l && Math.Abs(l.Direction.Z) < 0.1).ToList();
            int dam = 0;
            string mau = null;
            foreach (var f in gia)
            {
                var p = ((LocationPoint)f.Location).Point;
                double ty = f.LookupParameter("Chieu_dai_ty")?.AsDouble() ?? 0, thanh = f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0;
                bool tron = MotTy(f);
                var cungTam = new HashSet<string>(gia.Where(g => ((LocationPoint)g.Location).Point is XYZ q && Math.Abs(q.X - p.X) < 5 / 304.8 && Math.Abs(q.Y - p.Y) < 5 / 304.8)
                    .SelectMany(OngCua));
                double nuaTy = thanh / 2 - TyCachDau(f);
                var cacTy = tron ? new[] { p } : new[] { p + f.HandOrientation * nuaTy, p - f.HandOrientation * nuaTy };
                foreach (var t in cacTy)
                    foreach (var o in ngang)
                    {
                        if (cungTam.Contains(o.UniqueId)) continue;
                        var bb = o.get_BoundingBox(null);
                        if (bb == null || bb.Max.Z < p.Z + 10 / 304.8 || bb.Min.Z > p.Z + ty - 10 / 304.8) continue;   // ống không nằm trong đoạn ty
                        var ln = (Line)((LocationCurve)o.Location).Curve;
                        var u = new XYZ(ln.Direction.X, ln.Direction.Y, 0).Normalize();
                        var w = new XYZ(t.X - ln.GetEndPoint(0).X, t.Y - ln.GetEndPoint(0).Y, 0);
                        double doc_ = w.DotProduct(u), lech = Math.Abs(w.X * u.Y - w.Y * u.X);
                        double r = NuaRong(o);
                        if (lech < r && doc_ > 0 && doc_ < new XYZ(ln.Direction.X, ln.Direction.Y, 0).GetLength() * ln.Length)
                        {
                            dam++;
                            if (mau == null) mau = "giá " + Compat.Id(f.Id) + " đâm ống " + Compat.Id(o.Id);
                            if (chiGhi && dam <= 12)
                            {
                                // phân loại: góc giữa ống của giá và ống bị đâm, cao độ ống bị đâm so với gốc giá
                                var og = doc.GetElement(OngCua(f).FirstOrDefault() ?? "") as MEPCurve;
                                var lg = (og?.Location as LocationCurve)?.Curve as Line;
                                double goc = lg == null ? -1 : Math.Acos(Math.Min(1, Math.Abs(new XYZ(lg.Direction.X, lg.Direction.Y, 0).Normalize().DotProduct(u)))) * 180 / Math.PI;
                                var bbg = og?.get_BoundingBox(null);
                                so.GhiChu("      đâm: giá " + Compat.Id(f.Id) + " (" + f.Symbol.Name + ", ống " + (og == null ? "-" : CoChu(og)) + ")"
                                    + " → " + o.Category?.Name + " " + Compat.Id(o.Id) + " " + CoChu(o)
                                    + " · góc " + Math.Round(goc) + "° · đáy ống bị đâm " + Mm(bb.Min.Z - p.Z) + " so gốc giá · đỉnh ống giá " + Mm(bbg == null ? (double?)null : bbg.Max.Z - p.Z)
                                    + " · cách tim " + Mm(lech) + " / nửa rộng " + Mm(r));
                            }
                        }
                    }
            }
            if (chiGhi) so.GhiChu("   ty đâm ống (" + nhan + "): " + dam + (mau == null ? "" : " · " + mau));
            else so.Kiem("ty không đâm ống (" + nhan + ")", dam == 0, dam + " ty đâm ống" + (mau == null ? "" : " · " + mau));
        }

        /// <summary>
        /// Dựng 2 tình huống anh thử 22/11 ở chỗ trống (ngoài hộp bao các ống, cao độ level view + 3 m): (1) ống trên 400x200 nhỏ, ống dưới 800x300
        /// lớn, dọc trục X; (2) ống trên 800x300 lớn, ống dưới 400x200 nhỏ lệch ngang 200 mm, dọc trục Y. Chạy Tự chọn 4 ống → phải ra giá 2 lớp
        /// chung ty, không ty nào đâm ống, không thừa giá đơn.
        /// </summary>
        static void ThuHaiLopDung(UIApplication app, Document doc, SoThu so, ViewPlan view)
        {
            var lv = view.GenLevel;
            var tOng = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).Cast<DuctType>().FirstOrDefault(t => t.Shape == ConnectorProfileType.Rectangular);
            var he = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).FirstElementId();
            if (lv == null || tOng == null || he == null || he == ElementId.InvalidElementId) { so.Bo("2 lớp dựng", "thiếu level / Duct Type / hệ"); return; }
            BoundingBoxXYZ hop = null;
            foreach (var d in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)))
            {
                var bb = d.get_BoundingBox(null);
                if (bb == null) continue;
                hop = hop == null ? new BoundingBoxXYZ { Min = bb.Min, Max = bb.Max } : new BoundingBoxXYZ { Min = new XYZ(Math.Min(hop.Min.X, bb.Min.X), Math.Min(hop.Min.Y, bb.Min.Y), 0), Max = new XYZ(Math.Max(hop.Max.X, bb.Max.X), Math.Max(hop.Max.Y, bb.Max.Y), 0) };
            }
            double mm = 1 / 304.8, x0 = (hop?.Max.X ?? 0) + 20000 * mm, y0 = (hop?.Min.Y ?? 0), z0 = lv.ProjectElevation;
            var ids = new List<ElementId>();
            Duct Tao(XYZ a, XYZ b, double w, double h)
            {
                var d = Duct.Create(doc, he, tOng.Id, lv.Id, a, b);
                d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(w * mm);
                d.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(h * mm);
                ids.Add(d.Id);
                return d;
            }
            using (var t = new Transaction(doc, "HT2 thử 2 lớp: dựng ống"))
            {
                t.Start();
                // (1) dọc X: trên 400x200 tâm z0+3000 (đáy 2900); dưới 800x300 tâm z0+2450 (đỉnh 2600) → khe 300
                Tao(new XYZ(x0, y0, z0 + 3000 * mm), new XYZ(x0 + 6000 * mm, y0, z0 + 3000 * mm), 400, 200);
                Tao(new XYZ(x0, y0, z0 + 2450 * mm), new XYZ(x0 + 6000 * mm, y0, z0 + 2450 * mm), 800, 300);
                // (2) dọc Y: trên 800x300 tâm z0+3000 (đáy 2850); dưới 400x200 tâm z0+2500 (đỉnh 2600), lệch ngang 200 → khe 250
                double x2 = x0 + 10000 * mm;
                Tao(new XYZ(x2, y0, z0 + 3000 * mm), new XYZ(x2, y0 + 6000 * mm, z0 + 3000 * mm), 800, 300);
                Tao(new XYZ(x2 + 200 * mm, y0, z0 + 2500 * mm), new XYZ(x2 + 200 * mm, y0 + 6000 * mm, z0 + 2500 * mm), 400, 200);
                // (3) ống CẮT NGANG phía trên: dưới 600x300 dọc X tâm z0+2400; trên 500x250 dọc Y tâm z0+3000 cắt qua đúng chỗ giá thứ 2 (x = 2200)
                double y3 = y0 + 12000 * mm;
                Tao(new XYZ(x0, y3, z0 + 2400 * mm), new XYZ(x0 + 6000 * mm, y3, z0 + 2400 * mm), 600, 300);
                Tao(new XYZ(x0 + 2200 * mm, y3 - 3000 * mm, z0 + 3000 * mm), new XYZ(x0 + 2200 * mm, y3 + 3000 * mm, z0 + 3000 * mm), 500, 250);
                t.Commit();
            }
            var uidoc = app.ActiveUIDocument;
            uidoc.Selection.SetElementIds(ids);
            var bo = DatGiaDo.CaViewThu;
            DatGiaDo.CaViewThu = false;
            int truoc = Gia(doc).Count;
            try { new DatGiaDo().ChayTuBoThu(app); }
            finally { DatGiaDo.CaViewThu = bo; }
            var bc = Runner.LanTruoc;
            var giaMoi = Gia(doc).Where(f => ids.Any(i => doc.GetElement(f.LookupParameter("HT_Ong")?.AsString() ?? "")?.Id == i)).ToList();
            so.GhiChu("2 LỚP dựng: " + bc?.TomTat() + " · giá mới " + (Gia(doc).Count - truoc) + " (trên 4 ống thử " + giaMoi.Count + ")");
            if (bc != null) foreach (var d in bc.Dongs) so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "/" + d.IdsLienQuan.Count + "] " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
            // 2 tình huống ống chồng (4 ống đầu) → toàn giá chung; tình huống cắt ngang (2 ống cuối) → giá đơn né chỗ cắt
            var ongChong = new HashSet<long>(ids.Take(4).Select(Compat.Id));
            var giaChong = giaMoi.Where(f => ongChong.Contains(Compat.Id(doc.GetElement(f.LookupParameter("HT_Ong").AsString()).Id))).ToList();
            int capDuoi = giaChong.Count(f => f.LookupParameter("Co_tac_ke")?.AsInteger() == 0);
            so.Kiem("2 lớp dựng: mọi giá ống chồng là giá chung (không thừa giá đơn)", giaChong.Count > 0 && capDuoi * 2 == giaChong.Count, giaChong.Count + " giá, " + capDuoi + " cặp");
            so.Kiem("2 lớp dựng: không còn cảnh báo ty xuyên ống", bc != null && !bc.Dongs.Any(x => (x.LyDo ?? "").Contains("xuyên ống")), "");
            KiemHaiLop(doc, so, giaChong, "dựng");
            KiemDamOng(doc, so, giaMoi, ids.Select(i => doc.GetElement(i) as MEPCurve).Where(o => o != null).ToList(), "dựng");
            foreach (var f in giaMoi.Take(4))
                so.GhiChu("   mẫu " + f.Symbol.Name + " · tắc kê " + f.LookupParameter("Co_tac_ke")?.AsInteger() + " · thanh " + Mm(f.LookupParameter("Chieu_dai_thanh")?.AsDouble())
                    + " · ty " + Mm(f.LookupParameter("Chieu_dai_ty")?.AsDouble()) + " · gốc Z " + Mm(((LocationPoint)f.Location).Point.Z - lv.ProjectElevation) + " (từ level)");
        }

        // ================= CÁC HỆ: ống nước + máng cáp (22/11, THIET_KE mục 6) =================

        /// <summary>Một lượt chạy vùng các hệ qua móc thử: giá HT2 mới (so trước / sau), thời gian, báo cáo, đo giờ từng pha (DoGio, dòng nhật ký).</summary>
        internal sealed class LuotHe
        {
            public List<FamilyInstance> Moi;
            public double Giay;
            public BaoCao Bc;
            public string DoGio;
        }

        /// <summary>Chạy vùng <paramref name="vung"/> qua đúng khung (móc thử: không hộp thoại, bảng mặc định của vùng, mọi nhóm hệ). caView false = đang chọn.</summary>
        internal static LuotHe ChayVung(UIApplication app, Document doc, VungGiaDo vung, bool caView)
        {
            var truoc = new HashSet<long>(Gia(doc).Select(f => Compat.Id(f.Id)));
            var boCa = DatGiaDo.CaViewThu;
            DatGiaDo.VungThu = vung;
            DatGiaDo.NhomOngThu = null;   // mọi nhóm hệ (như anh bật đủ chip)
            DatGiaDo.CaViewThu = caView;
            var sw = Stopwatch.StartNew();
            try { new DatGiaDo().ChayTuBoThu(app); }
            finally
            {
                DatGiaDo.CaViewThu = boCa;
                DatGiaDo.VungThu = null;
            }
            sw.Stop();
            return new LuotHe
            {
                Moi = Gia(doc).Where(f => !truoc.Contains(Compat.Id(f.Id))).ToList(), Giay = sw.Elapsed.TotalSeconds, Bc = Runner.LanTruoc, DoGio = DoGioCuoi(),
            };
        }

        /// <summary>Đoạn đo giờ từng pha (DoGio: "chọn=… ms, dò tuyến=… ms, …") của dòng nhật ký lệnh vừa chạy.</summary>
        static string DoGioCuoi()
        {
            try
            {
                var dong = System.IO.File.ReadLines(NhatKy.TepLenh).LastOrDefault() ?? "";
                return dong.Split(new[] { " | " }, StringSplitOptions.None).FirstOrDefault(p => p.Contains(" ms") && p.Contains("=")) ?? "(dòng nhật ký không có đo giờ)";
            }
            catch (System.IO.IOException ex) { return "(không đọc được nhật ký: " + ex.Message + ")"; }
        }

        /// <summary>Tổng giây của các bước đo giờ (DoGio "tên=… ms") có tên trong <paramref name="ten"/>.</summary>
        static double GiayBuoc(string doGio, params string[] ten)
        {
            double ms = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(doGio ?? "", @"(?:^|, )([^,=]+)=(\d+) ms"))
                if (ten.Contains(m.Groups[1].Value.Trim())) ms += double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            return ms / 1000;
        }

        internal static void GhiLuot(SoThu so, string nhan, LuotHe l)
        {
            so.GhiChu(nhan + ": " + l.Bc?.TomTat() + " · " + l.Giay.ToString("0.0") + " s · giá mới " + l.Moi.Count);
            if (l.Bc != null)
                foreach (var d in l.Bc.Dongs) so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "/" + d.IdsLienQuan.Count + "] " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
            so.GhiChu("   đo giờ: " + l.DoGio);
        }

        /// <summary>Ống gió + ống nước + máng cáp đang hiện trong view (dò ty đâm ống).</summary>
        internal static List<MEPCurve> MepTrongView(Document doc, View view)
            => new FilteredElementCollector(doc, view.Id).WherePasses(new ElementMulticategoryFilter(new List<BuiltInCategory>
               {
                   BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_CableTray,
               })).WhereElementIsNotElementType().OfType<MEPCurve>().ToList();

        /// <summary>"Trapeze_Ong_Nuoc : V50x5" — family (bỏ tiền tố HT2_GD_) : type.</summary>
        internal static string TenGia(FamilyInstance f) => f.Symbol.FamilyName.Replace("HT2_GD_", "") + " : " + f.Symbol.Name;

        /// <summary>
        /// ỐNG NƯỚC + MÁNG CÁP trên <paramref name="view"/> (TẦNG 7, cả view; móc thử VungThu / NhomOngThu — không hộp thoại): vùng Ống nước (mọi
        /// nhóm) rồi vùng Máng cáp. Kiểm: có giá cho mỗi nhóm có ống ngang ≥ 1 m trong view; nhóm Revit đúng; gốc quang treo trên TÂM ống tại chỗ giá
        /// (±2 mm, kể cả ống dốc); Duong_kinh = OD + 2·bảo ôn (±1); gốc giá V = đáy (±2) + thanh ⊥ ống / máng; ty &gt; 0; Level = level ống; HT_He khác
        /// rỗng; chạy lại 0 giá mới; mỗi vùng ≤ 15 s; ty đâm ống CHỈ GHI SỐ (mô hình thật còn ống đứng / ống chưa chọn). Rồi dựng giả ở chỗ trống.
        /// </summary>
        static void ThuCacHe(UIApplication app, Document doc, SoThu so, ViewPlan view)
        {
            var docOng = DatGiaDo.DocOngThu(doc);
            var uidoc = app.ActiveUIDocument;
            // view TẦNG 7 của file TTXN là view HVAC — ẩn ống nước / máng (thử 22/11 20:05: "cả view" 0 ống) → thử trên ỐNG THẬT CỦA TẦNG (theo level
            // của view, không theo hiển thị) bằng Tự chọn (chọn sẵn) — đúng đường anh chọn ống rồi chạy.
            var lv = view.GenLevel;
            bool CungTang(MEPCurve m) => lv != null && m.ReferenceLevel != null && m.ReferenceLevel.Id.Equals(lv.Id);
            var ongTang = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().Where(CungTang).ToList();
            var mangTang = new FilteredElementCollector(doc).OfClass(typeof(CableTray)).Cast<CableTray>().Where(CungTang).ToList();
            var mepTang = new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(new List<BuiltInCategory>
                { BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_CableTray, BuiltInCategory.OST_Conduit }))
                .OfType<MEPCurve>().Where(CungTang).ToList();
            // nhóm có ống NGANG (dốc ≤ dốc tối đa bảng ống nước) dài ≥ 1 m trên tầng — mỗi nhóm đó phải có giá
            double docMax = BangGiaDoHe.MacDinhOngNuoc().DocToiDaPhanTram / 100;
            var nhomCo = new Dictionary<LoaiGiaDo, int>();
            foreach (var p in ongTang)
            {
                if (!(p.Location is LocationCurve lc) || !(lc.Curve is Line ln) || Math.Abs(ln.Direction.Z) > docMax + 1e-9 || ln.Length * 304.8 < 1000) continue;
                var n = docOng(p).Item1 ?? LoaiGiaDo.OngNuocKhac;
                nhomCo[n] = nhomCo.TryGetValue(n, out var c) ? c + 1 : 1;
            }
            so.GhiChu("CÁC HỆ · tầng " + lv?.Name + ": " + ongTang.Count + " ống nước, " + mangTang.Count + " máng · ống ngang ≥ 1 m theo nhóm: "
                + string.Join(", ", nhomCo.Select(kv => NhomHe.Ten(kv.Key) + " " + kv.Value)));

            // ---- vùng ỐNG NƯỚC (mọi nhóm), Tự chọn mọi ống nước của tầng ----
            uidoc.Selection.SetElementIds(ongTang.Select(p => p.Id).ToList());
            var n1 = ChayVung(app, doc, VungGiaDo.OngNuoc, false);
            GhiLuot(so, "ỐNG NƯỚC lần 1", n1);
            // ống đứng (khung V, 22/11 tối) đo riêng: giá ngang vẫn ≤ 15 s như trước; phần ống đứng (gộp + dò sàn + nạp family khung LẦN ĐẦU + đặt) ≤ 3 s
            double dungS = GiayBuoc(n1.DoGio, "ống đứng", "đọc tường", "nạp family khung", "đặt khung");
            // trừ nạp family giá ngang LẦN ĐẦU (một lần / dự án) như ống gió — 23/11 bản sửa khoảng giá trả lại ~174 giá ống nước trước bị bỏ sót (661 → 835)
            double napNgang = GiayBuoc(n1.DoGio, "nạp family");
            so.Kiem("ống nước: cả tầng, giá ngang ≤ 15 s (trừ nạp family lần đầu)", n1.Giay - dungS - napNgang <= 15,
                (n1.Giay - dungS - napNgang).ToString("0.0") + " s (cả lượt " + n1.Giay.ToString("0.0") + " s, nạp family " + napNgang.ToString("0.0") + " s)");
            // phần ống đứng: trừ nạp family lần đầu, ≤ 1 s + 50 ms mỗi giá ống đứng (khung + ê ke — family ê ke chép V1 nặng 72 khối, ~35–40 ms / giá)
            int soGiaDung = n1.Moi.Count(LaOngDung);
            double napS = GiayBuoc(n1.DoGio, "nạp family khung");
            so.Kiem("ống nước: phần ống đứng (trừ nạp family lần đầu) ≤ 1 s + 50 ms × " + soGiaDung + " giá", dungS - napS <= 1 + 0.05 * soGiaDung,
                (dungS - napS).ToString("0.0") + " s (+ nạp family " + napS.ToString("0.0") + " s)");
            var khungN = n1.Moi.Where(LaOngDung).ToList();
            so.GhiChu("   khung + ê ke ống đứng (ống nước T7): " + khungN.Count + " — " + string.Join(", ", khungN.GroupBy(TenGia).Select(g => g.Key + " ×" + g.Count())));
            KiemKhung(doc, so, khungN.Where(LaKhung).ToList(), "ống nước đứng T7", BuiltInCategory.OST_PipeAccessory, 60, 40);
            KiemEke(doc, so, khungN.Where(LaEke).ToList(), "ê ke ống nước T7", BuiltInCategory.OST_PipeAccessory);
            n1.Moi = n1.Moi.Where(f => !LaOngDung(f)).ToList();
            LoaiGiaDo NhomGia(FamilyInstance f)
                => doc.GetElement(OngCua(f).FirstOrDefault() ?? "") is Pipe p ? docOng(p).Item1 ?? LoaiGiaDo.OngNuocKhac : LoaiGiaDo.OngNuocKhac;
            var theoNhom = n1.Moi.GroupBy(NhomGia).ToDictionary(g => g.Key, g => g.ToList());
            so.GhiChu("   giá theo nhóm: " + string.Join(" · ", theoNhom.Select(kv => NhomHe.Ten(kv.Key) + " " + kv.Value.Count + " ("
                + string.Join(", ", kv.Value.GroupBy(TenGia).Select(g => g.Key + " ×" + g.Count())) + ")")));
            var thieuNhom = nhomCo.Keys.Where(n => !theoNhom.ContainsKey(n)).ToList();
            so.Kiem("ống nước: có giá cho mỗi nhóm có ống ngang", nhomCo.Count > 0 && thieuNhom.Count == 0,
                nhomCo.Count == 0 ? "tầng không có ống nước ngang ≥ 1 m" : "nhóm không có giá: " + string.Join(", ", thieuNhom.Select(NhomHe.Ten)));
            KiemGiaHe(doc, so, n1.Moi, false, "ống nước");
            KiemDamOng(doc, so, n1.Moi, mepTang, "ống nước", chiGhi: true);
            MauGia(doc, so, n1.Moi);
            uidoc.Selection.SetElementIds(ongTang.Select(p => p.Id).ToList());
            var n2 = ChayVung(app, doc, VungGiaDo.OngNuoc, false);
            so.GhiChu("ỐNG NƯỚC lần 2: " + n2.Bc?.TomTat() + " · " + n2.Giay.ToString("0.0") + " s · giá mới " + n2.Moi.Count);
            so.Kiem("ống nước: chạy lại không trùng", n2.Moi.Count == 0, "lần 2 thêm " + n2.Moi.Count);

            // ---- vùng MÁNG CÁP, Tự chọn mọi máng của tầng ----
            int soMang = mangTang.Count(m => m.Location is LocationCurve lc && lc.Curve is Line ln && Math.Abs(ln.Direction.Z) <= 0.02 && ln.Length * 304.8 >= 1000);
            uidoc.Selection.SetElementIds(mangTang.Select(m => m.Id).ToList());
            var m1 = ChayVung(app, doc, VungGiaDo.MangCap, false);
            GhiLuot(so, "MÁNG CÁP lần 1", m1);
            so.Kiem("máng cáp: cả tầng ≤ 15 s", m1.Giay <= 15, m1.Giay.ToString("0.0") + " s");
            var khungM = m1.Moi.Where(LaOngDung).ToList();
            so.GhiChu("   khung + ê ke máng đứng (T7): " + khungM.Count);
            KiemKhung(doc, so, khungM.Where(LaKhung).ToList(), "máng đứng T7", BuiltInCategory.OST_CableTrayFitting, 20, 10);
            KiemEke(doc, so, khungM.Where(LaEke).ToList(), "ê ke máng T7", BuiltInCategory.OST_CableTrayFitting);
            m1.Moi = m1.Moi.Where(f => !LaOngDung(f)).ToList();
            so.Kiem("máng cáp: có giá (view có " + soMang + " máng ngang ≥ 1 m)", soMang == 0 || m1.Moi.Count > 0, "giá mới " + m1.Moi.Count);
            so.GhiChu("   giá máng: " + string.Join(", ", m1.Moi.GroupBy(f => TenGia(f) + (OngCua(f).Length > 1 ? " chung" : "")).Select(g => g.Key + " ×" + g.Count())));
            KiemGiaHe(doc, so, m1.Moi, true, "máng cáp");
            KiemDamOng(doc, so, m1.Moi, mepTang, "máng cáp", chiGhi: true);
            MauGia(doc, so, m1.Moi);
            uidoc.Selection.SetElementIds(mangTang.Select(m => m.Id).ToList());
            var m2 = ChayVung(app, doc, VungGiaDo.MangCap, false);
            so.GhiChu("MÁNG CÁP lần 2: " + m2.Bc?.TomTat() + " · " + m2.Giay.ToString("0.0") + " s · giá mới " + m2.Moi.Count);
            so.Kiem("máng cáp: chạy lại không trùng", m2.Moi.Count == 0, "lần 2 thêm " + m2.Moi.Count);

            // ---- dựng giả ở chỗ trống: giá chung / không gom / ống dốc / máng chung ----
            DungGiaCacHe(app, doc, so, view);
            // ---- ống đứng dựng giả: 2 sàn + ống gió / ống nước / máng đứng xuyên cả 2 sàn + ống đứng ngắn ----
            DungOngDung(app, doc, so, view);
        }

        /// <summary>
        /// Ảnh PNG (kiem_thu\tam\&lt;làn&gt;\anh) quanh hộp <paramref name="hop"/> (+ lề <paramref name="leMm"/>): view 3D tạm, tỉ lệ 1:<paramref name="tiLe"/> (nét
        /// mảnh so với chi tiết nhỏ), Fine, tô bóng có cạnh, nhìn theo <paramref name="nhin"/>; xoá view sau khi xuất.
        /// </summary>
        internal static void XuatAnh(Document doc, SoThu so, BoundingBoxXYZ hop, double leMm, string ten, XYZ nhin, int tiLe)
        {
            try
            {
                var anhDir = System.IO.Path.Combine(ThuApp.GocTam, "anh");
                System.IO.Directory.CreateDirectory(anhDir);
                var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
                View3D v3 = null;
                double le = leMm / 304.8;
                using (var t = new Transaction(doc, "HT2 thử: view ảnh"))
                {
                    t.Start();
                    v3 = View3D.CreateIsometric(doc, vft.Id);
                    v3.Name = "HT2_" + ten + "_" + DateTime.Now.ToString("HHmmss");
                    v3.Scale = tiLe;
                    v3.DetailLevel = ViewDetailLevel.Fine;
                    v3.DisplayStyle = DisplayStyle.ShadingWithEdges;
                    v3.SetSectionBox(new BoundingBoxXYZ { Min = hop.Min - new XYZ(le, le, le), Max = hop.Max + new XYZ(le, le, le) });
                    var f = nhin.Normalize();
                    var len = XYZ.BasisZ.Subtract(f.Multiply(f.DotProduct(XYZ.BasisZ))).Normalize();
                    v3.SetOrientation(new ViewOrientation3D((hop.Min + hop.Max) / 2 - f * 30, len, f));
                    t.Commit();
                }
                var o = new ImageExportOptions
                {
                    ExportRange = ExportRange.SetOfViews, ZoomType = ZoomFitType.FitToPage, PixelSize = 1100, FilePath = System.IO.Path.Combine(anhDir, ten),
                    FitDirection = FitDirectionType.Horizontal, HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
                    ImageResolution = ImageResolution.DPI_150,
                };
                o.SetViewsAndSheets(new List<ElementId> { v3.Id });
                doc.ExportImage(o);
                using (var t = new Transaction(doc, "HT2 thử: xoá view ảnh")) { t.Start(); doc.Delete(v3.Id); t.Commit(); }
                var ra = System.IO.Directory.GetFiles(anhDir, ten + "*.png").OrderByDescending(System.IO.File.GetLastWriteTime).FirstOrDefault();
                so.GhiChu("   ảnh " + ten + ": " + ra);
            }
            catch (Exception ex) { so.GhiChu("   ảnh " + ten + " lỗi: " + ex.Message); }
        }

        internal static bool LaKhung(FamilyInstance f) => (f.Symbol?.FamilyName ?? "").Contains("Khung_Dung");

        internal static bool LaEke(FamilyInstance f) => (f.Symbol?.FamilyName ?? "").Contains("Eke_Tuong");

        internal static bool LaOngDung(FamilyInstance f) => LaKhung(f) || LaEke(f);

        /// <summary>
        /// Soát ê ke tường (mỗi ê ke): nhóm Revit của vùng; HT_He khác rỗng; HT_Ong trỏ ống đứng; gốc trên trục đứng (±2 mm); mặt +Y (FacingOrientation)
        /// nằm ngang; Cach_tuong &gt; 0; Rong, Sau &gt; 0; level ≤ cao độ gốc (level dưới). Một dòng mỗi kiểm + 3 mẫu.
        /// </summary>
        internal static void KiemEke(Document doc, SoThu so, List<FamilyInstance> eke, string nhan, BuiltInCategory nhom)
        {
            if (eke.Count == 0) return;
            const string KNhom = "nhóm Revit", KHe = "HT_He khác rỗng", KOng = "HT_Ong trỏ ống đứng", KTam = "gốc trên trục ống đứng (±2 mm)",
                         KHuong = "mặt ê ke nằm ngang", KSo = "Cach_tuong, Rong, Sau > 0", KLv = "level ≤ cao độ ê ke";
            var loi = new Dictionary<string, List<string>>();
            void Sai(string k, string m) { if (!loi.TryGetValue(k, out var ds)) loi[k] = ds = new List<string>(); ds.Add(m); }
            foreach (var f in eke)
            {
                string ma = Compat.Id(f.Id) + " " + TenGia(f);
                if (f.Category == null || Compat.Id(f.Category.Id) != (long)nhom) Sai(KNhom, ma + " · " + f.Category?.Name);
                if (string.IsNullOrWhiteSpace(f.LookupParameter("HT_He")?.AsString())) Sai(KHe, ma);
                var o = doc.GetElement(OngCua(f).FirstOrDefault() ?? "") as MEPCurve;
                var p = ((LocationPoint)f.Location).Point;
                if (!(o?.Location is LocationCurve lc) || !(lc.Curve is Line ln) || Math.Abs(ln.Direction.Z) <= 0.98) Sai(KOng, ma);
                else if (CachTruc(ln, p, out _) > 2) Sai(KTam, ma + " lệch " + CachTruc(ln, p, out _).ToString("0.0") + " mm");
                if (Math.Abs(f.FacingOrientation.Z) > 1e-6) Sai(KHuong, ma);
                double ct = (f.LookupParameter("Cach_tuong")?.AsDouble() ?? 0) * 304.8, r = (f.LookupParameter("Rong")?.AsDouble() ?? 0) * 304.8, s = (f.LookupParameter("Sau")?.AsDouble() ?? 0) * 304.8;
                if (!(ct > 0 && r > 0 && s > 0)) Sai(KSo, ma + " · " + Math.Round(ct) + " / " + Math.Round(r) + " / " + Math.Round(s));
                var lv = doc.GetElement(f.LevelId) as Level;
                if (lv == null || lv.ProjectElevation > p.Z + 1e-3) Sai(KLv, ma + " · " + lv?.Name);
            }
            foreach (var k in new[] { KNhom, KHe, KOng, KTam, KHuong, KSo, KLv })
                so.Kiem(nhan + ": " + k, !loi.ContainsKey(k), loi.TryGetValue(k, out var ds) ? ds.Count + " ê ke · " + string.Join(" | ", ds.Take(3)) : "");
            foreach (var f in eke.Take(3))
                so.GhiChu("   mẫu ê ke " + TenGia(f) + " · " + f.Category?.Name + " · Rong " + Mm(f.LookupParameter("Rong")?.AsDouble()) + " · Sau " + Mm(f.LookupParameter("Sau")?.AsDouble())
                    + " · Cach_tuong " + Mm(f.LookupParameter("Cach_tuong")?.AsDouble()) + " · gốc Z " + Mm(((LocationPoint)f.Location).Point.Z) + " · level " + doc.GetElement(f.LevelId)?.Name
                    + " · mặt " + f.FacingOrientation.X.ToString("0.00") + "," + f.FacingOrientation.Y.ToString("0.00"));
        }

        /// <summary>
        /// Soát khung V ống đứng (mỗi khung): nhóm Revit của vùng; HT_He khác rỗng; HT_Ong trỏ ống / máng ĐỨNG; gốc trên trục đứng (±2 mm, mặt
        /// bằng); ô khung Rong / Sau ≥ cỡ ngoài + khe (±1); thanh (trục X family) theo CẠNH DÀI tiết diện — đo ĐỘC LẬP: bề ngang hình ống theo hướng
        /// thanh = cạnh dài (±3 mm, ống chữ nhật / máng); đáy khung (gốc − Day_thanh) cách level gần nhất ≤ 600 mm và level khung = level đó.
        /// </summary>
        internal static void KiemKhung(Document doc, SoThu so, List<FamilyInstance> khung, string nhan, BuiltInCategory nhom, double kheRong, double kheSau)
        {
            if (khung.Count == 0) return;
            var lvs = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
            // anh 23/11 "L ngắn nhất giữa 2 kết cấu": thanh theo cạnh dài HOẶC cạnh ngắn (phương thanh ngắn nhất tì đủ) — ô đủ theo phương thanh
            const string KNhom = "nhóm Revit", KHe = "HT_He khác rỗng", KOng = "HT_Ong trỏ ống đứng", KTam = "gốc trên trục ống đứng (±2 mm)",
                         KO = "ô khung ≥ cỡ ngoài + khe (theo phương thanh)", KHuong = "thanh theo một cạnh tiết diện", KLv = "level = level gần mặt sàn";
            var loi = new Dictionary<string, List<string>>();
            void Sai(string k, string m) { if (!loi.TryGetValue(k, out var ds)) loi[k] = ds = new List<string>(); ds.Add(m); }
            foreach (var f in khung)
            {
                string ma = Compat.Id(f.Id) + " " + TenGia(f);
                if (f.Category == null || Compat.Id(f.Category.Id) != (long)nhom) Sai(KNhom, ma + " · " + f.Category?.Name);
                if (string.IsNullOrWhiteSpace(f.LookupParameter("HT_He")?.AsString())) Sai(KHe, ma);
                var o = doc.GetElement(OngCua(f).FirstOrDefault() ?? "") as MEPCurve;
                if (!(o?.Location is LocationCurve lc) || !(lc.Curve is Line ln) || Math.Abs(ln.Direction.Z) <= 0.98) { Sai(KOng, ma); continue; }
                var p = ((LocationPoint)f.Location).Point;
                double lech = CachTruc(ln, p, out _);
                if (lech > 2) Sai(KTam, ma + " lệch " + lech.ToString("0.0") + " mm");
                // cỡ ngoài độc lập: ống nước OD + 2 bảo ôn; ống gió / máng W, H (+ 2 bảo ôn ống gió)
                double rong, sau;
                bool tron = o is Pipe || o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM) == null && !(o is CableTray);
                if (o is Pipe) rong = sau = NgoaiOng(doc, o);
                else if (tron) rong = sau = (o.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.AsDouble() ?? 0) * 304.8 + 2 * BaoOnGio(doc, o);
                else
                {
                    double w = (o is CableTray ? o.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM) : o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)).AsDouble() * 304.8;
                    double h = (o is CableTray ? o.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM) : o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)).AsDouble() * 304.8;
                    double bo = o is CableTray ? 0 : BaoOnGio(doc, o);
                    rong = Math.Max(w, h) + 2 * bo;
                    sau = Math.Min(w, h) + 2 * bo;
                }
                double kr = (f.LookupParameter("Rong")?.AsDouble() ?? 0) * 304.8, ks = (f.LookupParameter("Sau")?.AsDouble() ?? 0) * 304.8;
                // ô theo phương thanh: thanh dọc cạnh dài → Rong ≥ cạnh dài + khe dài; dọc cạnh ngắn (xoay) → Rong ≥ cạnh ngắn + khe ngắn
                bool theoNgan = false;
                if (!tron && Math.Abs(rong - sau) > 5)
                {
                    // bề ngang THẬT của hình ống theo hướng thanh (không dùng trục đầu nối như lệnh)
                    double be = BeNgang(o, f.HandOrientation) * 304.8, beMax = Math.Max(w0(o), h0(o)), beMin = Math.Min(w0(o), h0(o));
                    theoNgan = Math.Abs(be - beMin) <= 3;
                    if (Math.Abs(be - beMax) > 3 && !theoNgan) Sai(KHuong, ma + " bề theo thanh " + Math.Round(be) + " ≠ cạnh dài " + Math.Round(beMax) + " / ngắn " + Math.Round(beMin));
                }
                // khe dọc thanh (kheRong) / giữa 2 thanh (kheSau) theo phương THANH — xoay chỉ đổi cạnh ống
                double canDoc = (theoNgan ? sau : rong) + kheRong, canNgang = (theoNgan ? rong : sau) + kheSau;
                if (kr < canDoc - 1 || ks < canNgang - 1)
                    Sai(KO, ma + " ô " + Math.Round(kr) + "x" + Math.Round(ks) + " / ống " + Math.Round(rong) + "x" + Math.Round(sau) + (theoNgan ? " (thanh theo cạnh ngắn)" : ""));
                double day = (f.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0);
                double zSan = p.Z - day;
                var gan = lvs.OrderBy(l => Math.Abs(l.ProjectElevation - zSan)).First();
                if (!f.LevelId.Equals(gan.Id) || Math.Abs(gan.ProjectElevation - zSan) * 304.8 > 600)
                    Sai(KLv, ma + " level " + doc.GetElement(f.LevelId)?.Name + " / gần sàn " + gan.Name + " (" + Math.Round((zSan - gan.ProjectElevation) * 304.8) + " mm)");
            }
            foreach (var k in new[] { KNhom, KHe, KOng, KTam, KO, KHuong, KLv })
                so.Kiem(nhan + ": " + k, !loi.ContainsKey(k), loi.TryGetValue(k, out var ds) ? ds.Count + " khung · " + string.Join(" | ", ds.Take(3)) : "");
            foreach (var f in khung.Take(3))
            {
                var p = ((LocationPoint)f.Location).Point;
                so.GhiChu("   mẫu khung " + TenGia(f) + " · " + f.Category?.Name + " · Rong " + Mm(f.LookupParameter("Rong")?.AsDouble()) + " · Sau " + Mm(f.LookupParameter("Sau")?.AsDouble())
                    + " · thanh " + Mm(f.LookupParameter("Chieu_dai_thanh")?.AsDouble()) + " · gốc Z " + Mm(p.Z) + " · level " + doc.GetElement(f.LevelId)?.Name + " · hệ " + f.LookupParameter("HT_He")?.AsString());
            }
        }

        static double w0(MEPCurve o) => (o is CableTray ? o.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM) : o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM))?.AsDouble() * 304.8 ?? 0;
        static double h0(MEPCurve o) => (o is CableTray ? o.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM) : o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM))?.AsDouble() * 304.8 ?? 0;

        /// <summary>Bảo ôn ống gió (mm) — đọc độc lập.</summary>
        static double BaoOnGio(Document doc, MEPCurve o)
        {
            double m = 0;
            foreach (var id in InsulationLiningBase.GetInsulationIds(doc, o.Id))
                if (doc.GetElement(id) is DuctInsulation di) m = Math.Max(m, di.Thickness * 304.8);
            return m;
        }

        /// <summary>Bề ngang (feet) hình thật của phần tử theo hướng ngang <paramref name="u"/>: chiếu mọi đỉnh cạnh của các khối lên u, max − min.</summary>
        static double BeNgang(Element e, XYZ u)
        {
            var h = new XYZ(u.X, u.Y, 0).Normalize();
            double mn = double.MaxValue, mx = double.MinValue;
            var g = e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine });
            if (g == null) return 0;
            foreach (var o in g)
            {
                if (!(o is Solid s)) continue;
                foreach (Edge ed in s.Edges)
                    foreach (var q in ed.Tessellate())
                    {
                        double t = q.DotProduct(h);
                        mn = Math.Min(mn, t);
                        mx = Math.Max(mx, t);
                    }
            }
            return mx > mn ? mx - mn : 0;
        }

        /// <summary>
        /// Ống đứng DỰNG GIẢ ở chỗ trống (ngoài hộp bao MEP + 70 m): 2 sàn 6 × 6 m (mặt sàn ở level view và level + 4 m), xuyên cả 2 sàn: ống gió
        /// 600x300 XOAY 30° quanh trục, ống CHW DN100 bảo ôn 25, máng 300x100; thêm ống đứng ngắn 600 không qua sàn. Mỗi vùng Tự chọn: đúng 2 khung
        /// mỗi ống / máng, đáy khung = mặt sàn (±2), family đúng vùng, ống ngắn "bên đỡ", chạy lại 0 khung mới; soát KiemKhung.
        /// </summary>
        static void DungOngDung(UIApplication app, Document doc, SoThu so, ViewPlan view)
        {
            var lv = view.GenLevel;
            var kSan = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(t => !t.IsFoundationSlab);
            var kOngGio = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).Cast<DuctType>().FirstOrDefault(t => t.Shape == ConnectorProfileType.Rectangular);
            var heGio = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>().FirstOrDefault(t => t.SystemClassification == MEPSystemClassification.SupplyAir);
            var heLanh = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().OrderBy(t => t.Name.Length).FirstOrDefault(t => t.SystemClassification == MEPSystemClassification.SupplyHydronic);
            var kieuOng = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().ToList();
            var kThep = kieuOng.FirstOrDefault(t => t.Name == "Black Steel Pipe(Tee)") ?? kieuOng.FirstOrDefault(t => t.Name.IndexOf("Steel", StringComparison.OrdinalIgnoreCase) >= 0);
            var kBaoOn = new FilteredElementCollector(doc).OfClass(typeof(PipeInsulationType)).FirstElementId();
            var kMang = new FilteredElementCollector(doc).OfClass(typeof(CableTrayType)).Cast<CableTrayType>().FirstOrDefault();
            var thieu = new List<string>();
            if (lv == null) thieu.Add("level view");
            if (kSan == null) thieu.Add("type sàn");
            if (kOngGio == null) thieu.Add("type ống gió chữ nhật");
            if (heGio == null) thieu.Add("hệ Supply Air");
            if (heLanh == null) thieu.Add("hệ Hydronic Supply");
            if (kThep == null) thieu.Add("type ống thép");
            if (kMang == null) thieu.Add("type máng");
            if (thieu.Count > 0) { so.Bo("ống đứng dựng giả", "file thiếu " + string.Join(", ", thieu)); return; }

            double xMax = double.MinValue, yMin = double.MaxValue;
            foreach (var e in MepTrongView(doc, view))
            {
                var bb = e.get_BoundingBox(null);
                if (bb == null) continue;
                xMax = Math.Max(xMax, bb.Max.X);
                yMin = Math.Min(yMin, bb.Min.Y);
            }
            const double mm = 1 / 304.8;
            double x0 = (xMax > double.MinValue ? xMax : 0) + 70000 * mm, y0 = yMin < double.MaxValue ? yMin : 0;
            double zL = lv.ProjectElevation, z0 = zL - 1500 * mm, z1 = zL + 5500 * mm;
            Duct gio;
            Pipe nuoc, ngan, p2 = null, p3;
            CableTray mang;
            Wall w1, w2;
            // ê ke: tường W1 dọc X (mặt +Y cách ống gió / CHW / P3 ~400), W2 dọc Y (mặt +X cách máng ~400); P2 uPVC Ø110 xa mọi tường (Cần kiểm)
            var kTuong = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().FirstOrDefault(t => t.Kind == WallKind.Basic && t.Width > 50 * mm);
            var heThoat = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().OrderBy(t => t.Name.Length).FirstOrDefault(t => t.SystemClassification == MEPSystemClassification.Sanitary);
            var kUpvc = kieuOng.FirstOrDefault(t => t.Name == "uPVC_Tien Phong - PN10") ?? kieuOng.FirstOrDefault(t => t.Name.IndexOf("PVC", StringComparison.OrdinalIgnoreCase) >= 0);
            if (kTuong == null) { so.Bo("ống đứng dựng giả", "file thiếu type tường cơ bản"); return; }
            using (var t = new Transaction(doc, "HT2 thử ống đứng: dựng sàn + ống"))
            {
                t.Start();
                double wt = kTuong.Width;
                w1 = Wall.Create(doc, Line.CreateBound(new XYZ(x0 + 500 * mm, y0 + 1100 * mm - wt / 2, zL), new XYZ(x0 + 5500 * mm, y0 + 1100 * mm - wt / 2, zL)), kTuong.Id, lv.Id, 3700 * mm, 0, false, false);
                w2 = Wall.Create(doc, Line.CreateBound(new XYZ(x0 + 1100 * mm - wt / 2, y0 + 2800 * mm, zL), new XYZ(x0 + 1100 * mm - wt / 2, y0 + 5500 * mm, zL)), kTuong.Id, lv.Id, 3700 * mm, 0, false, false);
                p3 = Pipe.Create(doc, heLanh.Id, kThep.Id, lv.Id, new XYZ(x0 + 3000 * mm, y0 + 1500 * mm, zL + 300 * mm), new XYZ(x0 + 3000 * mm, y0 + 1500 * mm, zL + 3300 * mm));
                p3.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 * mm);
                if (heThoat != null && kUpvc != null)
                {
                    p2 = Pipe.Create(doc, heThoat.Id, kUpvc.Id, lv.Id, new XYZ(x0 + 4800 * mm, y0 + 4800 * mm, z0), new XYZ(x0 + 4800 * mm, y0 + 4800 * mm, z1));
                    p2.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(110 * mm);
                }
                foreach (var cao in new[] { 0.0, 4000.0 })
                {
                    var vong = new CurveLoop();
                    var g = new[] { new XYZ(x0, y0, zL), new XYZ(x0 + 6000 * mm, y0, zL), new XYZ(x0 + 6000 * mm, y0 + 6000 * mm, zL), new XYZ(x0, y0 + 6000 * mm, zL) };
                    for (int i = 0; i < 4; i++) vong.Append(Line.CreateBound(g[i], g[(i + 1) % 4]));
                    var san = Floor.Create(doc, new List<CurveLoop> { vong }, kSan.Id, lv.Id);
                    san.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.Set(cao * mm);
                }
                var cg = new XYZ(x0 + 1500 * mm, y0 + 1500 * mm, 0);
                gio = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(cg.X, cg.Y, z0), new XYZ(cg.X, cg.Y, z1));
                gio.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(600 * mm);
                gio.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(300 * mm);
                doc.Regenerate();
                ElementTransformUtils.RotateElement(doc, gio.Id, Line.CreateBound(new XYZ(cg.X, cg.Y, z0), new XYZ(cg.X, cg.Y, z1)), Math.PI / 6);
                nuoc = Pipe.Create(doc, heLanh.Id, kThep.Id, lv.Id, new XYZ(x0 + 4000 * mm, y0 + 1500 * mm, z0), new XYZ(x0 + 4000 * mm, y0 + 1500 * mm, z1));
                nuoc.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(100 * mm);
                if (kBaoOn != null && kBaoOn != ElementId.InvalidElementId) PipeInsulation.Create(doc, nuoc.Id, kBaoOn, 25 * mm);
                ngan = Pipe.Create(doc, heLanh.Id, kThep.Id, lv.Id, new XYZ(x0 + 4000 * mm, y0 + 4000 * mm, zL + 1000 * mm), new XYZ(x0 + 4000 * mm, y0 + 4000 * mm, zL + 1600 * mm));
                ngan.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 * mm);
                mang = CableTray.Create(doc, kMang.Id, new XYZ(x0 + 1500 * mm, y0 + 4000 * mm, z0), new XYZ(x0 + 1500 * mm, y0 + 4000 * mm, z1), lv.Id);
                mang.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM).Set(300 * mm);
                mang.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM).Set(100 * mm);
                t.Commit();
            }
            so.GhiChu("ỐNG ĐỨNG dựng giả: 2 sàn " + kSan.Name + " (mặt ở " + lv.Name + " +0 / +4000) · ống gió 600x300 xoay 30° · CHW DN100 bảo ôn 25 · máng 300x100 · ống ngắn DN50 600");
            var uidoc = app.ActiveUIDocument;
            var lvs = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();

            // mặt tường thật (hộp bao sau khi Revit dựng): W1 mặt +Y, W2 mặt +X
            double matW1 = w1.get_BoundingBox(null).Max.Y, matW2 = w2.get_BoundingBox(null).Max.X;
            so.GhiChu("   tường " + kTuong.Name + " dày " + Math.Round(kTuong.Width * 304.8) + " · mặt W1 y0+" + Math.Round((matW1 - y0) * 304.8) + " · mặt W2 x0+" + Math.Round((matW2 - x0) * 304.8)
                + (p2 == null ? " · KHÔNG có hệ Sanitary / ống uPVC — bỏ ca không thấy tường" : ""));

            // ê ke của MỘT ống: đúng số, đúng cao độ (mm từ level view), mặt +Y ê ke = pháp tuyến tường, Cach_tuong = tâm → mặt tường (làm tròn 5)
            void KiemEkeOng(string nhan, LuotHe l, MEPCurve o, double[] caoMm, XYZ mat, double kcMm, string hoEke, BuiltInCategory nhom)
            {
                var ek = l.Moi.Where(f => LaEke(f) && OngCua(f).Contains(o.UniqueId)).OrderBy(f => ((LocationPoint)f.Location).Point.Z).ToList();
                var cao = ek.Select(f => Math.Round((((LocationPoint)f.Location).Point.Z - zL) * 304.8)).ToList();
                bool dungCao = ek.Count == caoMm.Length && cao.Zip(caoMm, (a, b) => Math.Abs(a - b) <= 2).All(x => x);
                bool dungMat = ek.All(f => f.FacingOrientation.DotProduct(mat) > 0.999 && f.Symbol.FamilyName == hoEke);
                double ctCan = Math.Round(kcMm / 5) * 5;
                bool dungCt = ek.All(f => Math.Abs((f.LookupParameter("Cach_tuong")?.AsDouble() ?? 0) * 304.8 - ctCan) <= 0.6);
                // ê ke V2: chống xiên dưới tay → hộp bao xuống dưới mặt thanh ≥ 150; bản mã sát mặt tường (mặt sau hộp bao cách tâm = Cach_tuong ± 2 + bu lông)
                var thieuXien = ek.Where(f => (((LocationPoint)f.Location).Point.Z - f.get_BoundingBox(null).Min.Z) * 304.8 < 150).ToList();
                so.Kiem(nhan + ": ê ke V2 có chống xiên", thieuXien.Count == 0, thieuXien.Count + " ê ke thiếu");
                so.Kiem(nhan + ": " + caoMm.Length + " ê ke, cao độ " + string.Join(" / ", caoMm) + ", mặt về tường, Cach_tuong " + ctCan, dungCao && dungMat && dungCt,
                    ek.Count + " ê ke · cao " + string.Join(" / ", cao) + " · mặt " + string.Join(" ", ek.Select(f => f.FacingOrientation.X.ToString("0.00") + "," + f.FacingOrientation.Y.ToString("0.00")))
                    + " · Cach_tuong " + string.Join(" / ", ek.Select(f => Mm(f.LookupParameter("Cach_tuong")?.AsDouble()))) + " · " + string.Join(", ", ek.Select(TenGia).Distinct()));
                KiemEke(doc, so, ek, nhan, nhom);
            }

            LuotHe Mot(string nhan, VungGiaDo vung, MEPCurve[] chon, MEPCurve dung, string ho, BuiltInCategory nhom, double kr, double ks, bool canhNgan = false)
            {
                uidoc.Selection.SetElementIds(chon.Select(c => c.Id).ToList());
                var l = ChayVung(app, doc, vung, false);
                GhiLuot(so, "ỐNG ĐỨNG dựng giả · " + nhan, l);
                var k = l.Moi.Where(f => LaKhung(f) && OngCua(f).Contains(dung.UniqueId)).ToList();
                var day = k.Select(f => Math.Round((((LocationPoint)f.Location).Point.Z - (f.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0) - zL) * 304.8)).OrderBy(x => x).ToList();
                // ĐÚNG 2 khung (soát 23/11: level dự án +4500 trên sàn dựng giả +4000 KHÔNG được thêm khung theo level lơ lửng — sàn đã dò cách level ≤ 1000)
                so.Kiem(nhan + ": 2 khung, đáy = mặt 2 sàn (0 / 4000 ±2), không khung theo level thừa", k.Count == 2 && Math.Abs(day[0]) <= 2 && Math.Abs(day[1] - 4000) <= 2 && k.All(f => f.Symbol.FamilyName == ho),
                    k.Count + " khung · đáy " + string.Join(" / ", day) + " · " + string.Join(", ", k.Select(TenGia).Distinct()));
                KiemKhung(doc, so, k, nhan, nhom, kr, ks);
                if (canhNgan)
                {
                    // sàn ĐẶC quanh ống: 2 phương đều tì đủ ở thò 150 → thanh theo CẠNH NGẮN (anh 23/11 "L ngắn nhất giữa 2 kết cấu"), thanh = ô + 2 × 150
                    var sai = k.Where(f =>
                    {
                        double be = BeNgang(dung, f.HandOrientation) * 304.8, beMin = Math.Min(w0(dung), h0(dung));
                        double le = (f.LookupParameter("Le")?.AsDouble() ?? 0) * 304.8, th = (f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0) * 304.8;
                        double rong = (f.LookupParameter("Rong")?.AsDouble() ?? 0) * 304.8;
                        return Math.Abs(be - beMin) > 3 || Math.Abs(le - 150) > 0.6 || Math.Abs(th - (rong + 300)) > 1;
                    }).ToList();
                    so.Kiem(nhan + ": sàn đặc → thanh theo CẠNH NGẮN, thò 150, thanh = ô + 300", k.Count > 0 && sai.Count == 0,
                        string.Join(" | ", k.Select(f => "bề theo thanh " + Math.Round(BeNgang(dung, f.HandOrientation) * 304.8) + " · Le " + Mm(f.LookupParameter("Le")?.AsDouble())
                                                        + " · thanh " + Mm(f.LookupParameter("Chieu_dai_thanh")?.AsDouble()) + " · Rong " + Mm(f.LookupParameter("Rong")?.AsDouble()))));
                    var tin = l.Bc?.ThongTin.FirstOrDefault(x => x.Contains("CẠNH NGẮN"));
                    so.Kiem(nhan + ": báo cáo nêu khung theo cạnh ngắn + thép V bớt", tin != null && tin.Contains("bớt"), tin ?? string.Join(" | ", l.Bc?.ThongTin ?? new string[0]));
                }
                uidoc.Selection.SetElementIds(chon.Select(c => c.Id).ToList());
                var l2 = ChayVung(app, doc, vung, false);
                so.Kiem(nhan + ": chạy lại không trùng", l2.Moi.Count == 0, "lần 2 thêm " + l2.Moi.Count + " · " + l2.Bc?.TomTat());
                if (vung == VungGiaDo.OngNuoc)
                    so.Kiem(nhan + ": ống đứng ngắn không qua sàn → ống bên đỡ, không khung", l.Moi.All(f => !OngCua(f).Contains(ngan.UniqueId))
                        && l.Bc != null && l.Bc.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(ngan.Id)) && (d.NoiDung ?? "").Contains("bên đỡ")),
                        string.Join(" | ", l.Bc?.Dongs.Where(d => d.Ids.Contains(Compat.Id(ngan.Id))).Select(d => d.Muc + " " + d.NoiDung) ?? new string[0]));
                return l;
            }
            // ống gió 600x300: 2 sàn cách 4000 > khoảng ê ke 3000 → 1 ê ke giữa (2000), W1 mặt +Y
            var lg = Mot("ống gió đứng", VungGiaDo.OngGio, new MEPCurve[] { gio }, gio, BangGiaDo.HoKhungDungOngGio, BuiltInCategory.OST_DuctAccessory, 20, 10, canhNgan: true);
            KiemEkeOng("ống gió đứng · ê ke", lg, gio, new[] { 2000.0 }, XYZ.BasisY, (gio.get_BoundingBox(null).Min.Y + gio.get_BoundingBox(null).Max.Y) / 2 * 304.8 - matW1 * 304.8,
                BangGiaDo.HoEkeTuongOngGio, BuiltInCategory.OST_DuctAccessory);
            // ảnh cho anh duyệt: ê ke ống gió trên tường W1 (cảnh thật: ống gió đứng, tường, sàn) — nhìn chéo + nhìn ngang dọc tường
            var ekeGio = lg.Moi.FirstOrDefault(f => LaEke(f) && OngCua(f).Contains(gio.UniqueId));
            if (ekeGio != null)
            {
                // nhìn từ PHÍA ỐNG (tường W1 ở −Y của ê ke) chéo xuống; nhìn ngang dọc tường (thấy tam giác cột – tay – thanh xiên)
                XuatAnh(doc, so, ekeGio.get_BoundingBox(null), 300, "eke_v2_ong_gio_3d", new XYZ(1, -1, -0.5), 10);
                XuatAnh(doc, so, ekeGio.get_BoundingBox(null), 300, "eke_v2_ong_gio_ngang", new XYZ(-1, 0, 0), 10);
                // anh 23/11 "V xiên đặt giữa": tay 725 → bộ gần nửa tay = 350 (bản 22/11 lấy bộ lớn nhất vừa tay = 500)
                so.Kiem("ống gió đứng · ê ke V2: bộ cột + xiên đặt giữa tay (Xien_350 cho tay 725)",
                    ekeGio.LookupParameter("Xien_350")?.AsInteger() == 1 && LuatEkeTuong.CacTamXien.Where(r => r != 350).All(r => ekeGio.LookupParameter("Xien_" + r)?.AsInteger() == 0),
                    string.Join(" ", LuatEkeTuong.CacTamXien.Select(r => "Xien_" + r + "=" + ekeGio.LookupParameter("Xien_" + r)?.AsInteger())));
            }
            var khungGio = lg.Moi.Where(f => LaKhung(f) && OngCua(f).Contains(gio.UniqueId)).OrderBy(f => ((LocationPoint)f.Location).Point.Z).FirstOrDefault();
            if (khungGio != null) XuatAnh(doc, so, khungGio.get_BoundingBox(null), 500, "khung_v2_ong_gio_3d", new XYZ(1, -1, -0.6), 10);
            // ống nước: CHW DN100 thép (khoảng 4500 ≥ 4000 → KHÔNG ê ke) · P3 DN50 không qua sàn dài 3000 → 1 ê ke giữa (1800) · P2 uPVC Ø110 (khoảng 2000)
            // → cần 1 ê ke ở 2000 nhưng không tường → Cần kiểm
            var dsNuoc = new List<MEPCurve> { nuoc, ngan, p3 };
            if (p2 != null) dsNuoc.Add(p2);
            var ln = Mot("ống nước đứng", VungGiaDo.OngNuoc, dsNuoc.ToArray(), nuoc, BangGiaDo.HoKhungDungOngNuoc, BuiltInCategory.OST_PipeAccessory, 60, 40);
            so.Kiem("ống nước đứng: thép DN100 giữa 2 sàn 4000 ≤ khoảng 4500 → không ê ke", ln.Moi.Count(f => LaEke(f) && OngCua(f).Contains(nuoc.UniqueId)) == 0,
                ln.Moi.Count(f => LaEke(f) && OngCua(f).Contains(nuoc.UniqueId)) + " ê ke");
            KiemEkeOng("ống nước không qua sàn · ê ke", ln, p3, new[] { 1800.0 }, XYZ.BasisY, (x0 * 0 + (y0 + 1500 * mm - matW1)) * 304.8,
                BangGiaDo.HoEkeTuongOngNuoc, BuiltInCategory.OST_PipeAccessory);
            if (p2 != null)
                so.Kiem("ống nước đứng: uPVC Ø110 xa tường → Cần kiểm không thấy tường, không ê ke",
                    ln.Moi.Count(f => LaEke(f) && OngCua(f).Contains(p2.UniqueId)) == 0 && ln.Bc != null
                    && ln.Bc.Dongs.Any(d => d.Muc == Muc.CanKiem && d.Ids.Contains(Compat.Id(p2.Id)) && (d.LyDo ?? "").Contains("Không thấy tường")),
                    string.Join(" | ", ln.Bc?.Dongs.Where(d => d.Ids.Contains(Compat.Id(p2.Id))).Select(d => d.Muc + " " + d.NoiDung + " — " + d.LyDo) ?? new string[0]));
            // máng 300x100: khoảng ê ke 1500, 2 sàn cách 4000 → 2 ê ke (1333 / 2667), W2 mặt +X
            var lm = Mot("máng đứng", VungGiaDo.MangCap, new MEPCurve[] { mang }, mang, BangGiaDo.HoKhungDungMangCap, BuiltInCategory.OST_CableTrayFitting, 20, 10, canhNgan: true);
            KiemEkeOng("máng đứng · ê ke", lm, mang, new[] { 1333.0, 2667.0 }, XYZ.BasisX, (x0 + 1500 * mm - matW2) * 304.8,
                BangGiaDo.HoEkeTuongMangCap, BuiltInCategory.OST_CableTrayFitting);

            // ---- anh 23/11 "khung đặt sàn tự tính L NGẮN NHẤT giữa 2 kết cấu": sàn KHOÉT LỖ quanh ống gió 600x300 (dọc X) ----
            // (a) lỗ 1240 × 440: theo cạnh dài 2 đầu thanh rơi vào lỗ (cần thò 400 → thanh 1420), theo cạnh ngắn tì được ở thò 150 (ô 320, thanh 620) → xoay
            // (b) lỗ 1600 × 1600 quanh ống 400x200: không phương nào tì ở thò 150 → VƯƠN thanh tới mép lỗ thay vì khung theo level lơ lửng trong lỗ (bản
            //     cũ): cạnh dài thò 675 (thanh 1770) = cạnh ngắn thò 775 (thanh 1770) → giữ cạnh dài; thanh > 1600 → Cần kiểm thanh dài
            Duct ga, gb;
            using (var t = new Transaction(doc, "HT2 thử khung: sàn khoét lỗ"))
            {
                t.Start();
                Floor SanLo(double cx, double cy, double loX, double loY)
                {
                    CurveLoop Vong(double hx, double hy)
                    {
                        var g = new[] { new XYZ(cx - hx, cy - hy, zL), new XYZ(cx + hx, cy - hy, zL), new XYZ(cx + hx, cy + hy, zL), new XYZ(cx - hx, cy + hy, zL) };
                        var vl = new CurveLoop();
                        for (int i = 0; i < 4; i++) vl.Append(Line.CreateBound(g[i], g[(i + 1) % 4]));
                        return vl;
                    }
                    return Floor.Create(doc, new List<CurveLoop> { Vong(2000 * mm, 2000 * mm), Vong(loX / 2 * mm, loY / 2 * mm) }, kSan.Id, lv.Id);
                }
                double cxa = x0 + 9000 * mm, cxb = x0 + 14000 * mm, cy = y0 + 2000 * mm;
                SanLo(cxa, cy, 1240, 440);
                SanLo(cxb, cy, 1600, 1600);
                ga = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(cxa, cy, z0), new XYZ(cxa, cy, zL + 1500 * mm));
                ga.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(600 * mm);
                ga.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(300 * mm);
                gb = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(cxb, cy, z0), new XYZ(cxb, cy, zL + 1500 * mm));
                gb.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(400 * mm);
                gb.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(200 * mm);
                t.Commit();
            }
            // thò tính cả MÉP BU LÔNG (anh 23/11: bu lông nở cách mép lỗ ≥ 75 khi khung xoay / vươn): (a) thò 225 (thanh 770), (b) thò 750 (thanh 1920)
            foreach (var (o, nhan, leCan, rongCan, vuon, canhNganCan) in new[] { (ga, "(a) lỗ 1240x440", 225.0, 320.0, false, true), (gb, "(b) lỗ 1600x1600", 750.0, 420.0, true, false) })
            {
                uidoc.Selection.SetElementIds(new List<ElementId> { o.Id });
                var l = ChayVung(app, doc, VungGiaDo.OngGio, false);
                GhiLuot(so, "KHUNG L NGẮN NHẤT " + nhan, l);
                var k = l.Moi.Where(f => LaKhung(f) && OngCua(f).Contains(o.UniqueId)).ToList();
                var f0 = k.FirstOrDefault();
                double be = f0 == null ? 0 : BeNgang(o, f0.HandOrientation) * 304.8, le = (f0?.LookupParameter("Le")?.AsDouble() ?? 0) * 304.8;
                double rong = (f0?.LookupParameter("Rong")?.AsDouble() ?? 0) * 304.8, th = (f0?.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0) * 304.8;
                double dayK = f0 == null ? double.NaN : (((LocationPoint)f0.Location).Point.Z - (f0.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0) - zL) * 304.8;
                so.Kiem("khung " + nhan + ": 1 khung tì MẶT SÀN, thanh theo cạnh " + (canhNganCan ? "ngắn" : "dài") + ", thò " + leCan + ", ô dọc thanh " + rongCan,
                    k.Count == 1 && Math.Abs(dayK) <= 2 && Math.Abs(be - (canhNganCan ? Math.Min(w0(o), h0(o)) : Math.Max(w0(o), h0(o)))) <= 3 && Math.Abs(le - leCan) <= 0.6
                    && Math.Abs(rong - rongCan) <= 0.6 && Math.Abs(th - (rong + 2 * le)) <= 1,
                    k.Count + " khung · đáy " + Math.Round(dayK) + " · bề theo thanh " + Math.Round(be) + " · thò " + Math.Round(le) + " · Rong " + Math.Round(rong) + " · thanh " + Math.Round(th)
                    + " · " + string.Join(" | ", l.Bc?.ThongTin ?? new string[0]));
                if (vuon)
                    so.Kiem("khung " + nhan + ": báo vươn qua lỗ + Cần kiểm thanh dài (xem cỡ thép)",
                        l.Bc != null && l.Bc.ThongTin.Any(x => x.Contains("vươn thanh qua lỗ")) && l.Bc.Dongs.Any(d => d.Muc == Muc.CanKiem && (d.LyDo ?? "").Contains("Thanh khung dài")),
                        string.Join(" | ", l.Bc?.ThongTin ?? new string[0]) + " || " + string.Join(" | ", l.Bc?.Dongs.Where(d => d.Muc == Muc.CanKiem).Select(d => d.LyDo) ?? new string[0]));
            }

            // ---- (c) anh 23/11 "ống đứng nằm sát tường → bắn ê ke vào tường, kéo dài ra — tiết kiệm": hộp kỹ thuật rộng (lỗ 1600x1600) như (b) + tường
            // dọc X cách mặt ống 200 → khung phải vươn (2 thanh 1770 ≈ 3,5 m thép) còn ê ke tường (tay 455, bộ xiên 200) ≈ 1,7 m → ê ke THAY khung,
            // mặt tay trên sàn 500, mặt về tường; chạy lại không thêm
            Duct gc;
            Wall wc;
            double cxc = x0 + 19000 * mm, cyc = y0 + 2000 * mm;
            using (var t = new Transaction(doc, "HT2 thử ê ke thay khung: hộp kỹ thuật + tường"))
            {
                t.Start();
                var g4 = new[] { new XYZ(cxc - 2000 * mm, cyc - 2000 * mm, zL), new XYZ(cxc + 2000 * mm, cyc - 2000 * mm, zL), new XYZ(cxc + 2000 * mm, cyc + 2000 * mm, zL), new XYZ(cxc - 2000 * mm, cyc + 2000 * mm, zL) };
                var l4 = new[] { new XYZ(cxc - 800 * mm, cyc - 800 * mm, zL), new XYZ(cxc + 800 * mm, cyc - 800 * mm, zL), new XYZ(cxc + 800 * mm, cyc + 800 * mm, zL), new XYZ(cxc - 800 * mm, cyc + 800 * mm, zL) };
                CurveLoop Vl(XYZ[] g) { var vl = new CurveLoop(); for (int i = 0; i < 4; i++) vl.Append(Line.CreateBound(g[i], g[(i + 1) % 4])); return vl; }
                Floor.Create(doc, new List<CurveLoop> { Vl(g4), Vl(l4) }, kSan.Id, lv.Id);
                double wtc = kTuong.Width;
                wc = Wall.Create(doc, Line.CreateBound(new XYZ(cxc - 600 * mm, cyc + 300 * mm + wtc / 2, zL), new XYZ(cxc + 600 * mm, cyc + 300 * mm + wtc / 2, zL)), kTuong.Id, lv.Id, 3000 * mm, 0, false, false);
                gc = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(cxc, cyc, z0), new XYZ(cxc, cyc, zL + 1500 * mm));
                gc.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(400 * mm);
                gc.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(200 * mm);
                t.Commit();
            }
            uidoc.Selection.SetElementIds(new List<ElementId> { gc.Id });
            var lc = ChayVung(app, doc, VungGiaDo.OngGio, false);
            GhiLuot(so, "Ê KE THAY KHUNG (c) hộp kỹ thuật + tường", lc);
            var kc = lc.Moi.Where(f => LaKhung(f) && OngCua(f).Contains(gc.UniqueId)).ToList();
            var ec = lc.Moi.Where(f => LaEke(f) && OngCua(f).Contains(gc.UniqueId)).ToList();
            double zEc = ec.Count == 1 ? (((LocationPoint)ec[0].Location).Point.Z - zL) * 304.8 : double.NaN;
            double matWc = wc.get_BoundingBox(null).Min.Y;
            so.Kiem("ê ke thay khung (c): 0 khung, 1 ê ke mặt tay sàn + 500, mặt về tường (−Y), dòng báo 'thay khung sàn' + thép bớt",
                kc.Count == 0 && ec.Count == 1 && Math.Abs(zEc - 500) <= 2 && ec[0].FacingOrientation.DotProduct(-XYZ.BasisY) > 0.999
                && Math.Abs((ec[0].LookupParameter("Cach_tuong")?.AsDouble() ?? 0) * 304.8 - Math.Round((matWc - cyc) * 304.8 / 5) * 5) <= 0.6
                && lc.Bc != null && lc.Bc.ThongTin.Any(x => x.Contains("ê ke tường thay khung sàn") && x.Contains("bớt"))
                && lc.Bc.Dongs.Any(d => d.Muc == Muc.Xong && (d.NoiDung ?? "").Contains("thay khung sàn")),
                kc.Count + " khung · " + ec.Count + " ê ke · cao " + Math.Round(zEc) + " · mặt " + (ec.Count == 1 ? ec[0].FacingOrientation.X.ToString("0.00") + "," + ec[0].FacingOrientation.Y.ToString("0.00") : "-")
                + " · Cach_tuong " + (ec.Count == 1 ? Mm(ec[0].LookupParameter("Cach_tuong")?.AsDouble()) : "-") + " · " + string.Join(" | ", lc.Bc?.ThongTin ?? new string[0]));
            if (ec.Count > 0) KiemEke(doc, so, ec, "ê ke thay khung (c)", BuiltInCategory.OST_DuctAccessory);
            uidoc.Selection.SetElementIds(new List<ElementId> { gc.Id });
            var lc2 = ChayVung(app, doc, VungGiaDo.OngGio, false);
            so.Kiem("ê ke thay khung (c): chạy lại không thêm khung / ê ke", lc2.Moi.Count == 0, "lần 2 thêm " + lc2.Moi.Count + " · " + lc2.Bc?.TomTat());

            // ---- (d) anh 23/11 17:00 "level 00 là cốt HOÀN THIỆN, cốt thật âm xuống — tool bám theo kết cấu": sàn KẾT CẤU (Structural) mặt ở level − 50
            // + lớp hoàn thiện 50 (không kết cấu) mặt ở level, cùng lỗ quanh ống gió 400x200. Khung phải tì MẶT KẾT CẤU (đáy khung = level − 50), không
            // ở level 00: (d1) lỗ 500x300 — 2 đầu thanh thấy cả 2 mặt → chọn mặt kết cấu; (d2) lỗ 1600x1600 — vươn tới mép kết cấu (thò 750);
            // (d3) lỗ 2800x2800 — không với tới → khung vẫn ở cao độ kết cấu + Cần kiểm (bản trước: khung theo level lơ lửng trên mặt kết cấu)
            var kHt = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(x => x.Name == "HT2 thử lớp hoàn thiện 50");
            Duct gd1, gd2, gd3;
            using (var t = new Transaction(doc, "HT2 thử khung: kết cấu dưới cốt hoàn thiện"))
            {
                t.Start();
                var opt = t.GetFailureHandlingOptions();
                opt.SetFailuresPreprocessor(new BatLoiRevit());
                t.SetFailureHandlingOptions(opt);
                if (kHt == null)
                {
                    kHt = (FloorType)kSan.Duplicate("HT2 thử lớp hoàn thiện 50");
                    kHt.SetCompoundStructure(CompoundStructure.CreateSingleLayerCompoundStructure(MaterialFunctionAssignment.Structure, 50 * mm, ElementId.InvalidElementId));
                }
                CurveLoop Vd(double cx, double cy, double hx, double hy)
                {
                    var g = new[] { new XYZ(cx - hx, cy - hy, zL), new XYZ(cx + hx, cy - hy, zL), new XYZ(cx + hx, cy + hy, zL), new XYZ(cx - hx, cy + hy, zL) };
                    var vl = new CurveLoop();
                    for (int i = 0; i < 4; i++) vl.Append(Line.CreateBound(g[i], g[(i + 1) % 4]));
                    return vl;
                }
                Duct DungLo(double cx, double cy, double ngoai, double loX, double loY)
                {
                    var kc = Floor.Create(doc, new List<CurveLoop> { Vd(cx, cy, ngoai / 2 * mm, ngoai / 2 * mm), Vd(cx, cy, loX / 2 * mm, loY / 2 * mm) }, kSan.Id, lv.Id, true, null, 0);
                    kc.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.Set(-50 * mm);
                    Floor.Create(doc, new List<CurveLoop> { Vd(cx, cy, ngoai / 2 * mm, ngoai / 2 * mm), Vd(cx, cy, loX / 2 * mm, loY / 2 * mm) }, kHt.Id, lv.Id, false, null, 0);
                    var d = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(cx, cy, z0), new XYZ(cx, cy, zL + 1500 * mm));
                    d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(400 * mm);
                    d.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(200 * mm);
                    return d;
                }
                double cyd = y0 + 2000 * mm;
                gd1 = DungLo(x0 + 24000 * mm, cyd, 4000, 500, 300);
                gd2 = DungLo(x0 + 29000 * mm, cyd, 4000, 1600, 1600);
                gd3 = DungLo(x0 + 36000 * mm, cyd, 6000, 2800, 2800);
                if (t.Commit() != TransactionStatus.Committed) { so.Bo("khung bám kết cấu (d)", "không dựng được sàn kết cấu + lớp hoàn thiện"); return; }
            }
            foreach (var (o, nhan, lyDoCan) in new[] { (gd1, "(d1) lỗ 500x300", (string)null), (gd2, "(d2) lỗ 1600x1600", "Thanh khung dài"),
                                                         (gd3, "(d3) lỗ 2800x2800", "cao độ kết cấu") })
            {
                uidoc.Selection.SetElementIds(new List<ElementId> { o.Id });
                var l = ChayVung(app, doc, VungGiaDo.OngGio, false);
                GhiLuot(so, "KHUNG BÁM KẾT CẤU " + nhan, l);
                var k = l.Moi.Where(f => LaKhung(f) && OngCua(f).Contains(o.UniqueId)).ToList();
                var f0 = k.FirstOrDefault();
                double dayK = f0 == null ? double.NaN : (((LocationPoint)f0.Location).Point.Z - (f0.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0) - zL) * 304.8;
                double le = (f0?.LookupParameter("Le")?.AsDouble() ?? 0) * 304.8;
                var ck = l.Bc?.Dongs.Where(d => d.Muc == Muc.CanKiem).Select(d => d.LyDo ?? "").ToList() ?? new List<string>();
                bool dungCk = lyDoCan == null ? !ck.Any(x => x.Contains("không tì") || x.Contains("theo level") || x.Contains("cao độ kết cấu"))
                                              : ck.Any(x => x.Contains(lyDoCan));
                so.Kiem("khung " + nhan + ": 1 khung, đáy = MẶT KẾT CẤU (level − 50), không ở level hoàn thiện" + (lyDoCan != null ? ", Cần kiểm '" + lyDoCan + "'" : ", không Cần kiểm tì sàn")
                        + (o == gd2 ? ", thò 750" : ""),
                    k.Count == 1 && Math.Abs(dayK + 50) <= 2 && dungCk && (o != gd2 || Math.Abs(le - 750) <= 0.6),
                    k.Count + " khung · đáy " + (double.IsNaN(dayK) ? "-" : Math.Round(dayK).ToString()) + " · thò " + Math.Round(le) + " · Cần kiểm: " + string.Join(" | ", ck));
            }
        }

        /// <summary>
        /// Soát giá các hệ vừa đặt (mỗi giá): nhóm Revit (Pipe Accessories / Cable Tray Fittings), ty &gt; 0, HT_He khác rỗng, HT_Ong trỏ đúng ống,
        /// Level = level ống, thanh / vòng ⊥ ống; quang treo: gốc trên TRỤC ống tại chỗ giá (±2 mm, kể cả ống dốc) + Duong_kinh = OD + 2·bảo ôn (±1);
        /// giá V: gốc = đáy ngoài THẤP NHẤT của các ống / máng đỡ tại chỗ giá (±2 mm). Mỗi kiểm một dòng: số giá sai + 3 mẫu.
        /// </summary>
        static void KiemGiaHe(Document doc, SoThu so, List<FamilyInstance> gia, bool mang, string nhan)
        {
            var nhom = mang ? BuiltInCategory.OST_CableTrayFitting : BuiltInCategory.OST_PipeAccessory;
            const string KNhom = "nhóm Revit", KTy = "ty > 0", KHe = "HT_He khác rỗng", KOng = "HT_Ong trỏ đúng ống", KLevel = "Level = level ống",
                         KVuong = "thanh / vòng ⊥ ống", KTam = "gốc quang treo trên tâm ống (±2 mm)", KDk = "Duong_kinh = OD + 2·bảo ôn (±1)", KDay = "gốc giá V = đáy (±2 mm)";
            var loi = new Dictionary<string, List<string>>();
            void Sai(string kiem, string mau)
            {
                if (!loi.TryGetValue(kiem, out var ds)) loi[kiem] = ds = new List<string>();
                ds.Add(mau);
            }
            int soTreo = 0, soV = 0;
            foreach (var f in gia)
            {
                string ma = Compat.Id(f.Id) + " " + TenGia(f);
                if (f.Category == null || Compat.Id(f.Category.Id) != (long)nhom) Sai(KNhom, ma + " · " + f.Category?.Name);
                double ty = f.LookupParameter("Chieu_dai_ty")?.AsDouble() ?? 0;
                if (!(ty > 0)) Sai(KTy, ma + " · ty " + Mm(ty));
                if (string.IsNullOrWhiteSpace(f.LookupParameter("HT_He")?.AsString())) Sai(KHe, ma);
                var ongs = OngCua(f).Select(u => doc.GetElement(u) as MEPCurve).ToList();
                if (ongs.Count == 0 || ongs.Any(o => o == null)) { Sai(KOng, ma + " · '" + f.LookupParameter("HT_Ong")?.AsString() + "'"); continue; }
                var o0 = ongs[0];
                if (!f.LevelId.Equals(o0.ReferenceLevel?.Id ?? ElementId.InvalidElementId))
                    Sai(KLevel, ma + " · giá " + doc.GetElement(f.LevelId)?.Name + " / ống " + o0.ReferenceLevel?.Name);
                if (!(o0.Location is LocationCurve lc0) || !(lc0.Curve is Line ln0)) continue;
                var p = ((LocationPoint)f.Location).Point;
                var huong = new XYZ(ln0.Direction.X, ln0.Direction.Y, 0);
                if (huong.GetLength() > 1e-9 && Math.Abs(f.HandOrientation.DotProduct(huong.Normalize())) > 0.01) Sai(KVuong, ma);
                if (MotTy(f))
                {
                    soTreo++;
                    double lech = CachTruc(ln0, p, out var t);
                    if (lech > 2 || t < -5 || t > ln0.Length * 304.8 + 5) Sai(KTam, ma + " lệch " + lech.ToString("0.0") + " mm (dọc " + Math.Round(t) + ")");
                    double dk = (f.LookupParameter("Duong_kinh")?.AsDouble() ?? 0) * 304.8, can = NgoaiOng(doc, o0);
                    if (Math.Abs(dk - can) > 1) Sai(KDk, ma + " Ø " + dk.ToString("0.0") + " ≠ " + can.ToString("0.0"));
                }
                else
                {
                    soV++;
                    double day = ongs.Min(o => DayTai(doc, o, p));
                    double lech = Math.Abs(p.Z - day) * 304.8;
                    if (double.IsNaN(lech) || lech > 2) Sai(KDay, ma + " lệch " + lech.ToString("0.0") + " mm (" + ongs.Count + " " + (mang ? "máng" : "ống") + ")");
                }
            }
            so.GhiChu("   soát " + nhan + ": " + gia.Count + " giá (" + soTreo + " quang treo, " + soV + " giá V)");
            var cacKiem = mang ? new[] { KNhom, KTy, KHe, KOng, KLevel, KVuong, KDay } : new[] { KNhom, KTy, KHe, KOng, KLevel, KVuong, KTam, KDk, KDay };
            foreach (var kiem in cacKiem)
                so.Kiem(nhan + ": " + kiem, !loi.ContainsKey(kiem), loi.TryGetValue(kiem, out var ds) ? ds.Count + " giá · " + string.Join(" | ", ds.Take(3)) : "");
        }

        /// <summary>Khoảng cách (mm) từ <paramref name="p"/> tới đường thẳng <paramref name="ln"/> (3D, kéo dài); <paramref name="tMm"/> = vị trí chiếu dọc đường tính từ đầu 0.</summary>
        static double CachTruc(Line ln, XYZ p, out double tMm)
        {
            var a = ln.GetEndPoint(0);
            var v = p - a;
            double t = v.DotProduct(ln.Direction);
            tMm = t * 304.8;
            return (v - ln.Direction * t).GetLength() * 304.8;
        }

        /// <summary>Ø ngoài ống nước (mm), đọc ĐỘC LẬP với lệnh: OD (0 → DN) + 2 × max(tham số bề dày bảo ôn, bảo ôn gắn ống).</summary>
        static double NgoaiOng(Document doc, MEPCurve o)
        {
            double od = o.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER)?.AsDouble() ?? 0;
            if (!(od > 0)) od = o.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.AsDouble() ?? 0;
            double ins = Math.Max(0, o.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS)?.AsDouble() ?? 0);
            foreach (var id in InsulationLiningBase.GetInsulationIds(doc, o.Id))
                if (doc.GetElement(id) is PipeInsulation pi) ins = Math.Max(ins, pi.Thickness);
            return (od + 2 * ins) * 304.8;
        }

        /// <summary>
        /// Đáy NGOÀI (feet) của ống / máng <paramref name="o"/> tại chỗ có hình chiếu mặt bằng gần <paramref name="p"/> nhất: ống = trục − Ø ngoài / 2
        /// (gồm bảo ôn); máng ngang = đáy hộp bao (đo hình thật, không theo đường định vị), máng dốc = trục − cao / 2.
        /// </summary>
        static double DayTai(Document doc, MEPCurve o, XYZ p)
        {
            if (!(o.Location is LocationCurve lc) || !(lc.Curve is Line ln)) return double.NaN;
            XYZ a = ln.GetEndPoint(0), v = ln.GetEndPoint(1) - a;
            double vv = v.X * v.X + v.Y * v.Y;
            var q = vv < 1e-12 ? a : a + v * (((p.X - a.X) * v.X + (p.Y - a.Y) * v.Y) / vv);
            if (o is CableTray m)
            {
                if (Math.Abs(ln.Direction.Z) < 0.001) return m.get_BoundingBox(null)?.Min.Z ?? double.NaN;
                return q.Z - (m.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM)?.AsDouble() ?? 0) / 2;
            }
            return q.Z - NgoaiOng(doc, o) / 304.8 / 2;
        }

        /// <summary>Mẫu vài giá (3 quang treo + 3 giá V): family : type, nhóm Revit, gốc so level, ty, Ø / thanh, ty ren, hệ, số ống.</summary>
        static void MauGia(Document doc, SoThu so, List<FamilyInstance> gia)
        {
            foreach (var f in gia.Where(MotTy).Take(3).Concat(gia.Where(x => !MotTy(x)).Take(3)))
            {
                var p = ((LocationPoint)f.Location).Point;
                var lv = doc.GetElement(f.LevelId) as Level;
                so.GhiChu("   mẫu " + TenGia(f) + " · " + f.Category?.Name + " · gốc Z " + Mm(p.Z - (lv?.ProjectElevation ?? 0)) + " (từ " + lv?.Name + ")"
                    + " · ty " + Mm(f.LookupParameter("Chieu_dai_ty")?.AsDouble())
                    + (MotTy(f) ? " · Ø " + Mm(f.LookupParameter("Duong_kinh")?.AsDouble()) : " · thanh " + Mm(f.LookupParameter("Chieu_dai_thanh")?.AsDouble()))
                    + " · DK_ty " + Mm(f.LookupParameter("DK_ty")?.AsDouble()) + " · hệ " + f.LookupParameter("HT_He")?.AsString() + " · " + OngCua(f).Length + " ống");
            }
        }

        /// <summary>
        /// Dựng giả ở chỗ TRỐNG (ngoài hộp bao MEP của view + 45 m — xa chỗ dựng 2 lớp ống gió; cao độ theo level view), chạy Tự chọn:
        /// (1) cặp ống thép CHW DN100 bảo ôn 25 song song, khe 100, cùng đáy → giá V CHUNG, không quang treo đơn trên đoạn chung;
        /// (2) cặp CHW như trên khe 250 + 1 ống PCCC DN50 chen giữa → KHÔNG gom (mỗi ống quang treo riêng, Ø gồm bảo ôn);
        /// (3) ống uPVC Ø110 Sanitary dốc 2 % → quang treo THEO DỐC (gốc trên trục ±2, cao độ đổi dọc ống);
        /// (4) 2 máng 300x100 khe 100 → giá V chung, gốc = đáy máng, thanh ⊥ máng. Type lấy sẵn trong file (ThuDemHe).
        /// </summary>
        static void DungGiaCacHe(UIApplication app, Document doc, SoThu so, ViewPlan view)
        {
            var lv = view.GenLevel;
            PipingSystemType He(MEPSystemClassification pl) => new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .OrderBy(t => t.Name.Length).FirstOrDefault(t => t.SystemClassification == pl);
            var kieuOng = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().ToList();
            PipeType KieuOng(string ten, string chua) => kieuOng.FirstOrDefault(t => t.Name == ten)
                ?? kieuOng.FirstOrDefault(t => t.Name.IndexOf(chua, StringComparison.OrdinalIgnoreCase) >= 0);
            PipingSystemType heLanh = He(MEPSystemClassification.SupplyHydronic), heThoat = He(MEPSystemClassification.Sanitary), hePccc = He(MEPSystemClassification.FireProtectWet);
            PipeType kThep = KieuOng("Black Steel Pipe(Tee)", "Steel"), kUpvc = KieuOng("uPVC_Tien Phong - PN10", "PVC"), kPccc = KieuOng("Black Steel - Fire Protection Pipe", "Fire") ?? kThep;
            var kBaoOn = new FilteredElementCollector(doc).OfClass(typeof(PipeInsulationType)).FirstElementId();
            var kieuMang = new FilteredElementCollector(doc).OfClass(typeof(CableTrayType)).Cast<CableTrayType>().ToList();
            var kMang = kieuMang.FirstOrDefault(t => t.Name == "Cable Tray") ?? kieuMang.FirstOrDefault();
            var thieu = new List<string>();
            if (lv == null) thieu.Add("level view");
            if (heLanh == null) thieu.Add("hệ Hydronic Supply");
            if (heThoat == null) thieu.Add("hệ Sanitary");
            if (hePccc == null) thieu.Add("hệ Fire Protection Wet");
            if (kThep == null) thieu.Add("type ống thép");
            if (kUpvc == null) thieu.Add("type ống uPVC");
            if (kBaoOn == null || kBaoOn == ElementId.InvalidElementId) thieu.Add("type bảo ôn ống");
            if (kMang == null) thieu.Add("type máng cáp");
            if (thieu.Count > 0) { so.Bo("các hệ dựng giả", "file thiếu " + string.Join(", ", thieu)); return; }
            so.GhiChu("CÁC HỆ dựng giả: " + heLanh.Name + " / " + kThep.Name + " · " + heThoat.Name + " / " + kUpvc.Name + " · " + hePccc.Name + " / " + kPccc.Name
                + " · máng " + kMang.Name);

            // chỗ trống: ngoài hộp bao mọi ống gió / ống nước / máng của view
            double xMax = double.MinValue, yMin = double.MaxValue;
            foreach (var e in MepTrongView(doc, view))
            {
                var bb = e.get_BoundingBox(null);
                if (bb == null) continue;
                xMax = Math.Max(xMax, bb.Max.X);
                yMin = Math.Min(yMin, bb.Min.Y);
            }
            const double mm = 1 / 304.8, L = 6000;
            double x0 = (xMax > double.MinValue ? xMax : 0) + 45000 * mm, y0 = yMin < double.MaxValue ? yMin : 0, zc = lv.ProjectElevation + 3000 * mm;
            Pipe a1, a2, b1, b2, pc, up;
            CableTray t1, t2;
            double dngA;
            using (var t = new Transaction(doc, "HT2 thử các hệ: dựng ống / máng"))
            {
                t.Start();
                Pipe Ong(PipingSystemType he, PipeType kieu, XYZ a, XYZ b, double dnMm, double baoOnMm)
                {
                    var p = Pipe.Create(doc, he.Id, kieu.Id, lv.Id, a, b);
                    p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dnMm * mm);
                    if (baoOnMm > 0) PipeInsulation.Create(doc, p.Id, kBaoOn, baoOnMm * mm);
                    return p;
                }
                // (1) cặp CHW khe 100: Ø ngoài đọc sau khi Revit dựng ống (OD theo segment của type)
                a1 = Ong(heLanh, kThep, new XYZ(x0, y0, zc), new XYZ(x0 + L * mm, y0, zc), 100, 25);
                doc.Regenerate();
                dngA = NgoaiOng(doc, a1);
                double buocA = dngA + 100;
                a2 = Ong(heLanh, kThep, new XYZ(x0, y0 + buocA * mm, zc), new XYZ(x0 + L * mm, y0 + buocA * mm, zc), 100, 25);
                // (2) cặp CHW khe 250 + PCCC DN50 chen giữa, cùng cao độ tâm
                double yB = y0 + 3000 * mm, buocB = dngA + 250;
                b1 = Ong(heLanh, kThep, new XYZ(x0, yB, zc), new XYZ(x0 + L * mm, yB, zc), 100, 25);
                b2 = Ong(heLanh, kThep, new XYZ(x0, yB + buocB * mm, zc), new XYZ(x0 + L * mm, yB + buocB * mm, zc), 100, 25);
                pc = Ong(hePccc, kPccc, new XYZ(x0, yB + buocB / 2 * mm, zc), new XYZ(x0 + L * mm, yB + buocB / 2 * mm, zc), 50, 0);
                // (3) uPVC Ø110 Sanitary dốc 2 % (6 m hạ 120)
                double yC = y0 + 6000 * mm;
                up = Ong(heThoat, kUpvc, new XYZ(x0, yC, zc - 200 * mm), new XYZ(x0 + L * mm, yC, zc - 320 * mm), 110, 0);
                // (4) 2 máng 300x100 khe 100 (tâm cách 400), cùng cao độ
                double yD = y0 + 9000 * mm;
                CableTray Mang(double y)
                {
                    var m = CableTray.Create(doc, kMang.Id, new XYZ(x0, y, zc + 200 * mm), new XYZ(x0 + L * mm, y, zc + 200 * mm), lv.Id);
                    m.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM).Set(300 * mm);
                    m.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM).Set(100 * mm);
                    return m;
                }
                t1 = Mang(yD);
                t2 = Mang(yD + 400 * mm);
                t.Commit();
            }
            so.GhiChu("   CHW DN100 Ø ngoài (gồm bảo ôn 25) " + dngA.ToString("0.0") + " mm · uPVC Ø ngoài " + NgoaiOng(doc, up).ToString("0.0") + " · PCCC Ø ngoài " + NgoaiOng(doc, pc).ToString("0.0"));
            var uidoc = app.ActiveUIDocument;

            // ---- ống nước: chọn 6 ống, chạy Tự chọn ----
            var ongGia = new[] { a1, a2, b1, b2, pc, up };
            uidoc.Selection.SetElementIds(ongGia.Select(o => o.Id).ToList());
            var ln = ChayVung(app, doc, VungGiaDo.OngNuoc, false);
            GhiLuot(so, "CÁC HỆ dựng giả · ống nước", ln);
            List<FamilyInstance> Tren(LuotHe l, params MEPCurve[] os) => l.Moi.Where(f => OngCua(f).Any(u => os.Any(o => o.UniqueId == u))).ToList();
            bool Co2(FamilyInstance f, MEPCurve x, MEPCurve y) { var c = OngCua(f); return c.Contains(x.UniqueId) && c.Contains(y.UniqueId); }
            var giaA = Tren(ln, a1, a2);
            so.Kiem("dựng giả: cặp CHW khe 100 → giá V chung, không quang treo đơn trên đoạn chung",
                giaA.Count >= 2 && giaA.All(f => !MotTy(f) && f.Symbol.FamilyName == BangGiaDo.HoTrapezeOngNuoc && Co2(f, a1, a2)),
                giaA.Count + " giá: " + string.Join(", ", giaA.GroupBy(f => TenGia(f) + " · " + OngCua(f).Length + " ống").Select(g => g.Key + " ×" + g.Count())));
            var giaB = Tren(ln, b1, b2, pc);
            so.Kiem("dựng giả: PCCC chen giữa cặp CHW → không gom, mỗi ống quang treo riêng",
                giaB.All(f => OngCua(f).Length == 1 && MotTy(f)) && new MEPCurve[] { b1, b2, pc }.All(o => Tren(ln, o).Count > 0),
                giaB.Count + " giá: " + string.Join(", ", giaB.GroupBy(f => TenGia(f) + " · " + OngCua(f).Length + " ống").Select(g => g.Key + " ×" + g.Count())));
            var giaC = Tren(ln, up);
            double dzC = giaC.Count > 1 ? (giaC.Max(f => ((LocationPoint)f.Location).Point.Z) - giaC.Min(f => ((LocationPoint)f.Location).Point.Z)) * 304.8 : 0;
            so.Kiem("dựng giả: uPVC dốc 2 % → quang treo theo dốc (cao độ gốc đổi dọc ống)", giaC.Count >= 2 && giaC.All(MotTy) && dzC > 40,
                giaC.Count + " quang treo · gốc chênh " + Math.Round(dzC) + " mm");
            KiemGiaHe(doc, so, ln.Moi, false, "dựng giả ống nước");
            MauGia(doc, so, ln.Moi);

            // ---- máng: chọn 2 máng, chạy Tự chọn ----
            uidoc.Selection.SetElementIds(new List<ElementId> { t1.Id, t2.Id });
            var lm = ChayVung(app, doc, VungGiaDo.MangCap, false);
            GhiLuot(so, "CÁC HỆ dựng giả · máng", lm);
            so.Kiem("dựng giả: 2 máng 300x100 khe 100 → giá V chung", lm.Moi.Count >= 2 && lm.Moi.All(f => !MotTy(f) && Co2(f, t1, t2)),
                lm.Moi.Count + " giá: " + string.Join(", ", lm.Moi.GroupBy(f => TenGia(f) + " · " + OngCua(f).Length + " máng").Select(g => g.Key + " ×" + g.Count())));
            KiemGiaHe(doc, so, lm.Moi, true, "dựng giả máng");
            MauGia(doc, so, lm.Moi);
            // ty không đâm ống / máng dựng giả nào (chỗ trống, không gì khác phía trên)
            KiemDamOng(doc, so, ln.Moi.Concat(lm.Moi).ToList(), ongGia.Cast<MEPCurve>().Concat(new MEPCurve[] { t1, t2 }).ToList(), "dựng giả các hệ");
        }

        /// <summary>
        /// Đo đúng ĐƯỜNG CỦA LỆNH (lệnh: 385 giá lưu 15,9 s, còn 100 giá "có hướng" trơn chỉ ~0,45 s): biến thể nào làm chậm.
        /// khoi = 1 giá + lưu (hấp thụ lần lưu đầu luôn chậm) · ts = có hướng + tham số cao độ (như lệnh) · z = có hướng, tạo thẳng ở Z, KHÔNG
        /// tham số cao độ (kiểm Z thật sau lưu) · sub = như z, mỗi 3 giá một SubTransaction · move = kiểu v1: tạo thường + MoveElement.
        /// </summary>
        static void DoDuongLenh(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            if (f0 == null) { so.GhiChu("ĐO: không có giá trapeze mẫu"); return; }
            var sym = f0.Symbol;
            var goc = ((LocationPoint)f0.Location).Point;
            var ong = doc.GetElement(f0.LookupParameter("HT_Ong")?.AsString() ?? "") as MEPCurve;
            var lv = ong?.ReferenceLevel ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.ProjectElevation - goc.Z)).First();
            var pc0 = f0.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM);
            var ph0 = f0.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM);
            so.GhiChu("ĐO mẫu " + Compat.Id(f0.Id) + ": LevelId " + Compat.Id(f0.LevelId) + " · Host " + (f0.Host?.Name ?? "-")
                + " · ELEVATION " + (pc0 == null ? "không có" : Mm(pc0.AsDouble()) + (pc0.IsReadOnly ? " (chỉ đọc)" : ""))
                + " · FREE_HOST_OFFSET " + (ph0 == null ? "không có" : Mm(ph0.AsDouble()) + (ph0.IsReadOnly ? " (chỉ đọc)" : ""))
                + " · level ống " + lv.Name + " " + Mm(lv.ProjectElevation));
            const double B = 2.0 / 0.3048;
            var huongX = new XYZ(0.6, 0.8, 0);
            using (var tg = new TransactionGroup(doc, "HT2 đo đường lệnh"))
            {
                tg.Start();
                int k = 0;
                foreach (var cach in new[] { "khoi", "hy_du", "cp_du", "z_du", "lp_xoay_du" })
                {
                    k++;
                    int n = cach == "khoi" ? 1 : 100;
                    var ds = new List<Tuple<ElementId, XYZ>>();
                    using (var t = new Transaction(doc, "đo " + cach))
                    {
                        t.Start();
                        var opt = t.GetFailureHandlingOptions();
                        opt.SetFailuresPreprocessor(new BatLoiRevit());
                        t.SetFailureHandlingOptions(opt);
                        var dh = Stopwatch.StartNew();
                        double goc0 = Math.Atan2(huongX.Y, huongX.X);
                        string ghi = "";
                        var diem = Enumerable.Range(0, n).Select(i => new XYZ(goc.X + (i % 10) * B + k * 0.4, goc.Y + (i / 10) * B + k * 0.4, goc.Z - 0.3 * k - (i % 7) * 0.1)).ToList();
                        if (cach == "lo_xoay")
                        {
                            // tạo theo lô, CÓ level, Z tính từ level (đường thường cộng cao độ level), Revit tự xoay quanh trục đứng
                            var du = diem.Select(p =>
                            {
                                var d = new Autodesk.Revit.Creation.FamilyInstanceCreationData(new XYZ(p.X, p.Y, p.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                d.Axis = Line.CreateBound(new XYZ(p.X, p.Y, 0), new XYZ(p.X, p.Y, 1));
                                d.RotateAngle = goc0;
                                return d;
                            }).ToList();
                            var ids = doc.Create.NewFamilyInstances2(du).ToList();
                            for (int i = 0; i < ids.Count; i++) ds.Add(Tuple.Create(ids[i], diem[i]));
                        }
                        else if (cach.StartsWith("cp"))
                        {
                            // giá MẪU theo level, xoay 1 lần → CHÉP tới các điểm khác (giữ level + hướng, khỏi xoay từng giá)
                            var p0 = diem[0];
                            var mau0 = doc.Create.NewFamilyInstance(new XYZ(p0.X, p0.Y, p0.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                            ((LocationPoint)mau0.Location).Rotate(Line.CreateBound(p0, p0 + XYZ.BasisZ), goc0);
                            ds.Add(Tuple.Create(mau0.Id, p0));
                            for (int i = 1; i < n; i++) ds.Add(Tuple.Create(ElementTransformUtils.CopyElement(doc, mau0.Id, diem[i] - p0).First(), diem[i]));
                        }
                        else
                            for (int i = 0; i < n; i++)
                            {
                                var p = diem[i];
                                FamilyInstance fi;
                                if (cach.StartsWith("lp_xoay"))
                                {
                                    fi = doc.Create.NewFamilyInstance(new XYZ(p.X, p.Y, p.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                    ((LocationPoint)fi.Location).Rotate(Line.CreateBound(p, p + XYZ.BasisZ), goc0);
                                }
                                else
                                {
                                    fi = doc.Create.NewFamilyInstance(p, sym, huongX, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                    if (cach == "z_sched")
                                    {
                                        var sl = fi.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM);
                                        if (i == 0) ghi += " · Schedule Level " + (sl == null ? "không có" : sl.IsReadOnly ? "chỉ đọc" : "ghi được");
                                        if (sl != null && !sl.IsReadOnly) sl.Set(lv.Id);
                                    }
                                    if (cach == "z_lv")
                                    {
                                        var fl = fi.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM);
                                        if (i == 0) ghi += " · FAMILY_LEVEL " + (fl == null ? "không có" : fl.IsReadOnly ? "chỉ đọc" : "ghi được");
                                        if (fl != null && !fl.IsReadOnly) fl.Set(lv.Id);
                                    }
                                }
                                ds.Add(Tuple.Create(fi.Id, p));
                            }
                        int j = 0;
                        bool duTs = cach.EndsWith("_du");
                        foreach (var x in ds)
                        {
                            var fi = (FamilyInstance)doc.GetElement(x.Item1);
                            fi.LookupParameter("Chieu_dai_thanh")?.Set((400 + j * 10) / 304.8);
                            fi.LookupParameter("Chieu_dai_ty")?.Set((800 + (j++) * 7) / 304.8);
                            fi.LookupParameter("HT_He")?.Set("ĐO");
                            if (cach == "z_dk" || duTs) ghi = DatThu(fi, "DK_ty", 10, ghi, j == 1);
                            if (cach == "z_tcd" || duTs) ghi = DatThu(fi, "Ty_cach_dau", 40, ghi, j == 1);
                            if (cach == "z_ong" || duTs) fi.LookupParameter("HT_Ong")?.Set(Guid.NewGuid().ToString() + "-0011aa");
                            if (cach == "z_du" && j == 1)
                            {
                                var sl = fi.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM);
                                ghi += " · Set(Schedule Level) = " + (sl == null ? "không có" : sl.Set(lv.Id).ToString()) + " → đọc lại " + Compat.Id(sl?.AsElementId() ?? ElementId.InvalidElementId);
                            }
                        }
                        var tTao = dh.ElapsedMilliseconds; dh.Restart();
                        var r = t.Commit();
                        var tLuu = dh.ElapsedMilliseconds;
                        double lech = ds.Max(x => Math.Abs((((doc.GetElement(x.Item1) as FamilyInstance)?.Location as LocationPoint)?.Point.Z ?? 0) - x.Item2.Z)) * 304.8;
                        var f1 = doc.GetElement(ds[0].Item1) as FamilyInstance;
                        int lechHuong = ds.Count(x => Math.Abs(((FamilyInstance)doc.GetElement(x.Item1)).HandOrientation.DotProduct(huongX) - 1) > 0.001);
                        so.GhiChu("ĐO " + cach + ": tạo " + tTao + " ms · lưu " + tLuu + " ms · " + r + " · " + n + " giá · lệch Z lớn nhất " + Math.Round(lech, 1) + " mm"
                            + " · lệch hướng " + lechHuong + " · LevelId " + Compat.Id(f1.LevelId) + " · Schedule Level " + (f1.get_Parameter(BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM)?.AsValueString() ?? "-") + ghi);
                    }
                }
                tg.RollBack();
            }
        }

        /// <summary>
        /// Đọc kết cấu kiểu nào làm lần lưu SAU chậm (bỏ đọc kết cấu: cả view 6,8 s; có đọc: 21 s): sau mỗi cách đọc, lưu 100 giá có hướng và đo.
        /// khong = không đọc · bbox = chỉ hộp bao phần tử link · hinh = get_Geometry (không tam giác) · tamgiac = KhoKetCau đầy đủ · khong2 = không đọc (lặp lại).
        /// </summary>
        static void DoDocKetCau(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            if (f0 == null) { so.GhiChu("ĐO: không có giá trapeze mẫu"); return; }
            var sym = f0.Symbol;
            var goc = ((LocationPoint)f0.Location).Point;
            var ong = doc.GetElement(f0.LookupParameter("HT_Ong")?.AsString() ?? "") as MEPCurve;
            var lv = ong?.ReferenceLevel;
            var mn = goc - new XYZ(100, 100, 10);
            var mx = goc + new XYZ(100, 100, 30);
            const double B = 2.0 / 0.3048;
            var loai = new ElementMulticategoryFilter(new List<BuiltInCategory> { BuiltInCategory.OST_Floors, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_StructuralFraming });
            int k = 0;
            foreach (var cach in new[] { "khong", "bbox", "hinh", "khong2", "tamgiac", "khong3" })
            {
                k++;
                var dh = Stopwatch.StartNew();
                int dem = 0;
                foreach (var li in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                {
                    var ld = li.GetLinkDocument();
                    if (ld == null || cach.StartsWith("khong") || cach == "tamgiac") continue;
                    foreach (var e in new FilteredElementCollector(ld).WherePasses(loai).WhereElementIsNotElementType())
                    {
                        if (cach == "bbox") { if (e.get_BoundingBox(null) != null) dem++; }
                        else
                        {
                            var g = e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Coarse });
                            if (g != null) foreach (var o in g) dem++;
                        }
                    }
                }
                if (cach == "tamgiac") dem = KhoKetCau.Dung(doc, mn, mx).SoTamGiac;
                var tDoc = dh.ElapsedMilliseconds;
                dh.Restart();
                using (var t = new Transaction(doc, "đo sau đọc " + cach))
                {
                    t.Start();
                    var opt = t.GetFailureHandlingOptions();
                    opt.SetFailuresPreprocessor(new BatLoiRevit());
                    t.SetFailureHandlingOptions(opt);
                    for (int i = 0; i < 100; i++)
                    {
                        var p = new XYZ(goc.X + (i % 10) * B + k * 0.4, goc.Y + (i / 10) * B + k * 0.4, goc.Z - 0.3 * k);
                        var fi = doc.Create.NewFamilyInstance(p, sym, new XYZ(0.6, 0.8, 0), lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                        fi.LookupParameter("Chieu_dai_ty")?.Set((800 + i * 7) / 304.8);
                    }
                    var tTao = dh.ElapsedMilliseconds; dh.Restart();
                    t.Commit();
                    so.GhiChu("ĐO đọc " + cach + ": đọc " + tDoc + " ms (" + dem + ") · tạo 100 giá " + tTao + " ms · LƯU " + dh.ElapsedMilliseconds + " ms");
                }
            }
        }

        /// <summary>
        /// Family giá dạng WORK PLANE-BASED: tạo trên mặt phẳng level + hướng ngay lúc tạo → có Level mà KHỎI xoay (xoay / dời / chép giá theo level
        /// ~30–50 ms/giá). Chép family trapeze ra bản sao (thư mục tạm của làn), bật Work Plane-Based, nạp, tạo 100 giá, đo + soát Level / Z / hướng.
        /// a = host là Level · b = host là SketchPlane ở cao độ giá. Cả nhóm giao dịch hoàn tác.
        /// </summary>
        static void DoMatPhang(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            var tam = Environment.GetEnvironmentVariable("HT2_THU_TAM");
            if (f0 == null || string.IsNullOrEmpty(tam)) { so.GhiChu("ĐO WP: thiếu mẫu / HT2_THU_TAM"); return; }
            var goc = ((LocationPoint)f0.Location).Point;
            var ong = doc.GetElement(f0.LookupParameter("HT_Ong")?.AsString() ?? "") as MEPCurve;
            var lv = ong?.ReferenceLevel ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.ProjectElevation - goc.Z)).First();
            System.IO.Directory.CreateDirectory(tam);
            var tep = System.IO.Path.Combine(tam, "HT2_GD_DO_WP.rfa");
            try
            {
                var fd = doc.EditFamily(f0.Symbol.Family);
                using (var t = new Transaction(fd, "work plane"))
                {
                    t.Start();
                    var p = fd.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_WORK_PLANE_BASED);
                    so.GhiChu("ĐO WP: tham số Work Plane-Based " + (p == null ? "không có" : (p.IsReadOnly ? "chỉ đọc" : "ghi được") + ", đang " + p.AsInteger()));
                    if (p != null && !p.IsReadOnly) p.Set(1);
                    t.Commit();
                }
                fd.SaveAs(tep, new SaveAsOptions { OverwriteExistingFile = true });
                fd.Close(false);
            }
            catch (Exception ex) { so.GhiChu("ĐO WP: sửa family lỗi " + ex.GetType().Name + ": " + ex.Message); return; }

            const double B = 2.0 / 0.3048;
            var huongX = new XYZ(0.6, 0.8, 0);
            using (var tg = new TransactionGroup(doc, "HT2 đo work plane"))
            {
                tg.Start();
                FamilySymbol sym = null;
                using (var t = new Transaction(doc, "nạp WP"))
                {
                    t.Start();
                    doc.LoadFamily(tep, out Family fam);
                    sym = fam?.GetFamilySymbolIds().Select(i => doc.GetElement(i) as FamilySymbol).FirstOrDefault(s => s?.Name == "V40x4");
                    sym?.Activate();
                    t.Commit();
                }
                if (sym == null) { so.GhiChu("ĐO WP: nạp không được"); tg.RollBack(); return; }
                int k = 0;
                foreach (var cach in new[] { "khoi", "a_level", "b_sketch" })
                {
                    k++;
                    int n = cach == "khoi" ? 1 : 100;
                    var ds = new List<Tuple<ElementId, XYZ>>();
                    string loi = null;
                    using (var t = new Transaction(doc, "đo " + cach))
                    {
                        t.Start();
                        var opt = t.GetFailureHandlingOptions();
                        opt.SetFailuresPreprocessor(new BatLoiRevit());
                        t.SetFailureHandlingOptions(opt);
                        var dh = Stopwatch.StartNew();
                        try
                        {
                            for (int i = 0; i < n; i++)
                            {
                                var p = new XYZ(goc.X + (i % 10) * B + k * 0.4, goc.Y + (i / 10) * B + k * 0.4, goc.Z - 0.3 * k - (i % 7) * 0.1);
                                Element host = lv;
                                if (cach == "b_sketch") host = SketchPlane.Create(doc, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, p.Z)));
                                var fi = doc.Create.NewFamilyInstance(p, sym, huongX, host, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                fi.LookupParameter("Chieu_dai_thanh")?.Set((400 + i * 10) / 304.8);
                                fi.LookupParameter("Chieu_dai_ty")?.Set((800 + i * 7) / 304.8);
                                ds.Add(Tuple.Create(fi.Id, p));
                            }
                        }
                        catch (Exception ex) { loi = ex.GetType().Name + ": " + ex.Message; }
                        var tTao = dh.ElapsedMilliseconds; dh.Restart();
                        var r = t.Commit();
                        if (ds.Count == 0) { so.GhiChu("ĐO WP " + cach + ": không tạo được — " + loi); continue; }
                        var f1 = doc.GetElement(ds[0].Item1) as FamilyInstance;
                        double lechZ = ds.Max(x => Math.Abs((((doc.GetElement(x.Item1) as FamilyInstance)?.Location as LocationPoint)?.Point.Z ?? 0) - x.Item2.Z)) * 304.8;
                        int lechH = ds.Count(x => Math.Abs(((FamilyInstance)doc.GetElement(x.Item1)).HandOrientation.DotProduct(huongX) - 1) > 0.001);
                        so.GhiChu("ĐO WP " + cach + ": tạo " + tTao + " ms · lưu " + dh.ElapsedMilliseconds + " ms · " + r + " · " + ds.Count + " giá · LevelId " + Compat.Id(f1.LevelId)
                            + " (" + (doc.GetElement(f1.LevelId)?.Name ?? "-") + ") · Host " + (f1.Host?.Name ?? "-") + " · lệch Z " + Math.Round(lechZ, 1) + " mm · lệch hướng " + lechH
                            + " · Elevation " + Mm(f1.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM)?.AsDouble()) + " · Offset host " + Mm(f1.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM)?.AsDouble())
                            + (loi == null ? "" : " · lỗi giữa chừng: " + loi));
                    }
                }
                tg.RollBack();
            }
        }

        /// <summary>
        /// Đụng link kiểu nào làm Revit dựng lại giá mới chậm (đọc kết cấu: xoay / lưu ~40–50 ms mỗi giá; không đọc: nhanh). Mỗi bước một nhóm giao dịch
        /// (như một lần chạy lệnh): [đụng link] → tạo 50 giá theo level + lưu → xoay 20 giá + lưu. goc = không đụng · ld = GetLinkDocument ·
        /// ld2 = lặp lại · col = thêm collector phần tử link · kho = KhoKetCau.Dung đầy đủ · goc2 = không đụng (lặp lại cuối).
        /// </summary>
        static void DoLink(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            if (f0 == null) { so.GhiChu("ĐO link: không có mẫu"); return; }
            var sym = f0.Symbol;
            var goc = ((LocationPoint)f0.Location).Point;
            var ong = doc.GetElement(f0.LookupParameter("HT_Ong")?.AsString() ?? "") as MEPCurve;
            var lv = ong?.ReferenceLevel ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.ProjectElevation - goc.Z)).First();
            const double B = 2.0 / 0.3048;
            int k = 0;
            foreach (var cach in new[] { "goc", "ld", "ld2", "col", "kho", "goc2" })
            {
                k++;
                var dh = Stopwatch.StartNew();
                int dem = 0;
                if (cach.StartsWith("ld") || cach == "col")
                    foreach (var li in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                    {
                        var ld = li.GetLinkDocument();
                        if (ld == null) continue;
                        dem++;
                        if (cach == "col")
                            dem += new FilteredElementCollector(ld).OfCategory(BuiltInCategory.OST_Floors).WhereElementIsNotElementType().GetElementCount();
                    }
                if (cach == "kho") dem = KhoKetCau.Dung(doc, goc - new XYZ(60, 60, 10), goc + new XYZ(60, 60, 30)).SoTamGiac;
                var tDung = dh.ElapsedMilliseconds;
                using (var tg = new TransactionGroup(doc, "đo link " + cach))
                {
                    tg.Start();
                    var ds = new List<FamilyInstance>();
                    long tTao, tLuu1, tXoay, tLuu2;
                    using (var t = new Transaction(doc, "tạo"))
                    {
                        t.Start();
                        var opt = t.GetFailureHandlingOptions();
                        opt.SetFailuresPreprocessor(new BatLoiRevit());
                        t.SetFailureHandlingOptions(opt);
                        dh.Restart();
                        for (int i = 0; i < 50; i++)
                        {
                            var p = new XYZ(goc.X + (i % 10) * B + k * 0.4, goc.Y + (i / 10) * B + k * 0.4, goc.Z - 0.3 * k);
                            var fi = doc.Create.NewFamilyInstance(new XYZ(p.X, p.Y, p.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                            fi.LookupParameter("Chieu_dai_ty")?.Set((800 + i * 7) / 304.8);
                            ds.Add(fi);
                        }
                        tTao = dh.ElapsedMilliseconds; dh.Restart();
                        t.Commit();
                        tLuu1 = dh.ElapsedMilliseconds;
                    }
                    using (var t = new Transaction(doc, "xoay"))
                    {
                        t.Start();
                        dh.Restart();
                        foreach (var fi in ds.Take(20))
                        {
                            var p = ((LocationPoint)fi.Location).Point;
                            ((LocationPoint)fi.Location).Rotate(Line.CreateBound(p, p + XYZ.BasisZ), Math.PI / 2);
                        }
                        tXoay = dh.ElapsedMilliseconds; dh.Restart();
                        t.Commit();
                        tLuu2 = dh.ElapsedMilliseconds;
                    }
                    tg.RollBack();
                    so.GhiChu("ĐO link " + cach + ": đụng link " + tDung + " ms (" + dem + ") · tạo 50 " + tTao + " ms · lưu " + tLuu1 + " ms · xoay 20 " + tXoay + " ms · lưu " + tLuu2 + " ms");
                }
            }
        }

        /// <summary>
        /// Family giá v1 nặng (Revit dựng ~130 ms mỗi bộ số đo mới): liệt kê cấu tạo (family lồng, khối + tham số hiển thị) rồi đo 100 giá khác số đo
        /// với: goc = family đang dùng · khong_long = bản sao bỏ family lồng · chi_v = bản sao bỏ family lồng + bỏ khối không hiện ở type V40x4.
        /// </summary>
        static void DoFamilyNhe(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            var tam = Environment.GetEnvironmentVariable("HT2_THU_TAM");
            if (f0 == null || string.IsNullOrEmpty(tam)) { so.GhiChu("ĐO nhẹ: thiếu mẫu / HT2_THU_TAM"); return; }
            var goc = ((LocationPoint)f0.Location).Point;
            var ong = doc.GetElement(f0.LookupParameter("HT_Ong")?.AsString() ?? "") as MEPCurve;
            var lv = ong?.ReferenceLevel ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.ProjectElevation - goc.Z)).First();
            System.IO.Directory.CreateDirectory(tam);
            var tepLong = System.IO.Path.Combine(tam, "HT2_GD_DO_KhongLong.rfa");
            var tepV = System.IO.Path.Combine(tam, "HT2_GD_DO_ChiV.rfa");
            try
            {
                // 1) cấu tạo + bản sao bỏ family lồng
                var fd = doc.EditFamily(f0.Symbol.Family);
                foreach (var ni in new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
                    so.GhiChu("ĐO cấu tạo: family lồng " + ni.Symbol.FamilyName + " : " + ni.Symbol.Name + " · shared " + ni.Symbol.Family.get_Parameter(BuiltInParameter.FAMILY_SHARED)?.AsInteger());
                var fm = fd.FamilyManager;
                foreach (var gf in new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>())
                {
                    var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                    var lk = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                    so.GhiChu("ĐO cấu tạo: khối " + gf.GetType().Name + " " + gf.Id + " · hiện theo " + (lk?.Definition.Name ?? "-") + (lk?.Formula == null ? "" : " = " + lk.Formula) + " · rắn " + gf.IsSolid);
                }
                using (var t = new Transaction(fd, "bỏ lồng"))
                {
                    t.Start();
                    fd.Delete(new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).ToElementIds());
                    t.Commit();
                }
                fd.SaveAs(tepLong, new SaveAsOptions { OverwriteExistingFile = true });
                // 2) bản chỉ V: bỏ khối có tham số hiển thị đang = 0 ở type V40x4
                var tV = fm.Types.Cast<FamilyType>().FirstOrDefault(x => x.Name == "V40x4");
                using (var t = new Transaction(fd, "chỉ V"))
                {
                    t.Start();
                    if (tV != null) fm.CurrentType = tV;
                    var xoa = new List<ElementId>();
                    foreach (var gf in new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>())
                    {
                        var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                        var lk = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                        if (lk != null && tV != null && tV.AsInteger(lk) == 0) xoa.Add(gf.Id);
                    }
                    so.GhiChu("ĐO cấu tạo: bỏ " + xoa.Count + " khối không hiện ở V40x4");
                    if (xoa.Count > 0) fd.Delete(xoa);
                    t.Commit();
                }
                fd.SaveAs(tepV, new SaveAsOptions { OverwriteExistingFile = true });
                fd.Close(false);
            }
            catch (Exception ex) { so.GhiChu("ĐO nhẹ: sửa family lỗi " + ex.GetType().Name + ": " + ex.Message); }

            const double B = 2.0 / 0.3048;
            using (var tg = new TransactionGroup(doc, "HT2 đo family nhẹ"))
            {
                tg.Start();
                int k = 0;
                foreach (var cach in new[] { "goc", "khong_long", "chi_v" })
                {
                    k++;
                    FamilySymbol sym = f0.Symbol;
                    if (cach != "goc")
                    {
                        var tep = cach == "khong_long" ? tepLong : tepV;
                        if (!System.IO.File.Exists(tep)) { so.GhiChu("ĐO nhẹ " + cach + ": không có tệp"); continue; }
                        using (var t = new Transaction(doc, "nạp " + cach))
                        {
                            t.Start();
                            doc.LoadFamily(tep, out Family fam);
                            sym = fam?.GetFamilySymbolIds().Select(i => doc.GetElement(i) as FamilySymbol).FirstOrDefault(s => s?.Name == "V40x4");
                            sym?.Activate();
                            t.Commit();
                        }
                        if (sym == null) { so.GhiChu("ĐO nhẹ " + cach + ": nạp không được"); continue; }
                    }
                    using (var t = new Transaction(doc, "đo " + cach))
                    {
                        t.Start();
                        var opt = t.GetFailureHandlingOptions();
                        opt.SetFailuresPreprocessor(new BatLoiRevit());
                        t.SetFailureHandlingOptions(opt);
                        var dh = Stopwatch.StartNew();
                        for (int i = 0; i < 100; i++)
                        {
                            var p = new XYZ(goc.X + (i % 10) * B + k * 0.4, goc.Y + (i / 10) * B + k * 0.4, goc.Z - 0.3 * k);
                            var fi = doc.Create.NewFamilyInstance(new XYZ(p.X, p.Y, p.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                            // số đo KHÁC nhau mỗi giá (như thật) — khác các lần đo trước để không dùng lại hình đã dựng
                            fi.LookupParameter("Chieu_dai_thanh")?.Set((413 + i * 11 + k * 3) / 304.8);
                            fi.LookupParameter("Chieu_dai_ty")?.Set((617 + i * 9 + k * 5) / 304.8);
                        }
                        var tTao = dh.ElapsedMilliseconds; dh.Restart();
                        t.Commit();
                        so.GhiChu("ĐO nhẹ " + cach + ": tạo 100 " + tTao + " ms · LƯU " + dh.ElapsedMilliseconds + " ms");
                    }
                }
                tg.RollBack();
            }
        }

        /// <summary>Cấu tạo family lồng HT_GD_Ty_Ren (ty ren + tắc kê) trong trapeze: khối, hiện theo tham số nào, tham số / công thức — để làm bản gọn.</summary>
        static void DoTyRen(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            if (f0 == null) { so.GhiChu("ĐO ty ren: thiếu mẫu"); return; }
            try
            {
                var fd = doc.EditFamily(f0.Symbol.Family);
                var fmH = fd.FamilyManager;
                foreach (FamilyParameter p in fmH.Parameters)
                    so.GhiChu("ĐO trapeze tham số: " + p.Definition.Name + (p.IsInstance ? " [inst]" : " [type]") + (p.Formula == null ? "" : " = " + p.Formula));
                var ni = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().FirstOrDefault();
                if (ni == null) { so.GhiChu("ĐO ty ren: không có family lồng"); fd.Close(false); return; }
                foreach (Parameter p in ni.Parameters)
                {
                    var lk = fmH.GetAssociatedFamilyParameter(p);
                    if (lk != null) so.GhiChu("ĐO ty ren (instance lồng): " + p.Definition.Name + " ← " + lk.Definition.Name);
                }
                var nd = fd.EditFamily(ni.Symbol.Family);
                var fm = nd.FamilyManager;
                foreach (FamilyParameter p in fm.Parameters)
                    so.GhiChu("ĐO ty ren tham số: " + p.Definition.Name + (p.IsInstance ? " [inst]" : " [type]") + (p.Formula == null ? "" : " = " + p.Formula));
                foreach (var gf in new FilteredElementCollector(nd).OfClass(typeof(GenericForm)).Cast<GenericForm>())
                {
                    var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                    var lk = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                    var bb = gf.get_BoundingBox(null);
                    so.GhiChu("ĐO ty ren khối: " + gf.GetType().Name + " " + gf.Id + " · hiện theo " + (lk?.Definition.Name ?? "-") + (lk?.Formula == null ? "" : " = " + lk.Formula)
                        + " · hộp " + (bb == null ? "-" : Mm(bb.Min.X) + "," + Mm(bb.Min.Y) + "," + Mm(bb.Min.Z) + " → " + Mm(bb.Max.X) + "," + Mm(bb.Max.Y) + "," + Mm(bb.Max.Z)));
                }
                foreach (var n2 in new FilteredElementCollector(nd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
                    so.GhiChu("ĐO ty ren lồng tiếp: " + n2.Symbol.FamilyName);
                so.GhiChu("ĐO ty ren: " + new FilteredElementCollector(nd).WhereElementIsNotElementType().GetElementCount() + " phần tử, " + fm.Types.Size + " type");
                nd.Close(false);
                fd.Close(false);
            }
            catch (Exception ex) { so.GhiChu("ĐO ty ren lỗi: " + ex.GetType().Name + ": " + ex.Message); }
        }

        /// <summary>Đặt tham số số (mm) như lệnh; lần đầu ghi kiểu lưu + giá trị cũ để biết có đổi thật không.</summary>
        static string DatThu(FamilyInstance fi, string ten, double mm, string ghi, bool dau)
        {
            var p = fi.LookupParameter(ten);
            if (p == null) return dau ? ghi + " · " + ten + " không có" : ghi;
            string cu = p.StorageType == StorageType.Double ? Math.Round(p.AsDouble() * 304.8, 1).ToString() : p.AsValueString();
            if (p.StorageType == StorageType.Double) p.Set(mm / 304.8);
            else if (p.StorageType == StorageType.Integer) p.Set((int)mm);
            else if (p.StorageType == StorageType.String) p.Set("M" + mm);
            return dau ? ghi + " · " + ten + " " + p.StorageType + " cũ " + cu + (p.IsReadOnly ? " (chỉ đọc)" : "") : ghi;
        }

        /// <summary>
        /// Lần lưu ĐẦU sau khi nạp family có đắt không: chép family trapeze ra tên khác (thư mục tạm của làn) → nạp → 100 giá (lưu lần 1)
        /// → 100 giá nữa (lưu lần 2). Cả nhóm hoàn tác.
        /// </summary>
        static void DoNapMoi(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            var tam = Environment.GetEnvironmentVariable("HT2_THU_TAM");
            if (f0 == null || string.IsNullOrEmpty(tam)) { so.GhiChu("ĐO nạp mới: thiếu mẫu / HT2_THU_TAM"); return; }
            var nguon = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(DatGiaDo).Assembly.Location) ?? "", "Families", HT2.Core.Luat.BangGiaDo.HoTrapeze + ".rfa");
            System.IO.Directory.CreateDirectory(tam);
            var ban = System.IO.Path.Combine(tam, "HT2_GD_DO_Trapeze.rfa");
            System.IO.File.Copy(nguon, ban, true);
            var lv = doc.GetElement(f0.LevelId) as Level;
            var goc = ((LocationPoint)f0.Location).Point;
            const double B = 2.0 / 0.3048;
            using (var tg = new TransactionGroup(doc, "HT2 đo nạp mới"))
            {
                tg.Start();
                FamilySymbol sym = null;
                using (var t = new Transaction(doc, "nạp"))
                {
                    t.Start();
                    var dh = Stopwatch.StartNew();
                    doc.LoadFamily(ban, out Family fam);
                    var tNap = dh.ElapsedMilliseconds; dh.Restart();
                    sym = fam?.GetFamilySymbolIds().Select(i => doc.GetElement(i) as FamilySymbol).FirstOrDefault(s => s?.Name == "V40x4");
                    sym?.Activate();
                    doc.Regenerate();
                    var tKh = dh.ElapsedMilliseconds; dh.Restart();
                    t.Commit();
                    so.GhiChu("ĐO nạp mới: nạp " + tNap + " ms · kích hoạt + dựng lại " + tKh + " ms · lưu " + dh.ElapsedMilliseconds + " ms");
                }
                if (sym != null)
                    for (int lan = 1; lan <= 2; lan++)
                        using (var t = new Transaction(doc, "giá " + lan))
                        {
                            t.Start();
                            var opt = t.GetFailureHandlingOptions();
                            opt.SetFailuresPreprocessor(new BatLoiRevit());
                            t.SetFailureHandlingOptions(opt);
                            var dh = Stopwatch.StartNew();
                            for (int i = 0; i < 100; i++)
                                using (var st = new SubTransaction(doc))
                                {
                                    st.Start();
                                    var p = new XYZ(goc.X + (i % 10) * B + lan * 0.7, goc.Y + (i / 10) * B + lan * 0.7, goc.Z - 1);
                                    var fi = doc.Create.NewFamilyInstance(p, sym, new XYZ(0.6, 0.8, 0), lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                    fi.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM)?.Set(p.Z - lv.ProjectElevation);
                                    fi.LookupParameter("Chieu_dai_thanh")?.Set((400 + i * 10) / 304.8);
                                    fi.LookupParameter("Chieu_dai_ty")?.Set((800 + i * 7) / 304.8);
                                    fi.LookupParameter("HT_He")?.Set("ĐO");
                                    st.Commit();
                                }
                            var tTao = dh.ElapsedMilliseconds; dh.Restart();
                            var r = t.Commit();
                            so.GhiChu("ĐO nạp mới lần lưu " + lan + ": tạo (SubTransaction) " + tTao + " ms · lưu " + dh.ElapsedMilliseconds + " ms · " + r);
                        }
                tg.RollBack();
            }
        }

        /// <summary>
        /// Đo từng cách tạo 100 giá trapeze (mỗi cách một giao dịch, cả nhóm hoàn tác): tạo / tham số / dựng lại / lưu.
        /// thuong = NewFamilyInstance(p, sym, level) · huong = có hướng (level host) · xoay = thường + RotateElement · lo = NewFamilyInstances2
        /// · giong = như huong nhưng mọi giá CÙNG số đo (xem Revit có dùng chung hình không) · regen = thường + 1 lần Regenerate trước lưu.
        /// </summary>
        static void DoTocDo(Document doc, SoThu so, List<FamilyInstance> mau)
        {
            var f0 = mau.FirstOrDefault(x => x.Symbol.FamilyName == HT2.Core.Luat.BangGiaDo.HoTrapeze);
            if (f0 == null) { so.GhiChu("ĐO: không có giá trapeze mẫu"); return; }
            var sym = f0.Symbol;
            var lv = doc.GetElement(f0.LevelId) as Level;
            var goc = ((LocationPoint)f0.Location).Point;
            // độ phức tạp family (đọc, không sửa)
            try
            {
                var fd = doc.EditFamily(sym.Family);
                so.GhiChu("ĐO family " + sym.FamilyName + ": family lồng " + new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).GetElementCount()
                    + " · khối " + new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).GetElementCount()
                    + " · tham số " + fd.FamilyManager.Parameters.Size + " · type " + fd.FamilyManager.Types.Size);
                fd.Close(false);
            }
            catch (Exception ex) { so.GhiChu("ĐO family: " + ex.Message); }

            const int N = 100;
            const double B = 2.0 / 0.3048;   // lưới 2 m
            using (var tg = new TransactionGroup(doc, "HT2 đo tốc độ giá"))
            {
                tg.Start();
                int k = 0;
                foreach (var cach in new[] { "thuong", "huong", "xoay", "lo", "giong", "regen" })
                {
                    k++;
                    var ds = new List<ElementId>();
                    using (var t = new Transaction(doc, "đo " + cach))
                    {
                        t.Start();
                        var opt = t.GetFailureHandlingOptions();
                        opt.SetFailuresPreprocessor(new BatLoiRevit());
                        t.SetFailureHandlingOptions(opt);
                        var dh = Stopwatch.StartNew();
                        var diem = Enumerable.Range(0, N).Select(i => new XYZ(goc.X + (i % 10) * B + k * 0.5, goc.Y + (i / 10) * B + k * 0.5, goc.Z + k * 0.2)).ToList();
                        var huongX = new XYZ(0.6, 0.8, 0);
                        if (cach == "lo")
                        {
                            var du = diem.Select(p => new Autodesk.Revit.Creation.FamilyInstanceCreationData(p, sym, huongX, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural)).ToList();
                            ds.AddRange(doc.Create.NewFamilyInstances2(du));
                        }
                        else
                            foreach (var p in diem)
                            {
                                var fi = cach == "thuong" || cach == "xoay" || cach == "regen"
                                    ? doc.Create.NewFamilyInstance(p, sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural)
                                    : doc.Create.NewFamilyInstance(p, sym, huongX, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                                if (cach == "xoay") ElementTransformUtils.RotateElement(doc, fi.Id, Line.CreateBound(p, p + XYZ.BasisZ), 0.927);
                                ds.Add(fi.Id);
                            }
                        var tTao = dh.ElapsedMilliseconds; dh.Restart();
                        int i2 = 0;
                        foreach (var id in ds)
                        {
                            var fi = (FamilyInstance)doc.GetElement(id);
                            double v = cach == "giong" ? 0 : (i2++ % 37) * 10;
                            fi.LookupParameter("Chieu_dai_thanh")?.Set((400 + v) / 304.8);
                            fi.LookupParameter("Chieu_dai_ty")?.Set((800 + v) / 304.8);
                            fi.LookupParameter("HT_He")?.Set("ĐO");
                        }
                        var tTs = dh.ElapsedMilliseconds; dh.Restart();
                        if (cach == "regen") doc.Regenerate();
                        var tRg = dh.ElapsedMilliseconds; dh.Restart();
                        var st = t.Commit();
                        so.GhiChu("ĐO " + cach + ": tạo " + tTao + " ms · tham số " + tTs + " ms · dựng lại " + tRg + " ms · lưu " + dh.ElapsedMilliseconds + " ms · " + st + " · " + ds.Count + " giá");
                    }
                }
                tg.RollBack();
            }
        }
    }
}
