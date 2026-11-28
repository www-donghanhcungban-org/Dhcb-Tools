using System;
using System.Collections.Generic;
using System.IO;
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
    /// C — SOÁT 23/11 GIÁ NGANG: các lỗi đã xác nhận #1–#8, #10, #11 (kiem_thu\tam\soat_2311_giado.md). Mỗi lỗi một cảnh dựng ở CHỖ TRỐNG (ngoài hộp
    /// MEP của tầng + 160 m; mỗi cảnh cách nhau 25 m theo Y), chạy lệnh qua móc thử (Tự chọn), kiểm ĐỘC LẬP với lệnh: vị trí giá đo từ LocationPoint
    /// dọc trục ống, ống của giá theo HT_Ong, dòng báo cáo theo Id ống. Một cảnh hỏng không làm rơi cảnh khác.
    /// </summary>
    public sealed partial class ThuSoatGiaDo
    {
        /// <summary>Bối cảnh dựng: gốc cảnh (x, y, cao độ level view) + type sẵn có trong tệp thử.</summary>
        sealed class CanhC
        {
            public Document Doc;
            public Level Lv;
            public double Z0;
            public XYZ G;
            public DuctType KOngGio;
            public MechanicalSystemType HeGio;
            public FloorType KSan;
            public WallType KTuong;
        }

        static void SoatNgang2311(UIApplication app, Document doc, SoThu so, ViewPlan view, BoundingBoxXYZ hopTang)
        {
            var lv = view.GenLevel;
            var c0 = new CanhC
            {
                Doc = doc, Lv = lv, Z0 = lv?.ProjectElevation ?? 0,
                KOngGio = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).Cast<DuctType>().FirstOrDefault(t => t.Shape == ConnectorProfileType.Rectangular),
                HeGio = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>().FirstOrDefault(t => t.SystemClassification == MEPSystemClassification.SupplyAir),
                KSan = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(t => !t.IsFoundationSlab),
                KTuong = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().FirstOrDefault(t => t.Kind == WallKind.Basic && t.Width > 50 * MM),
            };
            var thieu = new List<string>();
            if (lv == null) thieu.Add("level view");
            if (c0.KOngGio == null) thieu.Add("type ống gió chữ nhật");
            if (c0.HeGio == null) thieu.Add("hệ Supply Air");
            if (c0.KSan == null) thieu.Add("type sàn");
            if (c0.KTuong == null) thieu.Add("type tường cơ bản");
            if (thieu.Count > 0) { so.Bo("C soát giá ngang 23/11", "file thiếu " + string.Join(", ", thieu)); return; }
            double x0 = (hopTang?.Max.X ?? 0) + 160000 * MM, y0 = hopTang?.Min.Y ?? 0;
            int thu = 0;
            void Canh(string ten, Action<CanhC> lam)
            {
                var c = new CanhC
                {
                    Doc = doc, Lv = lv, Z0 = c0.Z0, G = new XYZ(x0, y0 + (thu++) * 25000 * MM, c0.Z0), KOngGio = c0.KOngGio, HeGio = c0.HeGio, KSan = c0.KSan, KTuong = c0.KTuong,
                };
                try { lam(c); }
                catch (Exception ex) { so.Kiem("C " + ten, false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
                finally { DatLaiMoc(); }
            }
            so.GhiChu("C — SOÁT 23/11 GIÁ NGANG: cảnh dựng từ x = hộp MEP + 160 m, mỗi cảnh cách 25 m theo Y");
            Canh("#3 dời giá rồi chạy lại", c => C3DoiGia(app, c, so));
            Canh("#2 ống gió: giá cũ chỉ một ống của cặp", c => C2GiaCuMotOng(app, c, so));
            Canh("#2/#3 đoạn chung 2 lớp bị chặn kín", c => C2DoanChungBiChan(app, c, so));
            Canh("#5a bảng thiếu dòng cho ống trên 2 lớp", c => C5BangThieuDong(app, c, so));
            Canh("#5b đoạn ngoài 2 lớp không có chỗ", c => C5DoanNgoaiVuong(app, c, so));
            Canh("#7 ống tầng trên không chắn ty", c => C7OngTangTren(app, c, so));
            Canh("#6 giá né tường", c => C6NeTuong(app, c, so));
            Canh("#1 ống nước nhỏ đi sát nhau", c => C1OngNhoSatNhau(app, c, so));
            Canh("#2 ống nước: giá cũ chỉ một ống của trạm chung", c => C2OngNuocGiaCu(app, c, so));
            Canh("#4 family giá riêng không mang tên HT2", c => C4FamilyRieng(app, c, so));
            Canh("#8 sàn dốc không báo nhầm sát mép", c => C8SanDoc(app, c, so));
            Canh("#10 máng trong file link", c => C10MangLink(app, c, so));
        }

        // ---------------- dựng / đo chung ----------------

        static XYZ Pc(CanhC c, double xMm, double yMm, double zMm) => new XYZ(c.G.X + xMm * MM, c.G.Y + yMm * MM, c.Z0 + zMm * MM);

        static Duct OngGioC(CanhC c, double xa, double ya, double xb, double yb, double zMm, double w, double h)
        {
            var d = Duct.Create(c.Doc, c.HeGio.Id, c.KOngGio.Id, c.Lv.Id, Pc(c, xa, ya, zMm), Pc(c, xb, yb, zMm));
            d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(w * MM);
            d.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(h * MM);
            return d;
        }

        /// <summary>Sàn chữ nhật (mm quanh gốc cảnh), mặt sàn ở level + <paramref name="caoMm"/>.</summary>
        static Floor SanC(CanhC c, double xa, double ya, double xb, double yb, double caoMm)
        {
            var g = new[] { Pc(c, xa, ya, 0), Pc(c, xb, ya, 0), Pc(c, xb, yb, 0), Pc(c, xa, yb, 0) };
            var vong = new CurveLoop();
            for (int i = 0; i < 4; i++) vong.Append(Line.CreateBound(g[i], g[(i + 1) % 4]));
            var san = Floor.Create(c.Doc, new List<CurveLoop> { vong }, c.KSan.Id, c.Lv.Id);
            san.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.Set(caoMm * MM);
            return san;
        }

        static Wall TuongC(CanhC c, double xa, double ya, double xb, double yb, double caoMm)
            => Wall.Create(c.Doc, Line.CreateBound(Pc(c, xa, ya, 0), Pc(c, xb, yb, 0)), c.KTuong.Id, c.Lv.Id, caoMm * MM, 0, false, false);

        /// <summary>Giá mới đỡ <paramref name="o"/> (HT_Ong chứa UniqueId của nó).</summary>
        static List<FamilyInstance> GiaCua(IEnumerable<FamilyInstance> moi, Element o) => moi.Where(f => ThuGiaDo.OngCua(f).Contains(o.UniqueId)).ToList();

        /// <summary>Vị trí giá dọc trục ống (mm, mặt bằng, từ đầu 0 của đường định vị).</summary>
        static double DocTruc(Element o, FamilyInstance f)
        {
            var ln = (Line)((LocationCurve)o.Location).Curve;
            var p = ((LocationPoint)f.Location).Point;
            var a = ln.GetEndPoint(0);
            var u = new XYZ(ln.Direction.X, ln.Direction.Y, 0).Normalize();
            return new XYZ(p.X - a.X, p.Y - a.Y, 0).DotProduct(u) / MM;
        }

        static double[] ViTri(IEnumerable<FamilyInstance> moi, Element o) => GiaCua(moi, o).Select(f => Math.Round(DocTruc(o, f))).OrderBy(x => x).ToArray();

        static bool CoDong(BaoCao bc, Muc muc, ElementId id, Func<string, bool> lyDo)
            => bc != null && bc.Dongs.Any(d => d.Muc == muc && d.Ids.Contains(Compat.Id(id)) && lyDo(d.LyDo ?? ""));

        static bool CoXong(BaoCao bc, ElementId id, string dauNoiDung)
            => bc != null && bc.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(id)) && (d.NoiDung ?? "").StartsWith(dauNoiDung, StringComparison.Ordinal));

        static string DongCuaBc(BaoCao bc, ElementId id)
            => bc == null ? "" : string.Join(" | ", bc.Dongs.Where(d => d.Ids.Contains(Compat.Id(id))).Select(d => d.Muc + " " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo)));

        static Luot TuChon(UIApplication app, Document doc, BangGiaDo bang, params Element[] chon)
        {
            app.ActiveUIDocument.Selection.SetElementIds(chon.Select(e => e.Id).ToList());
            return Chay(app, doc, false, PhanGiaDo.Ngang, null, bang);
        }

        static ThuGiaDo.LuotHe TuChonHe(UIApplication app, Document doc, VungGiaDo vung, params Element[] chon)
        {
            app.ActiveUIDocument.Selection.SetElementIds(chon.Select(e => e.Id).ToList());
            return ThuGiaDo.ChayVung(app, doc, vung, false);
        }

        // ---------------- #3: dời giá rồi chạy lại ----------------

        /// <summary>
        /// #3: ống 600x300 thẳng L = 4400 → 500 / 2200 / 3900. Dời giá giữa −800 (trong nửa khoảng 850) rồi chạy lại: 0 giá mới, Cần kiểm "Khoảng giá
        /// vượt … giá đã có lệch chỗ" nêu ống, không "Đã có giá". Đối chứng −900 (quá nửa khoảng): đúng 1 giá mới ở 2200, không câu khoảng vượt.
        /// </summary>
        static void C3DoiGia(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct a, b;
            using (var t = new Transaction(doc, "HT2 soát C #3: dựng"))
            {
                t.Start();
                SanC(c, -1000, -2000, 5400, 5000, 4500);
                a = OngGioC(c, 0, 0, 4400, 0, 2800, 600, 300);
                b = OngGioC(c, 0, 3000, 4400, 3000, 2800, 600, 300);
                t.Commit();
            }
            var l1 = TuChon(app, doc, null, a, b);
            Ghi(so, "C #3 lần 1", l1);
            var va = ViTri(l1.Moi, a);
            var vb = ViTri(l1.Moi, b);
            bool Ba(double[] v) => v.Length == 3 && Math.Abs(v[0] - 500) <= 5 && Math.Abs(v[1] - 2200) <= 5 && Math.Abs(v[2] - 3900) <= 5;
            so.Kiem("C #3: lần 1 mỗi ống 3 giá ở 500 / 2200 / 3900", Ba(va) && Ba(vb), "A " + string.Join("/", va) + " · B " + string.Join("/", vb));
            if (!Ba(va) || !Ba(vb)) return;
            var giuaA = GiaCua(l1.Moi, a).OrderBy(f => DocTruc(a, f)).ElementAt(1);
            var giuaB = GiaCua(l1.Moi, b).OrderBy(f => DocTruc(b, f)).ElementAt(1);
            using (var t = new Transaction(doc, "HT2 soát C #3: dời giá giữa"))
            {
                t.Start();
                ElementTransformUtils.MoveElement(doc, giuaA.Id, new XYZ(-800 * MM, 0, 0));
                ElementTransformUtils.MoveElement(doc, giuaB.Id, new XYZ(-900 * MM, 0, 0));
                t.Commit();
            }
            var l2 = TuChon(app, doc, null, a, b);
            Ghi(so, "C #3 lần 2 (A dời −800, B dời −900)", l2);
            KhongLoiTool(so, "C #3 lần 2", l2);
            so.Kiem("C #3: dời −800 → 0 giá mới, Cần kiểm \"Khoảng giá vượt … giá đã có lệch chỗ\" nêu ống, không \"Đã có giá\"",
                GiaCua(l2.Moi, a).Count == 0 && CoDong(l2.Bc, Muc.CanKiem, a.Id, x => x.StartsWith("Khoảng giá vượt", StringComparison.Ordinal) && x.Contains("giá đã có lệch chỗ"))
                && !CoXong(l2.Bc, a.Id, "Đã có giá"), DongCua(l2, a.Id));
            var vb2 = ViTri(l2.Moi, b);
            so.Kiem("C #3 đối chứng: dời −900 → đúng 1 giá mới ở 2200, không câu \"Khoảng giá vượt\"",
                vb2.Length == 1 && Math.Abs(vb2[0] - 2200) <= 5 && !CoDong(l2.Bc, Muc.CanKiem, b.Id, x => x.StartsWith("Khoảng giá vượt", StringComparison.Ordinal)),
                string.Join("/", vb2) + " · " + DongCua(l2, b.Id));
        }

        // ---------------- #2 ống gió: giá cũ chỉ đỡ một ống của cặp 2 lớp ----------------

        /// <summary>
        /// #2: 2 cặp ống chồng 6 m (trên 400x200 tâm 3000, dưới 800x300 tâm 2450, khe 300). Lần 1 Tự chọn CHỈ ống trên của cặp A + CHỈ ống dưới của cặp B;
        /// lần 2 chọn cả 4: không giá 2 lớp chồng giá cũ; ống thiếu giá không "Đã có giá" mà có Cần kiểm "2 lớp: giá cũ chỉ đỡ …" nêu nó.
        /// </summary>
        static void C2GiaCuMotOng(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct aT, aD, bT, bD;
            using (var t = new Transaction(doc, "HT2 soát C #2: dựng 2 cặp ống chồng"))
            {
                t.Start();
                SanC(c, -1000, -2000, 7000, 6000, 4500);
                aT = OngGioC(c, 0, 0, 6000, 0, 3000, 400, 200);
                aD = OngGioC(c, 0, 0, 6000, 0, 2450, 800, 300);
                bT = OngGioC(c, 0, 4000, 6000, 4000, 3000, 400, 200);
                bD = OngGioC(c, 0, 4000, 6000, 4000, 2450, 800, 300);
                t.Commit();
            }
            var l1 = TuChon(app, doc, null, aT, bD);
            Ghi(so, "C #2 lần 1 (chỉ ống trên cặp A + ống dưới cặp B)", l1);
            so.Kiem("C #2: lần 1 có giá đơn trên ống trên A và ống dưới B", GiaCua(l1.Moi, aT).Count > 0 && GiaCua(l1.Moi, bD).Count > 0,
                GiaCua(l1.Moi, aT).Count + " / " + GiaCua(l1.Moi, bD).Count);
            var l2 = TuChon(app, doc, null, aT, aD, bT, bD);
            Ghi(so, "C #2 lần 2 (cả 4 ống)", l2);
            KhongLoiTool(so, "C #2 lần 2", l2);
            so.Kiem("C #2: cặp A — ống dưới không \"Đã có giá\", Cần kiểm \"2 lớp: giá cũ chỉ đỡ ống trên\" nêu ống dưới, không giá mới trên cặp",
                !CoXong(l2.Bc, aD.Id, "Đã có giá") && CoDong(l2.Bc, Muc.CanKiem, aD.Id, x => x.StartsWith("2 lớp: giá cũ chỉ đỡ ống trên", StringComparison.Ordinal))
                && GiaCua(l2.Moi, aT).Count + GiaCua(l2.Moi, aD).Count == 0, DongCua(l2, aD.Id));
            so.Kiem("C #2: cặp B — ống trên không \"Đã có giá\", Cần kiểm \"2 lớp: giá cũ chỉ đỡ ống dưới\" nêu ống trên, không giá mới trên cặp",
                !CoXong(l2.Bc, bT.Id, "Đã có giá") && CoDong(l2.Bc, Muc.CanKiem, bT.Id, x => x.StartsWith("2 lớp: giá cũ chỉ đỡ ống dưới", StringComparison.Ordinal))
                && GiaCua(l2.Moi, bT).Count + GiaCua(l2.Moi, bD).Count == 0, DongCua(l2, bT.Id));
        }

        /// <summary>
        /// #2 / #3: ống trên 400x200 dài 6000, ống dưới 800x300 dài 800 nằm giữa (đoạn chung 2600–3400); ống 1500x300 cắt ngang phía trên phủ kín đoạn
        /// chung → Cần kiểm "2 lớp: Không có chỗ đặt giá" nêu CẢ 2 ống; ống dưới không có dòng Xong ("Đã có giá" / "Đỡ bằng giá 2 lớp").
        /// </summary>
        static void C2DoanChungBiChan(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct tren, duoi;
            using (var t = new Transaction(doc, "HT2 soát C #2/#3: dựng đoạn chung bị chặn"))
            {
                t.Start();
                SanC(c, -1000, -4000, 7000, 4000, 4500);
                tren = OngGioC(c, 0, 0, 6000, 0, 3000, 400, 200);
                duoi = OngGioC(c, 2600, 0, 3400, 0, 2450, 800, 300);
                OngGioC(c, 3000, -3000, 3000, 3000, 3500, 1500, 300);
                t.Commit();
            }
            var l = TuChon(app, doc, null, tren, duoi);
            Ghi(so, "C #2/#3 đoạn chung bị chặn", l);
            KhongLoiTool(so, "C #2/#3", l);
            so.Kiem("C #2/#3: Cần kiểm \"2 lớp: Không có chỗ đặt giá\" nêu cả ống trên lẫn ống dưới; ống dưới không có dòng Xong",
                CoDong(l.Bc, Muc.CanKiem, tren.Id, x => x.StartsWith("2 lớp: Không có chỗ", StringComparison.Ordinal))
                && CoDong(l.Bc, Muc.CanKiem, duoi.Id, x => x.StartsWith("2 lớp: Không có chỗ", StringComparison.Ordinal))
                && !(l.Bc?.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(duoi.Id))) ?? true),
                DongCua(l, tren.Id) + " || " + DongCua(l, duoi.Id));
        }

        // ---------------- #5: tuyến có giá 2 lớp nuốt lỗi phần giá đơn ----------------

        /// <summary>
        /// #5a: bảng bỏ dòng chữ nhật 1500–99999; ống trên 1600x400 dài 8000, ống dưới 1000x300 dài 2000 ở giữa (khe 300) → Không làm "Bảng giá chưa có
        /// dòng cho ống rộng 1600" nêu ống trên; ống trên vẫn có giá 2 lớp (chỉ trên đoạn chung); ống dưới không có dòng Không làm.
        /// </summary>
        static void C5BangThieuDong(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct tren, duoi;
            using (var t = new Transaction(doc, "HT2 soát C #5a: dựng"))
            {
                t.Start();
                SanC(c, -1000, -3000, 9000, 3000, 4500);
                tren = OngGioC(c, 0, 0, 8000, 0, 3000, 1600, 400);
                duoi = OngGioC(c, 3000, 0, 5000, 0, 2350, 1000, 300);
                t.Commit();
            }
            var bang = BangGiaDo.MacDinh();
            bang.Dong.RemoveAll(d => d?.Loai == LoaiGiaDo.OngGioChuNhat && d.DenMm > 1500 + 1e-6);
            var l = TuChon(app, doc, bang, tren, duoi);
            Ghi(so, "C #5a bảng thiếu dòng > 1500", l);
            KhongLoiTool(so, "C #5a", l);
            var giaTren = GiaCua(l.Moi, tren);
            so.Kiem("C #5a: Không làm \"Bảng giá chưa có dòng cho ống rộng 1600\" nêu ống trên; ống trên có giá 2 lớp chỉ trên đoạn chung; ống dưới không Không làm",
                CoDong(l.Bc, Muc.KhongLam, tren.Id, x => x.Contains("Bảng giá chưa có dòng cho ống rộng 1600")) && giaTren.Count > 0 && GiaCua(l.Moi, duoi).Count > 0
                && giaTren.All(f => DocTruc(tren, f) > 3000 - 5 && DocTruc(tren, f) < 5000 + 5)
                && !(l.Bc?.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(duoi.Id))) ?? true),
                giaTren.Count + " giá trên ống trên · " + DongCua(l, tren.Id) + " || " + DongCua(l, duoi.Id));
        }

        /// <summary>
        /// #5b: ống trên 800x300 dài 4000, ống dưới 600x300 dài 4800 (chìa ra 800 khỏi đoạn chung, khe 150); ống 500x250 cắt ngang phía trên phần chìa
        /// (x = 4550) → Cần kiểm "Đoạn ngoài giá 2 lớp: Không có chỗ…" nêu ống dưới, KHÔNG Xong "Đỡ bằng giá 2 lớp".
        /// </summary>
        static void C5DoanNgoaiVuong(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct tren, duoi;
            using (var t = new Transaction(doc, "HT2 soát C #5b: dựng"))
            {
                t.Start();
                SanC(c, -1000, -4000, 6000, 4000, 4500);
                tren = OngGioC(c, 0, 0, 4000, 0, 3000, 800, 300);
                duoi = OngGioC(c, 0, 0, 4800, 0, 2550, 600, 300);
                OngGioC(c, 4550, -3000, 4550, 3000, 3300, 500, 250);
                t.Commit();
            }
            var l = TuChon(app, doc, null, tren, duoi);
            Ghi(so, "C #5b đoạn ngoài bị chặn", l);
            KhongLoiTool(so, "C #5b", l);
            so.Kiem("C #5b: Cần kiểm \"Đoạn ngoài giá 2 lớp: Không có chỗ…\" nêu ống dưới, không Xong \"Đỡ bằng giá 2 lớp\"",
                CoDong(l.Bc, Muc.CanKiem, duoi.Id, x => x.StartsWith("Đoạn ngoài giá 2 lớp:", StringComparison.Ordinal) && x.Contains("Không có chỗ"))
                && !CoXong(l.Bc, duoi.Id, "Đỡ bằng giá 2 lớp"), DongCua(l, duoi.Id));
        }

        // ---------------- #7: ống tầng trên không chắn ty ----------------

        /// <summary>
        /// #7: sàn mặt +4000; ống 600x300 tâm 2400 dài 6000; ống 500x250 tâm 4600 (TRÊN sàn) cắt ở x = 2200 → giá ở 2200 không dời; đối chứng ống 500x250
        /// tâm 3000 (DƯỚI sàn) cắt ở x = 3900 → giá vẫn né (không giá trong 3590–4210); không Cần kiểm khoảng / chỗ đặt.
        /// </summary>
        static void C7OngTangTren(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct chinh;
            using (var t = new Transaction(doc, "HT2 soát C #7: dựng"))
            {
                t.Start();
                SanC(c, -1000, -4000, 7000, 4000, 4000);
                chinh = OngGioC(c, 0, 0, 6000, 0, 2400, 600, 300);
                OngGioC(c, 2200, -3000, 2200, 3000, 4600, 500, 250);
                OngGioC(c, 3900, -3000, 3900, 3000, 3000, 500, 250);
                t.Commit();
            }
            var l = TuChon(app, doc, null, chinh);
            Ghi(so, "C #7 ống trên sàn / dưới sàn", l);
            KhongLoiTool(so, "C #7", l);
            var vt = ViTri(l.Moi, chinh);
            so.Kiem("C #7: ống nằm TRÊN sàn không làm giá dời — có giá ở 2200 (±5)", vt.Any(x => Math.Abs(x - 2200) <= 5), string.Join("/", vt));
            so.Kiem("C #7 đối chứng: ống DƯỚI sàn vẫn làm giá né (không giá trong 3590–4210)", vt.Length > 0 && vt.All(x => x <= 3590 + 1 || x >= 4210 - 1), string.Join("/", vt));
            so.Kiem("C #7: không Cần kiểm khoảng vượt / không có chỗ cho ống chính",
                !CoDong(l.Bc, Muc.CanKiem, chinh.Id, x => x.StartsWith("Khoảng giá vượt", StringComparison.Ordinal) || x.Contains("Không có chỗ")), DongCua(l, chinh.Id));
        }

        // ---------------- #6: giá né tường ----------------

        /// <summary>
        /// #6: sàn mặt +4000. Ống gió 800x400 (tâm 2800) dài 6000 xuyên: (1) tường vuông góc tim x = 2200 cao 3800; (2) tường xiên 45° qua x = 2200;
        /// (3) tường THẤP 1500 (dưới đáy ống) → vị trí như không tường. Thêm ống CHW DN50 + máng 300x100 xuyên tường vuông góc. Kiểm: thanh / đai
        /// không chạm dải tường (đo hình: đầu thanh theo HandOrientation), khoảng ≤ khoảng bảng hoặc có Cần kiểm; chạy lại 0 giá mới.
        /// </summary>
        static void C6NeTuong(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct o1, o2, o3;
            Wall w1, w2;
            Pipe ong = null;
            CableTray mang = null;
            Wall w4 = null, w5 = null;
            var heLanh = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().OrderBy(x => x.Name.Length)
                .FirstOrDefault(x => x.SystemClassification == MEPSystemClassification.SupplyHydronic);
            var kOng = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault(x => x.Name.IndexOf("Steel", StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault();
            var kMang = new FilteredElementCollector(doc).OfClass(typeof(CableTrayType)).Cast<CableTrayType>().FirstOrDefault();
            using (var t = new Transaction(doc, "HT2 soát C #6: dựng tường + ống"))
            {
                t.Start();
                SanC(c, -1000, -3000, 7000, 22000, 4000);
                o1 = OngGioC(c, 0, 0, 6000, 0, 2800, 800, 400);
                w1 = TuongC(c, 2200, -2000, 2200, 2000, 3800);
                o2 = OngGioC(c, 0, 6000, 6000, 6000, 2800, 800, 400);
                w2 = TuongC(c, 200, 4000, 4200, 8000, 3800);
                o3 = OngGioC(c, 0, 12000, 6000, 12000, 2800, 800, 400);
                TuongC(c, 2200, 10000, 2200, 14000, 1500);
                if (heLanh != null && kOng != null)
                {
                    ong = Pipe.Create(doc, heLanh.Id, kOng.Id, c.Lv.Id, Pc(c, 0, 16000, 2800), Pc(c, 6000, 16000, 2800));
                    ong.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 * MM);
                    w4 = TuongC(c, 2200, 15000, 2200, 17000, 3800);
                }
                if (kMang != null)
                {
                    mang = CableTray.Create(doc, kMang.Id, Pc(c, 0, 19000, 2800), Pc(c, 6000, 19000, 2800), c.Lv.Id);
                    mang.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM).Set(300 * MM);
                    mang.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM).Set(100 * MM);
                    w5 = TuongC(c, 2200, 18000, 2200, 20000, 3800);
                }
                t.Commit();
            }
            double day = c.KTuong.Width / MM;
            so.GhiChu("C #6: tường " + c.KTuong.Name + " dày " + Math.Round(day));

            // thanh / đai của giá: đoạn tâm ± nửa dài theo HandOrientation (quang treo / đai tròn: ± Ø/2) — khoảng cách nhỏ nhất tới tim tường phải > dày / 2
            double CachTuong(FamilyInstance f, Wall w)
            {
                var ln = (Line)((LocationCurve)w.Location).Curve;
                XYZ a = ln.GetEndPoint(0), u = new XYZ(ln.Direction.X, ln.Direction.Y, 0).Normalize(), p = ((LocationPoint)f.Location).Point, h = f.HandOrientation;
                double nua = ((f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0) > 0 ? f.LookupParameter("Chieu_dai_thanh").AsDouble() : f.LookupParameter("Duong_kinh")?.AsDouble() ?? 0) / 2;
                double tot = double.MaxValue;
                for (int i = 0; i <= 20; i++)
                {
                    var q = p + h * (nua * (i / 10.0 - 1));
                    double kc = Math.Abs((q.X - a.X) * u.Y - (q.Y - a.Y) * u.X);
                    tot = Math.Min(tot, kc);
                }
                return tot / MM;
            }
            string KiemTuong(IEnumerable<FamilyInstance> gia, Wall w)
                => string.Join(", ", gia.Select(f => Math.Round(CachTuong(f, w))).Where(kc => kc <= day / 2 + 1).Select(kc => kc.ToString()));

            var lg = TuChon(app, doc, null, o1, o2, o3);
            Ghi(so, "C #6 ống gió qua tường", lg);
            KhongLoiTool(so, "C #6 ống gió", lg);
            string Khoang(Luot l, Element o, double S)
            {
                var v = ViTri(l.Moi, o);
                double dai = ((LocationCurve)o.Location).Curve.Length / MM;
                if (v.Length == 0) return "không giá";
                var loi = new List<string>();
                if (v[0] > S + 5) loi.Add("đầu " + v[0]);
                if (dai - v[v.Length - 1] > S + 5) loi.Add("cuối " + Math.Round(dai - v[v.Length - 1]));
                for (int i = 1; i < v.Length; i++) if (v[i] - v[i - 1] > S + 5) loi.Add("khoảng " + (v[i] - v[i - 1]));
                return loi.Count == 0 || CoDong(l.Bc, Muc.CanKiem, o.Id, x => x.Contains("Khoảng giá vượt") || x.Contains("không giá")) ? "" : string.Join(" ", loi);
            }
            var c1 = KiemTuong(GiaCua(lg.Moi, o1), w1);
            so.Kiem("C #6: tường vuông góc — không thanh nào chạm dải tường, khoảng ≤ 1700 hoặc có Cần kiểm", GiaCua(lg.Moi, o1).Count > 0 && c1.Length == 0 && Khoang(lg, o1, 1700).Length == 0,
                string.Join("/", ViTri(lg.Moi, o1)) + (c1.Length > 0 ? " · chạm (mm tới tim): " + c1 : "") + " " + Khoang(lg, o1, 1700));
            var c2 = KiemTuong(GiaCua(lg.Moi, o2), w2);
            so.Kiem("C #6: tường xiên 45° — không thanh nào chạm dải tường, khoảng ≤ 1700 hoặc có Cần kiểm", GiaCua(lg.Moi, o2).Count > 0 && c2.Length == 0 && Khoang(lg, o2, 1700).Length == 0,
                string.Join("/", ViTri(lg.Moi, o2)) + (c2.Length > 0 ? " · chạm (mm tới tim): " + c2 : "") + " " + Khoang(lg, o2, 1700));
            var v3 = ViTri(lg.Moi, o3);
            var mong3 = new[] { 500.0, 2200, 3900, 5500 };
            so.Kiem("C #6: tường thấp dưới đáy ống → vị trí như không tường (500 / 2200 / 3900 / 5500)",
                v3.Length == mong3.Length && v3.Zip(mong3, (x, y) => Math.Abs(x - y) <= 5).All(x => x), string.Join("/", v3));
            if (ong != null || mang != null)
            {
                var ln = ong != null ? TuChonHe(app, doc, VungGiaDo.OngNuoc, ong) : null;
                if (ln != null)
                {
                    ThuGiaDo.GhiLuot(so, "C #6 ống nước qua tường", ln);
                    var cn = KiemTuong(GiaCua(ln.Moi, ong), w4);
                    so.Kiem("C #6: ống CHW DN50 qua tường — quang treo không nằm trong tường", GiaCua(ln.Moi, ong).Count > 0 && cn.Length == 0,
                        string.Join("/", ViTri(ln.Moi, ong)) + (cn.Length > 0 ? " · chạm: " + cn : ""));
                }
                var lm = mang != null ? TuChonHe(app, doc, VungGiaDo.MangCap, mang) : null;
                if (lm != null)
                {
                    ThuGiaDo.GhiLuot(so, "C #6 máng qua tường", lm);
                    var cm = KiemTuong(GiaCua(lm.Moi, mang), w5);
                    so.Kiem("C #6: máng 300x100 qua tường — giá V không chạm dải tường", GiaCua(lm.Moi, mang).Count > 0 && cm.Length == 0,
                        string.Join("/", ViTri(lm.Moi, mang)) + (cm.Length > 0 ? " · chạm: " + cm : ""));
                }
            }
            var lg2 = TuChon(app, doc, null, o1, o2, o3);
            so.Kiem("C #6: chạy lại ống gió — 0 giá mới", lg2.Moi.Count == 0, "thêm " + lg2.Moi.Count + " · " + lg2.Bc?.TomTat());
        }

        // ---------------- #1: ống nước nhỏ đi sát nhau ----------------

        /// <summary>
        /// #1: (a) 2 ống DN20 cùng hệ cấp nước, tâm cách 75, dài 800 (không gom vì &lt; 1000); (b) DN25 cấp nước cạnh DN25 PCCC (khác nhóm) tâm cách
        /// 80, dài 3000; (c) 2 ống thoát DN32 dốc 1 % tâm cách 80. Mỗi ống có giá CỦA NÓ (HT_Ong), không ống nào "Đã có giá"; chạy lại 0 giá mới.
        /// </summary>
        static void C1OngNhoSatNhau(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            PipingSystemType He(MEPSystemClassification pl) => new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .OrderBy(x => x.Name.Length).FirstOrDefault(x => x.SystemClassification == pl);
            var heCap = He(MEPSystemClassification.DomesticColdWater) ?? He(MEPSystemClassification.SupplyHydronic);
            var hePccc = He(MEPSystemClassification.FireProtectWet);
            var heThoat = He(MEPSystemClassification.Sanitary);
            var kOng = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault(x => x.Name.IndexOf("Steel", StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault();
            if (heCap == null || kOng == null) { so.Bo("C #1", "file thiếu hệ cấp nước / Hydronic hoặc type ống"); return; }
            var ds = new List<Pipe>();
            Pipe Ong(PipingSystemType he, double xa, double ya, double za, double xb, double yb, double zb, double dn)
            {
                var p = Pipe.Create(doc, he.Id, kOng.Id, c.Lv.Id, Pc(c, xa, ya, za), Pc(c, xb, yb, zb));
                p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dn * MM);
                ds.Add(p);
                return p;
            }
            using (var t = new Transaction(doc, "HT2 soát C #1: dựng ống nhỏ sát nhau"))
            {
                t.Start();
                SanC(c, -1000, -2000, 4000, 7000, 4500);
                Ong(heCap, 0, 0, 2800, 800, 0, 2800, 20);
                Ong(heCap, 0, 75, 2800, 800, 75, 2800, 20);
                Ong(heCap, 0, 2000, 2800, 3000, 2000, 2800, 25);
                if (hePccc != null) Ong(hePccc, 0, 2080, 2800, 3000, 2080, 2800, 25);
                if (heThoat != null)
                {
                    Ong(heThoat, 0, 4000, 2800, 3000, 4000, 2770, 32);
                    Ong(heThoat, 0, 4080, 2800, 3000, 4080, 2770, 32);
                }
                t.Commit();
            }
            var l = TuChonHe(app, doc, VungGiaDo.OngNuoc, ds.ToArray());
            ThuGiaDo.GhiLuot(so, "C #1 ống nhỏ sát nhau", l);
            var thieu = ds.Where(p => !l.Moi.Any(f => (f.LookupParameter("HT_Ong")?.AsString() ?? "") == p.UniqueId)).ToList();
            var daCo = ds.Where(p => CoXong(l.Bc, p.Id, "Đã có giá")).ToList();
            so.Kiem("C #1: mỗi ống nhỏ có giá RIÊNG (HT_Ong = chính nó), không ống nào \"Đã có giá\"", thieu.Count == 0 && daCo.Count == 0,
                ds.Count + " ống · thiếu giá: " + string.Join(", ", thieu.Select(p => Compat.Id(p.Id))) + " · \"Đã có giá\": " + string.Join(", ", daCo.Select(p => Compat.Id(p.Id)))
                + " · " + string.Join(" | ", ds.Select(p => Compat.Id(p.Id) + ": " + GiaCua(l.Moi, p).Count)));
            var l2 = TuChonHe(app, doc, VungGiaDo.OngNuoc, ds.ToArray());
            so.Kiem("C #1: chạy lại — 0 giá mới", l2.Moi.Count == 0, "thêm " + l2.Moi.Count + " · " + l2.Bc?.TomTat());
        }

        // ---------------- #2 ống nước: giá cũ chỉ đỡ một ống của trạm giá chung ----------------

        /// <summary>
        /// #2 ống nước: 2 ống CHW DN50 bảo ôn 25, khe 50, dài 3000 (gom giá chung). Lần 1 Tự chọn ống A (quang treo đơn); lần 2 chọn cả 2: ống B không
        /// "Đã có giá" — có Cần kiểm "giá cũ chỉ đỡ ống bên cạnh" hoặc có giá chung mới đỡ nó.
        /// </summary>
        static void C2OngNuocGiaCu(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            var heLanh = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().OrderBy(x => x.Name.Length)
                .FirstOrDefault(x => x.SystemClassification == MEPSystemClassification.SupplyHydronic);
            var kOng = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault(x => x.Name.IndexOf("Steel", StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().FirstOrDefault();
            var kBaoOn = new FilteredElementCollector(doc).OfClass(typeof(PipeInsulationType)).FirstElementId();
            if (heLanh == null || kOng == null || kBaoOn == null || kBaoOn == ElementId.InvalidElementId) { so.Bo("C #2 ống nước", "file thiếu hệ Hydronic / type ống / bảo ôn"); return; }
            Pipe a, b;
            double ngoai;
            using (var t = new Transaction(doc, "HT2 soát C #2 ống nước: dựng"))
            {
                t.Start();
                SanC(c, -1000, -2000, 4000, 2000, 4500);
                a = Pipe.Create(doc, heLanh.Id, kOng.Id, c.Lv.Id, Pc(c, 0, 0, 2800), Pc(c, 3000, 0, 2800));
                a.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 * MM);
                PipeInsulation.Create(doc, a.Id, kBaoOn, 25 * MM);
                doc.Regenerate();
                double od = a.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER)?.AsDouble() ?? 50 * MM;
                ngoai = od / MM + 50;
                b = Pipe.Create(doc, heLanh.Id, kOng.Id, c.Lv.Id, Pc(c, 0, ngoai + 50, 2800), Pc(c, 3000, ngoai + 50, 2800));
                b.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 * MM);
                PipeInsulation.Create(doc, b.Id, kBaoOn, 25 * MM);
                t.Commit();
            }
            var l1 = TuChonHe(app, doc, VungGiaDo.OngNuoc, a);
            ThuGiaDo.GhiLuot(so, "C #2 ống nước lần 1 (chỉ ống A)", l1);
            so.Kiem("C #2 ống nước: lần 1 ống A có quang treo", GiaCua(l1.Moi, a).Count > 0, GiaCua(l1.Moi, a).Count + " giá");
            var l2 = TuChonHe(app, doc, VungGiaDo.OngNuoc, a, b);
            ThuGiaDo.GhiLuot(so, "C #2 ống nước lần 2 (cả 2 ống)", l2);
            so.Kiem("C #2 ống nước: ống B không \"Đã có giá\" — có Cần kiểm \"giá cũ chỉ đỡ ống bên cạnh\" hoặc có giá chung mới",
                !CoXong(l2.Bc, b.Id, "Đã có giá") && (CoDong(l2.Bc, Muc.CanKiem, b.Id, x => x.Contains("giá cũ chỉ đỡ")) || GiaCua(l2.Moi, b).Count > 0),
                "Ø ngoài " + Math.Round(ngoai) + " · " + DongCuaBc(l2.Bc, b.Id));
        }

        // ---------------- #4: family giá riêng (không mang tên HT2) ----------------

        /// <summary>
        /// #4: chép family HT2_GD_Trapeze_Ong_Gio thành "CTY_Gia_V" (bỏ tham số HT_Ong — như family công ty không ghi ống), bảng dùng "CTY_Gia_V : V40x4 /
        /// V50x5". Ống 600x300 dài 6000: lần 1 có giá CTY_Gia_V, lần 2 không thêm (giá đã có nhận theo family của bảng), không dòng "trùng cùng chỗ".
        /// </summary>
        static void C4FamilyRieng(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            var ho = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == BangGiaDo.HoTrapeze);
            if (ho == null) { so.Bo("C #4", "dự án chưa có family " + BangGiaDo.HoTrapeze); return; }
            const string Ten = "CTY_Gia_V";
            var cty = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == Ten);
            if (cty == null)
            {
                var duong = Path.Combine(ThuApp.ThuMucTam("soat_c4"), Ten + ".rfa");
                var fdoc = doc.EditFamily(ho);
                string boOng;
                try
                {
                    using (var t = new Transaction(fdoc, "bỏ HT_Ong"))
                    {
                        t.Start();
                        var p = fdoc.FamilyManager.get_Parameter("HT_Ong");
                        try { if (p != null) fdoc.FamilyManager.RemoveParameter(p); boOng = p == null ? "không có HT_Ong" : "đã bỏ HT_Ong"; }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex) { boOng = "không bỏ được HT_Ong: " + ex.Message; }
                        t.Commit();
                    }
                    fdoc.SaveAs(duong, new SaveAsOptions { OverwriteExistingFile = true });
                }
                finally { fdoc.Close(false); }
                using (var t = new Transaction(doc, "HT2 soát C #4: nạp " + Ten))
                {
                    t.Start();
                    doc.LoadFamily(duong, out cty);
                    t.Commit();
                }
                cty = cty ?? new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == Ten);
                so.GhiChu("C #4: chép " + BangGiaDo.HoTrapeze + " → " + Ten + " (" + boOng + ")");
            }
            if (cty == null) { so.Kiem("C #4: nạp family " + Ten, false, "không nạp được"); return; }
            var bang = BangGiaDo.MacDinh();
            foreach (var dong in bang.Dong.Where(x => x.Loai == LoaiGiaDo.OngGioChuNhat)) dong.Gia = dong.Gia.Replace(BangGiaDo.HoTrapeze, Ten);
            Duct o;
            using (var t = new Transaction(doc, "HT2 soát C #4: dựng"))
            {
                t.Start();
                SanC(c, -1000, -2000, 7000, 2000, 4500);
                o = OngGioC(c, 0, 0, 6000, 0, 2800, 600, 300);
                t.Commit();
            }
            int Dem() => cty.GetFamilySymbolIds().Sum(sid => new FilteredElementCollector(doc).WherePasses(new FamilyInstanceFilter(doc, sid)).GetElementCount());
            int truoc = Dem();
            var l1 = TuChon(app, doc, bang, o);
            int lan1 = Dem() - truoc;
            Ghi(so, "C #4 lần 1 (bảng " + Ten + ")", l1);
            var l2 = TuChon(app, doc, bang, o);
            int lan2 = Dem() - truoc - lan1;
            Ghi(so, "C #4 lần 2", l2);
            bool trung = l2.Bc != null && l2.Bc.Dongs.Any(d => (d.LyDo ?? "").Contains("cùng chỗ") || (d.NoiDung ?? "").Contains("cùng chỗ") || (d.LyDo ?? "").Contains("identical"));
            so.Kiem("C #4: family giá riêng — lần 1 có giá, chạy lại 0 giá mới, không dòng trùng cùng chỗ", lan1 > 0 && lan2 == 0 && !trung,
                "lần 1 " + lan1 + " · lần 2 " + lan2 + (trung ? " · có dòng trùng" : ""));
        }

        // ---------------- #8: sàn dốc — không báo nhầm "sát mép" ----------------

        /// <summary>
        /// #8: sàn DỐC (mũi tên dốc theo +X, 0,2), đáy cao hơn ống. Ống 600x300 dọc Y (thanh theo phương dốc → 2 ty lệch ~130) và dọc X (2 ty cùng cao).
        /// Không giá nào báo "sát mép"; ống dọc Y có câu "2 ty lệch"; ống dọc X không có câu đó.
        /// </summary>
        static void C8SanDoc(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            Duct ngangDoc, theoDoc;
            Floor san;
            using (var t = new Transaction(doc, "HT2 soát C #8: dựng sàn dốc"))
            {
                t.Start();
                var g = new[] { Pc(c, -1000, -4000, 0), Pc(c, 9000, -4000, 0), Pc(c, 9000, 8000, 0), Pc(c, -1000, 8000, 0) };
                var vong = new CurveLoop();
                for (int i = 0; i < 4; i++) vong.Append(Line.CreateBound(g[i], g[(i + 1) % 4]));
                san = Floor.Create(doc, new List<CurveLoop> { vong }, c.KSan.Id, c.Lv.Id, false, Line.CreateBound(Pc(c, -900, 0, 0), Pc(c, 8900, 0, 0)), 0.2);
                san.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.Set(5500 * MM);
                ngangDoc = OngGioC(c, 4000, -3000, 4000, 3000, 3000, 600, 300);
                theoDoc = OngGioC(c, 0, 5000, 6000, 5000, 3000, 600, 300);
                t.Commit();
            }
            var bb = san.get_BoundingBox(null);
            double cao = bb == null ? 0 : (bb.Max.Z - bb.Min.Z) / MM, dayMin = bb == null ? 0 : (bb.Min.Z - c.Z0) / MM;
            so.GhiChu("C #8: sàn dốc cao " + Math.Round(cao) + " mm, đáy thấp nhất +" + Math.Round(dayMin));
            if (cao < 1000 || dayMin < 3500) { so.Bo("C #8", "sàn tạo ra không dốc / không nằm trên ống (cao " + Math.Round(cao) + ", đáy +" + Math.Round(dayMin) + ")"); return; }
            var l = TuChon(app, doc, null, ngangDoc, theoDoc);
            Ghi(so, "C #8 dưới sàn dốc", l);
            KhongLoiTool(so, "C #8", l);
            bool satMep = CoDong(l.Bc, Muc.CanKiem, ngangDoc.Id, x => x.Contains("sát mép")) || CoDong(l.Bc, Muc.CanKiem, theoDoc.Id, x => x.Contains("sát mép"));
            so.Kiem("C #8: không giá nào báo nhầm \"Ty sát mép dầm\" dưới sàn dốc", GiaCua(l.Moi, ngangDoc).Count > 0 && GiaCua(l.Moi, theoDoc).Count > 0 && !satMep,
                DongCua(l, ngangDoc.Id) + " || " + DongCua(l, theoDoc.Id));
            so.Kiem("C #8: ống dọc Y (thanh theo phương dốc) có câu \"2 ty lệch\"; ống dọc X không", CoDong(l.Bc, Muc.CanKiem, ngangDoc.Id, x => x.Contains("2 ty lệch"))
                && !CoDong(l.Bc, Muc.CanKiem, theoDoc.Id, x => x.Contains("2 ty lệch")), DongCua(l, ngangDoc.Id) + " || " + DongCua(l, theoDoc.Id));
        }

        // ---------------- #10: máng trong file link ----------------

        /// <summary>
        /// #10: tệp link mới (máng 300x100 dọc Y của link, cao +3600) → link vào dự án, XOAY 30° + dời (máng cắt ống chính 600x300 dọc X ở x = 2200, góc
        /// 60°, nằm giữa ống và sàn). Tự chọn ống chính: không ty nào nằm trong bề rộng máng link (VungCat né theo link), chỗ không né được phải có
        /// Cần kiểm "trong file link". Gỡ link sau khi kiểm.
        /// </summary>
        static void C10MangLink(UIApplication app, CanhC c, SoThu so)
        {
            var doc = c.Doc;
            var kMang = new FilteredElementCollector(doc).OfClass(typeof(CableTrayType)).Cast<CableTrayType>().FirstOrDefault();
            if (kMang == null) { so.Bo("C #10", "file thiếu type máng"); return; }
            var duong = Path.Combine(ThuApp.ThuMucTam("soat_c10_link"), "HT2_thu_link_mang.rvt");
            XYZ a0 = new XYZ(0, -3000 * MM, c.Z0 + 3600 * MM), b0 = new XYZ(0, 3000 * MM, c.Z0 + 3600 * MM);
            var ld = app.Application.NewProjectDocument(UnitSystem.Metric);
            try
            {
                using (var t = new Transaction(ld, "HT2 thử link: máng"))
                {
                    t.Start();
                    var lvL = Level.Create(ld, 0);
                    var kieu = ElementTransformUtils.CopyElements(doc, new List<ElementId> { kMang.Id }, ld, Transform.Identity, new CopyPasteOptions()).First();
                    var m = CableTray.Create(ld, kieu, a0, b0, lvL.Id);
                    m.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM).Set(300 * MM);
                    m.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM).Set(100 * MM);
                    t.Commit();
                }
                ld.SaveAs(duong, new SaveAsOptions { OverwriteExistingFile = true });
            }
            finally { ld.Close(false); }
            ElementId ltId;
            RevitLinkInstance li;
            Duct o;
            using (var t = new Transaction(doc, "HT2 soát C #10: link máng + ống"))
            {
                t.Start();
                ltId = RevitLinkType.Create(doc, ModelPathUtils.ConvertUserVisiblePathToModelPath(duong), new RevitLinkOptions(false)).ElementId;
                li = RevitLinkInstance.Create(doc, ltId);
                ElementTransformUtils.RotateElement(doc, li.Id, Line.CreateBound(XYZ.Zero, XYZ.BasisZ), Math.PI / 6);
                ElementTransformUtils.MoveElement(doc, li.Id, new XYZ(c.G.X + 2200 * MM, c.G.Y, 0));
                SanC(c, -1000, -4000, 7000, 4000, 4500);
                o = OngGioC(c, 0, 0, 6000, 0, 2800, 600, 300);
                t.Commit();
            }
            try
            {
                var T = li.GetTotalTransform();
                XYZ a = T.OfPoint(a0), b = T.OfPoint(b0);
                var tam = (a + b) / 2;
                so.GhiChu("C #10: máng link tâm (" + Math.Round((tam.X - c.G.X) / MM) + ", " + Math.Round((tam.Y - c.G.Y) / MM) + ", +" + Math.Round((tam.Z - c.Z0) / MM) + ") so gốc cảnh");
                if (Math.Abs((tam.X - c.G.X) / MM - 2200) > 50 || Math.Abs((tam.Y - c.G.Y) / MM) > 50 || Math.Abs((tam.Z - c.Z0) / MM - 3600) > 50)
                { so.Bo("C #10", "link đặt không đúng chỗ dự tính (gốc link khác gốc dự án)"); return; }
                var l = TuChon(app, doc, null, o);
                Ghi(so, "C #10 ống dưới máng link", l);
                KhongLoiTool(so, "C #10", l);
                var u = new XYZ(b.X - a.X, b.Y - a.Y, 0).Normalize();
                // ty: tâm ± (nửa thanh − ty cách đầu) theo HandOrientation; cách tim máng ≤ 150 + 5 (nửa bề rộng + bán kính ty) là ty xuyên máng
                var cham = new List<string>();
                foreach (var f in GiaCua(l.Moi, o))
                {
                    var p = ((LocationPoint)f.Location).Point;
                    double nua = (f.LookupParameter("Chieu_dai_thanh")?.AsDouble() ?? 0) / 2 - ThuGiaDo.TyCachDau(f);
                    foreach (var phia in new[] { -1.0, 1.0 })
                    {
                        var q = p + f.HandOrientation * (phia * nua);
                        double kc = Math.Abs((q.X - a.X) * u.Y - (q.Y - a.Y) * u.X) / MM;
                        if (kc <= 155 && !CoDong(l.Bc, Muc.CanKiem, o.Id, x => x.Contains("trong file link"))) cham.Add(Math.Round(DocTruc(o, f)) + "→" + Math.Round(kc));
                    }
                }
                so.Kiem("C #10: ty không xuyên máng trong file link (né theo link, hoặc có Cần kiểm \"trong file link\")", GiaCua(l.Moi, o).Count > 0 && cham.Count == 0,
                    string.Join("/", ViTri(l.Moi, o)) + (cham.Count > 0 ? " · ty chạm (vị trí→mm tới tim máng): " + string.Join(", ", cham) : "") + " · " + DongCua(l, o.Id));
            }
            finally
            {
                using (var t = new Transaction(doc, "HT2 soát C #10: gỡ link"))
                {
                    t.Start();
                    doc.Delete(ltId);
                    t.Commit();
                }
            }
        }
    }
}
