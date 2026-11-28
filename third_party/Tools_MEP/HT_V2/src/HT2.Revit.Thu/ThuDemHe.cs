using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using HT2.Revit.Khung;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// CHỈ ĐẾM (không sửa mô hình): file thử có những hệ nào cho việc giá đỡ "các hệ" (anh 22/11) — ống nước theo phân loại hệ / vật liệu / bảo ôn / dốc,
    /// máng cáp, ống luồn, các type có sẵn (dựng ống giả trong bộ thử cần PipeType / PipingSystemType / CableTrayType), family phụ kiện ống.
    /// </summary>
    public sealed class ThuDemHe
    {
        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuDemHe");
            var doc = app.ActiveUIDocument.Document;
            try
            {
                so.GhiChu("file " + doc.Title);
                // ống nước: theo phân loại hệ + tên hệ + vật liệu (type) + đường kính + ngang / đứng / dốc + bảo ôn
                var ongs = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToList();
                so.GhiChu("ỐNG NƯỚC: " + ongs.Count);
                foreach (var g in ongs.GroupBy(p => (p.MEPSystem as PipingSystem)?.SystemType.ToString() ?? "(không hệ)").OrderByDescending(g => g.Count()))
                {
                    int ngang = 0, dung = 0, doc_ = 0, baoOn = 0;
                    foreach (var p in g)
                    {
                        if (p.Location is LocationCurve lc && lc.Curve is Line ln)
                        {
                            double z = Math.Abs(ln.Direction.Z);
                            if (z > 0.98) dung++; else if (z > 0.001) doc_++; else ngang++;
                        }
                        if (InsulationLiningBase.GetInsulationIds(doc, p.Id).Count > 0) baoOn++;
                    }
                    so.GhiChu("   " + g.Key + ": " + g.Count() + " (ngang " + ngang + ", dốc " + doc_ + ", đứng " + dung + ", có bảo ôn " + baoOn + ")");
                    foreach (var h in g.GroupBy(p => p.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString() ?? "?").OrderByDescending(h => h.Count()).Take(6))
                        so.GhiChu("      hệ \"" + h.Key + "\": " + h.Count());
                    foreach (var t in g.GroupBy(p => p.PipeType?.Name ?? "?").OrderByDescending(t => t.Count()).Take(6))
                        so.GhiChu("      type \"" + t.Key + "\": " + t.Count() + " · Ø " + string.Join("/", t.Select(p => Math.Round(p.Diameter * 304.8)).Distinct().OrderBy(x => x).Take(12)));
                }
                // dốc thật của ống không ngang
                var cacDoc = ongs.Select(p => (p.Location as LocationCurve)?.Curve as Line).Where(l => l != null && Math.Abs(l.Direction.Z) > 0.001 && Math.Abs(l.Direction.Z) < 0.98)
                    .Select(l => Math.Round(Math.Abs(l.Direction.Z) * 100, 1)).GroupBy(x => x).OrderByDescending(x => x.Count()).Take(6);
                so.GhiChu("   độ dốc (%): " + string.Join(", ", cacDoc.Select(x => x.Key + "×" + x.Count())));

                var mang = new FilteredElementCollector(doc).OfClass(typeof(CableTray)).Cast<CableTray>().ToList();
                so.GhiChu("MÁNG CÁP: " + mang.Count + " · " + string.Join(", ", mang.GroupBy(m => Math.Round(m.Width * 304.8) + "x" + Math.Round(m.Height * 304.8)).OrderByDescending(x => x.Count()).Take(8).Select(x => x.Key + "×" + x.Count())));
                var luon = new FilteredElementCollector(doc).OfClass(typeof(Conduit)).GetElementCount();
                so.GhiChu("ỐNG LUỒN: " + luon);
                so.GhiChu("ỐNG GIÓ: " + new FilteredElementCollector(doc).OfClass(typeof(Duct)).GetElementCount());

                // type có sẵn để dựng ống giả
                so.GhiChu("PipeType: " + string.Join(" | ", new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().Select(t => t.Name).Take(15)));
                so.GhiChu("PipingSystemType: " + string.Join(" | ", new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                    .Select(t => t.Name + " (" + t.SystemClassification + ")").Take(25)));
                so.GhiChu("PipeInsulationType: " + string.Join(" | ", new FilteredElementCollector(doc).OfClass(typeof(PipeInsulationType)).Cast<ElementType>().Select(t => t.Name).Take(10)));
                so.GhiChu("CableTrayType: " + string.Join(" | ", new FilteredElementCollector(doc).OfClass(typeof(CableTrayType)).Cast<ElementType>().Select(t => t.Name).Take(10)));
                so.GhiChu("ConduitType: " + string.Join(" | ", new FilteredElementCollector(doc).OfClass(typeof(ConduitType)).Cast<ElementType>().Select(t => t.Name).Take(10)));
                var pkOng = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_PipeAccessory).Cast<FamilySymbol>().ToList();
                so.GhiChu("Pipe Accessories (type): " + pkOng.Count + " · " + string.Join(" | ", pkOng.Select(s => s.FamilyName).Distinct().Take(15)));
                var gd = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().Where(f => f.Name.StartsWith("HT_GD_") || f.Name.StartsWith("HT2_GD_"))
                    .Select(f => f.Name + " [" + f.FamilyCategory?.Name + "]").ToList();
                so.GhiChu("family giá đã có: " + (gd.Count == 0 ? "không" : string.Join(" | ", gd)));
                so.Kiem("đếm hệ", true, ongs.Count + " ống nước, " + mang.Count + " máng cáp, " + luon + " ống luồn");
            }
            catch (Exception ex) { so.Kiem("đếm hệ", false, ex.GetType().Name + ": " + ex.Message); }
            tep = so.Ghi();
            return so;
        }
    }
}
