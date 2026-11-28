using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using HT2.Core.KetQua;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Chạy lại CHIA ĐỐT trên BẢN CHÉP mô hình thật của anh (làn thử mở bản chép, đóng không lưu — file gốc không đụng tới):
    /// đếm phần tử từng loại TRƯỚC / SAU để biết tool làm mất gì, in lý do từng dòng kết quả, và thống kê phụ kiện nằm giữa 2 ống
    /// thẳng hàng cùng cỡ (vì sao tuyến không gom qua mặt bích). Anh 21/11 19:17: "tool chạy chia ống còn lỗi và xoá nhiều quá".
    /// </summary>
    public sealed class ThuChiaThat
    {
        static readonly BuiltInCategory[] Loai =
        {
            BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_DuctFitting, BuiltInCategory.OST_FlexDuctCurves,
            BuiltInCategory.OST_DuctAccessory, BuiltInCategory.OST_DuctTerminal, BuiltInCategory.OST_MechanicalEquipment,
        };

        /// <summary>Số tap trong mô hình + số tap nối đủ 2 đầu (ống chính + nhánh).</summary>
        internal static Tuple<int, int> DemTap(Document doc)
        {
            int tong = 0, du = 0;
            foreach (var fi in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_DuctFitting).WhereElementIsNotElementType().OfType<FamilyInstance>())
            {
                var loai = PhuKienTheoKieu.Loai(fi);
                if (loai == null || !PhuKienTheoKieu.LaTap(loai.Value)) continue;
                tong++;
                if (PhuKienTheoKieu.SoNoiTatCa(fi) >= 2) du++;
            }
            return Tuple.Create(tong, du);
        }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuChiaThat");
            var uidoc = app.ActiveUIDocument;
            var doc = uidoc.Document;
            Runner.HienKetQua = false;
            try
            {
                // mặt bằng (không lấy trần cùng tên) "TẦNG 7" — đúng view anh chạy 19:17
                var view = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
                    .OrderBy(v => v.Name == "TẦNG 7" ? 0 : v.Name.Contains("7") ? 1 : 2).ThenBy(v => Compat.Id(v.Id)).FirstOrDefault();
                so.GhiChu("file " + doc.Title + " · view đang mở " + uidoc.ActiveView?.Name + " · view chia " + view?.Name);
                if (view == null) { so.Bo("chia that", "không có mặt bằng"); tep = so.Ghi(); return so; }
                if (!uidoc.ActiveView.Id.Equals(view.Id))
                {
                    try { uidoc.ActiveView = view; }
                    catch (Exception ex) { so.GhiChu("không đổi được view đang mở: " + ex.Message); }
                }
                bool caView = uidoc.ActiveView.Id.Equals(view.Id);

                // bảng kiểu nối anh đã lưu cho dự án thật (chỉ đọc) → lưu cho bản chép (bảng lưu theo tên tệp dự án)
                var tepBang = Environment.GetEnvironmentVariable("HT2_THU_BANG");
                HT2.Core.Luat.BangKieuOng bang = null;
                if (!string.IsNullOrEmpty(tepBang) && System.IO.File.Exists(tepBang))
                {
                    using (var r = System.IO.File.OpenRead(tepBang))
                        bang = (HT2.Core.Luat.BangKieuOng)new System.Xml.Serialization.XmlSerializer(typeof(HT2.Core.Luat.BangKieuOng)).Deserialize(r);
                    CaiDat.Luu(DoiKieuOng.KhoaBang, bang, doc, true);
                    so.GhiChu("   bảng: " + string.Join(" · ", bang.Dong.Select(d => d.Tu + "–" + d.Den + " " + d.Kieu + " " + d.DaiDot + " " + d.MoiNoi)));
                }

                // 1) phụ kiện nằm giữa 2 ống thẳng hàng cùng cỡ (đóng vai mặt bích): family + PartType
                var ongView = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Duct)).Cast<Duct>().ToList();
                var giua = new Dictionary<string, int>();
                foreach (var o in ongView)
                    foreach (Connector k in o.ConnectorManager.Connectors)
                    {
                        if (k.ConnectorType != ConnectorType.End || !k.IsConnected) continue;
                        foreach (Connector r in k.AllRefs)
                        {
                            if (!(r.Owner is FamilyInstance fi) || r.ConnectorType == ConnectorType.Logical) continue;
                            var cm = fi.MEPModel?.ConnectorManager;
                            if (cm == null || cm.Connectors.Size != 2) continue;
                            var khoa = fi.Symbol.FamilyName + " | " + ((fi.MEPModel as MechanicalFitting)?.PartType.ToString() ?? "?");
                            giua[khoa] = giua.TryGetValue(khoa, out var n) ? n + 1 : 1;
                        }
                    }
                foreach (var kv in giua.OrderByDescending(x => x.Value).Take(20)) so.GhiChu("   phụ kiện 2 đầu nối ở đầu ống: " + kv.Value + " × " + kv.Key);
                so.GhiChu("   ống trong view: " + ongView.Count);

                // (thí nghiệm 21/11 đã xong: BreakCurve giữ tap trên ống GỐC = phía đầu 1; tap phía đầu 0 → SEHException, đảo chiều ống cũng vậy
                //  → lệnh gỡ tap phía đó rồi gắn lại bằng NewTakeoffFitting — đếm tap trước / sau ở bước 4)
                // (thí nghiệm 21/11 22:00–22:08 cắt giữ đầu 0: có ống lưu được, có ống Revit báo tap rời → lệnh làm lượt 2 cắt thường cho tuyến hỏng)
                var tapTruoc = DemTap(doc);
                so.GhiChu("   tap trước: " + tapTruoc.Item1 + " · đang nối đủ 2 đầu " + tapTruoc.Item2);
                // ống anh chỉ (HT2_THU_ONG = id,id…): in tuyến + tap TRƯỚC và SAU khi chia (anh 21/11 22:30: ống RAD 600x350 tầng 7 vẫn không chia được)
                var ongChi = (Environment.GetEnvironmentVariable("HT2_THU_ONG") ?? "").Split(',', ';')
                    .Select(s => long.TryParse(s.Trim(), out var v) ? v : 0).Where(v => v > 0).ToList();
                // cỡ anh chỉ (HT2_THU_CO = "750x450,…"): mọi ống cỡ đó có tap trong view → thêm vào danh sách in trước / sau + chi tiết đo nhánh thò
                foreach (var co in (Environment.GetEnvironmentVariable("HT2_THU_CO") ?? "").Split(',', ';').Select(s => s.Trim()).Where(s => s.Contains("x")))
                {
                    var p = co.Split('x');
                    if (!double.TryParse(p[0], out var w) || !double.TryParse(p[1], out var h)) continue;
                    foreach (var o in ongView)
                    {
                        double ow = (o.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.AsDouble() ?? 0) * 304.8, oh = (o.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)?.AsDouble() ?? 0) * 304.8;
                        if (Math.Abs(ow - w) > 1 || Math.Abs(oh - h) > 1) continue;
                        bool coTap = false;
                        foreach (Connector k in o.ConnectorManager.Connectors) if (k.ConnectorType == ConnectorType.Curve && k.IsConnected) coTap = true;
                        if (coTap && !ongChi.Contains(Compat.Id(o.Id))) ongChi.Add(Compat.Id(o.Id));
                    }
                }
                if (bang != null)
                    foreach (var idChi in ongChi)
                    {
                        so.GhiChu("   ống " + idChi + " TRƯỚC: " + DoiKieuOng.KeHoachThu(doc, Compat.Id(idChi), bang, 300));
                        foreach (var dong in DoiKieuOng.TranChiTietThu(doc, Compat.Id(idChi))) so.GhiChu("      " + dong);
                    }
                // thí nghiệm từng thao tác (HT2_THU_THINGHIEM = id ống, id ống…): thao tác nào làm Revit báo tap rời — chạy TRƯỚC lệnh chia, mỗi cái hoàn tác
                foreach (var idTn in (Environment.GetEnvironmentVariable("HT2_THU_THINGHIEM") ?? "").Split(',', ';')
                             .Select(s => long.TryParse(s.Trim(), out var v) ? v : 0).Where(v => v > 0))
                    foreach (var dong in DoiKieuOng.ThiNghiemTapThu(doc, Compat.Id(idTn))) so.GhiChu("   TN " + dong);

                // 2) đếm + ghi tên phần tử trước khi chạy
                var truoc = new Dictionary<long, string>();
                var idTruoc = Loai.ToDictionary(c => c, c => new HashSet<long>());
                foreach (var c in Loai)
                    foreach (var e in new FilteredElementCollector(doc).OfCategory(c).WhereElementIsNotElementType())
                    {
                        long id = Compat.Id(e.Id);
                        idTruoc[c].Add(id);
                        truoc[id] = (e is FamilyInstance f ? f.Symbol.FamilyName : doc.GetElement(e.GetTypeId())?.Name ?? e.Name)
                                    + (e.OwnerViewId == ElementId.InvalidElementId && ongView.Count > 0 ? "" : "");
                    }

                // 3) chạy như anh: chia đốt cả view, đổi kiểu sai trước, L nhỏ nhất 300
                DoiKieuOng.TuyChonThu = new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot, CaView = caView, LNhoNhat = 300 };
                if (!caView) uidoc.Selection.SetElementIds(ongView.Select(o => o.Id).ToList());
                var sw = Stopwatch.StartNew();
                DoiKieuOng.ChanDoanThu = new List<string>();
                DoiKieuOng.ThoiGianGanTap = TimeSpan.Zero;
                DoiKieuOng.SoTapGan = 0;
                DoiKieuOng.DoCat.Reset(); DoiKieuOng.DoBich.Reset(); DoiKieuOng.DoDoiHo.Reset();
                new DoiKieuOng().ChayTuBoThu(app);
                sw.Stop();
                var dut = DoiKieuOng.ChanDoanThu;
                DoiKieuOng.ChanDoanThu = null;
                var bc = Runner.LanTruoc;
                so.GhiChu("CHIA: " + bc?.TomTat() + " · " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s · gắn lại tap " + DoiKieuOng.SoTapGan + " lần / "
                          + DoiKieuOng.ThoiGianGanTap.TotalSeconds.ToString("0.0") + " s · cắt " + DoiKieuOng.DoCat.Elapsed.TotalSeconds.ToString("0.0") + " s · chèn bích "
                          + DoiKieuOng.DoBich.Elapsed.TotalSeconds.ToString("0.0") + " s · đổi family bích " + DoiKieuOng.DoDoiHo.Elapsed.TotalSeconds.ToString("0.0") + " s");
                if (bc != null)
                {
                    foreach (var d in bc.Dongs.Where(x => x.Muc != Muc.Xong))
                    {
                        so.GhiChu("   " + d.Muc + " [" + d.Ids.Count + "] " + d.NoiDung + " — " + d.LyDo + " · id " + string.Join(",", d.Ids.Take(6)));
                        // tuyến chia hỏng / trúng tap: in kế hoạch (tuyến đã hoàn tác — hình học như cũ) để dò vì sao
                        if (bang != null && d.Ids.Count > 0 && d.Muc == Muc.KhongLam)
                            foreach (var id in d.Ids.Take(3)) so.GhiChu("      " + id + ": " + DoiKieuOng.KeHoachThu(doc, Compat.Id(id), bang, 300));
                    }
                    foreach (var d in bc.Dongs.Where(x => x.Muc == Muc.Xong)) so.GhiChu("   Xong [" + d.Ids.Count + "] " + d.NoiDung);
                }
                foreach (var s in dut.Take(150)) so.GhiChu("   ĐỨT " + s);
                if (bang != null)
                    foreach (var idChi in ongChi)
                    {
                        so.GhiChu("   ống " + idChi + " SAU: " + DoiKieuOng.KeHoachThu(doc, Compat.Id(idChi), bang, 300));
                        if (bc != null)
                            foreach (var d in bc.Dongs.Where(x => x.Ids.Contains(idChi))) so.GhiChu("      → " + d.Muc + ": " + d.NoiDung + (d.LyDo == null ? "" : " — " + d.LyDo));
                    }

                // 4) đếm sau: phần tử MẤT theo loại + tên
                int matNgoaiPhuKien = 0;
                foreach (var c in Loai)
                {
                    var sau = new HashSet<long>(new FilteredElementCollector(doc).OfCategory(c).WhereElementIsNotElementType().Select(e => Compat.Id(e.Id)));
                    var mat = idTruoc[c].Where(i => !sau.Contains(i)).ToList();
                    int moi = sau.Count(i => !idTruoc[c].Contains(i));
                    so.GhiChu("   " + c + ": trước " + idTruoc[c].Count + " · sau " + sau.Count + " · MẤT " + mat.Count + " · mới " + moi);
                    foreach (var g in mat.GroupBy(i => truoc[i]).OrderByDescending(g => g.Count()).Take(8))
                        so.GhiChu("      mất " + g.Count() + " × " + g.Key + " (id " + string.Join(",", g.Take(5)) + ")");
                    if (c != BuiltInCategory.OST_DuctFitting) matNgoaiPhuKien += mat.Count;
                }
                so.Kiem("Chia tren ban chep that: khong mat ong / ong mem / mieng gio / phu kien ong / thiet bi", matNgoaiPhuKien == 0, "mất " + matNgoaiPhuKien);
                so.Kiem("Chia tren ban chep that: khong loi tool", bc != null && bc.LoiTool.Count == 0, bc == null ? "không có báo cáo" : string.Join("; ", bc.LoiTool));
                // tap gỡ ra gắn lại: số tap không đổi, tap đang nối đủ không giảm
                var tapSau = DemTap(doc);
                int xoa = DoiKieuOng.SoTapDaXoaThu;   // tap lệnh XOÁ có chủ đích (anh 23:45: tap lỗi thì xoá, nhánh hở) — báo trên bảng kết quả
                so.GhiChu("   tap sau: " + tapSau.Item1 + " · đang nối đủ 2 đầu " + tapSau.Item2 + " · lệnh xoá " + xoa);
                so.Kiem("Chia tren ban chep that: so tap chi giam dung so tap lenh bao xoa, tap noi du khong giam them",
                    tapSau.Item1 == tapTruoc.Item1 - xoa && tapSau.Item2 >= tapTruoc.Item2 - xoa,
                    tapTruoc.Item1 + "/" + tapTruoc.Item2 + " → " + tapSau.Item1 + "/" + tapSau.Item2 + " (xoá " + xoa + ")");
                // chia chỉ tính ống thẳng: không còn câu chung chung về tap — dòng nào nói tới tap phải nêu TÊN family tap (anh biết tap nào mà sửa)
                var dongTap = bc?.Dongs.Where(x => x.Muc != Muc.Xong && !(x.LyDo ?? "").Contains("\"")
                                                   && ((x.LyDo ?? "").IndexOf("tap", StringComparison.OrdinalIgnoreCase) >= 0
                                                       || (x.NoiDung ?? "").IndexOf("tap", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                so.Kiem("Chia tren ban chep that: dong bao ve tap deu neu ten family tap", dongTap != null && dongTap.Count == 0,
                    dongTap == null ? "" : string.Join(" | ", dongTap.Select(x => x.NoiDung + " — " + x.LyDo)));
                foreach (var g in dut.Where(x => x.StartsWith("thay tap")).GroupBy(x => x).OrderByDescending(g => g.Count()))
                    so.GhiChu("   [" + g.Count() + "] " + g.Key);
            }
            catch (Exception ex) { so.Kiem("chia that", false, ex.ToString()); }
            finally
            {
                DoiKieuOng.TuyChonThu = null;
                Runner.HienKetQua = true;
            }
            tep = so.Ghi();
            return so;
        }
    }
}
