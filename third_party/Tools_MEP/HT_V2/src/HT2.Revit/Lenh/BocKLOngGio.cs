using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using HT2.Core.HinhHoc;
using HT2.Core.KhoiLuong;
using HT2.Core.Luat;
using HT2.Revit.Khung;

namespace HT2.Revit.Lenh
{
    /// <summary>
    /// BỐC KL ỐNG GIÓ (anh 23/11 — làm mới, KHÔNG theo V1): đọc mạng ống gió sau Chia đốt (mỗi ống Revit một dòng, theo mô hình) → xếp 2 cấp
    /// (lõi <see cref="XepKL"/>) → cửa sổ danh sách (bấm dòng tới ống / phụ kiện, tick đã kiểm) → Xuất Excel đúng khuôn file KL tổng.
    /// Phạm vi: đang chọn → TRỌN mạng chứa phần chọn; không chọn → cả view đang mở (phần ngoài view là đầu hở).
    /// Lệnh CHỈ ĐỌC mô hình.
    /// </summary>
    [Autodesk.Revit.Attributes.Transaction(Autodesk.Revit.Attributes.TransactionMode.Manual)]
    [Autodesk.Revit.Attributes.Regeneration(Autodesk.Revit.Attributes.RegenerationOption.Manual)]
    public sealed class BocKLOngGio : LenhHT
    {
        public const string TenLenh = "Bốc KL ống gió";
        public override string Ten => TenLenh;

        /// <summary>Cài đặt người dùng (nhớ giữa các lần): thứ tự nhánh, tệp mẫu Excel, thư mục xuất.</summary>
        public const string KhoaTuyChon = "BocKLOngGio.TuyChon";

        /// <summary>Bộ thử: true = cả view, false = đang chọn; null = như người dùng (có chọn → mạng chọn).</summary>
        internal static bool? CaViewThu { get; set; }

        /// <summary>Bộ thử: không mở cửa sổ; kết quả lần chạy cuối để soát.</summary>
        internal static KetQuaKL KetQuaThu { get; private set; }
        internal static List<NutKL> NutThu { get; private set; }

