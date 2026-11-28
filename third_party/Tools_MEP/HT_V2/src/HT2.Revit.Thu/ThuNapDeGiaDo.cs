using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// NẠP ĐÈ FAMILY HT2 BẢN CŨ KHI CHẠY LỆNH "Đặt giá đỡ" (bước "hoàn thiện mã" 22/11, THIET_KE mục 4): lệnh nạp đè với overwriteParameterValues =
    /// TRUE (HT_Phien_ban của type lên bản mới), đọc HT_He / HT_Ong mọi giá của family TRƯỚC khi nạp, ghi lại vào tham số SHARED cùng tên SAU khi nạp,
    /// 1 dòng "Cập nhật family … (N giá giữ hệ / ống)".
    ///  - Ca 1 (như dự án WEC của anh): dự án có quang treo bản CŨ (HT_He / HT_Ong tham số THƯỜNG, HT_Phien_ban cũ — thư mục HT2_GD_CU_THUONG) với 3
    ///    giá đã ghi hệ / ống → chạy lệnh vùng Ống nước, Tự chọn 3 ống ngang → kiểm phiên bản, giá cũ còn + số đo giữ, HT_He / HT_Ong đã shared và
    ///    CÒN giá trị, dòng thông tin, có giá mới.
    ///  - Ca 2 (không cần bản cũ): giá V máng bản MỚI (thư mục Families cạnh HT2.Revit.dll — đúng tệp lệnh nạp) với 2 giá, HẠ HT_Phien_ban của type
    ///    xuống 1 → chạy lệnh vùng Máng cáp, Tự chọn 2 máng ngang → như trên.
    /// File thử đóng không lưu (thu-revit.ps1) — không hoàn tác giữa chừng.
    /// </summary>
    public sealed class ThuNapDeGiaDo
    {
        const double Ft = 304.8;

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuNapDeGiaDo");
            var doc = app.ActiveUIDocument.Document;
            Runner.HienKetQua = false;
            try
            {
                so.GhiChu("file " + doc.Title + " · bản family của lệnh " + DatGiaDo.PhienBanFamily);
                var lv = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).FirstOrDefault();
                if (lv == null) { so.Bo("nạp đè", "file thử không có level"); tep = so.Ghi(); return so; }
                var cuThuong = Environment.GetEnvironmentVariable("HT2_GD_CU_THUONG");
                var tepCu = string.IsNullOrEmpty(cuThuong) ? null : Path.Combine(cuThuong, BangGiaDoTen.QuangTreo + ".rfa");
                if (tepCu == null || !File.Exists(tepCu)) so.Bo("ca 1 quang treo bản cũ tham số thường", "thiếu HT2_GD_CU_THUONG\\" + BangGiaDoTen.QuangTreo + ".rfa");
                else
                {
                    var ong = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().Where(p => NgangDai(p, 2000)).OrderByDescending(DaiMm).Take(3).ToList();
                    Ca(app, doc, so, lv, "ca 1 quang treo cũ (tham số thường)", tepCu, null, BangGiaDoTen.QuangTreo, new[] { ("Duong_kinh", 60.0), ("Chieu_dai_ty", 700.0) },
                        3, false, VungGiaDo.OngNuoc, ong.Cast<Element>().ToList());
                }
                var thuMucLenh = Path.Combine(Path.GetDirectoryName(typeof(DatGiaDo).Assembly.Location) ?? "", "Families");
                var tepMang = Path.Combine(thuMucLenh, BangGiaDoTen.GiaVMang + ".rfa");
                if (!File.Exists(tepMang)) so.Bo("ca 2 giá V máng hạ phiên bản", "thiếu " + tepMang);
                else
                {
                    var mang = new FilteredElementCollector(doc).OfClass(typeof(CableTray)).Cast<CableTray>().Where(m => NgangDai(m, 2000)).OrderByDescending(DaiMm).Take(2).ToList();
                    Ca(app, doc, so, lv, "ca 2 giá V máng hạ HT_Phien_ban", tepMang, "V40x4", BangGiaDoTen.GiaVMang, new[] { ("Chieu_dai_thanh", 500.0), ("Chieu_dai_ty", 650.0) },
                        2, true, VungGiaDo.MangCap, mang.Cast<Element>().ToList());
                }
            }
            catch (Exception ex)
            {
                so.Kiem("nạp đè", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
            }
            finally
            {
                DatGiaDo.CaViewThu = null;
                DatGiaDo.VungThu = null;
                DatGiaDo.NhomOngThu = null;
                DatGiaDo.BangThu = null;
                Runner.HienKetQua = true;
            }
            tep = so.Ghi();
            return so;
        }

        /// <summary>Tên family giá HT2 dùng trong bộ thử (Core BangGiaDo).</summary>
        static class BangGiaDoTen
        {
            public const string QuangTreo = HT2.Core.Luat.BangGiaDo.HoTreoOngNuoc, GiaVMang = HT2.Core.Luat.BangGiaDo.HoTrapezeMangCap;
        }

        static bool NgangDai(MEPCurve m, double minMm) => m.Location is LocationCurve lc && lc.Curve is Line ln && Math.Abs(ln.Direction.Z) < 0.001 && ln.Length * Ft >= minMm;

        static double DaiMm(MEPCurve m) => ((m.Location as LocationCurve)?.Curve?.Length ?? 0) * Ft;

        /// <summary>
        /// Một ca: nạp <paramref name="tepCu"/> (type <paramref name="type"/>), đặt <paramref name="soGia"/> giá xa mô hình, ghi số đo + HT_He / HT_Ong riêng
        /// từng giá; <paramref name="haPhienBan"/> → hạ HT_Phien_ban mọi type xuống 1. Chọn <paramref name="doiTuong"/>, chạy lệnh vùng <paramref name="vung"/>
        /// (Tự chọn, bảng mặc định của vùng) → kiểm.
        /// </summary>
        static void Ca(UIApplication app, Document doc, SoThu so, Level lv, string nhan, string tepCu, string type, string ho, (string Ten, double Mm)[] soDo,
            int soGia, bool haPhienBan, VungGiaDo vung, List<Element> doiTuong)
        {
            if (doiTuong.Count == 0) { so.Bo(nhan, "file thử không có " + (vung == VungGiaDo.MangCap ? "máng" : "ống") + " ngang ≥ 2 m"); return; }
            var gia = new List<ElementId>();
            using (var t = new Transaction(doc, "HT2 thử nạp đè: đặt bản cũ"))
            {
                t.Start();
                if (!doc.LoadFamily(tepCu, new NapDeThu(), out Family fam) || fam == null) throw new InvalidOperationException("không nạp được " + tepCu);
                var sym = fam.GetFamilySymbolIds().Select(i => doc.GetElement(i) as FamilySymbol).Where(s => s != null)
                    .OrderBy(s => type != null && s.Name == type ? 0 : 1).First();
                if (!sym.IsActive) sym.Activate();
                for (int i = 0; i < soGia; i++)
                {
                    var fi = doc.Create.NewFamilyInstance(new XYZ((210000 + 1500 * i) / Ft, -210000 / Ft, 3000 / Ft), sym, lv, StructuralType.NonStructural);
                    foreach (var (ten, mm) in soDo) fi.LookupParameter(ten)?.Set(mm / Ft);
                    fi.LookupParameter(DatGiaDo.TenHtHe)?.Set("HE_CU_" + i);
                    fi.LookupParameter(DatGiaDo.TenHtOng)?.Set("ONG_CU_" + i);
                    gia.Add(fi.Id);
                }
                if (haPhienBan)
                    foreach (var id in fam.GetFamilySymbolIds())
                        (doc.GetElement(id) as FamilySymbol)?.LookupParameter("HT_Phien_ban")?.Set(1);
                t.Commit();
            }
            var famCu = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().First(f => f.Name == ho);
            long pbTruoc = DatGiaDo.PhienBan(doc, famCu);
            var fi0 = (FamilyInstance)doc.GetElement(gia[0]);
            bool sharedTruoc = fi0.LookupParameter(DatGiaDo.TenHtHe)?.IsShared == true;
            so.GhiChu(nhan + ": " + soGia + " giá " + ho + " · HT_Phien_ban " + pbTruoc + " · HT_He shared " + sharedTruoc + " · " + doiTuong.Count + " đối tượng chọn");

            // chạy lệnh: Tự chọn các đối tượng, vùng, bảng mặc định của vùng, mọi nhóm hệ
            int truocLenh = DemGiaHT2(doc);
            app.ActiveUIDocument.Selection.SetElementIds(doiTuong.Select(e => e.Id).ToList());
            DatGiaDo.CaViewThu = false;
            DatGiaDo.VungThu = vung;
            DatGiaDo.NhomOngThu = null;
            DatGiaDo.BangThu = null;
            new DatGiaDo().ChayTuBoThu(app);
            DatGiaDo.CaViewThu = null;
            DatGiaDo.VungThu = null;
            var bc = Runner.LanTruoc;
            so.GhiChu(nhan + " · LỆNH: " + bc?.TomTat());
            if (bc != null)
            {
                foreach (var tt in bc.ThongTin) so.GhiChu("   thông tin: " + tt);
                foreach (var d in bc.Dongs) so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "/" + d.IdsLienQuan.Count + "] " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
            }

            // ---- kiểm ----
            var famSau = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == ho);
            long pbSau = famSau == null ? -1 : DatGiaDo.PhienBan(doc, famSau);
            so.Kiem(nhan + ": HT_Phien_ban type lên bản của lệnh", pbSau == DatGiaDo.PhienBanFamily, pbTruoc + " → " + pbSau);
            var sai = new List<string>();
            int giu = 0;
            for (int i = 0; i < gia.Count; i++)
            {
                if (!(doc.GetElement(gia[i]) is FamilyInstance fi)) { sai.Add("giá " + i + " mất"); continue; }
                var he = fi.get_Parameter(DatGiaDo.GuidHtHe);
                var ong = fi.get_Parameter(DatGiaDo.GuidHtOng);
                if (he == null || ong == null) { sai.Add("giá " + i + ": HT_He / HT_Ong chưa shared (" + (fi.LookupParameter(DatGiaDo.TenHtHe)?.IsShared) + ")"); continue; }
                if (he.AsString() != "HE_CU_" + i || ong.AsString() != "ONG_CU_" + i) { sai.Add("giá " + i + ": '" + he.AsString() + "' / '" + ong.AsString() + "'"); continue; }
                var lech = soDo.Where(x => Math.Abs((fi.LookupParameter(x.Ten)?.AsDouble() ?? double.NaN) * Ft - x.Mm) > 0.5)
                    .Select(x => x.Ten + " " + Math.Round((fi.LookupParameter(x.Ten)?.AsDouble() ?? double.NaN) * Ft, 1)).ToList();
                if (lech.Count > 0) { sai.Add("giá " + i + " số đo đổi: " + string.Join(", ", lech)); continue; }
                giu++;
            }
            so.Kiem(nhan + ": giá cũ còn, số đo giữ, HT_He / HT_Ong SHARED còn giá trị", sai.Count == 0 && giu == gia.Count, giu + "/" + gia.Count + " giữ" + (sai.Count == 0 ? "" : " · " + string.Join(" | ", sai)));
            var canDong = "Cập nhật family " + ho + " bản mới (" + gia.Count + " giá giữ hệ / ống)";
            so.Kiem(nhan + ": 1 dòng \"" + canDong + "\"", bc != null && bc.ThongTin.Count(x => x == canDong) == 1, bc == null ? "không có báo cáo" : string.Join(" | ", bc.ThongTin));
            int moi = DemGiaHT2(doc) - truocLenh;
            so.Kiem(nhan + ": lệnh vẫn đặt giá mới", moi > 0, moi + " giá mới");
        }

        static int DemGiaHT2(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
            .Count(f => (f.Symbol?.FamilyName ?? "").StartsWith("HT2_GD_", StringComparison.Ordinal));

        /// <summary>Nạp family bản cũ vào file thử (chưa có trong file → không hỏi); đã có thì ghi đè cả giá trị tham số type.</summary>
        sealed class NapDeThu : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = true; return true; }

            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = true;
                return true;
            }
        }
    }
}
