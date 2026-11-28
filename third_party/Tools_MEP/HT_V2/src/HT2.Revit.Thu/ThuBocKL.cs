using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using HT2.Core.KhoiLuong;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// THỬ BỐC KL ỐNG GIÓ (anh 23/11 "đúng tuyệt đối"):
    /// A — mạng DỰNG GIẢ trong mô hình thử (ống chính 1000x500 chia 3 đốt bằng mặt bích, cút 90 ngang, ống tiếp; tap 400x300 bên hông ra ống
    ///     nhánh) → so từng dòng với số tính ĐỘC LẬP từ đầu nối Revit (thứ tự 2 cấp, mã, cỡ, J, cút, G1).
    /// B — chạy THẬT cả view tầng (bản chép đã Chia đốt): không lỗi; MỌI ống trong view đúng 1 dòng (trừ dòng gom), mọi phụ kiện (cút / côn / tap /
    ///     tê / khúc lệch) có dòng; trục chính trước khối nhánh; ≤ 15 s; ghi danh sách ra tệp để soát.
    /// C — XUẤT EXCEL kết quả B ra bản chép file KL tổng (mẫu ở BOC_KL_HT2\tham_khao): đọc lại cột C / STT khớp 100 %, ô K4 tổng "✔"; C3 khuôn bẩn.
    /// F — ghi đè tệp trên ổ không có Thùng rác (UNC / ổ mạng / USB): giữ tệp cũ, bản mới "(2)".
    /// </summary>
    public sealed class ThuBocKL
    {
        const double MM = 1 / 304.8;

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuBocKL");
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            Runner.HienKetQua = false;
            try
            {
                var tenView = Environment.GetEnvironmentVariable("HT2_THU_VIEW") ?? "TẦNG 7";
                var view = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan && v.GenLevel != null)
                    .OrderBy(v => v.Name == tenView ? 0 : v.Name.Contains("7") ? 1 : 2).ThenBy(v => Compat.Id(v.Id)).FirstOrDefault();
                if (view == null) { so.Bo("bốc KL", "không có mặt bằng"); tep = so.Ghi(); return so; }
                if (!uidoc.ActiveView.Id.Equals(view.Id)) uidoc.ActiveView = view;
                so.GhiChu("file " + doc.Title + " · view " + view.Name);
                var hop = HopOng(doc, view);
                try { MangGia(app, doc, so, view, hop); }
                catch (Exception ex) { so.Kiem("A mạng dựng giả", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                KetQuaKL kqView = null;
                try { kqView = CaView(app, doc, so, view); }
                catch (Exception ex) { so.Kiem("B cả view", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                if (kqView != null)
                {
                    try { XuatExcel(so, kqView, view.Name); }
                    catch (Exception ex) { so.Kiem("C xuất Excel", false, ex.GetType().Name + ": " + ex.Message); }
                    try { ChupCuaSo(app, doc, so, kqView, view); }
                    catch (Exception ex) { so.Kiem("D cửa sổ KL", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                }
                try { HatGiongChon(doc, so, view); }
                catch (Exception ex) { so.Kiem("E phần chọn", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                try { ThungRac(so); }
                catch (Exception ex) { so.Kiem("F ổ không có Thùng rác", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
            }
            catch (Exception ex) { so.Kiem("bốc KL", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
            finally { BocKLOngGio.CaViewThu = null; }
            tep = so.Ghi();
            return so;
        }

        static BoundingBoxXYZ HopOng(Document doc, View view)
        {
            double x1 = double.MinValue, y0 = double.MaxValue;
            foreach (var e in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)))
            {
                var bb = e.get_BoundingBox(null);
                if (bb == null) continue;
                x1 = Math.Max(x1, bb.Max.X);
                y0 = Math.Min(y0, bb.Min.Y);
            }
            return x1 == double.MinValue ? null : new BoundingBoxXYZ { Min = new XYZ(0, y0, 0), Max = new XYZ(x1, 0, 0) };
        }

        static Connector DauGan(MEPCurve o, XYZ p)
        {
            Connector tot = null;
            double kc = double.MaxValue;
            foreach (Connector c in o.ConnectorManager.Connectors)
            {
                if (c.ConnectorType != ConnectorType.End) continue;
                double d = c.Origin.DistanceTo(p);
                if (d < kc) { kc = d; tot = c; }
            }
            return tot;
        }

        static double DaiDauNoi(Duct d)
        {
            var e = d.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToList();
            return e.Count == 2 ? e[0].Origin.DistanceTo(e[1].Origin) / MM : 0;
        }

        // =============== A. mạng dựng giả ===============

        static void MangGia(UIApplication app, Document doc, SoThu so, ViewPlan view, BoundingBoxXYZ hop)
        {
            var mau = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)).Cast<Duct>()
                .FirstOrDefault(d => d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM) != null && d.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() != ElementId.InvalidElementId);
            if (mau == null) { so.Bo("A mạng dựng giả", "view không có ống chữ nhật mẫu"); return; }
            var lv = view.GenLevel;
            double x0 = (hop?.Max.X ?? 0) + 150000 * MM, y0 = hop?.Min.Y ?? 0, z = lv.ProjectElevation + 3000 * MM;
            var he = mau.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM).AsElementId();
            Duct a1, a2, a3, b, nhanh;
            FamilyInstance cut, tap;
            using (var t = new Transaction(doc, "HT2 thử bốc KL: mạng giả"))
            {
                t.Start();
                var p0 = new XYZ(x0, y0, z);
                var p1 = p0 + new XYZ(3330 * MM, 0, 0);
                var p2 = p1 + new XYZ(0, 2000 * MM, 0);
                a1 = Duct.Create(doc, he, mau.GetTypeId(), lv.Id, p0, p1);
                b = Duct.Create(doc, he, mau.GetTypeId(), lv.Id, p1, p2);
                foreach (var o in new[] { a1, b })
                {
                    o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(1000 * MM);
                    o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(500 * MM);
                }
                doc.Regenerate();
                cut = doc.Create.NewElbowFitting(DauGan(a1, p1), DauGan(b, p1));
                doc.Regenerate();
                // chia ống chính thành 3 đốt bằng mặt bích tại 1110 / 2220 từ đầu
                var m1 = p0 + new XYZ(1110 * MM, 0, 0);
                a2 = (Duct)doc.GetElement(MechanicalUtils.BreakCurve(doc, a1.Id, m1));
                doc.Create.NewUnionFitting(DauGan(a1, m1), DauGan(a2, m1));
                doc.Regenerate();
                var m2 = p0 + new XYZ(2220 * MM, 0, 0);
                var dTai = new[] { a1, a2 }.First(d => ((LocationCurve)d.Location).Curve.Distance(m2) < 1 * MM);
                a3 = (Duct)doc.GetElement(MechanicalUtils.BreakCurve(doc, dTai.Id, m2));
                doc.Create.NewUnionFitting(DauGan(dTai, m2), DauGan(a3, m2));
                doc.Regenerate();
                // tap 400x300 bên hông −Y của ống chính tại x = 555 (đốt đầu), ống nhánh dài 1200 theo −Y
                var mat = p0 + new XYZ(555 * MM, -500 * MM, 0);
                nhanh = Duct.Create(doc, he, mau.GetTypeId(), lv.Id, mat - new XYZ(0, 1200 * MM, 0), mat);
                nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(400 * MM);
                nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(300 * MM);
                doc.Regenerate();
                var chuTap = new[] { a1, a2, a3 }.First(d => ((LocationCurve)d.Location).Curve.Distance(mat + new XYZ(0, 500 * MM, 0)) < 1 * MM);
                tap = doc.Create.NewTakeoffFitting(DauGan(nhanh, mat), chuTap);
                t.Commit();
            }
            var ongChinh = new[] { a1, a2, a3 }.OrderBy(d => ((LocationCurve)d.Location).Curve.GetEndPoint(0).X + ((LocationCurve)d.Location).Curve.GetEndPoint(1).X).ToList();
            so.GhiChu("A: dựng ống chính 1000x500 (3 đốt: " + string.Join(" / ", ongChinh.Select(d => Math.Round(DaiDauNoi(d)))) + ") · cút " + cut.Symbol.FamilyName
                + " · ống sau cút " + Math.Round(DaiDauNoi(b)) + " · tap " + tap.Symbol.FamilyName + " · ống nhánh " + Math.Round(DaiDauNoi(nhanh)));

            // chạy lệnh như anh: chọn 1 ống của mạng → bốc trọn mạng
            app.ActiveUIDocument.Selection.SetElementIds(new List<ElementId> { a2.Id });
            BocKLOngGio.CaViewThu = false;
            new BocKLOngGio().ChayTuBoThu(app);
            BocKLOngGio.CaViewThu = null;
            var kq = BocKLOngGio.KetQuaThu;
            var bc = Runner.LanTruoc;
            so.Kiem("A: lệnh chạy, không lỗi tool", kq != null && bc != null && bc.LoiTool.Count == 0 && !bc.DaHuy, bc?.TomTat() + " " + string.Join(" | ", bc?.LoiTool ?? new List<string>()));
            if (kq == null) return;
            var muc = kq.Muc.FirstOrDefault();
            so.Kiem("A: một mục", kq.Muc.Count == 1, kq.Muc.Count + " mục");
            if (muc == null) return;
            GhiMuc(so, muc, "A");
            string tenHe = mau.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();
            so.GhiChu("A: tên mục \"" + muc.Ten + "\" (hệ ống mẫu \"" + tenHe + "\")");

            // số tính ĐỘC LẬP từ đầu nối Revit
            var tc = new TuyChonKL();
            var mong = new List<string>();
            foreach (var d in ongChinh) mong.Add("Ống thẳng 1000x500/L" + MoTaKL.So(LuatKL.JDot(DaiDauNoi(d), 1110, tc.MocChuan)));
            var cks = cut.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToList();
            double rTam = LuatKL.BanKinhTam(new HT2.Core.HinhHoc.Diem3(cks[0].Origin.X / MM, cks[0].Origin.Y / MM, cks[0].Origin.Z / MM),
                new HT2.Core.HinhHoc.Diem3(cks[0].CoordinateSystem.BasisZ.X, cks[0].CoordinateSystem.BasisZ.Y, cks[0].CoordinateSystem.BasisZ.Z),
                new HT2.Core.HinhHoc.Diem3(cks[1].Origin.X / MM, cks[1].Origin.Y / MM, cks[1].Origin.Z / MM),
                new HT2.Core.HinhHoc.Diem3(cks[1].CoordinateSystem.BasisZ.X, cks[1].CoordinateSystem.BasisZ.Y, cks[1].CoordinateSystem.BasisZ.Z));
            mong.Add("Cút 90 độ 1000x500/R" + MoTaKL.So(Math.Round(rTam - 500, MidpointRounding.AwayFromZero)));
            mong.Add("Ống thẳng 1000x500/L" + MoTaKL.So(LuatKL.JDot(DaiDauNoi(b), 1110, tc.MocChuan)));
            var tapNhanh = tap.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToList();
            var cNhanh = tapNhanh.OrderBy(c => c.Origin.DistanceTo(((LocationCurve)nhanh.Location).Curve.GetEndPoint(1))).First();
            var cChinh = tapNhanh.First(c => c != cNhanh);
            double co = Math.Abs((cNhanh.Origin - cChinh.Origin).DotProduct(cNhanh.CoordinateSystem.BasisZ)) / MM;
            double jTap = LuatKL.JTap(co, out _, out _);
            mong.Add("Chân rẽ 600x300/400x300/L" + MoTaKL.So(jTap));
            mong.Add("Ống thẳng 400x300/L" + MoTaKL.So(LuatKL.JDot(DaiDauNoi(nhanh), 1110, tc.MocChuan)));
            var co_ = muc.Dong.Select(d => d.MoTa).ToList();
            so.Kiem("A: đúng thứ tự + số (trục 3 đốt → cút → ống → khối nhánh G1 → ống nhánh)", co_.SequenceEqual(mong),
                "có [" + string.Join(" | ", co_) + "] / cần [" + string.Join(" | ", mong) + "] · cổ tap đo " + Math.Round(co, 1));
            so.Kiem("A: cấp 1 = trục, cấp 2 = nhánh", muc.Dong.Select(d => d.Cap).SequenceEqual(new[] { 1, 1, 1, 1, 1, 2, 2 }), string.Join(",", muc.Dong.Select(d => d.Cap)));
            so.Kiem("A: dòng bấm tới đúng phần tử", muc.Dong[3].Ids.Contains(Compat.Id(cut.Id)) && muc.Dong[5].Ids.Contains(Compat.Id(tap.Id)) && muc.Dong[6].Ids.Contains(Compat.Id(nhanh.Id)),
                string.Join(" | ", muc.Dong.Select(d => string.Join(",", d.Ids))));

            // A2 — CỔ DỪNG SÁT MẶT ỐNG (không nối — cách vẽ anh đã chốt) ở chế độ CHỌN (soát 23/11): chọn ống chính phải ra cả cổ + G1 L200;
            // chọn cổ phải ra cả mạng chính
            Duct co2;
            using (var t = new Transaction(doc, "HT2 thử bốc KL: cổ dừng sát mặt ống"))
            {
                t.Start();
                // giữa đốt 2 (1110..2218), mặt +Y — đốt 3 chỉ còn ~109 vì cút 90 ăn vào (thử 23/11: đặt ở 2775 là cạnh cút, không phải ống thẳng)
                var mat2 = new XYZ(x0 + 1665 * MM, y0 + 500 * MM, z);
                co2 = Duct.Create(doc, he, mau.GetTypeId(), lv.Id, mat2, mat2 + new XYZ(0, 1110 * MM, 0));
                co2.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(400 * MM);
                co2.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(300 * MM);
                t.Commit();
            }
            try
            {
                foreach (var (chonId, nhan) in new[] { (a2.Id, "chọn ống chính"), (co2.Id, "chọn cổ") })
                {
                    app.ActiveUIDocument.Selection.SetElementIds(new List<ElementId> { chonId });
                    BocKLOngGio.CaViewThu = false;
                    new BocKLOngGio().ChayTuBoThu(app);
                    BocKLOngGio.CaViewThu = null;
                    var k2 = BocKLOngGio.KetQuaThu;
                    var dong2 = k2?.Muc.SelectMany(m => m.Dong).ToList() ?? new List<DongKL>();
                    long idCo = Compat.Id(co2.Id);
                    var dCo = dong2.FirstOrDefault(d => d.Ma == "T" && d.Ids.Contains(idCo));
                    var dG1 = dong2.FirstOrDefault(d => d.Ma == "G1" && d.Ids.Contains(idCo));
                    bool coChinh = dong2.Any(d => d.Ids.Contains(Compat.Id(a1.Id))) && dong2.Any(d => d.Ids.Contains(Compat.Id(a2.Id)));
                    so.Kiem("A2 (" + nhan + "): cổ dừng sát mặt ống ra \"Ống thẳng 400x300/L910\" + G1 L200, đủ ống chính, 1 mục",
                        k2 != null && k2.Muc.Count == 1 && dCo?.MoTa == "Ống thẳng 400x300/L910" && dG1 != null && dG1.J == 200 && coChinh,
                        (k2?.Muc.Count ?? 0) + " mục · cổ: " + (dCo?.MoTa ?? "không có") + " · G1: " + (dG1?.MoTa ?? "không có") + " · đủ ống chính: " + coChinh);
                }

                // A2' (soát 23/11 #20) — tìm cổ nối ảo: mỗi ứng viên đọc NHIỀU NHẤT 1 lần (trước đây mỗi vòng đọc lại cả hộp bao mạng), tìm đủ cổ,
                // tự dừng không chạm trần; ghi số vòng / ứng viên / ms
                DocMangKL.UngVienDocThu = new List<long>();
                try
                {
                    var swNoi = Stopwatch.StartNew();
                    var nutChon = DocMangKL.Doc(doc, new List<Element> { a2 }, null, out var tk);
                    swNoi.Stop();
                    var daDocUv = DocMangKL.UngVienDocThu;
                    long idCo2 = Compat.Id(co2.Id);
                    so.Kiem("A2': tìm cổ nối ảo — mỗi ứng viên đọc ≤ 1 lần, đủ cổ, tự dừng",
                        daDocUv.Count == daDocUv.Distinct().Count() && nutChon.Any(n => n.Id == idCo2) && !tk.ChamTran,
                        tk.SoVong + " vòng · " + tk.SoUngVien + " ứng viên · " + daDocUv.Count + " lần đọc (" + daDocUv.Distinct().Count() + " phần tử) · "
                        + swNoi.ElapsedMilliseconds + " ms");
                }
                finally { DocMangKL.UngVienDocThu = null; }
            }
            finally
            {
                BocKLOngGio.CaViewThu = null;
                using (var t = new Transaction(doc, "HT2 thử bốc KL: xoá cổ thử"))
                {
                    t.Start();
                    doc.Delete(co2.Id);
                    t.Commit();
                }
            }
        }

        // =============== B. cả view thật ===============

        static KetQuaKL CaView(UIApplication app, Document doc, SoThu so, ViewPlan view)
        {
            app.ActiveUIDocument.Selection.SetElementIds(new List<ElementId>());
            BocKLOngGio.CaViewThu = true;
            var sw = Stopwatch.StartNew();
            new BocKLOngGio().ChayTuBoThu(app);
            sw.Stop();
            BocKLOngGio.CaViewThu = null;
            var kq = BocKLOngGio.KetQuaThu;
            var nut = BocKLOngGio.NutThu;
            var bc = Runner.LanTruoc;
            so.GhiChu("B: " + bc?.TomTat() + " · " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s · " + kq?.Muc.Count + " mục · " + kq?.SoDong + " dòng · " + kq?.SoCanKiem + " cần kiểm · đo giờ: "
                + string.Join(", ", bc?.ThongTin ?? new List<string>()));
            so.Kiem("B: lệnh chạy, không lỗi tool", kq != null && bc != null && bc.LoiTool.Count == 0 && !bc.DaHuy, bc?.TomTat() + " " + string.Join(" | ", bc?.LoiTool ?? new List<string>()));
            so.Kiem("B: cả view ≤ 15 s", sw.Elapsed.TotalSeconds <= 15, sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
            if (kq == null || nut == null) return null;

            // phủ đủ: mỗi ống đúng 1 dòng (không tính dòng gom), mỗi phụ kiện có dòng (kể cả gom G3)
            var demOng = new Dictionary<long, int>();
            var coDong = new HashSet<long>();
            foreach (var d in kq.Muc.SelectMany(m => m.Dong))
            {
                foreach (var id in d.Ids) coDong.Add(id);
                if (d.Gom) continue;
                foreach (var id in d.Ids.Distinct()) demOng[id] = (demOng.TryGetValue(id, out var c) ? c : 0) + 1;
            }
            var ong = nut.Where(n => n.Loai == LoaiNutKL.Ong).ToList();
            var thieu = ong.Where(n => !coDong.Contains(n.Id)).ToList();
            var lap = ong.Where(n => demOng.TryGetValue(n.Id, out var c) && c > 1).ToList();
            so.Kiem("B: mọi ống trong view có đúng 1 dòng", thieu.Count == 0 && lap.Count == 0,
                ong.Count + " ống · thiếu " + thieu.Count + " (" + string.Join(",", thieu.Take(8).Select(n => n.Id)) + ") · lặp " + lap.Count + " (" + string.Join(",", lap.Take(8).Select(n => n.Id)) + ")");
            var loaiPk = new[] { LoaiNutKL.Cut, LoaiNutKL.Con, LoaiNutKL.Tap, LoaiNutKL.Te, LoaiNutKL.Thap, LoaiNutKL.Chac, LoaiNutKL.LechTam, LoaiNutKL.PhuKienKhac };
            var pk = nut.Where(n => loaiPk.Contains(n.Loai)).ToList();
            var pkThieu = pk.Where(n => !coDong.Contains(n.Id)).ToList();
            so.Kiem("B: mọi phụ kiện (cút / côn / tap / tê / khúc lệch) có dòng", pkThieu.Count == 0,
                pk.Count + " phụ kiện · thiếu " + pkThieu.Count + " (" + string.Join(", ", pkThieu.Take(8).Select(n => n.Loai + " " + n.Id + " " + n.Ho)) + ")");
            // thứ tự 2 cấp trong từng mục: dòng trục (cấp 1, không gom) đứng trước mọi dòng nhánh; gom ở cuối
            var saiThuTu = new List<string>();
            foreach (var m in kq.Muc)
            {
                int cuoiTruc = m.Dong.FindLastIndex(d => d.Cap == 1 && !d.Gom), dauNhanh = m.Dong.FindIndex(d => d.Cap == 2), dauGom = m.Dong.FindIndex(d => d.Gom);
                if (dauNhanh >= 0 && cuoiTruc > dauNhanh) saiThuTu.Add(m.Ten + ": trục sau nhánh");
                if (dauGom >= 0 && m.Dong.Skip(dauGom).Any(d => !d.Gom)) saiThuTu.Add(m.Ten + ": gom không ở cuối");
                if (m.Dong.Select((d, i) => d.Stt == i + 1).Any(x => !x)) saiThuTu.Add(m.Ten + ": STT không liên tục");
            }
            so.Kiem("B: trục chính trước khối nhánh, gom cuối mục, STT liên tục", saiThuTu.Count == 0, string.Join(" | ", saiThuTu.Take(6)));
            try { SoatDocLap(doc, so, view, kq); }
            catch (Exception ex) { so.Kiem("B độc lập", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
            // ghi danh sách để soát
            var tepDs = Path.Combine(ThuApp.GocTam, "boc_kl_" + view.Name.Replace(' ', '_') + "_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".txt");
            var sb = new StringBuilder();
            foreach (var m in kq.Muc)
            {
                sb.AppendLine("=== " + m.Ten + " (" + m.Dong.Count + " dòng)");
                foreach (var d in m.Dong)
                    sb.AppendLine(d.Stt + "\t" + d.Ma + "\t" + d.MoTa + "\tN" + MoTaKL.So(d.N) + "\tcap" + d.Cap + "/k" + d.Khoi + (d.T != null ? "\tT=" + d.T : "") + (d.R != null ? "\tR=" + d.R : "")
                        + (d.U != null ? "\tU=" + d.U : "") + (d.CanKiem != null ? "\tCK=" + d.CanKiem : "") + "\t#" + string.Join(",", d.Ids));
            }
            Directory.CreateDirectory(ThuApp.GocTam);
            File.WriteAllText(tepDs, sb.ToString(), new UTF8Encoding(true));
            so.GhiChu("B: danh sách → " + tepDs);
            // tóm tắt lý do cần kiểm
            foreach (var g in kq.Muc.SelectMany(m => m.Dong).Where(d => d.CanKiem != null).GroupBy(d => d.CanKiem.Split(';')[0].Trim()).OrderByDescending(g => g.Count()).Take(15))
                so.GhiChu("   cần kiểm ×" + g.Count() + ": " + g.Key);
            foreach (var g in kq.Muc.SelectMany(m => m.Dong).GroupBy(d => d.Ma).OrderByDescending(g => g.Count()))
                so.GhiChu("   mã " + g.Key + " ×" + g.Count());
            return kq;
        }

        // =============== B'. SOÁT ĐỘC LẬP — đọc thẳng Revit (bộ lọc riêng + tham số + đường tâm), KHÔNG qua mạng đầu nối của lệnh ===============

        static double R0(double x) => Math.Round(x, MidpointRounding.AwayFromZero);

        static void SoatDocLap(Document doc, SoThu so, ViewPlan view, KetQuaKL kq)
        {
            var tc = BocKLOngGio.TuyChon(doc, out _);
            var dongCua = new Dictionary<long, List<DongKL>>();
            foreach (var d in kq.Muc.SelectMany(m => m.Dong))
                foreach (var id in d.Ids.Distinct())
                {
                    if (!dongCua.TryGetValue(id, out var ds)) dongCua[id] = ds = new List<DongKL>();
                    ds.Add(d);
                }

            // 1) mọi ống cứng thấy trong view — bộ lọc riêng của bộ thử
            var ongs = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)).Cast<Duct>().ToList();
            var thieu = new List<long>();
            var lap = new List<long>();
            foreach (var o in ongs)
            {
                long id = Compat.Id(o.Id);
                int c = dongCua.TryGetValue(id, out var ds) ? ds.Count(x => !x.Gom) : 0;
                // cổ tròn ngắn dừng sát mặt ống tính TRONG G3 (QĐ D++ ý 5): chỉ có mặt ở dòng G3 gom — đủ, không phải thiếu (soát 23/11 #12)
                if (c == 0 && ds != null && ds.Any(x => x.Gom && x.Ma == "G3")) continue;
                if (c == 0) thieu.Add(id);
                else if (c > 1) lap.Add(id);
            }
            so.Kiem("B độc lập: mọi ống cứng trong view (bộ lọc riêng) có đúng 1 dòng", ongs.Count > 0 && thieu.Count == 0 && lap.Count == 0,
                ongs.Count + " ống · thiếu " + thieu.Count + " (" + string.Join(",", thieu.Take(8)) + ") · lặp " + lap.Count + " (" + string.Join(",", lap.Take(8)) + ")");

            // 2) mọi phụ kiện ống gió thấy trong view (trừ mặt bích nối / nắp bịt — gộp vào ống) có dòng
            var pkThieu = new List<string>();
            int soPk = 0;
            foreach (var e in new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType())
            {
                var fi = e as FamilyInstance;
                var pt = (fi?.MEPModel as MechanicalFitting)?.PartType;
                if (pt == PartType.Union || pt == PartType.Cap) continue;
                soPk++;
                if (!dongCua.ContainsKey(Compat.Id(e.Id))) pkThieu.Add(pt + " " + Compat.Id(e.Id) + " " + fi?.Symbol?.FamilyName);
            }
            so.Kiem("B độc lập: mọi phụ kiện ống gió trong view (trừ bích nối / nắp bịt) có dòng", pkThieu.Count == 0,
                soPk + " phụ kiện · thiếu " + pkThieu.Count + " (" + string.Join(" | ", pkThieu.Take(6)) + ")");

            // 3) từng dòng ống thẳng: cỡ = tham số Revit, J = luật làm tròn trên CHIỀU DÀI ĐƯỜNG TÂM Revit, cột R ⇔ có bảo ôn / lót
            var saiCo = new List<string>();
            var saiJ = new List<string>();
            var saiR = new List<string>();
            int soDong = 0, trongZet = 0, trongG3 = 0;
            double tongL = 0, tongJ = 0;
            foreach (var o in ongs)
            {
                long id = Compat.Id(o.Id);
                if (!dongCua.TryGetValue(id, out var ds)) continue;
                var d = ds.FirstOrDefault(x => !x.Gom && x.Ids.Count == 1 && (x.Ma == "T" || x.Ma == "B" || x.Ma == "D"));
                if (d == null && ds.All(x => x.Gom && x.Ma == "G3")) { trongG3++; continue; }   // cổ tròn ngắn tính trong G3
                if (d == null) { trongZet++; continue; }   // ống nằm trong dòng Zét / dòng "?" / G1 (van lắp thẳng gót) — không phải dòng ống thẳng
                soDong++;
                double L = ((LocationCurve)o.Location).Curve.Length / MM;
                tongL += L;
                tongJ += d.J ?? 0;
                var hinh = (doc.GetElement(o.GetTypeId()) as DuctType)?.Shape;
                string ghi = id + " [" + d.Ma + "] " + d.MoTa;
                double? lMax = null;
                if (hinh == ConnectorProfileType.Round)
                {
                    double dk = R0(o.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM).AsDouble() / MM);
                    if (d.Ma != "D" || d.K != dk) saiCo.Add(ghi + " ≠ Ø" + dk);
                    lMax = tc.DaiDotOngTron;
                }
                else if (hinh == ConnectorProfileType.Rectangular)
                {
                    double w = o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).AsDouble() / MM, h = o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).AsDouble() / MM;
                    if (d.Ma == "D" || d.D != R0(w) || d.E != R0(h)) saiCo.Add(ghi + " ≠ " + R0(w) + "x" + R0(h));
                    lMax = tc.DaiDotTheoCanh?.Invoke(Math.Max(w, h));
                }
                double j = d.J ?? double.NaN, lech = j - L;
                string u = d.U ?? "";
                bool dat;
                if (d.SoMiengAo > 0)
                {
                    // ống cổ dừng sát mặt ống / hộp: trừ MỖI miệng (chữ nhật G1 200, tròn G3 150) + phần vẽ lấn (≤ nối ảo tối đa mỗi đầu) — số miệng lấy
                    // từ DongKL.SoMiengAo, không dò chữ U (soát 23/11 #12, #13: ống 2 đầu cổ trừ 2 miệng; cổ tròn trừ 150 miệng G3)
                    double mieng = d.Ma == "D" ? tc.JG3Mm : tc.JTapAoMm, x = j - (L - d.SoMiengAo * mieng);
                    dat = x >= -(d.SoMiengAo * tc.NoiAoToiDaMm + 5.5) && x <= 5.5;
                }
                else if (u.Contains("Ống bù")) dat = lech > -10 && lech <= 0.5 && j % 10 == 0;
                else dat = j == LuatKL.JDot(L, lMax, tc.MocChuan) && Math.Abs(lech) <= 10.5;
                if (!dat) saiJ.Add(ghi + " · Revit L=" + L.ToString("0.#", CultureInfo.InvariantCulture));
                bool coBoc = InsulationLiningBase.GetInsulationIds(doc, o.Id).Count > 0 || InsulationLiningBase.GetLiningIds(doc, o.Id).Count > 0;
                if (coBoc != (d.R != null)) saiR.Add(ghi + " · R=" + (d.R ?? "trống") + " · Revit " + (coBoc ? "có" : "không") + " lớp bọc");
            }
            so.GhiChu("B độc lập: " + soDong + " dòng ống thẳng soát với Revit (" + trongZet + " ống nằm trong dòng Zét / ? / G1, " + trongG3 + " cổ tròn ngắn trong G3) · Σ L Revit " + (tongL / 1000).ToString("0.000", CultureInfo.InvariantCulture)
                + " m · Σ J " + (tongJ / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " m");
            so.Kiem("B độc lập: cỡ ống thẳng = tham số Revit (rộng × cao / Ø)", soDong > 0 && saiCo.Count == 0, saiCo.Count + " sai · " + string.Join(" | ", saiCo.Take(6)));
            so.Kiem("B độc lập: J ống thẳng = luật làm tròn trên chiều dài đường tâm Revit", soDong > 0 && saiJ.Count == 0, saiJ.Count + " sai · " + string.Join(" | ", saiJ.Take(6)));
            so.Kiem("B độc lập: cột R có ⇔ ống có bảo ôn / lớp lót trong Revit", saiR.Count == 0, saiR.Count + " sai · " + string.Join(" | ", saiR.Take(6)));

            // 4) cút: tổng góc các dòng của MỘT cút = tham số góc của family (nếu family có); cỡ dòng = cỡ đầu nối thật của cút (đọc thẳng Connector)
            var saiGoc = new List<string>();
            var saiCoCut = new List<string>();
            int soCut = 0, coThamSoGoc = 0;
            foreach (var e in new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType())
            {
                var mf = (e as FamilyInstance)?.MEPModel as MechanicalFitting;
                if (mf == null || mf.PartType != PartType.Elbow) continue;
                long id = Compat.Id(e.Id);
                if (!dongCua.TryGetValue(id, out var ds)) continue;
                var dc = ds.Where(x => x.Ma == "C" || x.Ma == "C1" || x.Ma == "D1").ToList();
                if (dc.Count == 0) continue;   // cút nằm trong dòng Zét
                soCut++;
                var pa = e.LookupParameter("Angle") ?? e.LookupParameter("Góc");
                if (pa != null && pa.StorageType == StorageType.Double && pa.HasValue)
                {
                    coThamSoGoc++;
                    double gocFam = R0(pa.AsDouble() * 180 / Math.PI), gocDong = dc.Sum(x => x.L ?? 0);
                    if (Math.Abs(gocFam - gocDong) > 0.5) saiGoc.Add(id + " " + dc[0].MoTa + (dc.Count > 1 ? " ×" + dc.Count : "") + " · family góc " + gocFam);
                }
                var coThat = new List<string>();
                foreach (Connector c in mf.ConnectorManager.Connectors)
                {
                    if (c.ConnectorType != ConnectorType.End) continue;
                    if (c.Shape == ConnectorProfileType.Rectangular) coThat.Add(R0(Math.Min(c.Width, c.Height) / MM) + "|" + R0(Math.Max(c.Width, c.Height) / MM));
                    else if (c.Shape == ConnectorProfileType.Round) coThat.Add("Ø" + R0(c.Radius * 2 / MM));
                }
                foreach (var x in dc)
                {
                    string k = x.Ma == "D1" ? "Ø" + R0((x.D ?? 0) + 5) : R0(Math.Min(x.D ?? 0, x.E ?? 0)) + "|" + R0(Math.Max(x.D ?? 0, x.E ?? 0));
                    if (!coThat.Contains(k)) saiCoCut.Add(id + " " + x.MoTa + " · đầu nối " + string.Join(",", coThat));
                }
            }
            so.GhiChu("B độc lập: " + soCut + " cút có dòng riêng, " + coThamSoGoc + " cút family có tham số góc");
            so.Kiem("B độc lập: góc cút (cộng các dòng của 1 cút) = tham số góc family", soCut > 0 && saiGoc.Count == 0, saiGoc.Count + " sai · " + string.Join(" | ", saiGoc.Take(6)));
            so.Kiem("B độc lập: cỡ dòng cút = cỡ đầu nối thật của cút", soCut > 0 && saiCoCut.Count == 0, saiCoCut.Count + " sai · " + string.Join(" | ", saiCoCut.Take(6)));
        }

        static void GhiMuc(SoThu so, MucKL m, string nhan)
        {
            so.GhiChu(nhan + ": mục \"" + m.Ten + "\"");
            foreach (var d in m.Dong) so.GhiChu("   " + d.Stt + ". [" + d.Ma + "] " + d.MoTa + " · cấp " + d.Cap + (d.CanKiem != null ? " · CK " + d.CanKiem : "") + (d.U != null ? " · U " + d.U : ""));
        }

        // =============== D. cửa sổ KL (chụp ảnh để soát giao diện) ===============

        static void ChupCuaSo(UIApplication app, Document doc, SoThu so, KetQuaKL kq, ViewPlan view)
        {
            // thư mục cài đặt TẠM: chưa có chỗ lưu → mở mặc định; lưu chỗ khi đóng không đụng cài đặt anh
            var cu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
            var tam = Path.Combine(ThuApp.GocTam, "cai_dat_cua_so_kl_" + DateTime.Now.ToString("HHmmss_fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(tam);
            Environment.SetEnvironmentVariable("HT2_CAI_DAT", tam);
            TiLeGiaoDien.QuenDaDoc();
            try
            {
                var tc = BocKLOngGio.TuyChon(doc, out var tuyChon);
                CuaSoKL.Hien(app, doc, kq, BocKLOngGio.NutThu, tc, tuyChon, "Cả view \"" + view.Name + "\"", view.Id, new List<long>());
                var w = CuaSoKL.DangMo;
                so.Kiem("D: cửa sổ KL mở được", w != null && w.IsVisible, w == null ? "không có cửa sổ" : "IsVisible " + w.IsVisible);
                if (w == null) return;
                ChoGiaoDien(w, 300);
                // anh 23/11 "bản quá to bấm tích thì bị che hết": mặc định dải dưới màn có Revit
                var vung = ViTriCuaSo.VungLamViec(w, app.MainWindowHandle);
                var mong = CuaSoKL.DaiDuoi(vung);
                bool duoi = Math.Abs(w.Left - mong.Left) <= 2 && Math.Abs(w.Top - mong.Top) <= 2 && Math.Abs(w.ActualWidth - mong.Width) <= 2 && Math.Abs(w.ActualHeight - mong.Height) <= 2;
                so.Kiem("D: mặc định dải dưới màn có Revit (rộng hết, cao 46 %), không che nửa trên",
                    duoi, w.Left.ToString("0") + "," + w.Top.ToString("0") + " " + w.ActualWidth.ToString("0") + "×" + w.ActualHeight.ToString("0")
                          + " / cần " + mong.Left.ToString("0") + "," + mong.Top.ToString("0") + " " + mong.Width.ToString("0") + "×" + mong.Height.ToString("0"));
                var anh = Path.Combine(ThuApp.GocTam, "anh");
                Directory.CreateDirectory(anh);
                var tep = Path.Combine(anh, "cua_so_kl_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".png");
                GiaoDien.ChupAnh(w, tep, 1.0, 900);
                so.GhiChu("D: ảnh cửa sổ → " + tep + " · " + Math.Round(w.ActualWidth) + "×" + Math.Round(w.ActualHeight));

                // bấm dòng → phần tử phải hiện ở phần ô nhìn KHÔNG bị danh sách che
                var dongOng = kq.Muc.SelectMany(m => m.Dong).Where(d => d.Ma == "T" && d.Ids.Count == 1).Skip(10).FirstOrDefault();
                if (dongOng != null)
                {
                    var che = w.VungCheThu;
                    var bao = ChonPhanTu.ChonVaZoom(app.ActiveUIDocument, doc, dongOng.Ids.ToList(), che);
                    var uiv = app.ActiveUIDocument.GetOpenUIViews().FirstOrDefault(u => u.ViewId == view.Id);
                    var el = doc.GetElement(Compat.Id(dongOng.Ids[0]));
                    var bb = el?.get_BoundingBox(view);
                    if (uiv != null && bb != null && che != null)
                    {
                        var r = uiv.GetWindowRectangle();
                        var z = uiv.GetZoomCorners();
                        XYZ phai = view.RightDirection, len = view.UpDirection, c = (bb.Min + bb.Max) / 2;
                        double zu0 = Math.Min(z[0].DotProduct(phai), z[1].DotProduct(phai)), zu1 = Math.Max(z[0].DotProduct(phai), z[1].DotProduct(phai));
                        double zv0 = Math.Min(z[0].DotProduct(len), z[1].DotProduct(len)), zv1 = Math.Max(z[0].DotProduct(len), z[1].DotProduct(len));
                        double px = r.Left + (c.DotProduct(phai) - zu0) / (zu1 - zu0) * (r.Right - r.Left);
                        double py = r.Top + (zv1 - c.DotProduct(len)) / (zv1 - zv0) * (r.Bottom - r.Top);
                        bool trongView = px >= r.Left && px <= r.Right && py >= r.Top && py <= r.Bottom;
                        bool biChe = px >= che[0] && px <= che[2] && py >= che[1] && py <= che[3];
                        bool coChe = Math.Max(r.Left, che[0]) < Math.Min(r.Right, che[2]) && Math.Max(r.Top, che[1]) < Math.Min(r.Bottom, che[3]);
                        so.Kiem("D: bấm dòng → phần tử hiện ở phần màn KHÔNG bị danh sách che", trongView && !biChe,
                            "tâm ống (" + px.ToString("0") + "," + py.ToString("0") + ") · ô nhìn " + r.Left + "," + r.Top + "–" + r.Right + "," + r.Bottom
                            + " · danh sách che " + che[0] + "," + che[1] + "–" + che[2] + "," + che[3] + (coChe ? "" : " (không che ô nhìn)") + " · " + bao);
                    }
                    else so.Bo("D: zoom tránh che", "không đo được ô nhìn / hộp bao");
                }

                // nhớ chỗ: dời + đổi cỡ rồi đóng → mở lại đúng chỗ đó
                w.Left = vung.Left + 40; w.Top = vung.Top + 60;
                w.Width = Math.Min(900, vung.Width - 80); w.Height = Math.Min(520, vung.Height - 120);
                ChoGiaoDien(w, 250);
                double l = w.Left, t = w.Top, ww = w.ActualWidth, hh = w.ActualHeight;
                w.Close();
                CuaSoKL.Hien(app, doc, kq, BocKLOngGio.NutThu, tc, tuyChon, "Cả view \"" + view.Name + "\"", view.Id, new List<long>());
                var w2 = CuaSoKL.DangMo;
                if (w2 != null)
                {
                    ChoGiaoDien(w2, 300);
                    bool nho = Math.Abs(w2.Left - l) <= 2 && Math.Abs(w2.Top - t) <= 2 && Math.Abs(w2.ActualWidth - ww) <= 2 && Math.Abs(w2.ActualHeight - hh) <= 2;
                    so.Kiem("D: mở lại đúng chỗ + cỡ anh đặt lần trước", nho,
                        w2.Left.ToString("0") + "," + w2.Top.ToString("0") + " " + w2.ActualWidth.ToString("0") + "×" + w2.ActualHeight.ToString("0")
                        + " / đã đặt " + l.ToString("0") + "," + t.ToString("0") + " " + ww.ToString("0") + "×" + hh.ToString("0"));
                    w2.Close();
                }

                // chỗ + cỡ nhớ CAO HƠN vùng làm việc màn này (lưu khi Revit ở màn cao hơn): mở lại giữ đúng cỡ — cửa sổ lớn không chốt MaxHeight theo
                // màn lúc mở (soát 23/11 #24: trước đây kẹp còn đúng vùng, LuuViTri lưu luôn cỡ đã kẹp; sang màn cao hơn phóng to bị lùn).
                // +40 DIP (không +150 như đề xuất): vẫn dưới cỡ tối đa Windows cho phép trên màn đơn (vùng + taskbar), khỏi bị hệ thống kẹp
                double caoNho = vung.Height + 40;
                CaiDat.Luu(CuaSoKL.KhoaViTri, new ViTriCuaSoKL { Trai = vung.Left + 40, Tren = vung.Top + 20, Rong = Math.Min(900, vung.Width - 80), Cao = caoNho }, null, false);
                CuaSoKL.Hien(app, doc, kq, BocKLOngGio.NutThu, tc, tuyChon, "Cả view \"" + view.Name + "\"", view.Id, new List<long>());
                var w3 = CuaSoKL.DangMo;
                if (w3 != null)
                {
                    ChoGiaoDien(w3, 300);
                    so.Kiem("D: cửa sổ lớn không chốt cao tối đa theo màn lúc mở — cỡ nhớ cao hơn vùng làm việc giữ đúng",
                        double.IsPositiveInfinity(w3.MaxHeight) && Math.Abs(w3.ActualHeight - caoNho) <= 2,
                        "MaxHeight " + w3.MaxHeight.ToString("0") + " · cao " + w3.ActualHeight.ToString("0") + " / nhớ " + caoNho.ToString("0") + " · vùng " + vung.Height.ToString("0"));
                    w3.Close();
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("HT2_CAI_DAT", cu);
                TiLeGiaoDien.QuenDaDoc();
            }
        }

        /// <summary>Bơm vòng thông điệp WPF <paramref name="ms"/> ms (bố cục / hiệu ứng chạy xong).</summary>
        static void ChoGiaoDien(System.Windows.Window w, int ms)
        {
            var khung = new System.Windows.Threading.DispatcherFrame();
            var hen = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, w.Dispatcher) { Interval = TimeSpan.FromMilliseconds(ms) };
            hen.Tick += (s, e) => { hen.Stop(); khung.Continue = false; };
            hen.Start();
            System.Windows.Threading.Dispatcher.PushFrame(khung);
        }

        // =============== C. xuất Excel ===============

        static void XuatExcel(SoThu so, KetQuaKL kq, string tenView)
        {
            var mau = Environment.GetEnvironmentVariable("HT2_THU_MAU_KL");
            if (string.IsNullOrWhiteSpace(mau)) { so.Bo("C xuất Excel", "chưa đặt HT2_THU_MAU_KL"); return; }
            if (!File.Exists(mau)) { so.Bo("C xuất Excel", "không có tệp mẫu " + mau); return; }
            var ra = Path.Combine(ThuApp.GocTam, "boc_kl_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".xlsm");
            var sw = Stopwatch.StartNew();
            var x = CuaSoKL.XuatThu(kq, mau, ra, "KL_" + tenView);
            sw.Stop();
            so.GhiChu("C: " + x.SoDong + " dòng → " + x.Tep + " · sheet " + x.Sheet + " · " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s · K4: " + x.KiemTong
                + (x.GhiChu.Count > 0 ? " · " + string.Join(" · ", x.GhiChu) : ""));
            so.Kiem("C: đọc lại cột C / STT khớp, ô công thức không lỗi, luật tô sạch, cột B/O/R ẩn", x.Dat, string.Join(" | ", x.Lech.Take(6)));
            so.Kiem("C: ô kiểm tổng (TỔNG DỰ ÁN K4) báo khớp", (x.KiemTong ?? "").Contains("✔"), x.KiemTong);
            so.Kiem("C: số dòng ghi = số dòng danh sách", x.SoDong == kq.SoDong, x.SoDong + " / " + kq.SoDong);

            // C2 — CHIA SHEET (hạ giới hạn nhóm gộp còn 120 để đi đường nhiều sheet trên mô hình thật) + GHI ĐÈ tệp vừa xuất (tệp cũ vào Thùng rác)
            XuatExcelKL.ToiDaNhomThu = 120;
            KetQuaXuatKL x2;
            try { x2 = CuaSoKL.XuatThu(kq, mau, ra, "KL_" + tenView + "'s"); }
            finally { XuatExcelKL.ToiDaNhomThu = null; }
            so.GhiChu("C2: " + x2.SoDong + " dòng → " + x2.Tep + " · sheet " + x2.Sheet + " · K4: " + x2.KiemTong + " · " + string.Join(" · ", x2.GhiChu));
            so.Kiem("C2: vượt giới hạn nhóm → chia ≥ 2 sheet, đủ dòng", x2.Sheets.Count >= 2 && x2.SoDong == kq.SoDong, x2.Sheets.Count + " sheet · " + x2.SoDong + " / " + kq.SoDong + " dòng");
            so.Kiem("C2: mọi sheet đọc lại khớp (C / STT / luật tô / B,O,R ẩn)", x2.Dat, string.Join(" | ", x2.Lech.Take(6)));
            so.Kiem("C2: K4 ✔ với nhiều sheet", (x2.KiemTong ?? "").Contains("✔"), x2.KiemTong);
            so.Kiem("C2: tên sheet bỏ dấu nháy ' (INDIRECT của TỔNG DỰ ÁN)", x2.Sheets.All(s => !s.Contains("'")), x2.Sheet);
            so.Kiem("C2: ghi đè → tệp cũ vào Thùng rác, bản mới đúng tên", x2.Tep == ra && x2.GhiChu.Any(g => g.Contains("Thùng rác")), x2.Tep + " · " + string.Join(" · ", x2.GhiChu));

            // C3 — KHUÔN BẨN (soát 23/11 #18): hàng 6 sheet khuôn tô hồng + chữ đỏ đậm (dòng cần kiểm cũ), hàng 7 tô vàng → mọi dòng chèn chép định
            // dạng hàng 6. Bản xuất phải gán lại hàng 6–7 theo DÒNG TRỐNG của khuôn: đọc lại (soát màu dòng thường / Cần kiểm hồng / tiêu đề vàng) khớp
            var ban = Path.Combine(ThuApp.GocTam, "mau_ban_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".xlsm");
            using (var vao = new FileStream(mau, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var raBan = new FileStream(ban, FileMode.Create, FileAccess.Write, FileShare.None))
                vao.CopyTo(raBan);
            File.SetAttributes(ban, FileAttributes.Normal);
            // tô bẩn MỌI sheet tuyến "Đơn …" (tên thật "Đơn 3. 2F_3"…; lệnh tự chọn khuôn theo cấu trúc, không theo tên) → khuôn nào được chọn cũng bẩn
            var loiTo = ToBanKhuon(ban, "Đơn ");
            if (loiTo != null) { so.Bo("C3 khuôn bẩn", loiTo); return; }
            var ra3 = Path.Combine(ThuApp.GocTam, "boc_kl_ban_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".xlsm");
            var x3 = CuaSoKL.XuatThu(kq, ban, ra3, "KL_" + tenView);
            so.GhiChu("C3: " + x3.SoDong + " dòng → " + x3.Tep + " · sheet " + x3.Sheet + " · K4: " + x3.KiemTong);
            so.Kiem("C3: khuôn bẩn (hàng 6 hồng + chữ đỏ, hàng 7 vàng) → dòng thường nền / chữ như dòng trống khuôn, Cần kiểm hồng, tiêu đề vàng, đọc lại khớp",
                x3.Dat, string.Join(" | ", x3.Lech.Take(6)));
        }

        /// <summary>
        /// Tô BẨN hàng 6 / 7 MỌI sheet có tên bắt đầu <paramref name="tienTo"/> trong bản chép mẫu <paramref name="tep"/> (Excel ẩn, tắt macro): A6:U6 hồng
        /// 13551615 + chữ đỏ đậm, A7:U7 vàng. null = xong; khác = lý do bỏ qua.
        /// </summary>
        static string ToBanKhuon(string tep, string tienTo)
        {
            var kieu = Type.GetTypeFromProgID("Excel.Application");
            if (kieu == null) return "máy chưa cài Excel";
            var en = new CultureInfo(1033);
            var rac = new List<object>();
            object Lay(object o, string ten, params object[] a)
            {
                var x = o.GetType().InvokeMember(ten, System.Reflection.BindingFlags.GetProperty, null, o, a, en);
                if (x != null && System.Runtime.InteropServices.Marshal.IsComObject(x)) rac.Add(x);
                return x;
            }
            void Dat(object o, string ten, object v) => o.GetType().InvokeMember(ten, System.Reflection.BindingFlags.SetProperty, null, o, new[] { v }, en);
            object Goi(object o, string ten, params object[] a)
            {
                var x = o.GetType().InvokeMember(ten, System.Reflection.BindingFlags.InvokeMethod, null, o, a, en);
                if (x != null && System.Runtime.InteropServices.Marshal.IsComObject(x)) rac.Add(x);
                return x;
            }
            object app = null, wb = null;
            try
            {
                app = Activator.CreateInstance(kieu);
                rac.Add(app);
                Dat(app, "Visible", false);
                Dat(app, "DisplayAlerts", false);
                Dat(app, "EnableEvents", false);
                Dat(app, "AutomationSecurity", 3);   // msoAutomationSecurityForceDisable — không chạy macro khi mở
                wb = Goi(Lay(app, "Workbooks"), "Open", tep);
                var cac = Lay(wb, "Worksheets");
                int n = Convert.ToInt32(Lay(cac, "Count"), en), daTo = 0;
                for (int i = 1; i <= n; i++)
                {
                    var ws = Lay(cac, "Item", i);
                    if (!Convert.ToString(Lay(ws, "Name"), en).StartsWith(tienTo, StringComparison.Ordinal)) continue;
                    var r6 = Lay(ws, "Range", "A6:U6");
                    Dat(Lay(r6, "Interior"), "Color", 13551615);
                    var f6 = Lay(r6, "Font");
                    Dat(f6, "Bold", true);
                    Dat(f6, "Color", 255);
                    Dat(Lay(Lay(ws, "Range", "A7:U7"), "Interior"), "Color", 65535);
                    daTo++;
                }
                if (daTo == 0) return "mẫu không có sheet tuyến \"" + tienTo + "…\"";
                Goi(wb, "Save");
                return null;
            }
            finally
            {
                try { if (wb != null) Goi(wb, "Close", false); }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is System.Reflection.TargetInvocationException) { /* đã đóng */ }
                try { if (app != null) Goi(app, "Quit"); }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is System.Reflection.TargetInvocationException) { /* đã thoát */ }
                for (int i = rac.Count - 1; i >= 0; i--)
                    try { if (rac[i] != null && System.Runtime.InteropServices.Marshal.IsComObject(rac[i])) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(rac[i]); }
                    catch (ArgumentException) { /* đã nhả */ }
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        // =============== F. ghi đè tệp trên ổ không có Thùng rác (soát 23/11 #21) ===============

        static void ThungRac(SoThu so)
        {
            // ổ UNC / ổ mạng / USB: Shell xoá VĨNH VIỄN thay vì vào Thùng rác — phải giữ tệp cũ, bản mới lưu tên "(2)"
            var ca = new List<(string tep, bool mong)>
            {
                (@"\\may\chia_se\a.xlsm", false),
                (@"\\localhost\C$\x\a.xlsm", false),
                (Path.Combine(ThuApp.GocTam, "a.xlsm"), true),
            };
            foreach (var o in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network || d.DriveType == DriveType.Removable))
                ca.Add((Path.Combine(o.Name, "a.xlsm"), false));
            var sai = ca.Where(c => XuatExcelKL.CoThungRac(c.tep) != c.mong).Select(c => c.tep + " → " + !c.mong).ToList();
            so.Kiem("F: CoThungRac — UNC / ổ mạng / USB không có Thùng rác, ổ C cố định có", sai.Count == 0, ca.Count + " ca · sai: " + string.Join(" | ", sai));

            // thay tệp qua đường UNC của thư mục thử (\\localhost\C$\…): tệp cũ còn nguyên, bản mới tên "(2)", ghi chú không nói "vào Thùng rác"
            var goc = Path.GetFullPath(ThuApp.GocTam);
            if (goc.Length < 3 || goc[1] != ':') { so.Bo("F: thay tệp qua UNC", "thư mục thử không nằm trên ổ có chữ: " + goc); return; }
            var thu = Path.Combine(@"\\localhost\" + char.ToUpperInvariant(goc[0]) + "$" + goc.Substring(2), "thung_rac_" + DateTime.Now.ToString("HHmmss_fff", CultureInfo.InvariantCulture));
            try
            {
                Directory.CreateDirectory(thu);
                var cu = Path.Combine(thu, "kl.xlsm");
                var tam = Path.Combine(thu, "~HT2_thu.xlsm");
                File.WriteAllText(cu, "cũ");
                File.WriteAllText(tam, "mới");
                var kq = new KetQuaXuatKL { Tep = cu };
                XuatExcelKL.ThayTep(tam, cu, kq);
                bool dat = File.Exists(cu) && File.ReadAllText(cu) == "cũ" && kq.Tep != null && kq.Tep.EndsWith(" (2).xlsm", StringComparison.OrdinalIgnoreCase)
                           && File.Exists(kq.Tep) && kq.GhiChu.Any(g => g.Contains("không có Thùng rác")) && !kq.GhiChu.Any(g => g.Contains("đã chuyển vào Thùng rác"));
                so.Kiem("F: ghi đè trên đường UNC → giữ tệp cũ, bản mới \"(2)\", không báo vào Thùng rác", dat, kq.Tep + " · " + string.Join(" · ", kq.GhiChu));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                so.Bo("F: thay tệp qua UNC", "không truy cập được " + thu + ": " + ex.Message);
            }
        }

        // =============== E. phần chọn → hạt giống mạng (bảo ôn, miệng gió, hệ, phần tử ngoài mạng) ===============

        static void HatGiongChon(Document doc, SoThu so, ViewPlan view)
        {
            var ongs = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)).Cast<Duct>().ToList();
            var idOng = new HashSet<long>(ongs.Select(o => Compat.Id(o.Id)));
            var boc = new FilteredElementCollector(doc).OfClass(typeof(DuctInsulation)).Cast<DuctInsulation>().FirstOrDefault(i => idOng.Contains(Compat.Id(i.HostElementId)));
            if (boc != null)
            {
                var h = BocKLOngGio.HatGiong(doc, new List<ElementId> { boc.Id });
                so.Kiem("E: chọn bảo ôn → ống chủ", h.Count == 1 && h[0].Id.Equals(boc.HostElementId), string.Join(",", h.Select(x => Compat.Id(x.Id))) + " / chủ " + Compat.Id(boc.HostElementId));
            }
            else so.Bo("E: chọn bảo ôn", "view không có ống bọc bảo ôn");
            var mieng = new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DuctTerminal).WhereElementIsNotElementType().FirstOrDefault(e => DocMangKL.NoiVoi(e).Any());
            if (mieng != null)
            {
                var h = BocKLOngGio.HatGiong(doc, new List<ElementId> { mieng.Id });
                so.Kiem("E: chọn miệng gió → ống / phụ kiện nối với nó (qua ống mềm)", h.Count > 0 && h.All(x => !DocMangKL.LaDiemDung(x)),
                    h.Count + " hạt: " + string.Join(", ", h.Take(4).Select(x => x.Category?.Name + " " + Compat.Id(x.Id))));
            }
            else so.Bo("E: chọn miệng gió", "view không có miệng gió nối ống");
            var ong = ongs.FirstOrDefault(o => o.MEPSystem != null);
            if (ong != null)
            {
                var h = BocKLOngGio.HatGiong(doc, new List<ElementId> { ong.MEPSystem.Id });
                so.Kiem("E: chọn hệ (System Browser) → phần tử của hệ", h.Any(x => x.Id.Equals(ong.Id)), h.Count + " hạt, hệ " + ong.MEPSystem.Name);
            }
            var truc = new FilteredElementCollector(doc).OfClass(typeof(Grid)).FirstElementId();
            if (truc != null && truc != ElementId.InvalidElementId)
                so.Kiem("E: chọn phần tử ngoài mạng → không có hạt (lệnh báo, không tự sang cả view)", BocKLOngGio.HatGiong(doc, new List<ElementId> { truc }).Count == 0, "trục " + Compat.Id(truc));
        }
    }
}
