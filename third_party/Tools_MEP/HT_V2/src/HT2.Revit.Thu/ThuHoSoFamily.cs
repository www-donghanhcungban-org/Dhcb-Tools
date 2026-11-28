using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// CHỈ ĐỌC: mở từng family giá đỡ và in hồ sơ để thiết kế / soát giá "các hệ" (anh 22/11). HT2_GD_NGUON = một hay nhiều thư mục (phân cách ';'):
    /// family v1 HT_GD_*.rfa và / hoặc bộ HT2 HT2_GD_*.rfa (bỏ tệp sao lưu *.0001.rfa). In: nhóm, kiểu đặt (level / work plane), type + HT_Phien_ban
    /// từng type, tham số (instance / type, shared + GUID, công thức), số khối hình (khối riêng + khối family lồng × số cái — Revit dựng mọi khối kể cả
    /// khối ẩn, quyết định tốc độ đặt), family lồng (nhóm, shared), hộp bao các khối (gốc family nằm đâu so với hình). Đóng KHÔNG lưu.
    /// Bộ HT2 (HT2_GD_*) có thêm dòng kiểm: nhóm phụ kiện, HT_He / HT_Ong shared đúng GUID, family lồng cùng nhóm, HT_Phien_ban mọi type.
    /// </summary>
    public sealed class ThuHoSoFamily
    {
        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuHoSoFamily");
            // family THAM KHẢO bất kỳ tên (anh đưa mẫu 22/11): hồ sơ + chi tiết từng khối / family lồng + ảnh nhiều hướng — chỉ đọc, đóng không lưu
            var dsTk = (Environment.GetEnvironmentVariable("HT2_HS_TEP") ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (dsTk.Count > 0)
            {
                foreach (var vao in dsTk)
                {
                    if (!File.Exists(vao)) { so.Kiem("tham khảo " + vao, false, "không có tệp"); continue; }
                    HoSoMot(app, vao, so);
                    ChiTiet(app, vao, so);
                }
                tep = so.Ghi();
                return so;
            }
            var dsNguon = (Environment.GetEnvironmentVariable("HT2_GD_NGUON") ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (dsNguon.Count == 0 || dsNguon.Any(d => !Directory.Exists(d))) { so.Bo("hồ sơ family", "thiếu / sai HT2_GD_NGUON"); tep = so.Ghi(); return so; }
            var saoLuu = new Regex(@"\.\d{4}\.rfa$", RegexOptions.IgnoreCase);
            foreach (var nguon in dsNguon)
            {
                so.GhiChu("##### " + nguon);
                var dsTep = Directory.GetFiles(nguon, "HT_GD_*.rfa").Concat(Directory.GetFiles(nguon, "HT2_GD_*.rfa"))
                    .Where(x => !saoLuu.IsMatch(x)).Distinct().OrderBy(x => x).ToList();
                foreach (var vao in dsTep) HoSoMot(app, vao, so);
            }
            tep = so.Ghi();
            return so;
        }

        static void HoSoMot(UIApplication app, string vao, SoThu so)
        {
            Document fd = null;
            var ten = Path.GetFileNameWithoutExtension(vao);
            try
            {
                fd = app.Application.OpenDocumentFile(vao);
                var fm = fd.FamilyManager;
                var fam = fd.OwnerFamily;
                var kieuDat = fam.get_Parameter(BuiltInParameter.FAMILY_WORK_PLANE_BASED)?.AsInteger() == 1 ? "work plane" : "level/điểm";
                var hostTpl = fam.get_Parameter(BuiltInParameter.FAMILY_HOSTING_BEHAVIOR)?.AsValueString();
                so.GhiChu("== " + ten + " · nhóm " + fam.FamilyCategory?.Name + " · " + kieuDat + (string.IsNullOrEmpty(hostTpl) ? "" : " · host " + hostTpl)
                    + " · placement " + fam.FamilyPlacementType + " · " + (new FileInfo(vao).Length / 1024) + " KB");
                so.GhiChu("   type (" + fm.Types.Size + "): " + string.Join(", ", fm.Types.Cast<FamilyType>().Select(x => x.Name).Take(40)));
                var pv = fm.get_Parameter(ThuFamilyGiaDo.TenPhienBan);
                so.GhiChu("   " + ThuFamilyGiaDo.TenPhienBan + ": " + (pv == null ? "không có"
                    : (pv.IsInstance ? "[i] " : "[t] ") + string.Join(", ", fm.Types.Cast<FamilyType>().Select(x => x.Name + "=" + x.AsInteger(pv)))));
                foreach (var p in fm.GetParameters().OrderBy(p => p.IsInstance ? 0 : 1).ThenBy(p => p.Definition.Name))
                    so.GhiChu("   " + (p.IsInstance ? "[i] " : "[t] ") + p.Definition.Name + " : " + p.Definition.GetDataType()?.TypeId?.Split(':').Last()?.Split('-').First()
                        + (p.IsShared ? " (shared " + p.GUID + ")" : "") + (string.IsNullOrEmpty(p.Formula) ? "" : " = " + p.Formula));
                var forms = new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>().ToList();
                int coDieuKienHien = forms.Count(f => f.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM) is Parameter vp
                    && fm.GetAssociatedFamilyParameter(vp) != null);
                int tong = ThuFamilyGiaDo.DemKhoiDung(fd);
                so.GhiChu("   khối hình: riêng " + forms.Count + " (" + string.Join(", ", forms.GroupBy(f => f.GetType().Name).Select(g => g.Key + " " + g.Count()))
                    + ", ẩn/hiện theo tham số " + coDieuKienHien + ") · TỔNG kể cả lồng " + tong);
                var long_ = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToList();
                var nhomLongSai = 0;
                foreach (var g in long_.GroupBy(f => f.Symbol.Family.Name))
                {
                    var lf = g.First().Symbol.Family;
                    bool shared = lf.get_Parameter(BuiltInParameter.FAMILY_SHARED)?.AsInteger() == 1;
                    if (lf.FamilyCategory?.Id.Equals(fam.FamilyCategory?.Id) != true) nhomLongSai++;
                    so.GhiChu("   family lồng: " + g.Key + " ×" + g.Count() + " · nhóm " + lf.FamilyCategory?.Name + (shared ? " · shared" : ""));
                }
                BoundingBoxXYZ hop = null;
                foreach (var f in forms)
                {
                    var b = f.get_BoundingBox(null);
                    if (b == null) continue;
                    hop = hop == null ? b : new BoundingBoxXYZ
                    {
                        Min = new XYZ(Math.Min(hop.Min.X, b.Min.X), Math.Min(hop.Min.Y, b.Min.Y), Math.Min(hop.Min.Z, b.Min.Z)),
                        Max = new XYZ(Math.Max(hop.Max.X, b.Max.X), Math.Max(hop.Max.Y, b.Max.Y), Math.Max(hop.Max.Z, b.Max.Z)),
                    };
                }
                if (hop != null)
                    so.GhiChu("   hộp khối riêng (mm, type mặc định): X " + Mm(hop.Min.X) + "→" + Mm(hop.Max.X) + " · Y " + Mm(hop.Min.Y) + "→" + Mm(hop.Max.Y) + " · Z " + Mm(hop.Min.Z) + "→" + Mm(hop.Max.Z));
                so.Kiem(ten, true, tong + " khối");
                if (!ten.StartsWith("HT2_GD_", StringComparison.Ordinal)) return;
                // ---- kiểm bộ HT2 ----
                var nhom = fam.FamilyCategory?.Id;
                bool phuKien = nhom != null && (nhom.Equals(new ElementId(BuiltInCategory.OST_DuctAccessory)) || nhom.Equals(new ElementId(BuiltInCategory.OST_PipeAccessory))
                    || nhom.Equals(new ElementId(BuiltInCategory.OST_CableTrayFitting)));
                so.Kiem(ten + " nhóm phụ kiện của hệ", phuKien, fam.FamilyCategory?.Name);
                var saiChung = ThuFamilyGiaDo.ThamSoChung.Where(c => !(fm.get_Parameter(c.Ten) is FamilyParameter p && p.IsShared && p.GUID == c.Guid && p.IsInstance))
                    .Select(c => c.Ten).ToList();
                so.Kiem(ten + " HT_He / HT_Ong shared đúng GUID", saiChung.Count == 0, "sai: " + string.Join(", ", saiChung));
                if (long_.Count > 0) so.Kiem(ten + " family lồng cùng nhóm family chủ", nhomLongSai == 0, nhomLongSai + " family lồng khác nhóm");
                so.Kiem(ten + " " + ThuFamilyGiaDo.TenPhienBan + " = " + ThuFamilyGiaDo.PhienBan + " mọi type",
                    pv != null && !pv.IsInstance && fm.Types.Cast<FamilyType>().All(x => x.AsInteger(pv) == ThuFamilyGiaDo.PhienBan), pv == null ? "không có" : "có type khác số");
            }
            catch (Exception ex) { so.Kiem(ten, false, ex.GetType().Name + ": " + ex.Message); }
            finally { fd?.Close(false); }
        }

        static string Mm(double ft) => Math.Round(ft * 304.8).ToString();
        static string P(XYZ p) => "(" + Mm(p.X) + "," + Mm(p.Y) + "," + Mm(p.Z) + ")";
        static string H(XYZ v) => "(" + Math.Round(v.X, 3) + "," + Math.Round(v.Y, 3) + "," + Math.Round(v.Z, 3) + ")";

        /// <summary>
        /// Chi tiết family tham khảo: từng khối (loại, hộp, tham số hiển thị, vật liệu; extrusion: mặt phác + đầu/cuối + đường biên; sweep: đường dẫn),
        /// family lồng (vị trí, hướng, tham số có giá trị — mở lồng 1 cấp in khối), mặt phẳng tham chiếu, dim có nhãn; ảnh PNG 6 hướng ở view 3D tạm.
        /// Mọi sửa trong giao dịch HOÀN TÁC, đóng không lưu.
        /// </summary>
        static void ChiTiet(UIApplication app, string vao, SoThu so)
        {
            Document fd = null;
            var ten = Path.GetFileNameWithoutExtension(vao);
            try
            {
                fd = app.Application.OpenDocumentFile(vao);
                so.GhiChu("######## CHI TIẾT " + ten);
                InKhoi(fd, so, "   ");
                var fm = fd.FamilyManager;
                so.GhiChu("   type hiện tại: " + fm.CurrentType?.Name);
                foreach (var p in fm.GetParameters().OrderBy(p => p.Definition.Name))
                {
                    string gt = "";
                    try
                    {
                        var st = p.StorageType;
                        gt = st == StorageType.Double ? (p.Definition.GetDataType() == SpecTypeId.Length ? Mm(fm.CurrentType.AsDouble(p) ?? 0) + " mm" : Math.Round(fm.CurrentType.AsDouble(p) ?? 0, 4).ToString())
                            : st == StorageType.Integer ? fm.CurrentType.AsInteger(p)?.ToString() : st == StorageType.String ? fm.CurrentType.AsString(p) : fm.CurrentType.AsElementId(p)?.ToString();
                    }
                    catch { }
                    so.GhiChu("   = " + p.Definition.Name + " = " + gt + (string.IsNullOrEmpty(p.Formula) ? "" : "  [" + p.Formula + "]"));
                }
                foreach (var rp in new FilteredElementCollector(fd).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>())
                    so.GhiChu("   RP " + rp.Name + " · qua " + P(rp.BubbleEnd) + "→" + P(rp.FreeEnd) + " · pháp " + H(rp.Normal));
                foreach (var d in new FilteredElementCollector(fd).OfClass(typeof(Dimension)).Cast<Dimension>())
                {
                    string nhan = null;
                    try { nhan = d.FamilyLabel?.Definition.Name; } catch { }
                    if (nhan == null) continue;
                    so.GhiChu("   DIM [" + nhan + "] = " + (d.Value.HasValue ? Mm(d.Value.Value) : "nhiều đoạn") + " · tham chiếu: "
                        + string.Join(", ", d.References.Cast<Reference>().Select(r => fd.GetElement(r)?.Name ?? "?")));
                }
                foreach (var fi in new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
                {
                    var lp = (fi.Location as LocationPoint)?.Point;
                    so.GhiChu("   LỒNG " + fi.Symbol.Family.Name + " : " + fi.Symbol.Name + " · id " + fi.Id + " · gốc " + (lp == null ? "?" : P(lp)) + " · hand " + H(fi.HandOrientation)
                        + " · facing " + H(fi.FacingOrientation) + " · mirrored " + fi.Mirrored + " · host " + (fi.Host?.Name ?? "-"));
                    var ds = fi.Parameters.Cast<Parameter>().Where(x => x.HasValue && !x.IsReadOnly && x.Definition != null)
                        .Select(x =>
                        {
                            var a = fm.GetAssociatedFamilyParameter(x);
                            string v = x.StorageType == StorageType.Double ? (x.Definition.GetDataType() == SpecTypeId.Length ? Mm(x.AsDouble()) : Math.Round(x.AsDouble(), 3).ToString())
                                : x.StorageType == StorageType.Integer ? x.AsInteger().ToString() : x.StorageType == StorageType.String ? x.AsString() : x.AsValueString();
                            return x.Definition.Name + "=" + v + (a == null ? "" : "←" + a.Definition.Name);
                        }).OrderBy(s => s);
                    so.GhiChu("        " + string.Join(" · ", ds));
                    var bb = fi.get_BoundingBox(null);
                    if (bb != null) so.GhiChu("        hộp " + P(bb.Min) + "→" + P(bb.Max));
                }
                // family lồng: in khối 1 cấp (mỗi family 1 lần)
                foreach (var g in new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().GroupBy(x => x.Symbol.Family.Id))
                {
                    var lf = g.First().Symbol.Family;
                    if (!lf.IsEditable) { so.GhiChu("   (lồng " + lf.Name + " không mở được)"); continue; }
                    Document nd = null;
                    try
                    {
                        nd = fd.EditFamily(lf);
                        so.GhiChu("   ---- trong lồng " + lf.Name + " (type " + nd.FamilyManager.CurrentType?.Name + ")");
                        foreach (var p in nd.FamilyManager.GetParameters().Where(p => !string.IsNullOrEmpty(p.Formula)))
                            so.GhiChu("        công thức " + p.Definition.Name + " = " + p.Formula);
                        InKhoi(nd, so, "        ");
                        foreach (var rp in new FilteredElementCollector(nd).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>())
                            so.GhiChu("        RP " + rp.Name + " · qua " + P(rp.BubbleEnd) + "→" + P(rp.FreeEnd) + " · pháp " + H(rp.Normal));
                    }
                    catch (Exception ex) { so.GhiChu("   (lồng " + lf.Name + ": " + ex.Message + ")"); }
                    finally { nd?.Close(false); }
                }
                AnhThamKhao(fd, ten, so);
                so.Kiem("chi tiết " + ten, true, "");
            }
            catch (Exception ex) { so.Kiem("chi tiết " + ten, false, ex.GetType().Name + ": " + ex.Message + " @ " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()); }
            finally { fd?.Close(false); }
        }

        static void InKhoi(Document d, SoThu so, string le)
        {
            var fm = d.FamilyManager;
            foreach (var f in new FilteredElementCollector(d).OfClass(typeof(GenericForm)).Cast<GenericForm>())
            {
                var b = f.get_BoundingBox(null);
                var vis = f.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                var pv = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                var mat = f.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                var pm = mat == null ? null : fm.GetAssociatedFamilyParameter(mat);
                string s = le + "KHỐI " + f.GetType().Name + " id " + f.Id + (f.IsSolid ? "" : " (rỗng)") + " · hộp " + (b == null ? "?" : P(b.Min) + "→" + P(b.Max))
                    + " · hiện " + (pv?.Definition.Name ?? (vis?.AsInteger() == 1 ? "luôn" : "TẮT")) + (pm == null ? "" : " · vl ←" + pm.Definition.Name);
                if (f is Extrusion ex)
                {
                    var pl = ex.Sketch.SketchPlane.GetPlane();
                    var pS = fm.GetAssociatedFamilyParameter(ex.get_Parameter(BuiltInParameter.EXTRUSION_START_PARAM));
                    var pE = fm.GetAssociatedFamilyParameter(ex.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM));
                    s += " · mặt phác gốc " + P(pl.Origin) + " pháp " + H(pl.Normal) + " · đầu " + Mm(ex.StartOffset) + (pS == null ? "" : "←" + pS.Definition.Name)
                        + " cuối " + Mm(ex.EndOffset) + (pE == null ? "" : "←" + pE.Definition.Name);
                    so.GhiChu(s);
                    so.GhiChu(le + "   biên: " + BienCua(ex.Sketch.Profile));
                }
                else if (f is Sweep sw)
                {
                    so.GhiChu(s);
                    try { so.GhiChu(le + "   biên quét: " + BienCua(sw.ProfileSketch?.Profile)); } catch { }
                    try { so.GhiChu(le + "   đường dẫn phác: " + BienCua(sw.PathSketch?.Profile)); } catch { }
                }
                else if (f is Revolution rv) { so.GhiChu(s + " · trục " + CongNgan(rv.Axis?.GeometryCurve)); so.GhiChu(le + "   biên: " + BienCua(rv.Sketch.Profile)); }
                else if (f is Blend bl) { so.GhiChu(s); so.GhiChu(le + "   đáy: " + BienCua(bl.BottomSketch?.Profile) + " | đỉnh: " + BienCua(bl.TopSketch?.Profile)); }
                else so.GhiChu(s);
            }
        }

        static string BienCua(CurveArrArray pr)
        {
            if (pr == null) return "?";
            var ds = new System.Collections.Generic.List<string>();
            foreach (CurveArray ca in pr)
            {
                var c = ca.Cast<Curve>().ToList();
                ds.Add("[" + c.Count + ": " + string.Join(" ", c.Take(14).Select(CongNgan)) + (c.Count > 14 ? " …" : "") + "]");
            }
            return string.Join(" ", ds);
        }

        static string CongNgan(Curve c)
        {
            if (c == null) return "?";
            if (c is Arc a) return "cung(tâm " + P(a.Center) + " r" + Mm(a.Radius) + ")";
            return P(c.GetEndPoint(0)) + "→" + P(c.GetEndPoint(1));
        }

        /// <summary>Ảnh 6 hướng: view 3D tạm (Fine, tô bóng có cạnh, tỉ lệ 1:5), giao dịch hoàn tác.</summary>
        static void AnhThamKhao(Document fd, string ten, SoThu so)
        {
            var anhDir = Path.Combine(ThuApp.GocTam, "anh");
            Directory.CreateDirectory(anhDir);
            var vft = new FilteredElementCollector(fd).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional);
            if (vft == null) { so.GhiChu("   (không có kiểu view 3D trong family)"); return; }
            var ra = new System.Collections.Generic.List<string>();
            using (var tg = new TransactionGroup(fd, "HT2 ảnh tham khảo"))
            {
                tg.Start();
                try
                {
                    foreach (var (tenAnh, nhin) in new[]
                    {
                        ("tk_3d_a", new XYZ(-1, 1, -0.7)), ("tk_3d_b", new XYZ(1, 1, -0.6)), ("tk_3d_c", new XYZ(-1, -1, -0.6)),
                        ("tk_truoc", new XYZ(0, 1, 0)), ("tk_canh", new XYZ(-1, 0, 0)), ("tk_tren", new XYZ(0, 0, -1)),
                    })
                    {
                        View3D v3 = null;
                        using (var t = new Transaction(fd, "view"))
                        {
                            t.Start();
                            v3 = View3D.CreateIsometric(fd, vft.Id);
                            v3.Name = "HT2_" + tenAnh;
                            v3.Scale = 5;
                            v3.DetailLevel = ViewDetailLevel.Fine;
                            v3.DisplayStyle = DisplayStyle.ShadingWithEdges;
                            var f = nhin.Normalize();
                            var len = Math.Abs(f.Z) > 0.99 ? XYZ.BasisY : XYZ.BasisZ.Subtract(f.Multiply(f.DotProduct(XYZ.BasisZ))).Normalize();
                            v3.SetOrientation(new ViewOrientation3D(-f * 50, len, f));
                            t.Commit();
                        }
                        var duong = Path.Combine(anhDir, tenAnh);
                        var o = new ImageExportOptions
                        {
                            ExportRange = ExportRange.SetOfViews, ZoomType = ZoomFitType.FitToPage, PixelSize = 1400, FilePath = duong,
                            FitDirection = FitDirectionType.Horizontal, HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
                            ImageResolution = ImageResolution.DPI_150,
                        };
                        o.SetViewsAndSheets(new System.Collections.Generic.List<ElementId> { v3.Id });
                        fd.ExportImage(o);
                        var tepAnh = Directory.GetFiles(anhDir, tenAnh + "*.png").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
                        if (tepAnh != null) ra.Add(tepAnh);
                    }
                }
                catch (Exception ex) { so.GhiChu("   ảnh lỗi: " + ex.Message); }
                finally { if (tg.HasStarted() && !tg.HasEnded()) tg.RollBack(); }
            }
            so.Kiem("ảnh tham khảo " + ten, ra.Count == 6, string.Join(" | ", ra));
        }
    }
}