        protected override void Chay(NguCanh nc)
        {
            var doc = nc.Doc;
            var bc = nc.BaoCao;
            var view = nc.UiDoc.ActiveView;
            var idChon = nc.UiDoc.Selection.GetElementIds();
            // phần chọn do chính danh sách KL đặt (bấm dòng) mà còn y nguyên → coi như không chọn (không thu hẹp lặng lẽ về một mạng)
            bool chonCuaDanhSach = idChon.Count > 0 && CuaSoKL.ChonBoiCuaSo != null && CuaSoKL.ChonBoiCuaSo.SetEquals(idChon.Select(Compat.Id));
            var chon = chonCuaDanhSach ? new List<Element>() : HatGiong(doc, idChon);
            if (CaViewThu == null && idChon.Count > 0 && !chonCuaDanhSach && chon.Count == 0)
            {
                // có chọn mà không ra phần tử mạng ống gió nào → báo, KHÔNG tự chuyển sang cả view
                bc.KhongCoGiDeLam("Phần đang chọn không thuộc mạng ống gió (ống, phụ kiện, bảo ôn, hệ, thiết bị / miệng gió đã nối ống) — bỏ chọn để bốc cả view.");
                return;
            }
            if (chonCuaDanhSach) bc.GhiThongTin("Phần đang chọn là do danh sách KL lần trước đặt — bốc lại cả view.");
            bool caView = CaViewThu ?? chon.Count == 0;
            nc.DoGio.Buoc("đọc mạng");
            List<NutKL> nut;
            string phamVi;
            if (caView)
            {
                if (view == null || view.IsTemplate || view is ViewSheet || view is ViewSchedule)
                {
                    bc.KhongCoGiDeLam("View đang mở không phải mặt bằng / mặt cắt / 3D — mở view có ống gió hoặc chọn ống rồi bấm lại.");
                    return;
                }
                var trongView = new FilteredElementCollector(doc, view.Id).WherePasses(new ElementMulticategoryFilter(LoaiMang)).WhereElementIsNotElementType().ToList();
                nut = DocMangKL.Doc(doc, trongView, new HashSet<long>(trongView.Select(e => Compat.Id(e.Id))));
                phamVi = "Cả view \"" + view.Name + "\"";
            }
            else
            {
                nut = DocMangKL.Doc(doc, chon, null, out var tk);
                phamVi = "Mạng chứa " + chon.Count + " phần tử đang chọn";
                nc.DoGio.Ghi("vòng nối ảo", tk.SoVong);
                nc.DoGio.Ghi("ứng viên nối ảo", tk.SoUngVien);
                if (tk.ChamTran)
                    bc.GhiThongTin("Tìm cổ dừng sát mặt ống dừng ở " + DocMangKL.ToiDaVongNoiAo + " vòng mà vẫn còn cổ mới — có thể thiếu phần mạng nối qua cổ, anh xem");
            }
            nc.DoGio.Ghi("phần tử", nut.Count);
            bc.PhamVi = phamVi;
            if (!nut.Any(n => n.Loai == LoaiNutKL.Ong))
            {
                bc.KhongCoGiDeLam(caView ? "View không có ống gió nào đang hiện." : "Phần tử đang chọn không thuộc mạng ống gió nào.");
                return;
            }
            nc.DoGio.Buoc("xếp KL");
            var tc = TuyChon(doc, out var tuyChon);
            if (tc.GhiChuBang != null) bc.GhiThongTin(tc.GhiChuBang);
            var kq = XepKL.Chay(nut, tc);
            nc.DoGio.Ghi("dòng", kq.SoDong);
            bc.Xong("Bốc KL: " + kq.Muc.Count + " mục, " + kq.SoDong + " dòng" + (kq.SoCanKiem > 0 ? " (" + kq.SoCanKiem + " dòng cần kiểm — tô hồng)" : ""));
            foreach (var t in kq.ThongTin.Take(20)) bc.GhiThongTin(t);
            KetQuaThu = kq;
            NutThu = nut;
            if (!Runner.HienKetQua) return;
            nc.TuMoCuaSo = true;
            CuaSoKL.Hien(nc.UiApp, doc, kq, nut, tc, tuyChon, phamVi, caView ? view.Id : null, chon.Select(e => Compat.Id(e.Id)).ToList());
        }

        internal static readonly List<BuiltInCategory> LoaiMang = new List<BuiltInCategory>
        {
            BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_DuctFitting, BuiltInCategory.OST_DuctAccessory, BuiltInCategory.OST_FlexDuctCurves,
            BuiltInCategory.OST_DuctTerminal, BuiltInCategory.OST_MechanicalEquipment,
        };

        static bool LaMangGio(Element e)
        {
            if (e?.Category == null) return false;
            long c = Compat.Id(e.Category.Id);
            return LoaiMang.Any(b => (long)b == c);
        }

