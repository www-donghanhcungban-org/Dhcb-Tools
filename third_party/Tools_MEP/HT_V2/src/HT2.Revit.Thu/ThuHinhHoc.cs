using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using HT2.Core;
using HT2.Core.HinhHoc;
using HT2.Revit.Khung;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Đối chiếu chỉ mục tường hình học (HT2) với cách bắn 16 tia ReferenceIntersector của HTTools v1:
    /// khoảng cách tới mặt tường gần nhất (≤ 3000 mm) + thời gian. Hai phần:
    ///  1) TƯỜNG MẪU: tự dựng lưới 6 x 6 phòng 4 m (14 tường) ở xa mô hình, 40 điểm trong phòng — luôn có tường để so;
    ///  2) MÔ HÌNH THẬT: tâm 40 đoạn ống của file (nếu file có tường / link đã nạp; không có thì ghi BỎ, không tính đạt).
    /// Đạt: ≥ 90 % điểm khớp (sai ≤ max(20 mm, 3 %)) và cách hình học nhanh hơn ≥ 10 lần. Mọi thứ dựng thêm được HOÀN TÁC.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ThuHinhHoc : IExternalCommand
    {
        const double ToiDaMm = 3000;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var so = ChayThu(data.Application, out var tep, out var tomTat);
            TaskDialog.Show("HT2 THỬ", "Hình học tường: " + so.TomTat + Environment.NewLine + tomTat + Environment.NewLine + tep);
            return Result.Succeeded;
        }

        internal SoThu ChayThu(UIApplication app, out string tep, out string tomTat)
        {
            var doc = app.ActiveUIDocument.Document;
            var so = new SoThu("ThuHinhHoc");
            var tt = new List<string>();
            using (var g = new TransactionGroup(doc, "HT2 THỬ hình học"))
            {
                g.Start();
                try
                {
                    // ---------- 1) tường mẫu ----------
                    var diemMau = DungTuongMau(doc, so);
                    if (diemMau != null)
                    {
                        HinhHocMoHinh.DanhDauCu(doc);
                        So(doc, diemMau, "tuong mau", so, tt);
                    }
                    // ---------- 2) mô hình thật (tường mẫu vẫn còn nhưng ở xa, không ảnh hưởng điểm thật) ----------
                    var mau = new FilteredElementCollector(doc).OfClass(typeof(MEPCurve)).Cast<MEPCurve>()
                        .Where(e => e.Location is LocationCurve lc && lc.Curve is Line).ToList();
                    int buoc = Math.Max(1, mau.Count / 40);
                    var diemThat = mau.Where((e, i) => i % buoc == 0).Take(40).Select(e => ((LocationCurve)e.Location).Curve.Evaluate(0.5, true)).ToList();
                    var dg = new DoGio();
                    var luoi = HinhHocMoHinh.Tuong(doc, dg);
                    int coTuongThat = diemThat.Count(p => luoi.TimGanNhat(new Diem2(DonVi.FtSangMm(p.X), DonVi.FtSangMm(p.Y)), 0, ToiDaMm, t => t.PhuZ(DonVi.FtSangMm(p.Z)), out _));
                    if (diemThat.Count == 0) so.Bo("mo hinh that", "file không có ống / máng");
                    else if (coTuongThat == 0) so.Bo("mo hinh that", "không điểm nào có tường trong 3 m (file không có tường hoặc link chưa nạp)");
                    else So(doc, diemThat, "mo hinh that", so, tt);
                }
                finally { if (g.HasStarted() && !g.HasEnded()) g.RollBack(); }
            }
            HinhHocMoHinh.DanhDauCu(doc);   // chỉ mục có tường mẫu đã hoàn tác → bỏ
            tomTat = string.Join(" || ", tt);
            foreach (var s in tt) so.GhiChu("THOI GIAN " + s);
            tep = so.Ghi();
            return so;
        }

        /// <summary>Lưới 6 x 6 phòng 4 m (7 + 7 tường dài 24 m, cao 3 m) ở xa mô hình; trả 40 điểm trong phòng ở cao độ +1,5 m.</summary>
        static List<XYZ> DungTuongMau(Document doc, SoThu so)
        {
            var lv = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).FirstOrDefault();
            var wt = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().FirstOrDefault(t => t.Kind == WallKind.Basic);
            if (lv == null || wt == null) { so.Bo("tuong mau", "file không có Level hoặc Wall Type cơ bản"); return null; }
            var bbs = new FilteredElementCollector(doc).WhereElementIsNotElementType().Select(e => e.get_BoundingBox(null)).Where(b => b != null).ToList();
            double x0 = (bbs.Count > 0 ? bbs.Max(b => b.Max.X) : 0) + DonVi.MmSangFt(100000), y0 = 0;
            double o = DonVi.MmSangFt(4000), dai = 6 * o, cao = DonVi.MmSangFt(3000);
            using (var t = new Transaction(doc, "HT2 THỬ tường mẫu"))
            {
                t.Start();
                for (int i = 0; i <= 6; i++)
                {
                    Wall.Create(doc, Line.CreateBound(new XYZ(x0 + i * o, y0, lv.Elevation), new XYZ(x0 + i * o, y0 + dai, lv.Elevation)), wt.Id, lv.Id, cao, 0, false, false);
                    Wall.Create(doc, Line.CreateBound(new XYZ(x0, y0 + i * o, lv.Elevation), new XYZ(x0 + dai, y0 + i * o, lv.Elevation)), wt.Id, lv.Id, cao, 0, false, false);
                }
                if (t.Commit() != TransactionStatus.Committed) { so.Bo("tuong mau", "Revit không tạo được tường mẫu"); return null; }
            }
            var ds = new List<XYZ>();
            double z = lv.Elevation + DonVi.MmSangFt(1500);
            for (int k = 0; k < 40; k++)
            {
                int ix = k % 6, iy = (k / 6) % 6;
                double fx = 0.15 + 0.7 * ((k * 37) % 100) / 100.0, fy = 0.15 + 0.7 * ((k * 61) % 100) / 100.0;   // trong phòng, tránh sát tim tường
                ds.Add(new XYZ(x0 + (ix + fx) * o, y0 + (iy + fy) * o, z));
            }
            return ds;
        }

        static void So(Document doc, List<XYZ> diem, string ten, SoThu so, List<string> tt)
        {
            // hình học: dựng chỉ mục (lần đầu / khi đã cũ) + hỏi
            var dg = new DoGio();
            var sw = Stopwatch.StartNew();
            var luoi = HinhHocMoHinh.Tuong(doc, dg);
            long msDung = sw.ElapsedMilliseconds;
            sw.Restart();
            var hh = new double?[diem.Count];
            for (int i = 0; i < diem.Count; i++)
            {
                var p = diem[i];
                double zMm = DonVi.FtSangMm(p.Z);
                if (luoi.TimGanNhat(new Diem2(DonVi.FtSangMm(p.X), DonVi.FtSangMm(p.Y)), 0, ToiDaMm, t => t.PhuZ(zMm), out var kq)) hh[i] = kq.KhoangCachMat;
            }
            long msHoi = sw.ElapsedMilliseconds;

            // cách v1: view 3D tạm + 16 tia mỗi điểm (nằm trong nhóm giao dịch của bộ thử → hoàn tác)
            var tia = new double?[diem.Count];
            sw.Restart();
            View3D v3;
            using (var t = new Transaction(doc, "HT2 THỬ view 3D"))
            {
                t.Start();
                var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(x => x.ViewFamily == ViewFamily.ThreeDimensional);
                v3 = View3D.CreateIsometric(doc, vft.Id);
                t.Commit();
            }
            var ri = new ReferenceIntersector(new ElementCategoryFilter(BuiltInCategory.OST_Walls), FindReferenceTarget.Face, v3) { FindReferencesInRevitLinks = true };
            for (int i = 0; i < diem.Count; i++)
            {
                double tot = double.MaxValue;
                for (int k = 0; k < 16; k++)
                {
                    var a = k * Math.PI / 8;
                    var hit = ri.FindNearest(diem[i], new XYZ(Math.Cos(a), Math.Sin(a), 0));
                    if (hit == null) continue;
                    var mm = DonVi.FtSangMm(hit.Proximity);
                    if (mm > 0 && mm <= ToiDaMm && mm < tot) tot = mm;
                }
                if (tot < double.MaxValue) tia[i] = tot;
            }
            long msTia = sw.ElapsedMilliseconds;

            int khop = 0;
            for (int i = 0; i < diem.Count; i++)
            {
                bool ok = (hh[i] == null && tia[i] == null)
                          || (hh[i] != null && tia[i] != null && Math.Abs(hh[i].Value - tia[i].Value) <= Math.Max(20, 0.03 * tia[i].Value));
                if (ok) khop++;
                else so.GhiChu(ten + " lệch điểm " + i + ": hình học " + (hh[i] != null ? Math.Round(hh[i].Value) + " mm" : "không có") + " / tia " + (tia[i] != null ? Math.Round(tia[i].Value) + " mm" : "không có"));
            }
            so.Kiem(ten + ": khop >= 90%", khop >= 0.9 * diem.Count, khop + "/" + diem.Count);
            long msHH = msDung + msHoi;
            var s = ten + ": hình học " + msHH + " ms (dựng " + msDung + ", hỏi " + msHoi + ") / tia " + msTia + " ms; " + dg.TomTat();
            so.Kiem(ten + ": hinh hoc nhanh hon >= 10 lan", msHH * 10 <= Math.Max(1, msTia), s);
            tt.Add(s);
        }
    }
}
