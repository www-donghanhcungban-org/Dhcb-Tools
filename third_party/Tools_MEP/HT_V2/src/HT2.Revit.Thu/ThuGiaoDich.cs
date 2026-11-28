using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using HT2.Core.KetQua;
using HT2.Revit.Khung;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Bộ thử KHUNG GIAO DỊCH (GiaoDich.TungPhanTu) đi qua đúng Runner như lệnh thật: cố ý cho Revit báo LỖI / CẢNH BÁO lúc lưu
    /// bằng FailureDefinition riêng của bộ thử (đăng ký ở ThuApp.OnStartup), trên các đường mô hình thử ở xa, rồi HOÀN TÁC hết.
    /// Vì sao có bộ này: bản c6ab934 gắn bộ bắt lỗi TRƯỚC Transaction.Start (Start đặt lại tuỳ chọn) → lúc lưu Revit bật hộp lỗi giữa lệnh,
    /// chọn "Delete Element(s)" thì phần tử bị xoá mà báo cáo vẫn ghi Xong — các ca A–F không sinh lỗi lưu nên không lộ.
    /// Ca: G1 lỗi gắn phần tử trong lô (+ có giải pháp "xoá") và cảnh báo; G2 lỗi gắn phần tử NGOÀI lô (phải chia đôi);
    /// G3 lỗi không gắn phần tử nào ở mọi phần tử (chạm ngưỡng hỏng liên tiếp → thôi chia, không treo).
    /// Hộp thoại bật ra trong lượt thử được ThuApp ghi thành dòng ROT.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ThuGiaoDich : IExternalCommand
    {
        static readonly FailureDefinitionId LoiXoaThu = new FailureDefinitionId(new Guid("6b1f3c5e-2a47-4d8e-9c61-0f2d7a9e4b13"));
        static readonly FailureDefinitionId LoiThu = new FailureDefinitionId(new Guid("0e7d5a92-81c4-4b3f-a6d2-5f9e1c37b8a4"));
        static readonly FailureDefinitionId CanhBaoThu = new FailureDefinitionId(new Guid("c0a8e2d4-5b19-4f6a-8e3c-7d41b2f9a605"));
        static bool _daDangKy;

        /// <summary>Gọi trong ThuApp.OnStartup: FailureDefinition chỉ đăng ký được lúc Revit khởi động.</summary>
        internal static void DangKyLoiThu()
        {
            var xoa = FailureDefinition.CreateFailureDefinition(LoiXoaThu, FailureSeverity.Error, "HT2 THỬ: lỗi cố ý khi lưu (có nút xoá phần tử).");
            xoa.AddResolutionType(FailureResolutionType.DeleteElements, "Xoá phần tử", typeof(DeleteElements));
            xoa.SetDefaultResolutionType(FailureResolutionType.DeleteElements);
            FailureDefinition.CreateFailureDefinition(LoiThu, FailureSeverity.Error, "HT2 THỬ: lỗi cố ý không gắn phần tử.");
            FailureDefinition.CreateFailureDefinition(CanhBaoThu, FailureSeverity.Warning, "HT2 THỬ: cảnh báo cố ý.");
            _daDangKy = true;
        }

        Document _doc;
        UIApplication _app;
        XYZ _goc;
        int _so;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var so = ChayThu(data.Application, out var tep);
            TaskDialog.Show("HT2 THỬ", "Giao dịch: " + so.TomTat + Environment.NewLine + tep);
            return Result.Succeeded;
        }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            _app = app;
            _doc = app.ActiveUIDocument.Document;
            var so = new SoThu("ThuGiaoDich");
            if (!_daDangKy) { so.Bo("tat ca", "chưa đăng ký FailureDefinition thử (Revit không mở với HT2_THU=1?)"); tep = so.Ghi(); return so; }
            Runner.HienKetQua = false;
            using (var g = new TransactionGroup(_doc, "HT2 THỬ giao dịch"))
            {
                g.Start();
                try { Chay(so); }
                catch (Exception ex) { so.Kiem("bo thu", false, "ngoại lệ: " + ex); }
                finally
                {
                    if (g.HasStarted() && !g.HasEnded()) g.RollBack();   // file thử giữ nguyên
                    Runner.HienKetQua = true;
                }
            }
            tep = so.Ghi();
            return so;
        }

        void Chay(SoThu so)
        {
            _goc = new XYZ(3000, 3000, 0);   // ~900 m khỏi gốc: ngoài mô hình thử, chưa tới ngưỡng "xa gốc" của Revit

            // ---------- G1: lỗi gắn phần tử TRONG lô (có giải pháp "Xoá phần tử" như hộp lỗi thật) + cảnh báo ----------
            var g1 = TaoDuong(6);
            ElementId loi = g1[2], cb = g1[4];
            var x0 = g1.ToDictionary(Compat.Id, X);
            var bc1 = ChayLenh("thử G1", g1, (nc, id) =>
            {
                ElementTransformUtils.MoveElement(nc.Doc, id, new XYZ(1, 0, 0));
                if (Compat.Id(id) == Compat.Id(loi))
                {
                    var fm = new FailureMessage(LoiXoaThu);
                    fm.SetFailingElement(id);
                    fm.AddResolution(FailureResolutionType.DeleteElements, DeleteElements.Create(nc.Doc, id));
                    nc.Doc.PostFailure(fm);
                }
                if (Compat.Id(id) == Compat.Id(cb))
                {
                    var fm = new FailureMessage(CanhBaoThu);
                    fm.SetFailingElement(id);
                    nc.Doc.PostFailure(fm);
                }
            });
            so.Kiem("G1 phan tu loi -> Khong lam + ly do Revit", CoDong(bc1, Muc.KhongLam, loi, "lỗi cố ý"), Dong(bc1));
            so.Kiem("G1 phan tu loi KHONG bi xoa, khong doi", _doc.GetElement(loi) != null && Math.Abs(X(loi) - x0[Compat.Id(loi)]) < 1e-9,
                _doc.GetElement(loi) == null ? "đã bị XOÁ" : "x lệch " + (X(loi) - x0[Compat.Id(loi)]));
            var conLai = g1.Where(i => Compat.Id(i) != Compat.Id(loi)).ToList();
            so.Kiem("G1 phan con lai da luu", conLai.All(i => _doc.GetElement(i) != null && Math.Abs(X(i) - x0[Compat.Id(i)] - 1) < 1e-9), Dong(bc1));
            so.Kiem("G1 canh bao -> Can kiem", CoDong(bc1, Muc.CanKiem, cb, "cảnh báo cố ý"), Dong(bc1));
            so.Kiem("G1 khong loi tool", bc1.LoiTool.Count == 0, string.Join("; ", bc1.LoiTool));

            // ---------- G2: lỗi gắn phần tử NGOÀI lô → không quy được → chia đôi khoanh đúng phần tử gây ra ----------
            var g2 = TaoDuong(8);
            var ngoai = TaoDuong(1)[0];
            var x2 = g2.ToDictionary(Compat.Id, X);
            ElementId gay = g2[5];
            var bc2 = ChayLenh("thử G2", g2, (nc, id) =>
            {
                ElementTransformUtils.MoveElement(nc.Doc, id, new XYZ(1, 0, 0));
                if (Compat.Id(id) == Compat.Id(gay))
                {
                    var fm = new FailureMessage(LoiThu);
                    fm.SetFailingElement(ngoai);
                    nc.Doc.PostFailure(fm);
                }
            });
            so.Kiem("G2 khoanh dung phan tu gay loi", CoDong(bc2, Muc.KhongLam, gay, "không gắn phần tử"), Dong(bc2));
            so.Kiem("G2 7 phan tu kia da luu", g2.Where(i => Compat.Id(i) != Compat.Id(gay)).All(i => Math.Abs(X(i) - x2[Compat.Id(i)] - 1) < 1e-9)
                                                && Math.Abs(X(gay) - x2[Compat.Id(gay)]) < 1e-9, Dong(bc2));
            so.Kiem("G2 khong loi tool", bc2.LoiTool.Count == 0, string.Join("; ", bc2.LoiTool));

            // ---------- G3: MỌI phần tử làm Revit báo lỗi không gắn phần tử → chạm ngưỡng, thôi chia, báo đủ, không treo ----------
            var g3 = TaoDuong(40);
            var x3 = g3.ToDictionary(Compat.Id, X);
            var bc3 = ChayLenh("thử G3", g3, (nc, id) =>
            {
                ElementTransformUtils.MoveElement(nc.Doc, id, new XYZ(1, 0, 0));
                nc.Doc.PostFailure(new FailureMessage(LoiThu));
            });
            var muc3 = bc3.MucTheoDauVao();
            so.Kiem("G3 ca 40 phan tu Khong lam", g3.All(i => muc3.TryGetValue(Compat.Id(i), out var m) && m == Muc.KhongLam), Dong(bc3));
            so.Kiem("G3 co dong thoi chia (cham nguong)", bc3.Dongs.Any(d => (d.LyDo ?? "").Contains("đã thôi chia nhỏ")), Dong(bc3));
            so.Kiem("G3 khong phan tu nao bi doi", g3.All(i => Math.Abs(X(i) - x3[Compat.Id(i)]) < 1e-9), "có đường bị dời");
            so.Kiem("G3 khong loi tool", bc3.LoiTool.Count == 0, string.Join("; ", bc3.LoiTool));
            so.GhiChu("G3: " + bc3.TomTat());
        }

        /// <summary>Chạy một "lệnh thử" qua Runner (đúng khung như người dùng bấm): GiaoDich.TungPhanTu trên <paramref name="ids"/>.</summary>
        BaoCao ChayLenh(string ten, List<ElementId> ids, Action<NguCanh, ElementId> lamMot)
        {
            var lenh = new LenhThu(ten, nc =>
            {
                nc.BaoCao.DauVao(ids.Select(Compat.Id));
                var xong = GiaoDich.TungPhanTu(nc, ten, ids, id => lamMot(nc, id), id => "đường thử " + Compat.Id(id));
                if (xong.Count > 0) nc.BaoCao.Xong("Dời " + xong.Count + " đường thử", xong.Select(Compat.Id));
            });
            lenh.ChayTuBoThu(_app);
            return Runner.LanTruoc;
        }

        List<ElementId> TaoDuong(int n)
        {
            var ds = new List<ElementId>();
            using (var t = new Transaction(_doc, "HT2 THỬ tạo đường"))
            {
                t.Start();
                var sp = SketchPlane.Create(_doc, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, _goc));
                for (int i = 0; i < n; i++)
                {
                    var a = _goc + new XYZ(0, 3.0 * _so++, 0);
                    ds.Add(_doc.Create.NewModelCurve(Line.CreateBound(a, a + new XYZ(5, 0, 0)), sp).Id);
                }
                t.Commit();
            }
            return ds;
        }

        double X(ElementId id) => ((LocationCurve)_doc.GetElement(id).Location).Curve.GetEndPoint(0).X;

        static bool CoDong(BaoCao bc, Muc muc, ElementId id, string chuaLyDo)
            => bc.Dongs.Any(d => d.Muc == muc && d.Ids.Contains(Compat.Id(id)) && ((d.LyDo ?? "") + " " + d.NoiDung).Contains(chuaLyDo));

        static string Dong(BaoCao bc)
            => bc == null ? "(không có báo cáo)" : string.Join(" | ", bc.Dongs.Select(d => CuaSoKetQua.TenMuc(d.Muc) + ": " + d.NoiDung + " — " + d.LyDo + " [" + d.Ids.Count + "]"));
    }

    /// <summary>Lệnh thử dựng tại chỗ, chạy qua đúng Runner (một bước Undo, hoàn tác khi lỗi, đóng báo cáo, Runner.LanTruoc).</summary>
    internal sealed class LenhThu : LenhHT
    {
        readonly Action<NguCanh> _viec;
        public LenhThu(string ten, Action<NguCanh> viec) { Ten = ten; _viec = viec; }
        public override string Ten { get; }
        protected override void Chay(NguCanh nc) => _viec(nc);
    }
}