        /// <summary>
        /// Phần chọn → hạt giống mạng (soát 23/11 — trước đây chọn bảo ôn / hệ bị lọc mất rồi lặng lẽ bốc CẢ VIEW, chọn AHU thì báo "không thuộc
        /// mạng"): bảo ôn / lớp lót → ống chủ; tag → phần tử được tag; hệ (System Browser) → phần tử của hệ; thiết bị / miệng gió / ống mềm (điểm
        /// DỪNG — đọc mạng không đi qua) → ống / phụ kiện nối thẳng với nó (qua tối đa 3 điểm dừng nối tiếp, vd miệng gió → ống mềm → ống).
        /// </summary>
        internal static List<Element> HatGiong(Document doc, ICollection<ElementId> ids)
        {
            var kq = new Dictionary<long, Element>();
            void Them(Element x)
            {
                if (x != null && LaMangGio(x)) kq[Compat.Id(x.Id)] = x;
            }
            var hangDoi = new Queue<Element>();
            foreach (var id in ids)
            {
                var e = doc.GetElement(id);
                if (e is IndependentTag tag)
                {
                    foreach (var t in tag.GetTaggedLocalElementIds()) hangDoi.Enqueue(doc.GetElement(t));
                    continue;
                }
                hangDoi.Enqueue(e);
            }
            while (hangDoi.Count > 0)
            {
                var e = hangDoi.Dequeue();
                if (e is InsulationLiningBase il) e = doc.GetElement(il.HostElementId);
                if (e == null) continue;
                if (e is MechanicalSystem he)
                {
                    var mang = he.DuctNetwork;
                    if (mang != null) foreach (Element x in mang) Them(x);
                    continue;
                }
                if (!LaMangGio(e)) continue;
                if (!DocMangKL.LaDiemDung(e)) { Them(e); continue; }
                var hang = new Queue<(Element x, int sau)>();
                var da = new HashSet<long> { Compat.Id(e.Id) };
                hang.Enqueue((e, 0));
                while (hang.Count > 0)
                {
                    var (x, sau) = hang.Dequeue();
                    foreach (var o in DocMangKL.NoiVoi(x).ToList())
                    {
                        if (!da.Add(Compat.Id(o.Id)) || !LaMangGio(o)) continue;
                        if (!DocMangKL.LaDiemDung(o)) Them(o);
                        else if (sau < 3) hang.Enqueue((o, sau + 1));
                    }
                }
            }
            return kq.Values.ToList();
        }

        /// <summary>
        /// Tuỳ chọn lõi từ cài đặt người dùng + bảng Chia đốt của DỰ ÁN (dài đốt theo cạnh lớn — soát "ống chưa chia", kẹp J đốt cuối).
        /// Không có bảng HT2 (chỉ có bảng HTTools v1 — KHÔNG dùng) hoặc bảng hỏng → dài đốt MẶC ĐỊNH HT2 (C / V 1180, TDC 1110 — anh chốt 13/10)
        /// + ghi chú vào báo cáo (soát 23/11: trước đây lặng lẽ bỏ soát).
        /// </summary>
        internal static TuyChonKL TuyChon(Document doc, out TuyChonBocKL tuyChon)
        {
            tuyChon = CaiDat.Doc<TuyChonBocKL>(KhoaTuyChon, doc, out _, out _) ?? new TuyChonBocKL();
            var tc = new TuyChonKL { NhanhLonTruoc = tuyChon.NhanhLonTruoc };
            BangKieuOng bang = null;
            try
            {
                var nguon = NguonBangKieuOng.Doc(doc);
                if (nguon.Hong == null && !nguon.LaV1 && nguon.Bang != null) bang = nguon.Bang;
                else tc.GhiChuBang = nguon.Hong != null
                    ? "Bảng Chia đốt của dự án HỎNG (" + nguon.Hong + ") — soát \"ống chưa chia\" theo dài đốt mặc định HT2 (C / V 1180, TDC 1110)."
                    : "Dự án chưa lưu bảng Chia đốt HT2 — soát \"ống chưa chia\" theo dài đốt mặc định HT2 (C / V 1180, TDC 1110).";
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException)
            {
                NhatKy.Loi("Bốc KL: đọc bảng kiểu ống", ex);
                tc.GhiChuBang = "Không đọc được bảng Chia đốt của dự án (" + ex.Message + ") — soát \"ống chưa chia\" theo dài đốt mặc định HT2.";
            }
            if (bang == null)
            {
                bang = BangKieuOng.MacDinh();
                bang.ChuanHoa();
            }
            var b = bang;
            tc.DaiDotTheoCanh = canh => b.DongCho(canh)?.DaiDot;
            tc.DaiDotOngTron = b.DaiDotOngTron > 0 ? b.DaiDotOngTron : 3000;
            var moc = b.Dong.Where(d => d != null && d.DaiDot > 0).Select(d => d.DaiDot).Distinct().ToList();
            if (moc.Count > 0) tc.MocChuan = moc;
            return tc;
        }
    }

