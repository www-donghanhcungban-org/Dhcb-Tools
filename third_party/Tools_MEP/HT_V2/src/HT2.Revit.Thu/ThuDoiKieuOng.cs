using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using HT2.Core;
using HT2.Core.KetQua;
using HT2.Core.Luat;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Bộ thử "Đổi kiểu ống" trong Revit, đi qua ĐÚNG khung lệnh như người dùng bấm.
    /// Tạo ống + Duct Type thử ở xa mô hình, dùng thư mục cài đặt tạm (HT2_CAI_DAT) và bảng v1 giả (HT2_TEP_V1 — không bao giờ đọc
    /// bảng v1 thật của người dùng), chạy lệnh, kiểm, rồi HOÀN TÁC TOÀN BỘ.
    /// Ca: A bảng mặc định (C / TDC / V + ống đã đúng); B bảng có khoảng hở; C bảng ghi type dự án không có; D tốc độ 200 ống;
    /// E ống đang nối cút / tê; F chọn lẫn ống tròn + phụ kiện; G chỉ có bảng HTTools v1 → không đổi type;
    /// H bảng chồng lấn → lỗi chặn, không đổi ống nào; I vùng chọn không có ống gió chữ nhật → báo lý do, không mở quét chọn.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ThuDoiKieuOng : IExternalCommand
    {
        Document _doc;
        UIApplication _app;
        Duct _mau;
        XYZ _goc;
        int _so;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var so = ChayThu(data.Application, out var tep);
            TaskDialog.Show("HT2 THỬ", "Đổi kiểu ống: " + so.TomTat + Environment.NewLine + tep);
            return Result.Succeeded;
        }

        /// <summary>Chạy cả bộ thử (gọi từ nút hoặc chế độ tự chạy); trả sổ kết quả + tệp đã ghi.</summary>
        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            _app = app;
            _doc = _app.ActiveUIDocument.Document;
            var so = new SoThu("ThuDoiKieuOng");
            var caiDatCu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
            var tepV1Cu = Environment.GetEnvironmentVariable("HT2_TEP_V1");
            var tam = ThuApp.ThuMucTam("cai_dat_doi_kieu");   // HT_V2\kiem_thu\tam\<làn>\... — không dùng %TEMP%
            Environment.SetEnvironmentVariable("HT2_CAI_DAT", tam);
            // mọi ca: bảng v1 trỏ vào tệp KHÔNG có trong thư mục thử — không ca nào đọc %APPDATA%\HTTools_Revit\BangKieuOng.xml thật (ca G tự ghi tệp mẫu)
            Environment.SetEnvironmentVariable("HT2_TEP_V1", Path.Combine(tam, "khong_co_v1", "BangKieuOng.xml"));
            Runner.HienKetQua = false;
            using (var g = new TransactionGroup(_doc, "HT2 THỬ Đổi kiểu ống"))
            {
                g.Start();
                try { Chay(so); }
                catch (Exception ex) { so.Kiem("bo thu", false, "ngoại lệ: " + ex); }
                finally
                {
                    if (g.HasStarted() && !g.HasEnded()) g.RollBack();   // file thử giữ nguyên
                    Runner.HienKetQua = true;
                    Environment.SetEnvironmentVariable("HT2_CAI_DAT", caiDatCu);
                    Environment.SetEnvironmentVariable("HT2_TEP_V1", tepV1Cu);
                }
            }
            tep = so.Ghi();
            return so;
        }

        void Chay(SoThu so)
        {
            _mau = new FilteredElementCollector(_doc).OfClass(typeof(Duct)).Cast<Duct>()
                .FirstOrDefault(d => LaChuNhat(d) && d.Location is LocationCurve lc && lc.Curve is Line ln && Math.Abs(ln.Direction.Z) < 1e-6);
            if (_mau == null) { so.Bo("tat ca", "file không có ống gió chữ nhật nằm ngang để làm mẫu"); return; }
            double maxX = new FilteredElementCollector(_doc).OfClass(typeof(MEPCurve)).Select(e => e.get_BoundingBox(null)).Where(b => b != null).Max(b => b.Max.X);
            _goc = new XYZ(maxX + DonVi.MmSangFt(50000), 0, 0);

            ElementId tC = null, tTdc = null, tV = null;
            ChayGiaoDich("tạo type thử", () =>
            {
                var loai = (DuctType)_doc.GetElement(_mau.GetTypeId());
                tC = TaoType(loai, "HT2_THU_C"); tTdc = TaoType(loai, "HT2_THU_TDC"); tV = TaoType(loai, "HT2_THU_V");
            });
            string Ten(ElementId id) => _doc.GetElement(id).Name;

            // ---------- A: bảng mặc định ----------
            var bang = BangKieuOng.MacDinh();
            bang.Dong[0].DuctType = Ten(tC); bang.Dong[1].DuctType = Ten(tTdc); bang.Dong[2].DuctType = Ten(tV);
            CaiDat.Luu(DoiKieuOng.KhoaBang, bang, _doc, true);
            List<ElementId> a = null;
            ChayGiaoDich("tạo ống A", () => { a = new List<ElementId> { Ong(400, 300), Ong(600, 300), Ong(2600, 600), Ong(500, 250) }; _doc.GetElement(a[3]).ChangeTypeId(tC); });
            var kichA = a.Select(KichThuoc).ToList();
            var bcA = ChayLenh(a);
            so.Kiem("A 400x300 -> C", _doc.GetElement(a[0]).GetTypeId() == tC, Ten(_doc.GetElement(a[0]).GetTypeId()));
            so.Kiem("A 600x300 -> TDC", _doc.GetElement(a[1]).GetTypeId() == tTdc, Ten(_doc.GetElement(a[1]).GetTypeId()));
            so.Kiem("A 2600x600 -> V", _doc.GetElement(a[2]).GetTypeId() == tV, Ten(_doc.GetElement(a[2]).GetTypeId()));
            so.Kiem("A da dung -> giu nguyen + Xong", bcA.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(a[3])) && d.NoiDung.StartsWith("Đã đúng")), Dong(bcA));
            so.Kiem("A giu W/H + duong tim", a.Select(KichThuoc).SequenceEqual(kichA), string.Join(" | ", a.Select(KichThuoc)));
            so.Kiem("A khong loi tool", bcA.LoiTool.Count == 0, string.Join("; ", bcA.LoiTool));

            // ---------- B: bảng có khoảng hở 500–601 (như bảng v1) ----------
            var ho = new BangKieuOng();
            ho.Dong.Add(new DongKieuOng { Tu = 0, Den = 500, Kieu = "C", DuctType = Ten(tC), DaiDot = 1180 });
            ho.Dong.Add(new DongKieuOng { Tu = 601, Den = 2500, Kieu = "TDC", DuctType = Ten(tTdc), DaiDot = 1110 });
            CaiDat.Luu(DoiKieuOng.KhoaBang, ho, _doc, true);
            List<ElementId> b = null;
            ChayGiaoDich("tạo ống B", () => b = new List<ElementId> { Ong(550, 300), Ong(450, 300) });
            var bcB = ChayLenh(b);
            so.Kiem("B 550 khong co dong -> Khong lam + ly do", bcB.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(b[0])) && (d.LyDo ?? "").Contains("không có dòng nào")), Dong(bcB));
            so.Kiem("B bang ho -> Can kiem bang", bcB.Dongs.Any(d => d.Muc == Muc.CanKiem && (d.LyDo ?? "").Contains("500–601")), Dong(bcB));
            so.Kiem("B 450 -> C", _doc.GetElement(b[1]).GetTypeId() == tC, Ten(_doc.GetElement(b[1]).GetTypeId()));

            // ---------- C: bảng ghi Duct Type dự án không có ----------
            var thieu = BangKieuOng.MacDinh();
            thieu.Dong[0].DuctType = Ten(tC); thieu.Dong[1].DuctType = "HT2_THU_KHONG_CO"; thieu.Dong[2].DuctType = Ten(tV);
            CaiDat.Luu(DoiKieuOng.KhoaBang, thieu, _doc, true);
            List<ElementId> c = null;
            ChayGiaoDich("tạo ống C", () => c = new List<ElementId> { Ong(800, 300) });
            var bcC = ChayLenh(c);
            so.Kiem("C type khong co -> Khong lam + ten type", bcC.Dongs.Any(d => d.Muc == Muc.KhongLam && (d.LyDo ?? "").Contains("HT2_THU_KHONG_CO")), Dong(bcC));

            // ---------- D: tốc độ 200 ống ----------
            CaiDat.Luu(DoiKieuOng.KhoaBang, bang, _doc, true);
            var d200 = new List<ElementId>();
            ChayGiaoDich("tạo 200 ống", () => { for (int i = 0; i < 200; i++) d200.Add(Ong(300 + (i % 25) * 100, 300)); });
            var bcD = ChayLenh(d200);
            so.Kiem("D 200 ong <= 3 s", bcD.ThoiGian.TotalSeconds <= 3, BaoCao.Giay(bcD.ThoiGian) + " — " + bcD.TomTat());
            so.Kiem("D 200 ong khong loi tool", bcD.LoiTool.Count == 0 && bcD.SoLuong(Muc.KhongLam) == 0, Dong(bcD));

            // ---------- E: ống ĐANG NỐI phụ kiện (chưa ca nào thử: đổi type có làm rời cút / union không) ----------
            CaiDat.Luu(DoiKieuOng.KhoaBang, bang, _doc, true);
            var noi = new FilteredElementCollector(_doc).OfClass(typeof(Duct)).Cast<Duct>().Where(LaChuNhat).FirstOrDefault(d => SoNoiPhuKien(d) >= 1);
            if (noi == null) so.Bo("E ong dang noi", "file không có ống gió chữ nhật đang nối cút / tê / côn");
            else
            {
                int noiTruoc = SoDauNoi(noi);
                var c0 = ((LocationCurve)noi.Location).Curve;
                XYZ a0 = c0.GetEndPoint(0), b0 = c0.GetEndPoint(1);
                var typeTruoc = noi.GetTypeId();
                var bcE = ChayLenh(new List<ElementId> { noi.Id });
                var e2 = _doc.GetElement(noi.Id);
                if (e2.GetTypeId() != typeTruoc)
                {
                    var c1 = ((LocationCurve)e2.Location).Curve;
                    bool giuTim = c1.GetEndPoint(0).DistanceTo(a0) <= DonVi.MmSangFt(0.1) && c1.GetEndPoint(1).DistanceTo(b0) <= DonVi.MmSangFt(0.1);
                    so.Kiem("E da doi: giu ket noi + duong tim", SoDauNoi(e2) >= noiTruoc && giuTim, "nối " + noiTruoc + " → " + SoDauNoi(e2) + ", giữ tim " + giuTim);
                    so.GhiChu("E: ống " + Compat.Id(noi.Id) + " đổi type được, phụ kiện vẫn nối (" + noiTruoc + " đầu).");
                }
                else
                {
                    so.Kiem("E khong doi thi phai co ly do", bcE.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(noi.Id))), Dong(bcE));
                    so.GhiChu("E: ống " + Compat.Id(noi.Id) + " giữ nguyên — " + string.Join(" | ", bcE.Dongs.Where(d => d.Ids.Contains(Compat.Id(noi.Id))).Select(d => d.ToString())));
                }
                so.Kiem("E khong loi tool", bcE.LoiTool.Count == 0, string.Join("; ", bcE.LoiTool));
            }

            // ---------- F: vùng chọn LẪN (ống CN + ống tròn + phụ kiện) — mọi phần tử phải có dòng, không biến mất ----------
            var tron = new FilteredElementCollector(_doc).OfClass(typeof(Duct)).Cast<Duct>()
                .FirstOrDefault(d => (_doc.GetElement(d.GetTypeId()) as DuctType)?.Shape == ConnectorProfileType.Round);
            var pk = new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType().FirstElement();
            if (tron == null && pk == null) so.Bo("F vung chon lan", "file không có ống tròn hay phụ kiện ống gió");
            else
            {
                List<ElementId> f = null;
                ChayGiaoDich("tạo ống F", () => f = new List<ElementId> { Ong(400, 300), Ong(900, 300) });
                var chon = new List<ElementId>(f);
                if (tron != null) chon.Add(tron.Id);
                if (pk != null) chon.Add(pk.Id);
                var bcF = ChayLenh(chon);
                so.Kiem("F moi phan tu co dong, khong loi tool", bcF.LoiTool.Count == 0 && chon.All(id => bcF.Dongs.Any(d => d.Ids.Contains(Compat.Id(id)))), Dong(bcF));
                if (tron != null) so.Kiem("F ong tron -> Can kiem", bcF.Dongs.Any(d => d.Muc == Muc.CanKiem && d.Ids.Contains(Compat.Id(tron.Id))), Dong(bcF));
                if (pk != null) so.Kiem("F phu kien -> Can kiem", bcF.Dongs.Any(d => d.Muc == Muc.CanKiem && d.Ids.Contains(Compat.Id(pk.Id))), Dong(bcF));
                so.Kiem("F 2 ong CN van doi", _doc.GetElement(f[0]).GetTypeId() == tC && _doc.GetElement(f[1]).GetTypeId() == tTdc, Ten(_doc.GetElement(f[0]).GetTypeId()) + " / " + Ten(_doc.GetElement(f[1]).GetTypeId()));
            }

            // ---------- G: chưa có bảng dự án / người dùng, chỉ có bảng HTTools v1 (dùng chung mọi dự án) → KHÔNG đổi type ----------
            // Bảng v1 mẫu (định dạng tai_lieu\v1_appdata\BangKieuOng.xml) trỏ ĐÚNG tới type HT2_THU_* có trong dự án — ca xấu nhất: tên khớp nên
            // trước đây lệnh đổi luôn và báo Xong. Tệp mẫu nằm trong thư mục thử, trỏ HT2_TEP_V1 tới đó; tạm dời tệp bảng dự án / người dùng.
            var tepV1MauCu = Environment.GetEnvironmentVariable("HT2_TEP_V1");
            var tepV1Mau = Path.Combine(CaiDat.ThuMuc, "v1_mau", "BangKieuOng.xml");
            CaiDat.DocCap<BangKieuOng>(DoiKieuOng.KhoaBang, _doc, true, out var tepDuAnG, out _);
            CaiDat.DocCap<BangKieuOng>(DoiKieuOng.KhoaBang, _doc, false, out var tepNguoiDungG, out _);
            var doiTenG = new List<KeyValuePair<string, string>>();   // tệp gốc → tên tạm (trả lại trong finally)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(tepV1Mau));
                File.WriteAllText(tepV1Mau, XmlBangV1(Ten(tC), Ten(tTdc)), new System.Text.UTF8Encoding(false));
                Environment.SetEnvironmentVariable("HT2_TEP_V1", tepV1Mau);
                foreach (var tepG in new[] { tepDuAnG, tepNguoiDungG })
                {
                    if (string.IsNullOrEmpty(tepG) || !File.Exists(tepG)) continue;
                    File.Move(tepG, tepG + ".tam_G");
                    doiTenG.Add(new KeyValuePair<string, string>(tepG, tepG + ".tam_G"));
                }
                var nguonG = NguonBangKieuOng.Doc(_doc);
                so.Kiem("G nguon la bang v1, cua so van du Duct Type", nguonG.LaV1 && nguonG.Hong == null
                        && nguonG.Bang.Dong.Any(d => d.DuctType == Ten(tC)) && nguonG.Bang.Dong.Any(d => d.DuctType == Ten(tTdc)), nguonG.Nguon);
                List<ElementId> ongG = null;
                ChayGiaoDich("tạo ống G", () => ongG = new List<ElementId> { Ong(400, 300), Ong(900, 300) });
                var typeTruocG = ongG.Select(id => _doc.GetElement(id).GetTypeId()).ToList();
                var bcG = ChayLenh(ongG);
                so.Kiem("G bang v1 khong doi type", ongG.Select(id => _doc.GetElement(id).GetTypeId()).SequenceEqual(typeTruocG),
                    string.Join(" / ", ongG.Select(id => Ten(_doc.GetElement(id).GetTypeId()))) + " — " + Dong(bcG));
                so.Kiem("G moi ong co dong Khong lam", ongG.All(id => bcG.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(id)))), Dong(bcG));
                so.Kiem("G ly do: bang chua luu cho du an", bcG.Dongs.Any(d => d.Muc == Muc.KhongLam && (d.LyDo ?? "").Contains("chưa lưu cho dự án này")), Dong(bcG));
                so.Kiem("G khong loi tool", bcG.LoiTool.Count == 0, string.Join("; ", bcG.LoiTool));
            }
            finally
            {
                Environment.SetEnvironmentVariable("HT2_TEP_V1", tepV1MauCu);
                foreach (var kv in doiTenG) File.Move(kv.Value, kv.Key);
            }

            // ---------- H: bảng CHỒNG LẤN (đặc tả C23: C [0;600), TDC [500;2500)) → lỗi chặn: Không làm được cả lệnh, 0 ống đổi ----------
            var chongLan = new BangKieuOng();
            chongLan.Dong.Add(new DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DuctType = Ten(tC), DaiDot = 1180 });
            chongLan.Dong.Add(new DongKieuOng { Tu = 500, Den = 2500, Kieu = "TDC", DuctType = Ten(tTdc), DaiDot = 1110 });
            CaiDat.Luu(DoiKieuOng.KhoaBang, chongLan, _doc, true);
            List<ElementId> ongH = null;
            ChayGiaoDich("tạo ống H", () => ongH = new List<ElementId> { Ong(550, 300), Ong(900, 300) });
            var typeTruocH = ongH.Select(id => _doc.GetElement(id).GetTypeId()).ToList();
            var bcH = ChayLenh(ongH);
            so.Kiem("H bang chong lan -> khong doi ong nao", ongH.Select(id => _doc.GetElement(id).GetTypeId()).SequenceEqual(typeTruocH),
                string.Join(" / ", ongH.Select(id => Ten(_doc.GetElement(id).GetTypeId()))) + " — " + Dong(bcH));
            so.Kiem("H moi ong Khong lam, ly do neu dong chong", ongH.All(id => bcH.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(id))
                    && (d.LyDo ?? "").Contains("Dòng 2 (TDC, 500–2500 mm) chồng lên dòng 1 (C, 0–600 mm)"))), Dong(bcH));
            so.Kiem("H khong loi tool", bcH.LoiTool.Count == 0, string.Join("; ", bcH.LoiTool));

            // ---------- I: vùng chọn KHÔNG có ống gió chữ nhật (chỉ ống tròn / phụ kiện) → không mở quét chọn, mọi phần tử có dòng + lý do ----------
            if (tron == null && pk == null) so.Bo("I vung chon khong co ong CN", "file không có ống tròn hay phụ kiện ống gió");
            else
            {
                var chonI = new List<ElementId>();
                if (tron != null) chonI.Add(tron.Id);
                if (pk != null) chonI.Add(pk.Id);
                var bcI = ChayLenh(chonI);
                so.Kiem("I vung chon khong co ong CN -> Khong lam + ly do", bcI.LoiTool.Count == 0
                        && chonI.All(id => bcI.Dongs.Any(d => d.Muc == Muc.KhongLam && d.Ids.Contains(Compat.Id(id)) && (d.LyDo ?? "").Contains("không có ống gió chữ nhật"))),
                    Dong(bcI));
            }

            // ---------- J: ĐÚNG CA ANH GẶP 21/11 — vẽ ống 400 bằng type TDC (quên đổi C) → cút sinh theo TDC → chạy: ống thành C, CÚT thành cút của C ----------
            CaiDat.Luu(DoiKieuOng.KhoaBang, bang, _doc, true);
            var rpmMau = ((DuctType)_doc.GetElement(_mau.GetTypeId())).RoutingPreferenceManager;
            FamilySymbol cutA = null;
            for (int i = 0; i < rpmMau.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows) && cutA == null; i++)
            {
                var s = _doc.GetElement(rpmMau.GetRule(RoutingPreferenceRuleGroupType.Elbows, i).MEPPartId) as FamilySymbol;
                if (s != null && PhuKienTheoKieu.LoaiCuaType(s) == PartType.Elbow) cutA = s;
            }
            if (cutA == null) so.Bo("J ong + cut ve bang type sai", "Duct Type mẫu không có cút trong Routing Preferences");
            else
            {
                ElementId cutB = null, d1 = null, d2 = null, cut = null;
                ChayGiaoDich("J: cút thử + luật routing", () =>
                {
                    // cút B = type khác của cùng family cút A → luật TDC dùng B, luật C dùng A (thấy rõ cút đổi đúng theo kiểu)
                    if (!cutA.IsActive) cutA.Activate();
                    cutB = cutA.Duplicate("HT2_THU_CUT_TDC").Id;
                    DatLuatCut((DuctType)_doc.GetElement(tC), cutA.Id);
                    DatLuatCut((DuctType)_doc.GetElement(tTdc), cutB);
                });
                ChayGiaoDich("J: 2 ống 400x300 vẽ bằng type TDC + cút", () =>
                {
                    _so++;
                    var p0 = _goc + new XYZ(DonVi.MmSangFt(20000), DonVi.MmSangFt(_so * 1500.0), 0);
                    var p1 = p0 + new XYZ(DonVi.MmSangFt(3000), 0, 0);
                    var p2 = p1 + new XYZ(0, DonVi.MmSangFt(3000), 0);
                    var he = _mau.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM).AsElementId();
                    var o1 = Duct.Create(_doc, he, tTdc, _mau.ReferenceLevel.Id, p0, p1);
                    var o2 = Duct.Create(_doc, he, tTdc, _mau.ReferenceLevel.Id, p1, p2);
                    foreach (var o in new[] { o1, o2 })
                    {
                        o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(DonVi.MmSangFt(400));
                        o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(DonVi.MmSangFt(300));
                    }
                    _doc.Regenerate();
                    cut = _doc.Create.NewElbowFitting(DauGan(o1, p1), DauGan(o2, p1)).Id;
                    d1 = o1.Id; d2 = o2.Id;
                });
                var cutTruoc = _doc.GetElement(cut).GetTypeId();
                if (!cutTruoc.Equals(cutB)) so.Bo("J ong + cut ve bang type sai", "cút tạo ra không theo luật của type TDC (" + Ten(cutTruoc) + ")");
                else
                {
                    DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { CaView = false, DoiPhuKien = true };
                    try
                    {
                        var bcJ = ChayLenh(new List<ElementId> { d1, d2 });   // chọn 2 ỐNG — cút đang nối phải được sửa theo
                        so.Kiem("J 2 ong 400 ve bang TDC -> C", _doc.GetElement(d1).GetTypeId() == tC && _doc.GetElement(d2).GetTypeId() == tC,
                            Ten(_doc.GetElement(d1).GetTypeId()) + " / " + Ten(_doc.GetElement(d2).GetTypeId()));
                        var cutSau = _doc.GetElement(cut) as FamilyInstance;
                        so.Kiem("J cut TDC -> cut cua C (routing preference)", cutSau != null && cutSau.GetTypeId().Equals(cutA.Id), cutSau == null ? "cút mất" : Ten(cutSau.GetTypeId()));
                        so.Kiem("J cut van noi 2 ong", cutSau != null && PhuKienTheoKieu.SoDauNoi(cutSau) == 2, cutSau == null ? "" : PhuKienTheoKieu.SoDauNoi(cutSau) + " đầu nối");
                        so.Kiem("J bao cao: dong doi cut", bcJ.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(cut)) && d.NoiDung.Contains("cút")), Dong(bcJ));
                        so.Kiem("J khong loi tool", bcJ.LoiTool.Count == 0, string.Join("; ", bcJ.LoiTool));
                    }
                    finally { DoiKieuOng.TuyChonThu = null; }
                }
            }

            // ---------- K: chế độ CẢ VIEW trên view thật của file thử, đổi cả phụ kiện — chạy hết, không lỗi tool, đo thời gian ----------
            DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { CaView = true, DoiPhuKien = true };
            // ghi MỌI lần báo tiến độ của lượt chạy thật (anh 21/11: "tiến trình báo xong mà tool vẫn còn làm việc")
            var baoK = new List<(string viec, int xong, int tong, double tiLe, bool sapChan)>();
            NguCanh.TheoDoiThu = (v, x, t, r, s) => baoK.Add((v ?? "", x, t, r, s));
            try
            {
                var bcK = ChayLenh(new List<ElementId>());
                NguCanh.TheoDoiThu = null;
                so.Kiem("K ca view: co dau vao, khong loi tool", bcK.SoDauVao > 0 && bcK.LoiTool.Count == 0, bcK.TomTat() + " | " + string.Join("; ", bcK.LoiTool));
                so.Kiem("K ca view: ghi pham vi (hien duoi ten lenh), ten tep bang chi vao nhat ky", (bcK.PhamVi ?? "").StartsWith("Cả view")
                        && bcK.ChiNhatKy.Any(t => t.StartsWith("Bảng kiểu nối")) && !bcK.ThongTin.Any(t => t.StartsWith("Bảng kiểu nối")),
                        (bcK.PhamVi ?? "(null)") + " | hiện: " + string.Join(" | ", bcK.ThongTin));
                // tiến trình khớp việc thật: vòng không lùi (không về 0 giữa chặng ống → phụ kiện), ≤ 95 % và không "Xong rồi" trước khi lệnh xong,
                // báo "Revit đang lưu" trước lần lưu, "Xong rồi!" là lần báo CUỐI và chỉ sau bước gộp 1 bước Undo
                var tl = baoK.Where(b => b.tiLe >= 0 && b.viec != "Xong rồi!").Select(b => b.tiLe).ToList();
                bool khongLui = tl.Zip(tl.Skip(1), (a, b) => b >= a - 1e-9).All(x => x);
                int iXong = baoK.FindIndex(b => b.viec == "Xong rồi!");
                int iGop = baoK.FindIndex(b => b.viec.Contains("gộp thay đổi"));
                bool chuaXongTruoc = baoK.Take(iXong < 0 ? baoK.Count : iXong).All(b => b.tiLe <= TienTrinh.TranKhiLam + 1e-9 && !b.viec.Contains("Xong rồi"));
                bool coDangLuu = baoK.Any(b => b.sapChan && b.viec.Contains("Revit đang lưu"));
                bool xongCuoi = iXong == baoK.Count - 1 && iGop >= 0 && iGop < iXong;
                so.Kiem("K tien trinh khop viec that (khong lui, <=95% truoc khi xong, co 'Revit dang luu', 'Xong roi' chi sau buoc gop Undo)",
                    khongLui && chuaXongTruoc && coDangLuu && xongCuoi,
                    baoK.Count + " lần báo; không lùi=" + khongLui + " chưa xong trước=" + chuaXongTruoc + " đang lưu=" + coDangLuu + " xong cuối=" + xongCuoi
                    + " (gộp ở " + iGop + ", xong ở " + iXong + "); tỉ lệ cao nhất trước xong " + (tl.Count > 0 ? tl.Max().ToString("0.###") : "-"));
                so.GhiChu("K tiến trình: " + string.Join(" › ", baoK.Where(b => b.sapChan || b.viec.Contains("xong") || b.viec.Contains("Xong")).Take(10)
                    .Select(b => b.viec + (b.tiLe >= 0 ? " " + Math.Round(b.tiLe * 100) + "%" : ""))));
                so.GhiChu("K cả view \"" + _app.ActiveUIDocument.ActiveView.Name + "\": " + bcK.TomTat());
                foreach (var d in bcK.Dongs.Where(x => x.Muc != Muc.Xong).Take(14))
                    so.GhiChu("   K " + d.Muc + " [" + d.Ids.Count + "] " + d.NoiDung + " — " + (d.LyDo ?? "").Replace("\r", " ").Replace("\n", " "));
                // ảnh cửa sổ kết quả THẬT của lượt cả view (anh 21/11: chữ ngắn, không Id) — xem được không cần mở tay
                try
                {
                    var anhDir = Path.Combine(ThuApp.GocTam, "anh");
                    Directory.CreateDirectory(anhDir);
                    var wk = CuaSoKetQua.TaoChoThu(bcK, _doc, BangMau.MauToi);
                    try { wk.Show(); GiaoDien.ChupAnh(wk, Path.Combine(anhDir, "ket_qua_that_K.png"), 1.5, 1500); }
                    finally { wk.Close(); }
                }
                catch (Exception ex) { so.GhiChu("K ảnh cửa sổ kết quả: " + ex.Message); }

                // ---------- L: SỬA TỪ BẢNG KẾT QUẢ (anh 21/11: Chọn → Sửa / Bỏ qua) — đúng đường nút Sửa (Runner.ChayNgam), trên kết quả K ----------
                DoiKieuOng.DangKySua();
                so.Kiem("L dong tap co ma sua", bcK.Dongs.Any(d => d.MaSua == DoiKieuOng.SUA_TAP && d.Muc == Muc.CanKiem), Dong(bcK));
                // mọi dòng có mã sửa: sửa LẦN LƯỢT từng dòng (như anh bấm Sửa từng dòng) — kiểm nhất quán; tỉ lệ sửa được ghi chú để đo
                // phụ kiện Revit không cho đổi (tap rời / rời kết nối): cuối lệnh đã thử lại riêng + chẩn đoán → lý do CỤ THỂ (trừ phần tử Revit đã thay mất)
                // còn lý do CHUNG ("Revit báo: tap rời ống" / "Đổi type làm rời kết nối") trên phụ kiện còn trong mô hình = chưa chẩn đoán
                var chuaChanDoan = bcK.Dongs.Where(d => d.Muc == Muc.KhongLam && DoiKieuOng.LaLyDoChung(d.LyDo)
                                                        && d.Ids.Any(i => _doc.GetElement(Compat.Id(i)) is FamilyInstance)).ToList();
                so.Kiem("L phu kien Revit khong cho doi: da thu lai rieng + chan doan ly do cu the", chuaChanDoan.Count == 0,
                        string.Join(" | ", chuaChanDoan.Select(d => d.NoiDung + ": " + d.LyDo)));
                // anh 21/11: "không cần ghi ID, chỉ vài chữ đúng trọng tâm" — không dòng nào có Id phần tử (số ≥ 6 chữ số), lý do ngắn
                var coId = new System.Text.RegularExpressions.Regex(@"\d{6,}");
                var dai = bcK.Dongs.Where(d => coId.IsMatch(d.NoiDung + " " + d.LyDo) || (d.LyDo ?? "").Length > 120).ToList();
                so.Kiem("K bang ket qua gon: khong Id, ly do <= 120 ky tu", dai.Count == 0, string.Join(" | ", dai.Take(5).Select(d => d.NoiDung + ": " + d.LyDo)));
                // cùng lý do (cùng mức, cùng mã sửa) chỉ MỘT dòng
                var trung = bcK.Dongs.Where(d => d.Muc != Muc.Xong && !d.ChiKhiGiuThayDoi && d.Ids.Count > 0)
                                     .GroupBy(d => d.Muc + "|" + d.LyDo + "|" + d.MaSua).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                so.Kiem("K cung ly do -> mot dong", trung.Count == 0, string.Join(" | ", trung));
                var thuLaiDuoc = bcK.Dongs.Where(d => d.Muc == Muc.Xong && d.NoiDung.StartsWith(DoiKieuOng.XONG_THU_LAI)).Sum(d => d.Ids.Count);
                so.GhiChu("   thử lại riêng cuối lệnh đổi được: " + thuLaiDuoc);
                var demSua = new Dictionary<string, int[]>();   // mã → [sửa được, tổng]
                foreach (var dong in bcK.Dongs.Where(d => d.MaSua != null).ToList())
                {
                    var ma = dong.MaSua;
                    int tong0 = bcK.SoLuong(Muc.Xong) + bcK.SoLuong(Muc.CanKiem) + bcK.SoLuong(Muc.KhongLam);
                    int con0 = bcK.SoViecConLai();
                    var noiTruoc = dong.Ids.ToDictionary(i => i, i => PhuKienTheoKieu.SoNoiTatCa(_doc.GetElement(Compat.Id(i)) as FamilyInstance));
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var kq = SuaTuKetQua.ChayNgay(_app, _doc, bcK, dong);
                    int tong1 = bcK.SoLuong(Muc.Xong) + bcK.SoLuong(Muc.CanKiem) + bcK.SoLuong(Muc.KhongLam);
                    // phần tử đã sửa: còn trong mô hình, chỗ nối KHÔNG giảm (tap còn dính ống / phụ kiện nối lại đủ)
                    var hong = kq.DaSua.Where(i =>
                    {
                        var fi = _doc.GetElement(Compat.Id(i)) as FamilyInstance;
                        return fi == null || PhuKienTheoKieu.SoNoiTatCa(fi) < noiTruoc[i];
                    }).ToList();
                    // phần tử chưa sửa: có dòng "Sửa không được: <lý do>" trong báo cáo đang mở, không còn nút Sửa
                    var thieuLyDo = kq.ChuaSua.Keys.Where(i => !bcK.Dongs.Any(d => d.Ids.Contains(i) && d.Muc != Muc.Xong && (d.LyDo ?? "").StartsWith("Sửa không được") && d.MaSua == null)).ToList();
                    so.Kiem("L sua " + ma + " (" + dong.NoiDung + "): ap vao bao cao, khong mat phan tu, da sua thi con noi du, chua sua co ly do",
                        kq.DaAp && !bcK.Dongs.Contains(dong) && tong1 == tong0 && hong.Count == 0 && thieuLyDo.Count == 0 && kq.DaSua.Count + kq.ChuaSua.Count == dong.Ids.Count
                        && bcK.SoViecConLai() <= con0,
                        kq.TomTat + " | hỏng nối: " + string.Join(",", hong) + " | thiếu lý do: " + string.Join(",", thieuLyDo) + " | tổng " + tong0 + "→" + tong1);
                    if (!demSua.TryGetValue(ma, out var dm)) demSua[ma] = dm = new int[2];
                    dm[0] += kq.DaSua.Count;
                    dm[1] += dong.Ids.Count;
                    so.GhiChu("L " + ma + " [" + dong.NoiDung + "]: sửa được " + kq.DaSua.Count + "/" + dong.Ids.Count + " trong " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s"
                              + (kq.ChuaSua.Count > 0 ? " — " + string.Join(" · ", kq.ChuaSua.Values.GroupBy(v => v).Select(g => g.Count() + "× " + g.Key).Take(3)) : ""));
                }
                so.GhiChu("L TỔNG: " + string.Join(" · ", demSua.Select(kv => kv.Key.Replace("DoiKieuOng.", "") + " " + kv.Value[0] + "/" + kv.Value[1])));
            }
            finally { DoiKieuOng.TuyChonThu = null; NguCanh.TheoDoiThu = null; }

            // ---------- M: Duct Type THIẾU LUẬT tê → nút Sửa thêm luật (SUA_THEM_LUAT). Dựng tình huống như ảnh anh 21/11 ("Tap_TDC Flanged"
            //            không có tê): gỡ luật tê khỏi Duct Type đúng kiểu của một tê trong view, chạy lệnh trên tê đó, bấm Sửa ----------
            {
                var nguonM = NguonBangKieuOng.Doc(_doc);
                FamilyInstance teM = null;
                DuctType dtM = null;
                DongKieuOng dongM = null;
                var typesM = new FilteredElementCollector(_doc).OfClass(typeof(DuctType)).Cast<DuctType>().Where(t => t.Shape == ConnectorProfileType.Rectangular)
                    .GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
                foreach (var e in new FilteredElementCollector(_doc, _app.ActiveUIDocument.ActiveView.Id).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType().OfType<FamilyInstance>())
                {
                    if (PhuKienTheoKieu.Loai(e) != PartType.Tee || PhuKienTheoKieu.SoNoiTatCa(e) < 3) continue;
                    var canh = PhuKienTheoKieu.CanhLonMm(e, out _);
                    var dong = canh == null ? null : nguonM.Bang.DongCho(canh.Value);
                    if (dong == null || !typesM.TryGetValue(dong.DuctType ?? "", out var dt)) continue;
                    var rpm = dt.RoutingPreferenceManager;
                    bool coTe = false;
                    for (int i = 0; i < rpm.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions) && !coTe; i++)
                        coTe = _doc.GetElement(rpm.GetRule(RoutingPreferenceRuleGroupType.Junctions, i).MEPPartId) is FamilySymbol s && PhuKienTheoKieu.LoaiCuaType(s) == PartType.Tee;
                    if (!coTe) continue;
                    teM = e; dtM = dt; dongM = dong;
                    break;
                }
                if (teM == null) so.Bo("M them luat te", "view không có tê nào (đủ 3 đầu nối) mà Duct Type đúng kiểu đang có luật tê để gỡ");
                else
                {
                    ChayGiaoDich("gỡ luật tê khỏi " + dtM.Name, () =>
                    {
                        var rpm = dtM.RoutingPreferenceManager;
                        for (int i = rpm.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions) - 1; i >= 0; i--)
                            if (_doc.GetElement(rpm.GetRule(RoutingPreferenceRuleGroupType.Junctions, i).MEPPartId) is FamilySymbol s && PhuKienTheoKieu.LoaiCuaType(s) == PartType.Tee)
                                rpm.RemoveRule(RoutingPreferenceRuleGroupType.Junctions, i);
                    });
                    // dự án phải có ĐÚNG 1 family tê tên gợi ý kiểu đó thì tool mới tự thêm luật → tạo 1 type tê tên có kiểu (nếu file thử chưa có)
                    var teHop = new FilteredElementCollector(_doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_DuctFitting).Cast<FamilySymbol>()
                        .Where(s => PhuKienTheoKieu.LoaiCuaType(s) == PartType.Tee && DoiKieuOngLuat.GoiYKieuTheoTen(s.FamilyName + " " + s.Name) == dongM.Kieu).ToList();
                    if (teHop.Count == 0)
                        ChayGiaoDich("tạo type tê kiểu " + dongM.Kieu, () => ((FamilySymbol)_doc.GetElement(teM.GetTypeId())).Duplicate("HT2 Tee " + dongM.Kieu + " Flanged (thử)"));
                    DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { CaView = false, DoiPhuKien = true };
                    try
                    {
                        var bcM = ChayLenh(new List<ElementId> { teM.Id });
                        var dongLuat = bcM.Dongs.FirstOrDefault(d => d.MaSua == DoiKieuOng.SUA_THEM_LUAT);
                        so.Kiem("M dong 'Routing preference ... khong co te' co nut Sua", dongLuat != null, Dong(bcM));
                        if (dongLuat != null)
                        {
                            var kqM = SuaTuKetQua.ChayNgay(_app, _doc, bcM, dongLuat);
                            var teSau = _doc.GetElement(teM.Id) as FamilyInstance;
                            var rpm2 = dtM.RoutingPreferenceManager;
                            bool coLuat = false;
                            for (int i = 0; i < rpm2.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions); i++)
                                if (teSau != null && rpm2.GetRule(RoutingPreferenceRuleGroupType.Junctions, i).MEPPartId.Equals(teSau.GetTypeId())) coLuat = true;
                            bool dung = kqM.DaAp && (kqM.DaSua.Count == 1 ? coLuat && PhuKienTheoKieu.SoNoiTatCa(teSau) >= 3 : kqM.ChuaSua.Count == 1 && !string.IsNullOrWhiteSpace(kqM.ChuaSua.Values.First()));
                            so.Kiem("M sua them luat: sua duoc thi luat co trong Duct Type + te con noi du; khong thi co ly do", dung,
                                    kqM.TomTat + " | " + string.Join(" · ", kqM.ChuaSua.Values) + " | luật có: " + coLuat);
                            so.GhiChu("M thêm luật tê (" + dtM.Name + ", kiểu " + dongM.Kieu + "): " + (kqM.DaSua.Count == 1
                                ? "sửa được → " + teSau?.Symbol.FamilyName + " : " + teSau?.Symbol.Name
                                : "không sửa — " + string.Join(" · ", kqM.ChuaSua.Values)));
                        }
                    }
                    finally { DoiKieuOng.TuyChonThu = null; }
                }
            }

            ThuChiaDot(so, Ten(tC), Ten(tTdc), Ten(tV));
        }

        // ---------- N: CHIA ĐỐT (vùng 2 của hộp thoại một nút — anh 21/11) ----------
        void ThuChiaDot(SoThu so, string typeC, string typeTdc, string typeV)
        {
            var bichs = NguonBangKieuOng.MatBich(_doc);   // "Family : Type" các mặt bích (union) của dự án
            if (bichs.Count == 0) { so.Bo("N chia dot", "dự án không có mặt bích (union) nào"); return; }
            string BichKieu(string k) => bichs.FirstOrDefault(b => DoiKieuOngLuat.GoiYKieuTheoTen(b) == k) ?? bichs[0];
            var bang = BangKieuOng.MacDinh();
            bang.Dong[0].DuctType = typeC; bang.Dong[1].DuctType = typeTdc; bang.Dong[2].DuctType = typeV;
            bang.Dong[0].MoiNoi = BichKieu("C"); bang.Dong[1].MoiNoi = BichKieu("TDC"); bang.Dong[2].MoiNoi = BichKieu("V");
            CaiDat.Luu(DoiKieuOng.KhoaBang, bang, _doc, true);
            so.GhiChu("N bảng: C " + bang.Dong[0].MoiNoi + " · TDC " + bang.Dong[1].MoiNoi);

            // đốt đúng luật: mỗi đốt ≤ dài đốt (+1 mm), ≥ 300 khi > 1 đốt, chiều dài tuyến giữ nguyên, số mặt bích = số đốt − 1
            string KiemTuyen(ElementId id, double daiTruoc, double daiDot)
            {
                var t = DoiKieuOng.TuyenThu(_doc, id);
                var dot = t.Item1;
                if (dot.Count == 0) return "không đọc được tuyến";
                if (t.Item2 != dot.Count - 1) return "mặt bích " + t.Item2 + " / đốt " + dot.Count;
                if (dot.Max() > daiDot + 11) return "đốt " + Math.Round(dot.Max()) + " > " + daiDot + " + 10";   // dư ≤ 10 dồn đốt cuối (luật 23/10)
                if (dot.Count > 1 && dot.Min() < 299) return "đốt " + Math.Round(dot.Min()) + " < 300";
                if (daiTruoc > 0 && Math.Abs(t.Item3 - daiTruoc) > 1) return "dài " + Math.Round(t.Item3) + " ≠ " + Math.Round(daiTruoc);
                return null;
            }
            string ChuTuyen(ElementId id) => string.Join(" + ", DoiKieuOng.TuyenThu(_doc, id).Item1.Select(d => Math.Round(d).ToString()));

            // N1: một ống TDC 800x400 dài 5000 + ống C 400x300 dài 3400 + ống 1115 (không cần chia).
            // N2t: ống 400x300 (cỡ C) mà type TDC → vẫn chia theo KÍCH THƯỚC trong bảng: bích C, đốt 1180 (anh 21/11 21:45: bỏ qua type)
            ElementId n1 = null, n2 = null, n3 = null, n2t = null, typeTruoc = null;
            var idTdc = new FilteredElementCollector(_doc).OfClass(typeof(DuctType)).Cast<DuctType>().First(t => t.Name == typeTdc).Id;
            var idC = new FilteredElementCollector(_doc).OfClass(typeof(DuctType)).Cast<DuctType>().First(t => t.Name == typeC).Id;
            // type đặt rõ (chia theo TYPE ống — ống mẫu có thể đã bị ca K đổi type): ống to TDC, ống nhỏ C, riêng n2t nhỏ mà TDC
            ChayGiaoDich("tạo ống N", () =>
            {
                n1 = OngDai(800, 400, 5000);
                n2 = OngDai(400, 300, 3400);
                n3 = OngDai(800, 400, 1115);
                n2t = OngDai(400, 300, 3400);
                foreach (var id in new[] { n1, n3, n2t }) _doc.GetElement(id).ChangeTypeId(idTdc);
                _doc.GetElement(n2).ChangeTypeId(idC);
            });
            typeTruoc = _doc.GetElement(n2).GetTypeId();
            DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot, CaView = false };
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                // anh 21/11 19:20: "tiến trình 95 % mà mới chia 60/111" — chặng đổi kiểu trước không được đẩy vòng lên cao, chặng chia đi tiếp từ đó
                var baoN = new List<(string viec, double tiLe)>();
                NguCanh.TheoDoiThu = (v, x, t, r, s) => baoN.Add((v ?? "", r));
                var bcN = ChayLenh(new List<ElementId> { n1, n2, n3, n2t });
                NguCanh.TheoDoiThu = null;
                sw.Stop();
                int iChia = baoN.FindIndex(b => b.viec.StartsWith("Chia đốt"));
                double maxTruoc = baoN.Take(Math.Max(0, iChia)).Where(b => b.tiLe >= 0).Select(b => b.tiLe).DefaultIfEmpty(0).Max();
                var tlChia = baoN.Skip(Math.Max(0, iChia)).Where(b => b.tiLe >= 0).Select(b => b.tiLe).ToList();
                so.Kiem("N1 tien trinh: truoc chang chia khong day vong qua 50%, chang chia khong lui",
                    iChia >= 0 && maxTruoc <= 0.5 && tlChia.Zip(tlChia.Skip(1), (a, b) => b >= a - 1e-9).All(x => x),
                    "trước chặng chia tối đa " + Math.Round(maxTruoc * 100) + "% · chặng chia: " + string.Join(" › ", tlChia.Take(8).Select(r => Math.Round(r * 100) + "%")));
                so.Kiem("N ten lenh 'Chia dot ong gio' + khong loi tool", bcN.TenLenh == DoiKieuOng.TenChia && bcN.LoiTool.Count == 0, bcN.TenLenh + " | " + Dong(bcN));
                var k1 = KiemTuyen(n1, 5000, 1110);
                so.Kiem("N1 TDC 800x400 L5000: dot dung luat 1110, du chieu dai, du mat bich", k1 == null && DoiKieuOng.TuyenThu(_doc, n1).Item2 >= 4, (k1 ?? "") + " | " + ChuTuyen(n1));
                var k2 = KiemTuyen(n2, 3400, 1180);
                so.Kiem("N2 C 400x300 L3400: dot dung luat 1180, KHONG doi type ong", k2 == null && DoiKieuOng.TuyenThu(_doc, n2).Item2 >= 2
                        && _doc.GetElement(n2).GetTypeId() == typeTruoc,
                        (k2 ?? "") + " | " + ChuTuyen(n2) + " | type " + _doc.GetElement(_doc.GetElement(n2).GetTypeId()).Name);
                // N2t: cỡ C (400x300) nhưng type TDC → chia theo KÍCH THƯỚC trong bảng, bỏ qua type (anh 21/11 21:45): đốt 1180, bích C
                var k2t = KiemTuyen(n2t, 3400, 1180);
                var bichN2t = DoiKieuOng.HoMatBichThu(_doc, n2t);
                so.Kiem("N2t 400x300 type TDC: chia theo kich thuoc trong bang (dot 1180, bich C), bo qua type", k2t == null && DoiKieuOng.TuyenThu(_doc, n2t).Item2 >= 2
                        && bichN2t.Count > 0 && bichN2t.All(b => bang.Dong[0].MoiNoi.StartsWith(b)),
                        (k2t ?? "") + " | " + ChuTuyen(n2t) + " | bích " + string.Join(",", bichN2t));
                so.Kiem("N3 L1115: khong chia (<= 1110 + 10)", DoiKieuOng.TuyenThu(_doc, n3).Item2 == 0
                        && bcN.Dongs.Any(d => d.Muc == Muc.Xong && d.Ids.Contains(Compat.Id(n3)) && d.NoiDung.StartsWith("Ngắn hơn dài đốt")), Dong(bcN));
                so.GhiChu("N1 5000 → " + ChuTuyen(n1) + " · N2 3400 → " + ChuTuyen(n2) + " (" + sw.Elapsed.TotalSeconds.ToString("0.00") + " s)");

                // N2b: chạy lại trên ống đã chia → mối có sẵn đúng → giữ nguyên, không chèn thêm
                int moiTruoc = DoiKieuOng.TuyenThu(_doc, n1).Item2;
                var bcN2 = ChayLenh(new List<ElementId> { n1 });
                so.Kiem("N chay lai tren tuyen da chia -> giu nguyen", DoiKieuOng.TuyenThu(_doc, n1).Item2 == moiTruoc
                        && bcN2.Dongs.Any(d => d.Muc == Muc.Xong && d.NoiDung.StartsWith("Đã chia đúng")), Dong(bcN2));

                // N5: tap nằm ở phần ống mà BreakCurve tách ra thành ống MỚI (phía đầu 0) — Revit không tự chuyển tap sang (TTXN 21/11: "tap rời ống").
                // Anh 21/11: "chia ống thôi … lỗi gì ở tap" → lệnh gỡ tap rồi gắn lại: tuyến chia đủ, tap còn nối ống + nhánh, đúng chỗ, không dòng nào báo tap
                ElementId n5 = null, tap5 = null;
                XYZ choTap = null;
                string loiTao = null;
                try
                {
                    ChayGiaoDich("tạo ống N5 + tap", () =>
                    {
                        n5 = OngDai(800, 400, 3400);
                        _doc.GetElement(n5).ChangeTypeId(idTdc);   // chia theo type: TDC → đốt 1110
                        var o = (Duct)_doc.GetElement(n5);
                        var ln = (Line)((LocationCurve)o.Location).Curve;
                        var mat = ln.GetEndPoint(0) + ln.Direction.Multiply(DonVi.MmSangFt(500)) + XYZ.BasisZ.Multiply(DonVi.MmSangFt(200));   // mặt trên ống, cách đầu 0 500
                        var heThong = o.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId();
                        if (heThong == null || heThong == ElementId.InvalidElementId)
                            heThong = new FilteredElementCollector(_doc).OfClass(typeof(MechanicalSystemType)).FirstElementId();
                        var nhanh = Duct.Create(_doc, heThong, o.GetTypeId(), o.ReferenceLevel.Id, mat + XYZ.BasisZ.Multiply(DonVi.MmSangFt(800)), mat);
                        nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(DonVi.MmSangFt(300));
                        nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(DonVi.MmSangFt(200));
                        _doc.Regenerate();
                        var tap = _doc.Create.NewTakeoffFitting(DauGan(nhanh, mat), o);
                        tap5 = tap.Id;
                    });
                    choTap = ((_doc.GetElement(tap5) as FamilyInstance)?.Location as LocationPoint)?.Point;
                }
                catch (Exception ex) { loiTao = ex.Message; }
                if (tap5 == null || choTap == null) so.Bo("N5 tap phia dau 0", "file thử không tạo được tap: " + loiTao);
                else
                {
                    var tapTruoc = ThuChiaThat.DemTap(_doc);
                    DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot, CaView = false, DoiKieuTruoc = false };
                    DoiKieuOng.ChanDoanThu = new List<string>();
                    var bc5 = ChayLenh(new List<ElementId> { n5 });
                    var chanDoan = DoiKieuOng.ChanDoanThu;
                    DoiKieuOng.ChanDoanThu = null;
                    var tapSau = ThuChiaThat.DemTap(_doc);
                    // tap gắn lại phải nằm đúng chỗ cũ (± 2 mm) và nối đủ 2 đầu
                    var tapCho = new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType().OfType<FamilyInstance>()
                        .FirstOrDefault(f => PhuKienTheoKieu.Loai(f) is PartType pt && PhuKienTheoKieu.LaTap(pt) && f.Location is LocationPoint lp && lp.Point.DistanceTo(choTap) < DonVi.MmSangFt(2));
                    var k5 = KiemTuyen(n5, 3400, 1110);
                    var dongTap = bc5.Dongs.Where(d => d.Muc != Muc.Xong && ((d.LyDo ?? "") + (d.NoiDung ?? "")).IndexOf("tap", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    so.Kiem("N5 tap o phia dau 0: tuyen chia du, tap gan lai dung cho noi du 2 dau, so tap khong doi, khong dong bao tap",
                        k5 == null && DoiKieuOng.TuyenThu(_doc, n5).Item2 == 3 && tapCho != null && PhuKienTheoKieu.SoNoiTatCa(tapCho) >= 2
                        && tapSau.Item1 == tapTruoc.Item1 && tapSau.Item2 >= tapTruoc.Item2 && dongTap.Count == 0 && bc5.LoiTool.Count == 0,
                        (k5 ?? "") + " | " + ChuTuyen(n5) + " | tap " + tapTruoc.Item1 + "/" + tapTruoc.Item2 + " → " + tapSau.Item1 + "/" + tapSau.Item2
                        + " | tap đúng chỗ " + (tapCho == null ? "KHÔNG" : "nối " + PhuKienTheoKieu.SoNoiTatCa(tapCho)) + " | " + Dong(bc5) + " | " + string.Join("; ", chanDoan.Take(4)));
                }

                // N6: tuyến có NHIỀU mối cũ hơn kế hoạch (anh 21/11 "làm tiếp" gộp mối cũ): ống TDC 2000 cắt sẵn ở 200 / 1100 (đốt 200 sai luật)
                // + 2 tap (650 trên đoạn sẽ bị gộp, 1600 trên đoạn cuối) → còn ĐÚNG 1 mối, dài giữ nguyên, tap đúng chỗ nối đủ, số tap không đổi
                ElementId n6 = null;
                var choTap6 = new List<XYZ>();
                var tapIds6 = new List<ElementId>();
                string loiTao6 = null;
                try
                {
                    ChayGiaoDich("tạo ống N6 có mối cũ + tap", () =>
                    {
                        n6 = OngDai(800, 400, 2000);
                        _doc.GetElement(n6).ChangeTypeId(idTdc);
                        var ln6 = (Line)((LocationCurve)_doc.GetElement(n6).Location).Curve;
                        var A6 = ln6.GetEndPoint(0);
                        var huong6 = ln6.Direction;
                        var cac = CatSan(n6, 1100, 200);
                        foreach (var s in new[] { 650.0, 1600.0 })
                        {
                            var mat = A6 + huong6.Multiply(DonVi.MmSangFt(s)) + XYZ.BasisZ.Multiply(DonVi.MmSangFt(200));
                            var chu = cac.Select(i => (Duct)_doc.GetElement(i)).First(d =>
                            {
                                var l = (Line)((LocationCurve)d.Location).Curve;
                                double x = (mat - l.GetEndPoint(0)).DotProduct(l.Direction);
                                return x > 0.1 && x < l.Length - 0.1;
                            });
                            var heThong = chu.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId();
                            if (heThong == null || heThong == ElementId.InvalidElementId)
                                heThong = new FilteredElementCollector(_doc).OfClass(typeof(MechanicalSystemType)).FirstElementId();
                            var nhanh = Duct.Create(_doc, heThong, chu.GetTypeId(), chu.ReferenceLevel.Id, mat + XYZ.BasisZ.Multiply(DonVi.MmSangFt(800)), mat);
                            nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(DonVi.MmSangFt(300));
                            nhanh.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(DonVi.MmSangFt(200));
                            _doc.Regenerate();
                            tapIds6.Add(_doc.Create.NewTakeoffFitting(DauGan(nhanh, mat), chu).Id);
                        }
                    });
                    choTap6 = tapIds6.Select(i => ((_doc.GetElement(i) as FamilyInstance)?.Location as LocationPoint)?.Point).Where(p => p != null).ToList();
                }
                catch (Exception ex) { loiTao6 = ex.Message; }
                if (n6 == null || DoiKieuOng.TuyenThu(_doc, n6).Item2 != 2) so.Bo("N6 gop moi cu", "file thử không tạo được tuyến có mối cũ: " + loiTao6);
                else
                {
                    var tapTruoc6 = ThuChiaThat.DemTap(_doc);
                    DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot, CaView = false };
                    DoiKieuOng.ChanDoanThu = new List<string>();
                    var bc6 = ChayLenh(new List<ElementId> { n6 });
                    var chanDoan6 = DoiKieuOng.ChanDoanThu;
                    DoiKieuOng.ChanDoanThu = null;
                    var tapSau6 = ThuChiaThat.DemTap(_doc);
                    var k6 = KiemTuyen(n6, 2000, 1110);
                    var tapDungCho = choTap6.Count(p => new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType().OfType<FamilyInstance>()
                        .Any(f => PhuKienTheoKieu.Loai(f) is PartType pt && PhuKienTheoKieu.LaTap(pt) && f.Location is LocationPoint lp && lp.Point.DistanceTo(p) < DonVi.MmSangFt(2)
                                  && PhuKienTheoKieu.SoNoiTatCa(f) >= 2));
                    so.Kiem("N6 gop moi cu: con dung 1 moi, dot dung luat, dai giu nguyen, tap dung cho noi du, so tap khong doi, co dong Gop",
                        k6 == null && DoiKieuOng.TuyenThu(_doc, n6).Item2 == 1 && choTap6.Count == 2 && tapDungCho == 2
                        && tapSau6.Item1 == tapTruoc6.Item1 && tapSau6.Item2 >= tapTruoc6.Item2 && bc6.LoiTool.Count == 0
                        && bc6.Dongs.Any(d => d.Muc == Muc.Xong && d.NoiDung.StartsWith("Gộp bớt mối cũ")),
                        (k6 ?? "") + " | " + ChuTuyen(n6) + " | tap đúng chỗ " + tapDungCho + "/" + choTap6.Count + " | tap " + tapTruoc6.Item1 + "/" + tapTruoc6.Item2 + " → "
                        + tapSau6.Item1 + "/" + tapSau6.Item2 + " | " + Dong(bc6) + " | " + string.Join("; ", chanDoan6.Take(4)));
                }

                // N4: CẢ VIEW trên view thật của file thử (sau các ca trước) — không lỗi tool, tuyến đã chia đúng luật, đo thời gian
                DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot, CaView = true, DoiKieuTruoc = false };   // đổi kiểu cả view đã thử ở K
                sw.Restart();
                DoiKieuOng.ChanDoanThu = new List<string>();
                var bcV = ChayLenh(new List<ElementId>());
                var chanDoanV = DoiKieuOng.ChanDoanThu;
                DoiKieuOng.ChanDoanThu = null;
                sw.Stop();
                foreach (var s in chanDoanV.Where(x => x.Contains("đốt lệch") || x.Contains("KHÔNG ĐẠT") || x.Contains("chưa đạt") || x.Contains("đầu chia lệch") || x.Contains("mối cũ")).Take(25))
                    so.GhiChu("   N chẩn đoán: " + s);
                so.Kiem("N cả view: co dau vao, khong loi tool", bcV.SoDauVao > 0 && bcV.LoiTool.Count == 0, bcV.TomTat() + " | " + string.Join("; ", bcV.LoiTool));
                // dòng chưa làm / cần kiểm chỉ nói về ống CÒN trong mô hình: tool không xoá (gộp) ống của tuyến mà rồi lại không chia được
                // (21/11: tuyến tap che kín từng bị gộp hết mối cũ rồi báo "chia tay")
                var daXoa = bcV.Dongs.Where(d => d.Muc != Muc.Xong).SelectMany(d => d.Ids).Distinct().Where(i => _doc.GetElement(Compat.Id(i)) == null).ToList();
                so.Kiem("N cả view: dong chua lam / can kiem khong chua ong da bi xoa", daXoa.Count == 0, string.Join(",", daXoa.Take(8)));
                var saiLuat = new List<string>();
                int soTuyenKiem = 0;
                foreach (var d in bcV.Dongs.Where(x => x.Muc == Muc.Xong && x.NoiDung.StartsWith("Chia ")))
                    foreach (var id in d.Ids.Take(40))
                    {
                        var o = _doc.GetElement(Compat.Id(id)) as Duct;
                        if (o == null) continue;
                        var dong = bang.DongCho(Math.Max(Mm(o, BuiltInParameter.RBS_CURVE_WIDTH_PARAM), Mm(o, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)));
                        if (dong == null) continue;
                        soTuyenKiem++;
                        var loi = KiemTuyen(o.Id, 0, dong.DaiDot);
                        if (loi != null) saiLuat.Add(Math.Round(Mm(o, BuiltInParameter.RBS_CURVE_WIDTH_PARAM)) + "x" + Math.Round(Mm(o, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)) + ": " + loi + " (" + ChuTuyen(o.Id) + ")");
                    }
                so.Kiem("N cả view: moi tuyen da chia dung luat (" + soTuyenKiem + " ong kiem)", saiLuat.Count == 0 && soTuyenKiem > 0, string.Join(" | ", saiLuat.Take(6)));
                so.GhiChu("N cả view \"" + _app.ActiveUIDocument.ActiveView.Name + "\": " + bcV.TomTat() + " · " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
                foreach (var d in bcV.Dongs.Where(x => x.Muc != Muc.Xong).Take(12))
                    so.GhiChu("   N " + d.Muc + " [" + d.Ids.Count + "] " + d.NoiDung + " — " + d.LyDo);
                foreach (var d in bcV.Dongs.Where(x => x.Muc == Muc.Xong && x.NoiDung.StartsWith("Chia ")))
                    so.GhiChu("   N Xong [" + d.Ids.Count + "] " + d.NoiDung);
                try
                {
                    var anhDir = Path.Combine(ThuApp.GocTam, "anh");
                    Directory.CreateDirectory(anhDir);
                    var wk = CuaSoKetQua.TaoChoThu(bcV, _doc, BangMau.MauToi);
                    try { wk.Show(); GiaoDien.ChupAnh(wk, Path.Combine(anhDir, "ket_qua_chia_dot.png"), 1.5, 1500); }
                    finally { wk.Close(); }
                }
                catch (Exception ex) { so.GhiChu("N ảnh cửa sổ kết quả: " + ex.Message); }
            }
            finally { DoiKieuOng.TuyChonThu = null; }
        }

        static double Mm(Element e, BuiltInParameter p)
        {
            var pr = e.get_Parameter(p);
            return pr != null && pr.HasValue ? DonVi.FtSangMm(pr.AsDouble()) : 0;
        }

        /// <summary>Ống chữ nhật thử dài đúng <paramref name="daiMm"/>, nằm ngang, hai đầu hở.</summary>
        ElementId OngDai(double wMm, double hMm, double daiMm)
        {
            var id = Ong(wMm, hMm);
            var lc = (LocationCurve)_doc.GetElement(id).Location;
            var a = lc.Curve.GetEndPoint(0);
            var huong = ((Line)lc.Curve).Direction;
            lc.Curve = Line.CreateBound(a, a + huong.Multiply(DonVi.MmSangFt(daiMm)));
            return id;
        }

        /// <summary>Mối cũ có sẵn: cắt ống tại các điểm (mm từ đầu 0, cắt từ xa về gần) + chèn mặt bích theo luật Unions của type. Trả các đoạn ống.</summary>
        List<ElementId> CatSan(ElementId ong, params double[] tuDau0Mm)
        {
            var o = (Duct)_doc.GetElement(ong);
            var ln = (Line)((LocationCurve)o.Location).Curve;
            var A = ln.GetEndPoint(0);
            var ongs = new List<Duct> { o };
            foreach (var s in tuDau0Mm.OrderByDescending(x => x))
            {
                var p = A + ln.Direction.Multiply(DonVi.MmSangFt(s));
                var d = ongs.First(x =>
                {
                    var l = (Line)((LocationCurve)x.Location).Curve;
                    double t = (p - l.GetEndPoint(0)).DotProduct(l.Direction);
                    return t > 0.01 && t < l.Length - 0.01;
                });
                var o2 = (Duct)_doc.GetElement(MechanicalUtils.BreakCurve(_doc, d.Id, p));
                ongs.Add(o2);
                _doc.Create.NewUnionFitting(DauGan(d, p), DauGan(o2, p));
                _doc.Regenerate();
            }
            return ongs.Select(x => x.Id).ToList();
        }

        /// <summary>Luật cút của type: chỉ một cút <paramref name="cut"/> (thêm vào đầu rồi bỏ các luật cũ).</summary>
        static void DatLuatCut(DuctType dt, ElementId cut)
        {
            var rpm = dt.RoutingPreferenceManager;
            rpm.AddRule(RoutingPreferenceRuleGroupType.Elbows, new RoutingPreferenceRule(cut, "HT2 thử"), 0);
            while (rpm.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows) > 1) rpm.RemoveRule(RoutingPreferenceRuleGroupType.Elbows, 1);
        }

        /// <summary>Đầu nối của ống gần điểm <paramref name="p"/> nhất.</summary>
        static Connector DauGan(Duct o, XYZ p)
        {
            Connector tot = null;
            foreach (Connector k in o.ConnectorManager.Connectors)
                if (k.ConnectorType == ConnectorType.End && (tot == null || k.Origin.DistanceTo(p) < tot.Origin.DistanceTo(p))) tot = k;
            return tot;
        }

        BaoCao ChayLenh(List<ElementId> ids)
        {
            _app.ActiveUIDocument.Selection.SetElementIds(ids);
            new DoiKieuOng().ChayTuBoThu(_app);
            return Runner.LanTruoc;
        }

        void ChayGiaoDich(string ten, Action viec)
        {
            using (var t = new Transaction(_doc, "HT2 THỬ - " + ten))
            {
                t.Start();
                viec();
                if (t.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Không lưu được bước thử: " + ten);
            }
        }

        ElementId TaoType(DuctType goc, string ten)
        {
            var daCo = new FilteredElementCollector(_doc).OfClass(typeof(DuctType)).Cast<DuctType>().FirstOrDefault(t => t.Name == ten && t.Shape == ConnectorProfileType.Rectangular);
            return daCo?.Id ?? goc.Duplicate(ten).Id;
        }

        ElementId Ong(double wMm, double hMm)
        {
            _so++;
            var lc = (LocationCurve)_mau.Location;
            var dich = _goc + new XYZ(0, DonVi.MmSangFt(_so * 1500.0), 0) - lc.Curve.GetEndPoint(0);
            var id = ElementTransformUtils.CopyElement(_doc, _mau.Id, dich).First();
            var e = _doc.GetElement(id);
            e.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(DonVi.MmSangFt(wMm));
            e.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(DonVi.MmSangFt(hMm));
            return id;
        }

        string KichThuoc(ElementId id)
        {
            var e = _doc.GetElement(id);
            var ln = (Line)((LocationCurve)e.Location).Curve;
            double Mm(BuiltInParameter bp) => Math.Round(DonVi.FtSangMm(e.get_Parameter(bp).AsDouble()), 1);
            return Mm(BuiltInParameter.RBS_CURVE_WIDTH_PARAM) + "x" + Mm(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)
                   + "@" + Math.Round(DonVi.FtSangMm(ln.GetEndPoint(0).Z), 1) + "/" + Math.Round(DonVi.FtSangMm(ln.GetEndPoint(1).Z), 1);
        }

        static bool LaChuNhat(Duct d) => (d.Document.GetElement(d.GetTypeId()) as DuctType)?.Shape == ConnectorProfileType.Rectangular;

        static int SoDauNoi(Element e)
        {
            if (!(e is MEPCurve c) || c.ConnectorManager == null) return 0;
            int n = 0;
            foreach (Connector k in c.ConnectorManager.Connectors) if (k.IsConnected) n++;
            return n;
        }

        static int SoNoiPhuKien(Duct d)
        {
            if (d.ConnectorManager == null) return 0;
            var cat = new ElementId(BuiltInCategory.OST_DuctFitting);
            int n = 0;
            foreach (Connector k in d.ConnectorManager.Connectors)
            {
                if (!k.IsConnected) continue;
                foreach (Connector r in k.AllRefs)
                    if (r.Owner is FamilyInstance fi && fi.Id != d.Id && fi.Category != null && fi.Category.Id.Equals(cat)) { n++; break; }
            }
            return n;
        }

        static string Dong(BaoCao bc) => bc == null ? "(không có báo cáo)" : string.Join(" | ", bc.Dongs.Select(d => d.Muc + ": " + d));

        /// <summary>Bảng v1 mẫu đúng định dạng HTTools v1 (tai_lieu\v1_appdata\BangKieuOng.xml: C 0–500, TDC 601–2500) nhưng trỏ tới type thử.</summary>
        static string XmlBangV1(string typeC, string typeTdc)
        {
            string Dong1(string tu, string den, string kieu, string type, string moiNoi, string daiDot)
                => "    <DuctKindRow>\n      <From>" + tu + "</From>\n      <To>" + den + "</To>\n      <Kind>" + kieu + "</Kind>\n      <DuctType>"
                   + System.Security.SecurityElement.Escape(type) + "</DuctType>\n      <Joint>" + System.Security.SecurityElement.Escape(moiNoi) + "</Joint>\n      <DaiDot>"
                   + daiDot + "</DaiDot>\n    </DuctKindRow>\n";
            return "<?xml version=\"1.0\"?>\n<DuctKindTable xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\n  <Rows>\n"
                   + Dong1("0", "500", "C", typeC, "01.REC_Union(C Flanged) : Standard", "1180")
                   + Dong1("601", "2500", "TDC", typeTdc, "02.REC Union (TDC Flanged) : Standard", "1110")
                   + "  </Rows>\n</DuctKindTable>";
        }
    }
}
