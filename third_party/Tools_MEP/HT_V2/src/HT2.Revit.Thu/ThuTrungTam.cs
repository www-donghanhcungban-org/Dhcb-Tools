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
    /// Bộ thử FILE CENTRAL cho Đổi kiểu ống: bật worksharing trên bản đang mở, LƯU THÀNH CENTRAL TẠM (HT_V2\kiem_thu\tam\&lt;làn&gt;\central),
    /// nhả quyền, tạo ống thử, nhả quyền lần nữa, rồi chạy lệnh qua đúng khung → KhoaChung phải MƯỢN được phần tử và đổi đúng type.
    /// Chưa thử được nhánh "người khác đang giữ" (cần tài khoản Revit thứ hai) — ghi BỎ.
    /// CHỈ chạy trên file thử của làn (sau thử Revit đóng không lưu; tệp TEST gốc không đổi vì đã SaveAs sang tệp tạm).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ThuTrungTam : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var so = ChayThu(data.Application, out var tep);
            TaskDialog.Show("HT2 THỬ", "File central: " + so.TomTat + Environment.NewLine + tep);
            return Result.Succeeded;
        }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuTrungTam");
            var doc = app.ActiveUIDocument.Document;
            if (!Path.GetFileName(doc.PathName).StartsWith("TEST_HT2_", StringComparison.OrdinalIgnoreCase))
            {
                so.Bo("tat ca", "chỉ chạy trên file thử TEST_HT2_<làn>.rvt (đang mở: " + doc.Title + ")");
                tep = so.Ghi();
                return so;
            }
            var caiDatCu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
            var tamCaiDat = ThuApp.ThuMucTam("cai_dat_central");   // HT_V2\kiem_thu\tam\<làn>\... — không dùng %TEMP%
            Environment.SetEnvironmentVariable("HT2_CAI_DAT", tamCaiDat);
            Runner.HienKetQua = false;
            try
            {
                // 1) central tạm
                if (!doc.IsWorkshared) doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
                // thư mục CỐ ĐỊNH mỗi làn (central ~80 MB, lượt sau ghi đè) trong HT_V2\kiem_thu\tam\<làn>\central
                var thuMuc = Path.Combine(ThuApp.GocTam, "central");
                Directory.CreateDirectory(thuMuc);
                var central = Path.Combine(thuMuc, "TEST_HT2_central_" + ThuApp.Lan + ".rvt");
                var opt = new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 1 };
                var ws = new WorksharingSaveAsOptions { SaveAsCentral = true };
                opt.SetWorksharingOptions(ws);
                doc.SaveAs(central, opt);
                so.Kiem("luu central tam", doc.IsWorkshared, doc.PathName);
                WorksharingUtils.RelinquishOwnership(doc, new RelinquishOptions(true), new TransactWithCentralOptions());

                // 2) type + ống thử
                var mau = new FilteredElementCollector(doc).OfClass(typeof(Duct)).Cast<Duct>()
                    .FirstOrDefault(d => (doc.GetElement(d.GetTypeId()) as DuctType)?.Shape == ConnectorProfileType.Rectangular && d.Location is LocationCurve lc && lc.Curve is Line ln && Math.Abs(ln.Direction.Z) < 1e-6);
                if (mau == null) { so.Bo("doi kieu tren central", "không có ống gió chữ nhật nằm ngang làm mẫu"); tep = so.Ghi(); return so; }
                ElementId tC = null, tTdc = null;
                var ids = new List<ElementId>();
                using (var t = new Transaction(doc, "HT2 THỬ central: type + ống"))
                {
                    t.Start();
                    var loai = (DuctType)doc.GetElement(mau.GetTypeId());
                    tC = loai.Duplicate("HT2_THU_CT_C").Id;
                    tTdc = loai.Duplicate("HT2_THU_CT_TDC").Id;
                    var bb = new FilteredElementCollector(doc).OfClass(typeof(MEPCurve)).Select(e => e.get_BoundingBox(null)).Where(b => b != null).Max(b => b.Max.X);
                    var p0 = ((LocationCurve)mau.Location).Curve.GetEndPoint(0);
                    for (int i = 0; i < 6; i++)
                    {
                        var id = ElementTransformUtils.CopyElement(doc, mau.Id, new XYZ(bb + DonVi.MmSangFt(60000), DonVi.MmSangFt(i * 1500.0), 0) - p0).First();
                        doc.GetElement(id).get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM).Set(DonVi.MmSangFt(i < 3 ? 400 : 800));
                        doc.GetElement(id).get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM).Set(DonVi.MmSangFt(300));
                        ids.Add(id);
                    }
                    t.Commit();
                }
                // đồng bộ để phần tử mới vào central rồi nhả quyền → trạng thái "không ai giữ" như người khác vừa Sync
                var sync = new SynchronizeWithCentralOptions();
                sync.SetRelinquishOptions(new RelinquishOptions(true));
                sync.SaveLocalBefore = false; sync.SaveLocalAfter = false;
                doc.SynchronizeWithCentral(new TransactWithCentralOptions(), sync);
                int dangGiu = ids.Count(i => WorksharingUtils.GetCheckoutStatus(doc, i) == CheckoutStatus.OwnedByCurrentUser);
                so.Kiem("sau sync: khong ai giu ong thu", dangGiu == 0, dangGiu + " ống vẫn do mình giữ");

                // 3) chạy lệnh thật
                var bang = BangKieuOng.MacDinh();
                bang.Dong[0].DuctType = doc.GetElement(tC).Name;
                bang.Dong[1].DuctType = doc.GetElement(tTdc).Name;
                bang.Dong[2].DuctType = doc.GetElement(tTdc).Name;
                CaiDat.Luu(DoiKieuOng.KhoaBang, bang, doc, true);
                app.ActiveUIDocument.Selection.SetElementIds(ids);
                new DoiKieuOng().ChayTuBoThu(app);
                var bc = Runner.LanTruoc;
                int dungType = ids.Count(i => doc.GetElement(i).GetTypeId() == (ids.IndexOf(i) < 3 ? tC : tTdc));
                so.Kiem("doi kieu 6 ong tren central", dungType == 6, dungType + "/6 đúng type — " + bc.TomTat() + " | " + string.Join(" | ", bc.Dongs.Select(d => d.ToString())));
                so.Kiem("khong dong Khong lam / loi tool", bc.SoLuong(Muc.KhongLam) == 0 && bc.LoiTool.Count == 0, string.Join(" | ", bc.Dongs.Where(d => d.Muc == Muc.KhongLam).Select(d => d.ToString())));
                int muon = ids.Count(i => WorksharingUtils.GetCheckoutStatus(doc, i) == CheckoutStatus.OwnedByCurrentUser);
                so.Kiem("da muon (giu) 6 ong sau khi doi", muon == 6, muon + "/6");
                so.GhiChu("THOI GIAN central: " + BaoCao.Giay(bc.ThoiGian) + " — xem dòng nhật ký HT2 (mượn phần tử trên central = ... ms)");

                // 4) lệnh MƯỢN xong rồi dừng (hoàn tác): quyền mượn không nằm trong Undo → báo cáo phải có "Đang giữ 6 phần tử" để anh trả
                doc.SynchronizeWithCentral(new TransactWithCentralOptions(), sync);
                int conGiu = ids.Count(i => WorksharingUtils.GetCheckoutStatus(doc, i) == CheckoutStatus.OwnedByCurrentUser);
                so.Kiem("sau sync 2: khong ai giu ong thu", conGiu == 0, conGiu + " ống vẫn do mình giữ");
                int duocMuon = -1;
                new LenhThu("HT2 thử mượn rồi dừng", nc =>
                {
                    nc.BaoCao.DauVao(ids.Select(Compat.Id));
                    duocMuon = KhoaChung.LocSuaDuoc(nc, ids, id => "ống " + Compat.Id(id)).Count;
                    throw new HuyLenhException("Thử: dừng ngay sau khi mượn.");
                }).ChayTuBoThu(app);
                var bc4 = Runner.LanTruoc;
                var dongGiu = bc4.Dongs.FirstOrDefault(d => d.NoiDung.StartsWith("Đang giữ"));
                so.Kiem("muon duoc 6 ong", duocMuon == 6, duocMuon + "/6");
                so.Kiem("hoan tac sau khi muon -> bao dang giu 6", dongGiu != null && dongGiu.IdsLienQuan.Count == 6,
                    string.Join(" | ", bc4.Dongs.Select(d => d.ToString())));
                so.Kiem("hoan tac sau khi muon: khong loi tool", bc4.LoiTool.Count == 0, string.Join("; ", bc4.LoiTool));
                so.Bo("nguoi khac dang giu", "cần tài khoản Revit thứ hai giữ phần tử — chưa thử tự động");
            }
            catch (Exception ex) { so.Kiem("bo thu central", false, "ngoại lệ: " + ex); }
            finally
            {
                Runner.HienKetQua = true;
                Environment.SetEnvironmentVariable("HT2_CAI_DAT", caiDatCu);
            }
            tep = so.Ghi();
            return so;
        }
    }
}
