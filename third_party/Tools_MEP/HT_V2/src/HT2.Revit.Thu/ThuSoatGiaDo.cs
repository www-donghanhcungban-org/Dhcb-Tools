using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using HT2.Core.KetQua;
using HT2.Core.Luat;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// SOÁT THẬT lệnh Đặt giá đỡ (anh 23/11 00:48: "tool thực sự chưa chạy được" — 3D view, phần Đứng, ống gió: Lỗi tool 4 phần tử, "Bảng chưa có
    /// dòng Ống đứng / Ê ke tường cho ô 1420 mm", link chưa nạp).
    /// A — DỰNG LẠI ĐÚNG CA ĐÓ ở chỗ trống: link CHƯA nạp, ống gió đứng 1400x600 xuyên 2 level (không sàn trong dự án — sàn nằm ở link), tường sau
    ///     cạnh dài, 1 ống ngang trong cùng view 3D; bảng như của anh (dòng Ống đứng / Ê ke tường chỉ tới 1000). Cả view 3D phần Đứng → chạy lại →
    ///     Tự chọn phần Đứng (có ống ngang) → Tự chọn phần Ngang.
    /// B — NẠP LINK, chạy THẬT tầng của view (view 3D hộp cắt quanh tầng): phần Đứng rồi phần Ngang, mỗi phần chạy lại.
    /// C — lỗi giá NGANG đã xác nhận ở đợt soát 23/11 (#1–#8, #10, #11): mỗi lỗi một cảnh dựng ở chỗ trống (ThuSoatGiaDo.Ngang.cs).
    /// Kiểm ĐỘC LẬP với lệnh: không Lỗi tool; đúng phần (Đứng chỉ khung / ê ke, Ngang chỉ giá ngang, phần kia không thành đầu vào); khung tì mặt sàn
    /// thật (tia chiếu xuống) hoặc đúng cao độ level; khoảng giá dọc mọi chuỗi ống thẳng ≤ khoảng của bảng; ty = khoảng tới mặt dưới kết cấu (tia
    /// chiếu lên, kể cả link) hoặc đã báo Cần kiểm; ảnh mẫu.
    /// </summary>
    public sealed partial class ThuSoatGiaDo
    {
        const double MM = 1 / 304.8;

        sealed class Luot
        {
            public List<FamilyInstance> Moi;
            public BaoCao Bc;
            public double Giay;
        }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuSoatGiaDo");
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            Runner.HienKetQua = false;
            try
            {
                var tenView = Environment.GetEnvironmentVariable("HT2_THU_VIEW") ?? "TẦNG 7";
                var view = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan && v.GenLevel != null)
                    .OrderBy(v => v.Name == tenView ? 0 : v.Name.Contains("7") ? 1 : 2).ThenBy(v => Compat.Id(v.Id)).FirstOrDefault();
                if (view == null) { so.Bo("soát giá đỡ", "không có mặt bằng"); tep = so.Ghi(); return so; }
                if (!uidoc.ActiveView.Id.Equals(view.Id)) uidoc.ActiveView = view;
                so.GhiChu("file " + doc.Title + " · view " + view.Name);
                // hộp bao MEP THẬT của tầng — lấy trước khi dựng cảnh giả (cảnh giả đặt ngoài hộp này)
                var hopTang = HopMep(doc, view);
                try { CaAnhGap(app, doc, so, view, hopTang); }
                catch (Exception ex) { so.Kiem("A ca anh gặp", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                finally { DatLaiMoc(); }
                ThuGiaDo.NapLink(doc, so);
                try { ChayThatTang(app, doc, so, view, hopTang); }
                catch (Exception ex) { so.Kiem("B chạy thật tầng", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                // C — soát 23/11 giá NGANG (#1–#8, #10, #11): cảnh dựng ở chỗ trống (ThuSoatGiaDo.Ngang.cs); HT2_THU_SOAT_C=0 bỏ
                if (Environment.GetEnvironmentVariable("HT2_THU_SOAT_C") != "0") SoatNgang2311(app, doc, so, view, hopTang);
            }
            catch (Exception ex) { so.Kiem("soát giá đỡ", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
            finally { DatLaiMoc(); }
            tep = so.Ghi();
            return so;
        }

        static void DatLaiMoc()
        {
            DatGiaDo.CaViewThu = null;
            DatGiaDo.ViewThu = null;
            DatGiaDo.BangThu = null;
            DatGiaDo.PhanThu = null;
            DatGiaDo.VungThu = null;
            DatGiaDo.NhomOngThu = null;
            DatGiaDo.NhatKyRaiThu = null;
        }

        /// <summary>Chạy lệnh qua móc thử (vùng ống gió, không hộp thoại). caView false = phần tử đang chọn.</summary>
        static Luot Chay(UIApplication app, Document doc, bool caView, PhanGiaDo phan, View viewCa, BangGiaDo bang, Action<string> nhatKyRai = null)
        {
            DatGiaDo.NhatKyRaiThu = nhatKyRai;
            var truoc = new HashSet<long>(ThuGiaDo.Gia(doc).Select(f => Compat.Id(f.Id)));
            DatGiaDo.VungThu = VungGiaDo.OngGio;
            DatGiaDo.NhomOngThu = null;
            DatGiaDo.CaViewThu = caView;
            DatGiaDo.PhanThu = phan;
            DatGiaDo.ViewThu = viewCa?.Id;
            DatGiaDo.BangThu = bang;
            var sw = Stopwatch.StartNew();
            try { new DatGiaDo().ChayTuBoThu(app); }
            finally { DatLaiMoc(); }
            sw.Stop();
            return new Luot { Moi = ThuGiaDo.Gia(doc).Where(f => !truoc.Contains(Compat.Id(f.Id))).ToList(), Bc = Runner.LanTruoc, Giay = sw.Elapsed.TotalSeconds };
        }

        static void Ghi(SoThu so, string nhan, Luot l)
        {
            so.GhiChu(nhan + ": " + l.Bc?.TomTat() + " · " + l.Giay.ToString("0.0") + " s · giá mới " + l.Moi.Count
                + " (" + l.Moi.Count(ThuGiaDo.LaKhung) + " khung, " + l.Moi.Count(ThuGiaDo.LaEke) + " ê ke, " + l.Moi.Count(f => !ThuGiaDo.LaOngDung(f)) + " giá ngang)");
            if (l.Bc == null) return;
            so.GhiChu("   phạm vi: " + l.Bc.PhamVi + " · nhận vào " + l.Bc.SoDauVao);
            foreach (var d in l.Bc.Dongs) so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "/" + d.IdsLienQuan.Count + "] " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
            foreach (var t in l.Bc.ThongTin) so.GhiChu("   (i) " + t);
            foreach (var t in l.Bc.LoiTool) so.GhiChu("   LỖI TOOL: " + t);
            foreach (var t in l.Bc.LoiNhatKy) so.GhiChu("   lỗi nhật ký: " + t);
        }

        static void KhongLoiTool(SoThu so, string nhan, Luot l)
            => so.Kiem(nhan + ": không Lỗi tool (mọi phần tử nhận vào đều có kết quả), không huỷ", l.Bc != null && l.Bc.LoiTool.Count == 0 && !l.Bc.DaHuy,
                l.Bc == null ? "không có báo cáo" : string.Join(" | ", l.Bc.LoiTool) + (l.Bc.DaHuy ? " · huỷ: " + l.Bc.LyDoHuy : ""));

        static string DongCua(Luot l, ElementId id)
            => l.Bc == null ? "" : string.Join(" | ", l.Bc.Dongs.Where(d => d.Ids.Contains(Compat.Id(id))).Select(d => d.Muc + " " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo)));

        static BoundingBoxXYZ HopMep(Document doc, View view)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var e in ThuGiaDo.MepTrongView(doc, view))
            {
                var bb = e.get_BoundingBox(null);
                if (bb == null) continue;
                x0 = Math.Min(x0, bb.Min.X); y0 = Math.Min(y0, bb.Min.Y);
                x1 = Math.Max(x1, bb.Max.X); y1 = Math.Max(y1, bb.Max.Y);
            }
            return x0 > x1 ? null : new BoundingBoxXYZ { Min = new XYZ(x0, y0, 0), Max = new XYZ(x1, y1, 0) };
        }

        /// <summary>Level "Building Story" (bỏ level tham chiếu), level sát nhau ≤ 300 gộp giữ level CAO — đặc tả anh 23/11, đo độc lập với lệnh.</summary>
        static List<Level> LevelTang(Document doc)
        {
            var ds = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() != 0)
                .OrderByDescending(l => l.ProjectElevation).ToList();
            var kq = new List<Level>();
            foreach (var l in ds)
                if (!kq.Any(k => Math.Abs(k.ProjectElevation - l.ProjectElevation) <= 300 * MM)) kq.Add(l);
            return kq.OrderBy(l => l.ProjectElevation).ToList();
        }

        static View3D TaoView3D(Document doc, string ten, BoundingBoxXYZ hop)
        {
            var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
            using (var t = new Transaction(doc, "HT2 soát: view 3D " + ten))
            {
                t.Start();
                var v3 = View3D.CreateIsometric(doc, vft.Id);
                v3.Name = "HT2_soat_" + ten + "_" + DateTime.Now.ToString("HHmmss");
                v3.DetailLevel = ViewDetailLevel.Fine;
                if (hop != null) v3.SetSectionBox(hop);
                t.Commit();
                return v3;
            }
        }

        /// <summary>
        /// Tia dò kết cấu ĐỘC LẬP với kho của lệnh: ReferenceIntersector trên view 3D không hộp cắt, sàn / dầm / mái, CẢ link. Trả khoảng cách (feet) tới mặt
        /// gần nhất theo hướng, null = không chạm.
        /// </summary>
        static Func<XYZ, XYZ, double?> TaoTia(View3D v)
        {
            var ri = TaoRi(v);
            return (p, huong) => ri.FindNearest(p, huong)?.Proximity;
        }

        static ReferenceIntersector TaoRi(View3D v)
        {
            var loc = new ElementMulticategoryFilter(new List<BuiltInCategory> { BuiltInCategory.OST_Floors, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Roofs });
            return new ReferenceIntersector(loc, FindReferenceTarget.Face, v) { FindReferencesInRevitLinks = true };
        }

        /// <summary>Chẩn đoán: tia chạm phần tử nào (link, nhóm, tên, Id) ở khoảng bao nhiêu.</summary>
        static string TiaCham(Document doc, ReferenceIntersector ri, XYZ p, XYZ huong)
        {
            var r = ri.FindNearest(p, huong);
            if (r == null) return "không chạm";
            var rf = r.GetReference();
            var e = doc.GetElement(rf.ElementId);
            string mo;
            if (e is RevitLinkInstance li && rf.LinkedElementId != ElementId.InvalidElementId)
            {
                var le = li.GetLinkDocument()?.GetElement(rf.LinkedElementId);
                mo = "link " + li.Name.Split(':')[0].Trim() + " · " + le?.Category?.Name + " · " + le?.Name + " · " + Compat.Id(rf.LinkedElementId);
            }
            else mo = e?.Category?.Name + " · " + e?.Name + " · " + Compat.Id(rf.ElementId);
            return Math.Round(r.Proximity / MM) + " mm → " + mo;
        }

        /// <summary>
        /// Chẩn đoán: hình học phần tử (trong link) mà tia chạm — bỏ qua (phá dỡ / phương án)?, số khối / instance / mesh ở Coarse + Fine, các mặt hướng
        /// xuống / lên (pháp tuyến Z, cao độ mm so <paramref name="zGoc"/>) đúng như KhoKetCau đọc (instance geometry + phép đổi link).
        /// </summary>
        static string HinhPhanTu(Document doc, Reference rf, double zGoc)
        {
            var li = doc.GetElement(rf.ElementId) as RevitLinkInstance;
            var d = li?.GetLinkDocument() ?? doc;
            var e = li != null ? d.GetElement(rf.LinkedElementId) : doc.GetElement(rf.ElementId);
            if (e == null) return "không lấy được phần tử";
            var T = li?.GetTotalTransform() ?? Transform.Identity;
            var kq = new List<string> { e.Category?.Name + " " + Compat.Id(e.Id) + " · BoQua " + KhoKetCau.BoQua(e) + " · " + e.GetType().Name };
            foreach (var muc in new[] { ViewDetailLevel.Coarse, ViewDetailLevel.Fine })
            {
                int nKhoi = 0, nInst = 0, nMesh = 0;
                var mat = new List<string>();
                void Duyet(GeometryElement ge)
                {
                    if (ge == null) return;
                    foreach (var o in ge)
                    {
                        if (o is Solid s && s.Faces.Size > 0)
                        {
                            nKhoi++;
                            foreach (Face f in s.Faces)
                            {
                                var m = f.Triangulate();
                                if (m == null || m.Vertices.Count == 0) continue;
                                double z0 = m.Vertices.Min(v => T.OfPoint(v).Z), z1 = m.Vertices.Max(v => T.OfPoint(v).Z);
                                double nz = f is PlanarFace pf ? T.OfVector(pf.FaceNormal).Z : double.NaN;
                                if (!double.IsNaN(nz) && Math.Abs(nz) < 0.3) continue;
                                if (mat.Count < 12) mat.Add((f is PlanarFace ? "P" : "C") + " nz " + (double.IsNaN(nz) ? "?" : nz.ToString("0.00")) + " z " + Math.Round((z0 - zGoc) / MM) + (z1 - z0 > 1 * MM ? "…" + Math.Round((z1 - zGoc) / MM) : ""));
                            }
                        }
                        else if (o is GeometryInstance gi) { nInst++; Duyet(gi.GetInstanceGeometry()); }
                        else if (o is Mesh) nMesh++;
                    }
                }
                Duyet(e.get_Geometry(new Options { DetailLevel = muc, ComputeReferences = false, IncludeNonVisibleObjects = false }));
                kq.Add(muc + ": " + nKhoi + " khối, " + nInst + " instance, " + nMesh + " mesh · mặt " + string.Join(" | ", mat));
            }
            var bb = e.get_BoundingBox(null);
            if (bb != null) kq.Add("hộp bao (link) z " + Math.Round((T.OfPoint(bb.Min).Z - zGoc) / MM) + "…" + Math.Round((T.OfPoint(bb.Max).Z - zGoc) / MM));
            return string.Join(" · ", kq);
        }

        /// <summary>Chẩn đoán: mỗi đầu nối End của ống đang nối với gì.</summary>
        static string DauNoiCua(Duct d)
        {
            var ds = new List<string>();
            foreach (Connector c in d.ConnectorManager.Connectors)
            {
                if (c.ConnectorType != ConnectorType.End) continue;
                string noi = "hở";
                if (c.IsConnected)
                    foreach (Connector r in c.AllRefs)
                    {
                        if (r.Owner == null || r.Owner.Id.Equals(d.Id) || r.ConnectorType == ConnectorType.Logical || r.Owner is InsulationLiningBase) continue;
                        var fi = r.Owner as FamilyInstance;
                        string loai = (fi?.MEPModel as MechanicalFitting)?.PartType.ToString();
                        noi = r.Owner.Category?.Name + (loai == null ? "" : " " + loai) + (fi == null ? "" : " " + fi.Symbol.FamilyName) + " " + Compat.Id(r.Owner.Id);
                    }
                ds.Add(noi);
            }
            return string.Join(" | ", ds);
        }

        // =============================== A. CA ANH GẶP ===============================

        static void CaAnhGap(UIApplication app, Document doc, SoThu so, ViewPlan view, BoundingBoxXYZ hopTang)
        {
            // 1) link CHƯA nạp — đúng như anh chạy (bản thử mở từ kiem_thu: Revit không thấy link). Bộ khác nạp rồi thì gỡ tạm.
            foreach (var lt in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType)).Cast<RevitLinkType>().ToList())
            {
                if (!RevitLinkType.IsLoaded(doc, lt.Id)) continue;
                try { lt.Unload(null); so.GhiChu("   gỡ tạm link " + lt.Name); }
                catch (Exception ex) { so.GhiChu("   gỡ link " + lt.Name + " lỗi: " + ex.Message); }
            }
            int conNap = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType)).ToElementIds().Count(i => RevitLinkType.IsLoaded(doc, i));
            so.Kiem("A: link chưa nạp (như anh chạy)", conNap == 0, conNap + " link đang nạp");

            var lv = view.GenLevel;
            var tang = LevelTang(doc);
            var lvTren = tang.FirstOrDefault(l => l.ProjectElevation > lv.ProjectElevation + 1000 * MM);
            var kOngGio = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).Cast<DuctType>().FirstOrDefault(t => t.Shape == ConnectorProfileType.Rectangular);
            var heGio = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>().FirstOrDefault(t => t.SystemClassification == MEPSystemClassification.SupplyAir);
            var kTuong = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().FirstOrDefault(t => t.Kind == WallKind.Basic && t.Width > 50 * MM);
            var thieu = new List<string>();
            if (lvTren == null) thieu.Add("level trên " + lv.Name);
            if (kOngGio == null) thieu.Add("type ống gió chữ nhật");
            if (heGio == null) thieu.Add("hệ Supply Air");
            if (kTuong == null) thieu.Add("type tường");
            if (thieu.Count > 0) { so.Bo("A ca anh gặp", "file thiếu " + string.Join(", ", thieu)); return; }

            double z7 = lv.ProjectElevation, z8 = lvTren.ProjectElevation, zA = z7 - 1500 * MM, zB = z8 + 1500 * MM;
            double x0 = (hopTang?.Max.X ?? 0) + 120000 * MM, y0 = hopTang?.Min.Y ?? 0;
            Duct dung, ngang;
            Wall tuong;
            using (var t = new Transaction(doc, "HT2 soát: dựng ca anh gặp"))
            {
                t.Start();
                dung = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(x0, y0, zA), new XYZ(x0, y0, zB));
                dung.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(1400 * MM);
                dung.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(600 * MM);
                doc.Regenerate();
                var bb = dung.get_BoundingBox(null);
                bool daiTheoX = bb.Max.X - bb.Min.X > bb.Max.Y - bb.Min.Y;
                // tường sau CẠNH DÀI, mặt tường cách mặt ống 250 (ĐÚNG ca thật); chân từ zA, cao tới zB. Từ 23/11 ống sát tường (≤ 300) được xét ê ke
                // THAY khung khi ít thép hơn — ở ca này ê ke (tay 905, bộ xiên 500) nhiều thép hơn khung 1420 nên vẫn khung theo level (ca thay: ThuGiaDo (c))
                double wt = kTuong.Width, khe = 250 * MM;
                var tim = daiTheoX
                    ? Line.CreateBound(new XYZ(bb.Min.X - 1500 * MM, bb.Min.Y - khe - wt / 2, z7), new XYZ(bb.Max.X + 1500 * MM, bb.Min.Y - khe - wt / 2, z7))
                    : Line.CreateBound(new XYZ(bb.Min.X - khe - wt / 2, bb.Min.Y - 1500 * MM, z7), new XYZ(bb.Min.X - khe - wt / 2, bb.Max.Y + 1500 * MM, z7));
                tuong = Wall.Create(doc, tim, kTuong.Id, lv.Id, zB - zA, zA - z7, false, false);
                // ống NGANG 600x300 trong cùng view 3D (anh chạy cả view 3D: ống ngang trong view thành "phần tử chưa có kết quả")
                ngang = Duct.Create(doc, heGio.Id, kOngGio.Id, lv.Id, new XYZ(x0 + 2500 * MM, y0 + 2500 * MM, z7 + 2800 * MM), new XYZ(x0 + 5500 * MM, y0 + 2500 * MM, z7 + 2800 * MM));
                ngang.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(600 * MM);
                ngang.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(300 * MM);
                t.Commit();
            }
            so.GhiChu("A: ống đứng 1400x600 " + Compat.Id(dung.Id) + " từ " + lv.Name + " −1500 tới " + lvTren.Name + " +1500 · tường " + kTuong.Name + " sau cạnh dài · ống ngang 600x300 " + Compat.Id(ngang.Id));

            double le = 500 * MM;
            var hopCanh = Gop(new Element[] { dung, ngang, tuong });
            var v3 = TaoView3D(doc, "ca_anh", new BoundingBoxXYZ { Min = hopCanh.Min - new XYZ(le, le, le), Max = hopCanh.Max + new XYZ(le, le, le) });
            int soOngView = new FilteredElementCollector(doc, v3.Id).OfClass(typeof(Duct)).GetElementCount();
            so.GhiChu("A: view 3D " + v3.Name + " (hộp cắt quanh cảnh) có " + soOngView + " ống gió");

            // bảng NHƯ CỦA ANH: dòng Ống đứng / Ê ke tường chỉ tới 1000 (bảng dự án đã lưu — ống 1400 không có dòng)
            var bangAnh = BangGiaDo.MacDinh();
            foreach (var loai in new[] { LoaiGiaDo.KhungDung, LoaiGiaDo.EkeTuong })
            {
                var mau = bangAnh.Dong.FirstOrDefault(d => d?.Loai == loai);
                bangAnh.Dong.RemoveAll(d => d?.Loai == loai && d.DenMm > 1000 + 1e-6);
                if (mau != null && !bangAnh.Dong.Any(d => d?.Loai == loai))
                    bangAnh.Dong.Add(new DongGiaDo { Loai = loai, TuMm = 0, DenMm = 1000, Gia = mau.Gia, KhoangMaxMm = mau.KhoangMaxMm, DkTyMm = mau.DkTyMm });
            }
            so.GhiChu("A: bảng như của anh — " + string.Join(", ", bangAnh.Dong.Where(d => d?.Loai == LoaiGiaDo.KhungDung || d?.Loai == LoaiGiaDo.EkeTuong)
                .Select(d => d.Loai + " " + d.TuMm + "–" + d.DenMm + " " + d.Gia + " K" + d.KhoangMaxMm)));
            so.Kiem("A: bảng thử thiếu dòng Khung trên sàn + Ê ke tường cho ô 1420 (như bảng anh)",
                bangAnh.DongCho(LoaiGiaDo.KhungDung, 1420) == null && bangAnh.DongCho(LoaiGiaDo.EkeTuong, 1420) == null && bangAnh.Dong.Any(d => d?.Loai == LoaiGiaDo.KhungDung), "");

            // A1: cả view 3D, phần Đứng
            var a1 = Chay(app, doc, true, PhanGiaDo.Dung, v3, bangAnh);
            Ghi(so, "A1 cả view 3D · phần Đứng · bảng anh · link chưa nạp", a1);
            KhongLoiTool(so, "A1", a1);
            var lvXuyen = tang.Where(l => l.ProjectElevation > zA + 50 * MM && l.ProjectElevation < zB - 50 * MM).ToList();
            var khung = a1.Moi.Where(f => ThuGiaDo.LaKhung(f) && ThuGiaDo.OngCua(f).Contains(dung.UniqueId)).ToList();
            var day = khung.Select(f => ((LocationPoint)f.Location).Point.Z - (f.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0)).OrderBy(z => z).ToList();
            so.Kiem("A1: khung ống 1400x600 ở MỌI level ống xuyên (" + string.Join(", ", lvXuyen.Select(l => l.Name)) + "), đáy khung = cao độ level ±2",
                khung.Count == lvXuyen.Count && day.Zip(lvXuyen, (z, l) => Math.Abs(z - l.ProjectElevation) <= 2 * MM).All(x => x),
                khung.Count + " khung · đáy " + string.Join(" / ", day.Select(z => Math.Round((z - z7) / MM))) + " mm từ " + lv.Name + " · " + DongCua(a1, dung.Id));
            ThuGiaDo.KiemKhung(doc, so, khung, "A1 khung", BuiltInCategory.OST_DuctAccessory, 20, 10);
            bool CoCanKiem(Luot l, ElementId id, params string[] chu)
                => l.Bc != null && l.Bc.Dongs.Any(d => d.Muc == Muc.CanKiem && d.Ids.Contains(Compat.Id(id)) && chu.All(c => (d.LyDo ?? "").Contains(c)));
            so.Kiem("A1: Cần kiểm \"Khung đặt theo level — link kết cấu chưa nạp …\"", CoCanKiem(a1, dung.Id, "Khung đặt theo level", "link kết cấu chưa nạp"), DongCua(a1, dung.Id));
            so.Kiem("A1: Cần kiểm \"Bảng chưa có dòng Khung trên sàn cho ô 1420 mm — dùng mặc định HT2\" (không bị câu theo level che)",
                CoCanKiem(a1, dung.Id, "Bảng chưa có dòng Khung trên sàn cho ô 1420 mm", "mặc định HT2"), DongCua(a1, dung.Id));
            var eke = a1.Moi.Where(f => ThuGiaDo.LaEke(f) && ThuGiaDo.OngCua(f).Contains(dung.UniqueId)).ToList();
            so.Kiem("A1: có ê ke tường giữa 2 level (tường sau cạnh dài)", eke.Count >= 1 && eke.All(f => { double z = ((LocationPoint)f.Location).Point.Z; return z > zA && z < zB; }),
                eke.Count + " ê ke · cao " + string.Join(" / ", eke.Select(f => Math.Round((((LocationPoint)f.Location).Point.Z - z7) / MM))));
            if (eke.Count > 0)
            {
                ThuGiaDo.KiemEke(doc, so, eke, "A1 ê ke", BuiltInCategory.OST_DuctAccessory);
                so.Kiem("A1: Cần kiểm \"Bảng chưa có dòng Ê ke tường cho ô 1420 mm — dùng mặc định HT2\"",
                    CoCanKiem(a1, dung.Id, "Bảng chưa có dòng Ê ke tường cho ô 1420 mm", "mặc định HT2"), DongCua(a1, dung.Id));
            }
            so.Kiem("A1: ống ngang trong view KHÔNG thành đầu vào, 1 dòng thông tin \"thuộc phần Ngang\", không giá",
                a1.Bc != null && !a1.Bc.Dongs.Any(d => d.Ids.Contains(Compat.Id(ngang.Id))) && a1.Bc.ThongTin.Any(t => t.Contains("ngang / dốc") && t.Contains("phần Ngang"))
                && !a1.Moi.Any(f => ThuGiaDo.OngCua(f).Contains(ngang.UniqueId)),
                DongCua(a1, ngang.Id) + " · " + string.Join(" | ", a1.Bc?.ThongTin ?? new List<string>()));
            if (khung.Count > 0)
                ThuGiaDo.XuatAnh(doc, so, Gop(new Element[] { khung[0] }.Concat(eke.Take(1)).ToArray()), 900, "soat_A_khung_level_1400", new XYZ(1, -1, -0.6), 20);

            // A2: chạy lại y vậy — không thêm giá, không lỗi
            var a2 = Chay(app, doc, true, PhanGiaDo.Dung, v3, bangAnh);
            Ghi(so, "A2 chạy lại", a2);
            KhongLoiTool(so, "A2", a2);
            so.Kiem("A2: chạy lại không trùng", a2.Moi.Count == 0, "thêm " + a2.Moi.Count);

            // A3: Tự chọn ống đứng + ống ngang, phần Đứng
            var uidoc = app.ActiveUIDocument;
            uidoc.Selection.SetElementIds(new List<ElementId> { dung.Id, ngang.Id });
            var a3 = Chay(app, doc, false, PhanGiaDo.Dung, null, bangAnh);
            Ghi(so, "A3 tự chọn (đứng + ngang) · phần Đứng", a3);
            KhongLoiTool(so, "A3", a3);
            so.Kiem("A3: ống ngang → Không làm \"Thuộc phần Ngang — bấm Ngang rồi Chạy\"",
                a3.Bc != null && a3.Bc.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(ngang.Id)) && (d.LyDo ?? "").Contains("Thuộc phần Ngang")), DongCua(a3, ngang.Id));
            so.Kiem("A3: ống đứng đã có giá → giữ nguyên, 0 giá mới", a3.Moi.Count == 0 && DongCua(a3, dung.Id).Length > 0, "thêm " + a3.Moi.Count + " · " + DongCua(a3, dung.Id));

            // A4: Tự chọn ống đứng + ống ngang, phần Ngang (link chưa nạp: ty mặc định + Cần kiểm)
            uidoc.Selection.SetElementIds(new List<ElementId> { dung.Id, ngang.Id });
            var a4 = Chay(app, doc, false, PhanGiaDo.Ngang, null, bangAnh);
            Ghi(so, "A4 tự chọn (đứng + ngang) · phần Ngang", a4);
            KhongLoiTool(so, "A4", a4);
            so.Kiem("A4: ống ngang có giá, không khung / ê ke", a4.Moi.Any(f => ThuGiaDo.OngCua(f).Contains(ngang.UniqueId)) && a4.Moi.All(f => !ThuGiaDo.LaOngDung(f)),
                a4.Moi.Count + " giá · " + DongCua(a4, ngang.Id));
            so.Kiem("A4: ống đứng → Không làm \"Thuộc phần Đứng — bấm Đứng rồi Chạy\"",
                a4.Bc != null && a4.Bc.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(dung.Id)) && (d.LyDo ?? "").Contains("Thuộc phần Đứng")), DongCua(a4, dung.Id));
        }

        static BoundingBoxXYZ Gop(Element[] ds)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
            foreach (var e in ds)
            {
                var bb = e?.get_BoundingBox(null);
                if (bb == null) continue;
                x0 = Math.Min(x0, bb.Min.X); y0 = Math.Min(y0, bb.Min.Y); z0 = Math.Min(z0, bb.Min.Z);
                x1 = Math.Max(x1, bb.Max.X); y1 = Math.Max(y1, bb.Max.Y); z1 = Math.Max(z1, bb.Max.Z);
            }
            return new BoundingBoxXYZ { Min = new XYZ(x0, y0, z0), Max = new XYZ(x1, y1, z1) };
        }

        // =============================== B. CHẠY THẬT TẦNG (link đã nạp) ===============================

        static void ChayThatTang(UIApplication app, Document doc, SoThu so, ViewPlan view, BoundingBoxXYZ hopTang)
        {
            int soNap = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType)).ToElementIds().Count(i => RevitLinkType.IsLoaded(doc, i));
            so.GhiChu("B: link đang nạp " + soNap);
            if (soNap == 0) { so.Bo("B chạy thật tầng", "không nạp được link (HT2_THU_LINK_DIR)"); return; }
            if (hopTang == null) { so.Bo("B chạy thật tầng", "view không có ống"); return; }
            var lv = view.GenLevel;
            var tang = LevelTang(doc);
            var lvTren = tang.FirstOrDefault(l => l.ProjectElevation > lv.ProjectElevation + 1000 * MM);
            double z7 = lv.ProjectElevation, z8 = lvTren?.ProjectElevation ?? z7 + 4500 * MM;
            var v3 = TaoView3D(doc, "tang", new BoundingBoxXYZ
            {
                Min = new XYZ(hopTang.Min.X - 1, hopTang.Min.Y - 1, z7 - 500 * MM), Max = new XYZ(hopTang.Max.X + 1, hopTang.Max.Y + 1, z8 + 500 * MM),
            });
            var vTia = TaoView3D(doc, "tia", null);
            var tia = TaoTia(vTia);
            var ri = TaoRi(vTia);
            var ongView = new FilteredElementCollector(doc, v3.Id).OfClass(typeof(Duct)).Cast<Duct>().ToList();
            var idDung = new HashSet<long>(ongView.Where(d => d.Location is LocationCurve lc && lc.Curve is Line l && Math.Abs(l.Direction.Z) > 0.98).Select(d => Compat.Id(d.Id)));
            var idNgang = new HashSet<long>(ongView.Select(d => Compat.Id(d.Id)).Where(i => !idDung.Contains(i)));
            so.GhiChu("B: view 3D " + v3.Name + " (" + lv.Name + " −500 → " + (lvTren?.Name ?? "+4500") + " +500) · " + ongView.Count + " ống gió (" + idDung.Count + " đứng)");

            // B1: phần Đứng
            var b1 = Chay(app, doc, true, PhanGiaDo.Dung, v3, null);
            Ghi(so, "B1 cả view 3D · phần Đứng · link đã nạp", b1);
            KhongLoiTool(so, "B1", b1);
            so.Kiem("B1: phần Đứng chỉ đặt khung / ê ke", b1.Moi.All(ThuGiaDo.LaOngDung), b1.Moi.Count(f => !ThuGiaDo.LaOngDung(f)) + " giá ngang");
            so.Kiem("B1: ống ngang / dốc không thành đầu vào (1 dòng thông tin)",
                b1.Bc != null && !b1.Bc.Dongs.Any(d => d.Ids.Any(idNgang.Contains)) && (idNgang.Count == 0 || b1.Bc.ThongTin.Any(t => t.Contains("ngang / dốc"))),
                string.Join(" | ", b1.Bc?.Dongs.Where(d => d.Ids.Any(idNgang.Contains)).Select(d => d.Muc + " " + d.NoiDung).Take(3) ?? new string[0]));
            var khung = b1.Moi.Where(ThuGiaDo.LaKhung).ToList();
            var eke = b1.Moi.Where(ThuGiaDo.LaEke).ToList();
            if (idDung.Count > 0)
                so.Kiem("B1: ống đứng có khung / ê ke hoặc lý do", khung.Count + eke.Count > 0 || b1.Bc.Dongs.Any(d => d.Muc != Muc.Xong), khung.Count + " khung, " + eke.Count + " ê ke");
            ThuGiaDo.KiemKhung(doc, so, khung, "B1 khung", BuiltInCategory.OST_DuctAccessory, 20, 10);
            ThuGiaDo.KiemEke(doc, so, eke, "B1 ê ke", BuiltInCategory.OST_DuctAccessory);
            SoatTiSan(so, b1, khung, tang, tia, "B1");
            if (khung.Count > 0) ThuGiaDo.XuatAnh(doc, so, khung[0].get_BoundingBox(null), 800, "soat_B_khung", new XYZ(1, -1, -0.6), 20);
            if (eke.Count > 0) ThuGiaDo.XuatAnh(doc, so, eke[0].get_BoundingBox(null), 600, "soat_B_eke", new XYZ(1, -1, -0.5), 20);
            var b1b = Chay(app, doc, true, PhanGiaDo.Dung, v3, null);
            Ghi(so, "B1 lần 2", b1b);
            KhongLoiTool(so, "B1 lần 2", b1b);
            so.Kiem("B1: chạy lại không trùng", b1b.Moi.Count == 0, "thêm " + b1b.Moi.Count);

            // B2: phần Ngang (ghi kế hoạch rải để chẩn đoán chuỗi sai khoảng)
            var nkRai = new List<string>();
            var b2 = Chay(app, doc, true, PhanGiaDo.Ngang, v3, null, s => nkRai.Add(s));
            Ghi(so, "B2 cả view 3D · phần Ngang · link đã nạp", b2);
            KhongLoiTool(so, "B2", b2);
            so.Kiem("B2: có giá ngang, không khung / ê ke", b2.Moi.Count > 0 && b2.Moi.All(f => !ThuGiaDo.LaOngDung(f)),
                b2.Moi.Count + " giá · " + b2.Moi.Count(ThuGiaDo.LaOngDung) + " khung / ê ke");
            so.Kiem("B2: ống đứng không thành đầu vào (1 dòng thông tin)",
                b2.Bc != null && !b2.Bc.Dongs.Any(d => d.Ids.Any(idDung.Contains)) && (idDung.Count == 0 || b2.Bc.ThongTin.Any(t => t.Contains("đứng") && t.Contains("phần Đứng"))),
                string.Join(" | ", b2.Bc?.Dongs.Where(d => d.Ids.Any(idDung.Contains)).Select(d => d.Muc + " " + d.NoiDung).Take(3) ?? new string[0]));
            SoatKhoangGia(doc, so, b2, ongView, BangGiaDo.MacDinh(), "B2", nkRai);
            SoatTy(so, b2, tia, BangGiaDo.MacDinh(), "B2", doc, ri);
            var mau = b2.Moi.FirstOrDefault(f => !ThuGiaDo.MotTy(f));
            if (mau != null) ThuGiaDo.XuatAnh(doc, so, mau.get_BoundingBox(null), 1500, "soat_B_gia_ngang", new XYZ(1, -1, -0.5), 20);
            var b2b = Chay(app, doc, true, PhanGiaDo.Ngang, v3, null);
            Ghi(so, "B2 lần 2", b2b);
            KhongLoiTool(so, "B2 lần 2", b2b);
            so.Kiem("B2: chạy lại không trùng", b2b.Moi.Count == 0, "thêm " + b2b.Moi.Count);
        }

        /// <summary>
        /// Khung tì THẬT: tia chiếu xuống từ đáy khung + 5 mm tại 2 đầu thanh (trục X family, cách đầu 30) phải chạm mặt sàn trong ±5 mm; không chạm
        /// thì đáy khung phải đúng cao độ một level (khung theo level — sàn mở lỗ), hoặc khung đã có dòng Cần kiểm. Còn lại = lơ lửng.
        /// </summary>
        static void SoatTiSan(SoThu so, Luot l, List<FamilyInstance> khung, List<Level> tang, Func<XYZ, XYZ, double?> tia, string nhan)
        {
            if (khung.Count == 0) return;
            int tiSan = 0, theoLevel = 0, baoCao = 0;
            var loi = new List<string>();
            foreach (var f in khung)
            {
                var p = ((LocationPoint)f.Location).Point;
                double day = f.Symbol.LookupParameter("Day_thanh")?.AsDouble() ?? 0, thanh = f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0;
                double zDay = p.Z - day;
                int cham = 0;
                var doDuoc = new List<string>();
                foreach (var s in new[] { 1.0, -1.0 })
                {
                    var q = new XYZ(p.X, p.Y, zDay + 5 * MM) + f.HandOrientation * (s * (thanh / 2 - 30 * MM));
                    var d = tia(q, -XYZ.BasisZ);
                    doDuoc.Add(d == null ? "-" : Math.Round(d.Value / MM - 5).ToString());
                    if (d != null && Math.Abs(d.Value - 5 * MM) <= 5 * MM) cham++;
                }
                if (cham == 2) tiSan++;
                else if (tang.Any(lv => Math.Abs(lv.ProjectElevation - zDay) <= 2 * MM)) theoLevel++;
                else if (l.Bc != null && l.Bc.Dongs.Any(d => d.Muc != Muc.Xong && d.IdsLienQuan.Contains(Compat.Id(f.Id)))) baoCao++;
                else loi.Add(Compat.Id(f.Id) + " đáy " + Math.Round(zDay / MM) + " · sàn dưới 2 đầu " + string.Join("/", doDuoc) + " mm");
            }
            so.Kiem(nhan + ": khung tì mặt sàn thật (tia xuống 2 đầu thanh ±5) hoặc đúng cao độ level hoặc đã báo", loi.Count == 0,
                tiSan + " tì sàn · " + theoLevel + " theo level · " + baoCao + " đã báo · " + loi.Count + " lơ lửng: " + string.Join(" | ", loi.Take(5)));
            so.GhiChu("   " + nhan + " tì sàn: " + tiSan + " tì sàn / " + theoLevel + " theo level / " + baoCao + " đã báo / " + loi.Count + " lơ lửng");
        }

        /// <summary>Khoá cỡ ống gió: chữ nhật W×H (mm), tròn Ø.</summary>
        static string CoOng(Duct d)
        {
            var w = d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
            if (w != null && w.HasValue) return "R" + Math.Round(d.Width / MM) + "x" + Math.Round(d.Height / MM);
            return "T" + Math.Round((d.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.AsDouble() ?? 0) / MM);
        }

        /// <summary>Bề rộng tra bảng (mm) của ống ngang: chữ nhật theo bề NGANG thật (ống xoay 90° thì là Height), tròn Ø.</summary>
        static double BeTraBang(Duct d, Line ln, out bool tron)
        {
            var w = d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
            tron = w == null || !w.HasValue;
            if (tron) return (d.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.AsDouble() ?? 0) / MM;
            double W = d.Width / MM, H = d.Height / MM;
            var bb = d.get_BoundingBox(null);
            if (bb == null) return W;
            double cao = (bb.Max.Z - bb.Min.Z) / MM - Math.Abs(ln.Direction.Z) * ln.Length / MM;
            return Math.Abs(cao - H) <= Math.Abs(cao - W) ? W : H;
        }

        /// <summary>
        /// KHOẢNG GIÁ dọc tuyến, đo ĐỘC LẬP: chuỗi = ống gió ngang thẳng CÙNG cỡ, cùng trục (lệch ≤ 3 mm), đầu nối đầu (khe ≤ 60 mm — mối bích / union);
        /// chuỗi có ống nằm ngoài view bỏ qua (lệnh tính vị trí theo cả tuyến). Giá của chuỗi = giá mới có HT_Ong trỏ ống trong chuỗi, chiếu lên trục.
        /// Kiểm: 2 giá liền nhau ≤ K + 5 và đầu / cuối chuỗi tới giá gần nhất ≤ K + 5 (K = khoảng của dòng bảng; giá 2 lớp: lấy K lớn hơn của dòng 2 lớp);
        /// chuỗi ≥ 400 phải có giá — trừ khi lệnh đã báo (khoảng vượt / không có chỗ / 2 lớp / ống bên đỡ / Cần kiểm / Không làm cho ống của chuỗi).
        /// </summary>
        static void SoatKhoangGia(Document doc, SoThu so, Luot l, List<Duct> ongView, BangGiaDo bang, string nhan, List<string> nkRai = null)
        {
            var tatCaGia = ThuGiaDo.Gia(doc);
            var trongView = new HashSet<long>(ongView.Select(d => Compat.Id(d.Id)));
            double xa = 3000 * MM;
            double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
            foreach (var d in ongView)
            {
                var bb = d.get_BoundingBox(null);
                if (bb == null) continue;
                x0 = Math.Min(x0, bb.Min.X); y0 = Math.Min(y0, bb.Min.Y); z0 = Math.Min(z0, bb.Min.Z);
                x1 = Math.Max(x1, bb.Max.X); y1 = Math.Max(y1, bb.Max.Y); z1 = Math.Max(z1, bb.Max.Z);
            }
            if (x0 > x1) return;
            // MỌI ống gió ngang quanh vùng (cả ống ngoài view) — biết chuỗi nào bị view cắt
            var ong = new FilteredElementCollector(doc).OfClass(typeof(Duct)).WherePasses(new BoundingBoxIntersectsFilter(new Outline(
                    new XYZ(x0 - xa, y0 - xa, z0 - xa), new XYZ(x1 + xa, y1 + xa, z1 + xa)))).Cast<Duct>()
                .Where(d => d.Location is LocationCurve lc && lc.Curve is Line ln && Math.Abs(ln.Direction.Z) < 0.02).ToList();
            int n = ong.Count;
            var ln_ = ong.Select(d => (Line)((LocationCurve)d.Location).Curve).ToArray();
            var co = ong.Select(CoOng).ToArray();
            var cha = Enumerable.Range(0, n).ToArray();
            int Goc(int i) { while (cha[i] != i) { cha[i] = cha[cha[i]]; i = cha[i]; } return i; }
            double Lech(Line a, XYZ p) { var v = p - a.GetEndPoint(0); var u = a.Direction; return (v - u * v.DotProduct(u)).GetLength(); }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (co[i] != co[j]) continue;
                    Line a = ln_[i], b = ln_[j];
                    double kc = Math.Min(Math.Min(a.GetEndPoint(0).DistanceTo(b.GetEndPoint(0)), a.GetEndPoint(0).DistanceTo(b.GetEndPoint(1))),
                                         Math.Min(a.GetEndPoint(1).DistanceTo(b.GetEndPoint(0)), a.GetEndPoint(1).DistanceTo(b.GetEndPoint(1))));
                    if (kc > 60 * MM) continue;
                    if (Math.Abs(a.Direction.DotProduct(b.Direction)) < 0.9999) continue;
                    if (Lech(a, b.GetEndPoint(0)) > 3 * MM || Lech(a, b.GetEndPoint(1)) > 3 * MM) continue;
                    cha[Goc(i)] = Goc(j);
                }
            var chuoi = Enumerable.Range(0, n).GroupBy(Goc).Select(g => g.ToList()).ToList();

            // giá mới (ngang) theo ống
            var theoUid = new Dictionary<string, List<FamilyInstance>>();
            foreach (var f in l.Moi.Where(f => !ThuGiaDo.LaOngDung(f)))
                foreach (var u in ThuGiaDo.OngCua(f))
                {
                    if (!theoUid.TryGetValue(u, out var ds)) theoUid[u] = ds = new List<FamilyInstance>();
                    ds.Add(f);
                }
            bool DaBao(IEnumerable<long> ids, bool chiKhoang)
            {
                var s = new HashSet<long>(ids);
                return l.Bc != null && l.Bc.Dongs.Any(d => d.Ids.Any(s.Contains) && (chiKhoang
                    ? (d.Muc != Muc.Xong && ((d.LyDo ?? "").Contains("Khoảng giá vượt") || (d.LyDo ?? "").Contains("không giá") || (d.LyDo ?? "").Contains("Không có chỗ")
                        || (d.LyDo ?? "").Contains("2 lớp") || (d.LyDo ?? "").Contains("vướng")))
                    : (d.Muc != Muc.Xong || (d.NoiDung + " " + d.LyDo).Contains("bên đỡ") || (d.NoiDung + " " + d.LyDo).Contains("2 lớp") || (d.NoiDung + " " + d.LyDo).Contains("Đã có"))));
            }
            int soChuoi = 0, catView = 0, coGia = 0, soKhoang = 0;
            var viPham = new List<string>();
            var lechNho = new List<string>();
            foreach (var c in chuoi)
            {
                var ids = c.Select(i => Compat.Id(ong[i].Id)).ToList();
                if (!ids.Any(trongView.Contains)) continue;   // chuỗi ngoài view
                if (!ids.All(trongView.Contains)) { catView++; continue; }
                soChuoi++;
                var a = ln_[c[0]];
                var u = a.Direction;
                var g0 = a.GetEndPoint(0);
                var s = c.SelectMany(i => new[] { (ln_[i].GetEndPoint(0) - g0).DotProduct(u), (ln_[i].GetEndPoint(1) - g0).DotProduct(u) }).ToList();
                double smin = s.Min(), smax = s.Max(), L = (smax - smin) / MM;
                var gia = c.SelectMany(i => theoUid.TryGetValue(ong[i].UniqueId, out var ds) ? ds : new List<FamilyInstance>()).Distinct().ToList();
                var vt = gia.Select(f => (((LocationPoint)f.Location).Point - g0).DotProduct(u)).Select(x => (x - smin) / MM).OrderBy(x => x).ToList();
                // gộp giá trùng chỗ (2 lớp: cùng tim)
                var vtGon = new List<double>();
                foreach (var x in vt) if (vtGon.Count == 0 || x - vtGon[vtGon.Count - 1] > 5) vtGon.Add(x);
                bool tron;
                double be = BeTraBang(ong[c[0]], a, out tron);
                var dong = bang.DongCho(tron ? LoaiGiaDo.OngGioTron : LoaiGiaDo.OngGioChuNhat, be);
                double K = dong?.KhoangMaxMm > 0 ? dong.KhoangMaxMm : 1700;
                if (gia.Any(f => ThuGiaDo.OngCua(f).Length > 1))
                {
                    var d2 = bang.Dong.Where(d => d?.Loai == LoaiGiaDo.OngGio2Lop && d.KhoangMaxMm > 0).Select(d => d.KhoangMaxMm).DefaultIfEmpty(K).Max();
                    K = Math.Max(K, d2);
                }
                string ten = Compat.Id(ong[c[0]].Id) + " " + co[c[0]] + " L" + Math.Round(L);
                if (vtGon.Count == 0)
                {
                    if (L >= 400 && !DaBao(ids, false)) viPham.Add(ten + ": chuỗi ≥ 400 không giá, không lý do");
                    continue;
                }
                coGia++;
                var loiChuoi = new List<string>();
                if (vtGon[0] > K + 5) loiChuoi.Add("đầu " + Math.Round(vtGon[0]));
                if (L - vtGon[vtGon.Count - 1] > K + 5) loiChuoi.Add("cuối " + Math.Round(L - vtGon[vtGon.Count - 1]));
                for (int k = 1; k < vtGon.Count; k++)
                {
                    soKhoang++;
                    double kh = vtGon[k] - vtGon[k - 1];
                    if (kh > K + 5) loiChuoi.Add("khoảng " + Math.Round(kh) + " tại " + Math.Round(vtGon[k - 1]));
                    if (kh < 295 && lechNho.Count < 8) lechNho.Add(ten + " khoảng " + Math.Round(kh));
                }
                if (loiChuoi.Count > 0 && !DaBao(ids, true))
                {
                    viPham.Add(ten + " K" + K + " giá [" + string.Join(", ", vtGon.Select(x => Math.Round(x))) + "]: " + string.Join("; ", loiChuoi));
                    if (viPham.Count <= 6)
                    {
                        // chẩn đoán: từng ống của chuỗi (đoạn trên trục, đầu nối) + dòng báo nói tới nó
                        so.GhiChu("   [chuỗi sai] " + ten + " · giá " + string.Join(", ", gia.Select(f => Compat.Id(f.Id) + "@" + Math.Round(((((LocationPoint)f.Location).Point - g0).DotProduct(u) - smin) / MM) + "→" + string.Join("/", ThuGiaDo.OngCua(f).Select(x => doc.GetElement(x)?.Id.ToString() ?? "?")))));
                        foreach (var i in c.OrderBy(i => Math.Min((ln_[i].GetEndPoint(0) - g0).DotProduct(u), (ln_[i].GetEndPoint(1) - g0).DotProduct(u))))
                        {
                            double a0 = ((ln_[i].GetEndPoint(0) - g0).DotProduct(u) - smin) / MM, a1 = ((ln_[i].GetEndPoint(1) - g0).DotProduct(u) - smin) / MM;
                            long oid = Compat.Id(ong[i].Id);
                            so.GhiChu("      ống " + oid + " [" + Math.Round(Math.Min(a0, a1)) + "–" + Math.Round(Math.Max(a0, a1)) + "] · nối: " + DauNoiCua(ong[i])
                                + " · báo: " + string.Join(" / ", l.Bc?.Dongs.Where(d => d.Ids.Contains(oid)).Select(d => d.Muc + " " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo)) ?? new string[0]));
                        }
                        // kế hoạch rải của lệnh cho các tuyến chạm chuỗi này + giá "đã có" chặn vị trí là giá nào
                        if (nkRai != null)
                        {
                            var idSet = new HashSet<string>(ids.Select(x => x.ToString()));
                            for (int q = 0; q < nkRai.Count; q++)
                            {
                                if (!nkRai[q].StartsWith("tuyến ", StringComparison.Ordinal)) continue;
                                var dsId = nkRai[q].Substring(6).Split(' ')[0].Split(',');
                                if (!dsId.Any(idSet.Contains)) continue;
                                so.GhiChu("      [kế hoạch] " + nkRai[q]);
                                for (int r = q + 1; r < nkRai.Count && nkRai[r].StartsWith("   bỏ", StringComparison.Ordinal); r++)
                                {
                                    string ghi = nkRai[r];
                                    var m = System.Text.RegularExpressions.Regex.Match(ghi, @"\((-?\d+), (-?\d+), (-?\d+)\)");
                                    if (m.Success)
                                    {
                                        var pt = new XYZ(double.Parse(m.Groups[1].Value) * MM, double.Parse(m.Groups[2].Value) * MM, double.Parse(m.Groups[3].Value) * MM);
                                        var chan = tatCaGia.Where(f => ((LocationPoint)f.Location).Point.DistanceTo(pt) < 3 * MM).ToList();
                                        ghi += " ← " + (chan.Count == 0 ? "(không thấy giá ở điểm đó)" : string.Join(", ", chan.Select(f => Compat.Id(f.Id) + " " + ThuGiaDo.TenGia(f) + " ống " + string.Join("/", ThuGiaDo.OngCua(f).Select(x => doc.GetElement(x)?.Id.ToString() ?? "?")))));
                                    }
                                    so.GhiChu("      " + ghi);
                                }
                            }
                        }
                    }
                }
            }
            so.Kiem(nhan + ": khoảng giá dọc mọi chuỗi ống thẳng ≤ K của bảng (+5), đầu / cuối ≤ K, chuỗi ≥ 400 có giá — hoặc đã báo", viPham.Count == 0,
                viPham.Count + " chuỗi sai: " + string.Join(" | ", viPham.Take(6)));
            so.GhiChu("   " + nhan + " khoảng giá: " + soChuoi + " chuỗi trọn trong view (" + coGia + " có giá, " + soKhoang + " khoảng) · " + catView + " chuỗi bị view cắt — bỏ qua"
                + (lechNho.Count > 0 ? " · khoảng < 295: " + string.Join(" | ", lechNho) : ""));
        }

        /// <summary>
        /// TY đo ĐỘC LẬP: mỗi giá ngang có tắc kê (giá dưới cặp 2 lớp bắt vào thanh trên — bỏ), mỗi ty (tâm ± (thanh / 2 − ty cách đầu) theo trục X family;
        /// đai tròn 1 ty ở tâm): tia chiếu LÊN từ gốc + 1 mm tới mặt dưới sàn / dầm / mái gần nhất (cả link). Chieu_dai_ty phải = khoảng THẤP nhất
        /// của các ty (±bước làm tròn + 5) và mọi ty đều chạm — hoặc giá đã có dòng Cần kiểm / Không làm.
        /// </summary>
        static void SoatTy(SoThu so, Luot l, Func<XYZ, XYZ, double?> tia, BangGiaDo bang, string nhan, Document doc = null, ReferenceIntersector ri = null)
        {
            var gia = l.Moi.Where(f => !ThuGiaDo.LaOngDung(f)).ToList();
            const int ToiDa = 800;
            int soDo = 0, dung = 0, daBao = 0, duoi2Lop = 0, chamTia = 0;
            var loi = new List<string>();
            double dungSai = Math.Max(10, bang.TyLamTronMm) + 5;
            foreach (var f in gia.Take(ToiDa))
            {
                if (f.LookupParameter("Co_tac_ke")?.AsInteger() == 0) { duoi2Lop++; continue; }
                var p = ((LocationPoint)f.Location).Point;
                double ty = (f.LookupParameter("Chieu_dai_ty")?.AsDouble() ?? 0) / MM, thanh = f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0;
                double nua = thanh / 2 - ThuGiaDo.TyCachDau(f);
                var cacTy = ThuGiaDo.MotTy(f) ? new[] { p } : new[] { p + f.HandOrientation * nua, p - f.HandOrientation * nua };
                var doTy = cacTy.Select(t => tia(new XYZ(t.X, t.Y, p.Z + 1 * MM), XYZ.BasisZ)).Select(d => d == null ? (double?)null : d.Value / MM + 1).ToList();
                soDo++;
                if (doTy.Any(x => x != null)) chamTia++;
                bool ok = doTy.All(x => x != null) && Math.Abs(ty - doTy.Min(x => x.Value)) <= dungSai;
                if (ok) { dung++; continue; }
                if (l.Bc != null && l.Bc.Dongs.Any(d => d.Muc != Muc.Xong && d.IdsLienQuan.Contains(Compat.Id(f.Id)))) { daBao++; continue; }
                loi.Add(Compat.Id(f.Id) + " " + f.Symbol.Name + " ty " + Math.Round(ty) + " / đo " + string.Join("/", doTy.Select(x => x == null ? "-" : Math.Round(x.Value).ToString())));
                if (doc != null && ri != null && loi.Count <= 6)
                {
                    // chẩn đoán: tia chạm gì; kho kết cấu của lệnh (dựng lại quanh giá) thấy mặt dưới nào + kho đọc từng phần tử ra sao
                    var nkKho = new List<string>();
                    KhoKetCau.NhatKyThu = s => nkKho.Add(s);
                    KhoKetCau kho;
                    try { kho = KhoKetCau.Dung(doc, p - new XYZ(3, 3, 1), p + new XYZ(3, 3, 6000 * MM)); }
                    finally { KhoKetCau.NhatKyThu = null; }
                    so.GhiChu("      [kho đọc] " + string.Join(" | ", nkKho) + (kho.CanhBao.Count > 0 ? " · cảnh báo: " + string.Join("; ", kho.CanhBao) : ""));
                    foreach (var t in cacTy)
                    {
                        var q = new XYZ(t.X, t.Y, p.Z + 1 * MM);
                        var mt = kho.MatTren(new XYZ(t.X, t.Y, p.Z), 6000 * MM, out bool trong);
                        so.GhiChu("      [ty sai] giá " + Compat.Id(f.Id) + " ty tại (" + Math.Round(t.X * 304.8) + ", " + Math.Round(t.Y * 304.8) + ", z " + Math.Round(p.Z * 304.8) + ") ống " + string.Join("/", ThuGiaDo.OngCua(f).Select(x => doc.GetElement(x)?.Id.ToString() ?? "?"))
                            + " · tia: " + TiaCham(doc, ri, q, XYZ.BasisZ) + " · kho lệnh: " + (mt == null ? "không thấy" : Math.Round((mt.Value - p.Z) / MM) + " mm") + (trong ? " (trong kết cấu)" : "")
                            + " · kho " + kho.SoPhanTu + " phần tử, " + kho.SoTamGiac + " tam giác");
                    }
                    // hình học phần tử tia chạm: các mặt hướng xuống (cao độ so gốc giá) — kho bỏ sót vì sao
                    var r0 = ri.FindNearest(new XYZ(cacTy[0].X, cacTy[0].Y, p.Z + 1 * MM), XYZ.BasisZ);
                    if (r0 != null) so.GhiChu("      [hình dầm] " + HinhPhanTu(doc, r0.GetReference(), p.Z));
                }
            }
            if (chamTia == 0 && soDo > 0) { so.Bo(nhan + ": ty đo bằng tia", "tia không chạm kết cấu nào (" + soDo + " giá) — tia không thấy link?"); return; }
            so.Kiem(nhan + ": ty = khoảng tới mặt dưới kết cấu (tia lên, ±" + dungSai + " mm) hoặc giá đã báo Cần kiểm", loi.Count == 0,
                dung + " đúng · " + daBao + " đã báo · " + loi.Count + " sai: " + string.Join(" | ", loi.Take(6)));
            so.GhiChu("   " + nhan + " ty: đo " + soDo + " giá (" + duoi2Lop + " giá dưới 2 lớp bỏ qua" + (gia.Count > ToiDa ? ", chỉ " + ToiDa + "/" + gia.Count + " giá đầu" : "") + ") · "
                + dung + " đúng · " + daBao + " đã báo · " + loi.Count + " sai");
        }
    }
}