    /// <summary>Cài đặt lệnh Bốc KL (XmlSerializer — public, có setter).</summary>
    /// <summary>Chỗ + cỡ cửa sổ danh sách Bốc KL anh đặt lần trước (DIP) — XmlSerializer cần lớp public có setter.</summary>
    public sealed class ViTriCuaSoKL
    {
        public double Trai { get; set; }
        public double Tren { get; set; }
        public double Rong { get; set; }
        public double Cao { get; set; }
    }

    /// <summary>Thống kê bước tìm cổ nối ảo ở chế độ chọn (đo giờ / báo chạm trần).</summary>
    internal sealed class ThongKeNoiAo
    {
        public int SoVong;
        public int SoUngVien;
        public bool ChamTran;
    }

    public sealed class TuyChonBocKL
    {
        public bool NhanhLonTruoc { get; set; } = true;
        /// <summary>Tệp KL tổng dùng làm MẪU (tool chỉ CHÉP, không ghi vào tệp này).</summary>
        public string TepMau { get; set; }
        public string ThuMucXuat { get; set; }
    }

    /// <summary>
    /// ĐỌC MẠNG ỐNG GIÓ từ Revit sang lõi (mm, toạ độ dự án). Đi theo đầu nối VẬT LÝ (bỏ đầu nối logic, bảo ôn / lớp lót trong AllRefs);
    /// ống mềm, miệng gió, thiết bị là điểm DỪNG (có nút để biết gốc / dòng nối ống mềm, không đi qua). Giá đỡ HT2 / phần tử khác không thuộc mạng.
    /// </summary>
    internal static class DocMangKL
    {
        const double Mm = 304.8;

        /// <summary>Trần số vòng tìm cổ nối ảo (mỗi vòng thêm ít nhất 1 nút nên tự dừng; trần chỉ chặn mạng lạ) — chạm trần thì báo.</summary>
        internal const int ToiDaVongNoiAo = 50;

        /// <summary>Bộ thử: khác null → ghi Id mọi ứng viên nối ảo đã đọc (DocMot) — soát mỗi ứng viên chỉ đọc một lần.</summary>
        internal static List<long> UngVienDocThu { get; set; }

        /// <param name="hat">Phần tử bắt đầu.</param>
        /// <param name="phamVi">Id phần tử được bốc (cả view); null = trọn mạng chứa <paramref name="hat"/>.</param>
        public static List<NutKL> Doc(Document doc, IEnumerable<Element> hat, HashSet<long> phamVi) => Doc(doc, hat, phamVi, out _);

        /// <param name="tk">Thống kê bước tìm cổ nối ảo (chế độ chọn): số vòng, số ứng viên đã đọc, chạm trần.</param>
        internal static List<NutKL> Doc(Document doc, IEnumerable<Element> hat, HashSet<long> phamVi, out ThongKeNoiAo tk)
        {
            tk = new ThongKeNoiAo();
            var kq = DocMot(doc, hat, phamVi);
            if (phamVi != null) return kq;   // cả view: lõi tự nối ảo các cổ dừng sát mặt ống trong view
            // CHỌN mạng: đọc THÊM phần chỉ gắn với mạng qua cổ dừng sát mặt ống (không có đầu nối — cách vẽ anh đã chốt), lặp tới khi hết
            // (soát 23/11: trước đây chọn ống chính là mất cổ + G1 / mất trọn khối nhánh, không báo).
            // Soát 23/11 #20: trước đây MỖI vòng dựng hộp bao CẢ mạng (ống đứng nhiều tầng → gần cả toà nhà) và đọc lại mọi ứng viên. Nay: vòng sau
            // chỉ quét quanh các nút vừa thêm; ứng viên đã đọc mà chưa nối được NHỚ lại (không đọc lần 2) và chỉ soát với phần MỚI —
            // NoiAoVoi(A ∪ B, U) = NoiAoVoi(A, U) ∪ NoiAoVoi(B, U). Không bỏ hẳn ứng viên cũ: cổ cấp 2 nằm sát nhánh vừa đọc ở vòng trước.
            var daCo = new HashSet<long>(kq.Select(n => n.Id));
            var ungDaDoc = new Dictionary<long, NutKL>();   // ứng viên đã đọc, CHƯA nối
            var daXetUng = new HashSet<long>();              // mọi Id ứng viên đã quét (kể cả phần tử không thành nút)
            var moi = kq;                                    // nút thêm ở vòng trước (vòng đầu: cả phần đã đọc)
            for (int vong = 0; ; vong++)
            {
                if (vong >= ToiDaVongNoiAo) { tk.ChamTran = true; break; }
                tk.SoVong = vong + 1;
                var cu = ungDaDoc.Values.ToList();
                var ungMoi = DocUngVien(doc, moi, daCo, daXetUng);
                tk.SoUngVien += ungMoi.Count;
                var noi = new HashSet<long>(XepKL.NoiAoVoi(kq, ungMoi).Select(n => n.Id));
                if (vong > 0 && cu.Count > 0) foreach (var n in XepKL.NoiAoVoi(moi, cu)) noi.Add(n.Id);
                foreach (var n in ungMoi) ungDaDoc[n.Id] = n;
                if (noi.Count == 0) break;
                var them = noi.Select(id => doc.GetElement(Compat.Id(id))).Where(e => e != null).ToList();
                moi = new List<NutKL>();
                foreach (var n in DocMot(doc, them, null))
                    if (daCo.Add(n.Id)) { kq.Add(n); moi.Add(n); }
                // phần tử vừa vào mạng (kể cả ứng viên cũ nằm trong mạng con vừa đọc) không còn là ứng viên — DocMot(…, null) đã đọc lại đủ
                foreach (var id in ungDaDoc.Keys.Where(daCo.Contains).ToList()) ungDaDoc.Remove(id);
                if (moi.Count == 0) break;
            }
            return kq.OrderBy(n => n.Id).ToList();
        }

        /// <summary>
        /// Ứng viên MỚI quanh <paramref name="quanh"/> (hộp bao đầu nối + nửa cạnh lớn nhất + 200): ống / phụ kiện / phụ kiện ống chưa thuộc mạng và
        /// chưa quét ở vòng trước — đọc (DocMot) mỗi ứng viên đúng một lần. Một collector mỗi vòng (quét cả dự án ~25–50 ms).
        /// </summary>
        static List<NutKL> DocUngVien(Document doc, List<NutKL> quanh, HashSet<long> daCo, HashSet<long> daXetUng)
        {
            var cong = quanh.SelectMany(n => n.Cong).ToList();
            if (cong.Count == 0) return new List<NutKL>();
            double co = cong.Select(c => c.Hinh == HinhCong.Tron ? c.DuongKinhMm : Math.Max(c.RongMm, c.CaoMm)).Max();
            double le = co / 2 + 200;
            var min = new XYZ((cong.Min(c => c.Goc.X) - le) / Mm, (cong.Min(c => c.Goc.Y) - le) / Mm, (cong.Min(c => c.Goc.Z) - le) / Mm);
            var max = new XYZ((cong.Max(c => c.Goc.X) + le) / Mm, (cong.Max(c => c.Goc.Y) + le) / Mm, (cong.Max(c => c.Goc.Z) + le) / Mm);
            var loai = new ElementMulticategoryFilter(new List<BuiltInCategory> { BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_DuctFitting, BuiltInCategory.OST_DuctAccessory });
            var ung = new FilteredElementCollector(doc).WherePasses(new LogicalAndFilter(loai, new BoundingBoxIntersectsFilter(new Outline(min, max))))
                .WhereElementIsNotElementType().Where(e => { long id = Compat.Id(e.Id); return !daCo.Contains(id) && daXetUng.Add(id); }).ToList();
            if (ung.Count == 0) return new List<NutKL>();
            UngVienDocThu?.AddRange(ung.Select(e => Compat.Id(e.Id)));
            return DocMot(doc, ung, new HashSet<long>(ung.Select(e => Compat.Id(e.Id))));
        }

        static List<NutKL> DocMot(Document doc, IEnumerable<Element> hat, HashSet<long> phamVi)
        {
            var nut = new Dictionary<long, NutKL>();
            var cong = new Dictionary<(long, int), CongKL>();
            var doi = new List<(CongKL, long, int)>();
            var hang = new Queue<Element>();
            var daXet = new HashSet<long>();
            foreach (var e in hat)
                if (e != null && daXet.Add(Compat.Id(e.Id))) hang.Enqueue(e);
            while (hang.Count > 0)
            {
                var e = hang.Dequeue();
                var n = TaoNut(doc, e);
                if (n == null) continue;
                long id = Compat.Id(e.Id);
                nut[id] = n;
                var cm = QuanLyDauNoi(e);
                if (cm == null) continue;
                foreach (Connector k in cm.Connectors)
                {
                    if (!PhuKienTheoKieu.LaVatLy(k) || k.Domain != Domain.DomainHvac) continue;
                    var c = TaoCong(k);
                    n.Them(c);
                    cong[(id, k.Id)] = c;
                    if (!k.IsConnected) continue;
                    foreach (Connector r in k.AllRefs)
                    {
                        var o = r.Owner;
                        if (o == null || o.Id.Equals(e.Id) || r.ConnectorType == ConnectorType.Logical || o is InsulationLiningBase) continue;
                        if (r.Domain != Domain.DomainHvac) continue;
                        long oid = Compat.Id(o.Id);
                        doi.Add((c, oid, r.Id));
                        if (n.LaDung) continue;   // không đi qua điểm dừng
                        bool laDung = LaDiemDung(o);
                        // cả view: phần tử ống / phụ kiện ngoài view là đầu hở; điểm dừng (thiết bị, miệng gió, ống mềm) vẫn đọc để biết gốc / nối ống mềm
                        if (phamVi != null && !phamVi.Contains(oid) && !laDung) continue;
                        if (daXet.Add(oid)) hang.Enqueue(o);
                    }
                }
            }
            foreach (var (c, oid, kid) in doi)
            {
                if (cong.TryGetValue((oid, kid), out var k)) c.Doi = k;
                else c.NgoaiPhamVi = true;
            }
            // đầu nối THÂN ống (chỗ tap gắn): hệ trục / cỡ / gốc của đầu nối Curve không tin được → theo đầu nối tap đối tác (gốc trên mặt ống,
            // hướng ngược, cùng cỡ chỗ gắn)
            foreach (var c in cong.Values.Where(c => c.LaThan && c.Doi != null))
            {
                c.Goc = c.Doi.Goc;
                c.Huong = -c.Doi.Huong;
                c.TrucRong = c.Doi.TrucRong;
                c.Hinh = c.Doi.Hinh;
                c.RongMm = c.Doi.RongMm;
                c.CaoMm = c.Doi.CaoMm;
                c.DuongKinhMm = c.Doi.DuongKinhMm;
            }
            return nut.Values.OrderBy(n => n.Id).ToList();
        }

        static ConnectorManager QuanLyDauNoi(Element e)
        {
            if (e is MEPCurve mc) return mc.ConnectorManager;
            return (e as FamilyInstance)?.MEPModel?.ConnectorManager;
        }

        /// <summary>Các phần tử nối với <paramref name="e"/> qua đầu nối VẬT LÝ ống gió (bỏ đầu nối logic, bảo ôn / lớp lót).</summary>
        internal static IEnumerable<Element> NoiVoi(Element e)
        {
            var cm = QuanLyDauNoi(e);
            if (cm == null) yield break;
            foreach (Connector k in cm.Connectors)
            {
                if (!PhuKienTheoKieu.LaVatLy(k) || k.Domain != Domain.DomainHvac || !k.IsConnected) continue;
                foreach (Connector r in k.AllRefs)
                {
                    var o = r.Owner;
                    if (o == null || o.Id.Equals(e.Id) || r.ConnectorType == ConnectorType.Logical || o is InsulationLiningBase || r.Domain != Domain.DomainHvac) continue;
                    yield return o;
                }
            }
        }

        internal static bool LaDiemDung(Element e)
        {
            if (e is FlexDuct) return true;
            long c = e.Category == null ? 0 : Compat.Id(e.Category.Id);
            return c == (long)BuiltInCategory.OST_DuctTerminal || c == (long)BuiltInCategory.OST_MechanicalEquipment
                   || (c != (long)BuiltInCategory.OST_DuctCurves && c != (long)BuiltInCategory.OST_DuctFitting && c != (long)BuiltInCategory.OST_DuctAccessory);
        }

        static NutKL TaoNut(Document doc, Element e)
        {
            var n = new NutKL { Id = Compat.Id(e.Id), UniqueId = e.UniqueId };
            if (e is Duct d)
            {
                n.Loai = LoaiNutKL.Ong;
                var hinh = (doc.GetElement(d.GetTypeId()) as DuctType)?.Shape ?? ConnectorProfileType.Rectangular;
                n.HinhOng = hinh == ConnectorProfileType.Round ? HinhCong.Tron : hinh == ConnectorProfileType.Oval ? HinhCong.Oval : HinhCong.ChuNhat;
                n.RongMm = SoMm(e, BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                n.CaoMm = SoMm(e, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
                n.DuongKinhMm = SoMm(e, BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                n.Ho = d.DuctType?.FamilyName;
                n.Kieu = d.DuctType?.Name;
            }
            else if (e is FlexDuct) n.Loai = LoaiNutKL.OngMem;
            else if (e is FamilyInstance fi)
            {
                if ((fi.Symbol?.FamilyName ?? "").StartsWith("HT2_GD_", StringComparison.Ordinal) || (fi.Symbol?.FamilyName ?? "").StartsWith("HT_GD_", StringComparison.Ordinal))
                    return null;   // giá đỡ — không thuộc mạng
                n.Ho = fi.Symbol?.FamilyName;
                n.Kieu = fi.Symbol?.Name;
                long c = fi.Category == null ? 0 : Compat.Id(fi.Category.Id);
                if (c == (long)BuiltInCategory.OST_DuctFitting) n.Loai = LoaiPhuKien(PhuKienTheoKieu.Loai(fi));
                else if (c == (long)BuiltInCategory.OST_DuctAccessory) n.Loai = LoaiNutKL.PhuKienOng;
                else if (c == (long)BuiltInCategory.OST_DuctTerminal) n.Loai = LoaiNutKL.MiengGio;
                else n.Loai = LoaiNutKL.ThietBi;
                if (n.Loai == LoaiNutKL.ThietBi)
                {
                    var mark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                    n.TenThietBi = !string.IsNullOrWhiteSpace(mark) ? mark.Trim() : fi.Symbol?.Name;
                }
            }
            else return null;
            n.TenHe = e.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();
            n.VietTatHe = e.get_Parameter(BuiltInParameter.RBS_SYSTEM_ABBREVIATION_PARAM)?.AsString();
            if (n.Loai != LoaiNutKL.ThietBi && n.Loai != LoaiNutKL.MiengGio && n.Loai != LoaiNutKL.OngMem) n.LopBoc = LopBoc(doc, e);
            return n;
        }

        static LoaiNutKL LoaiPhuKien(PartType? p)
        {
            switch (p)
            {
                case PartType.Elbow: return LoaiNutKL.Cut;
                case PartType.Transition: return LoaiNutKL.Con;
                case PartType.Tee: return LoaiNutKL.Te;
                case PartType.Cross: return LoaiNutKL.Thap;
                case PartType.Wye:
                case PartType.LateralTee:
                case PartType.LateralCross:
                case PartType.Pants: return LoaiNutKL.Chac;
                case PartType.TapPerpendicular:
                case PartType.TapAdjustable:
                case PartType.SpudPerpendicular:
                case PartType.SpudAdjustable: return LoaiNutKL.Tap;
                case PartType.Union: return LoaiNutKL.Bich;
                case PartType.Cap: return LoaiNutKL.Nap;
                case PartType.Offset: return LoaiNutKL.LechTam;
                default: return LoaiNutKL.PhuKienKhac;
            }
        }

        static double SoMm(Element e, BuiltInParameter bip)
        {
            var p = e.get_Parameter(bip);
            return p != null && p.HasValue && p.StorageType == StorageType.Double ? Math.Round(p.AsDouble() * Mm, 2) : 0;
        }

        static Diem3 D3(XYZ p) => new Diem3(p.X * Mm, p.Y * Mm, p.Z * Mm);
        static Diem3 V3(XYZ p) => new Diem3(p.X, p.Y, p.Z);

        static CongKL TaoCong(Connector k)
        {
            var c = new CongKL { LaThan = k.ConnectorType == ConnectorType.Curve };
            try { c.Goc = D3(k.Origin); }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { c.Goc = Diem3.O; }   // đầu nối không có gốc: lấy theo đối tác (dưới)
            try
            {
                var cs = k.CoordinateSystem;
                c.Huong = V3(cs.BasisZ);
                c.TrucRong = V3(cs.BasisX);
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException)
            {
                // đầu nối Curve (thân ống) không có hệ trục: hướng lấy ngược đầu nối tap đối tác (Doc gán sau)
                c.Huong = Diem3.O;
                c.TrucRong = Diem3.O;
            }
            try
            {
                switch (k.Shape)
                {
                    case ConnectorProfileType.Round:
                        c.Hinh = HinhCong.Tron;
                        c.DuongKinhMm = Math.Round(k.Radius * 2 * Mm, 2);
                        break;
                    case ConnectorProfileType.Oval:
                        c.Hinh = HinhCong.Oval;
                        c.RongMm = Math.Round(k.Width * Mm, 2);
                        c.CaoMm = Math.Round(k.Height * Mm, 2);
                        break;
                    default:
                        c.Hinh = HinhCong.ChuNhat;
                        c.RongMm = Math.Round(k.Width * Mm, 2);
                        c.CaoMm = Math.Round(k.Height * Mm, 2);
                        break;
                }
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException)
            {
                // cỡ không đọc được (đầu nối Curve): để 0 → lấy theo đầu nối đối tác (Doc gán sau)
                c.RongMm = c.CaoMm = c.DuongKinhMm = 0;
            }
            return c;
        }

        static readonly Regex RxEi = new Regex(@"EI\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Cột R (đúng tên bảng ⑤ ĐK BỐC KL): bảo ôn → "Cách nhiệt {dày}mm" (tên type có EI.. → "EI.."), lớp lót → "Tiêu âm {dày}mm"; nhiều loại cách ", ".
        /// </summary>
        static string LopBoc(Document doc, Element e)
        {
            var ds = new List<string>();
            try
            {
                foreach (var id in InsulationLiningBase.GetInsulationIds(doc, e.Id))
                    if (doc.GetElement(id) is DuctInsulation di)
                    {
                        var ten = doc.GetElement(di.GetTypeId())?.Name ?? "";
                        var m = RxEi.Match(ten);
                        ds.Add(m.Success ? "EI" + m.Groups[1].Value : "Cách nhiệt " + Math.Round(di.Thickness * Mm).ToString(CultureInfo.InvariantCulture) + "mm");
                    }
                foreach (var id in InsulationLiningBase.GetLiningIds(doc, e.Id))
                    if (doc.GetElement(id) is DuctLining dl)
                        ds.Add("Tiêu âm " + Math.Round(dl.Thickness * Mm).ToString(CultureInfo.InvariantCulture) + "mm");
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException ex) { NhatKy.Loi("Bốc KL: đọc lớp bọc " + e.Id, ex); }
            return ds.Count == 0 ? null : string.Join(", ", ds.Distinct());
        }
    }
}
