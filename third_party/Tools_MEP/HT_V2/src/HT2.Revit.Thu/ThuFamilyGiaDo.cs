using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// DỰNG BỘ FAMILY GIÁ ĐỠ HT2 từ thư viện HT_GD_* của v1 (Generic Model) — chạy trong Revit thử, không đụng dự án:
    /// mở từng .rfa v1 → đổi nhóm sang PHỤ KIỆN của hệ (anh 22/11: "support đặt lên hệ nào thì theo accessories của hệ đó, tắt hệ nào support tắt
    /// theo") → F1 HT_He (tên hệ được đỡ) + HT_Ong (mã ống được đỡ) là SHARED PARAMETER GUID cố định (dùng được trong View Filter / Schedule / Tag)
    /// → làm gọn (type, thép hình; bỏ ty M20) → F3 vòng ôm ống THAM SỐ thay các vòng bậc → TY THAM SỐ M6–M16 (anh 22/11 19:30: một bộ khối
    /// thân ty / tắc kê / long đen / ê cu cho mọi cỡ, đường kính gắn nhãn theo DK_ty — quang treo, đai tròn và ty ren lồng của giá V) → F2 family
    /// lồng đổi nhóm theo family chủ → F4 HT_Phien_ban → lưu tên mới HT2_GD_* (tên khác v1 để HTTools v1 còn cài không tự nạp đè). Lưu ra thư mục
    /// tạm của làn rồi chép vào thư viện: thư viện không có tệp sao lưu *.0001.rfa.
    /// Sau khi dựng: ty M6…M16 hiện đúng đường kính TRONG DỰ ÁN (mọi family có ty); nếu có HT2_GD_CU (thư mục bộ HT2 cũ): mỗi phép một nhóm giao
    /// dịch HOÀN TÁC — F5 / F5b đo tốc độ đặt quang treo / giá V ống nước cũ ↔ mới, F2 khối ty lồng thuộc nhóm nào, nạp đè bản cũ bằng bản mới.
    /// Biến: HT2_GD_NGUON = thư mục family v1 (chỉ đọc), HT2_GD_DICH = thư mục bộ family HT2, HT2_GD_CHI = chỉ dựng các tên này (phẩy).
    /// </summary>
    public sealed class ThuFamilyGiaDo
    {
        /// <summary>
        /// Family v1 → (tên HT2, nhóm). Đợt 1: ống gió (Duct Accessories). Đợt "các hệ" (anh 22/11): ống nước (Pipe Accessories) — quang treo 1 ống từ
        /// cụm treo ống v1 (gốc TÂM ống) + giá V chung nhiều ống; máng cáp (Cable Tray Fittings — Revit không có nhóm phụ kiện máng; tắt máng
        /// + phụ kiện máng là giá tắt theo) — giá V.
        /// </summary>
        static readonly (string Cu, string Moi, BuiltInCategory Nhom)[] Bo =
        {
            ("HT_GD_Trapeze", "HT2_GD_Trapeze_Ong_Gio", BuiltInCategory.OST_DuctAccessory),
            ("HT_GD_Dai_Treo_Ong_Gio_Tron", "HT2_GD_Dai_Treo_Ong_Gio_Tron", BuiltInCategory.OST_DuctAccessory),
            ("HT_GD_Khung_Dung", "HT2_GD_Khung_Dung_Ong_Gio", BuiltInCategory.OST_DuctAccessory),
            ("HT_GD_Eke_Tuong", "HT2_GD_Eke_Tuong_Ong_Gio", BuiltInCategory.OST_DuctAccessory),
            ("HT_GD_Cum_Treo", "HT2_GD_Dai_Treo_Ong_Nuoc", BuiltInCategory.OST_PipeAccessory),
            ("HT_GD_Trapeze", "HT2_GD_Trapeze_Ong_Nuoc", BuiltInCategory.OST_PipeAccessory),
            ("HT_GD_Trapeze", "HT2_GD_Trapeze_Mang_Cap", BuiltInCategory.OST_CableTrayFitting),
            // ống đứng (anh 22/11 20:20: "đặt support cho trục đứng"): khung V trên sàn + ê ke tường cho ống nước / máng (bản ống gió đã có ở trên)
            ("HT_GD_Khung_Dung", "HT2_GD_Khung_Dung_Ong_Nuoc", BuiltInCategory.OST_PipeAccessory),
            ("HT_GD_Khung_Dung", "HT2_GD_Khung_Dung_Mang_Cap", BuiltInCategory.OST_CableTrayFitting),
            ("HT_GD_Eke_Tuong", "HT2_GD_Eke_Tuong_Ong_Nuoc", BuiltInCategory.OST_PipeAccessory),
            ("HT_GD_Eke_Tuong", "HT2_GD_Eke_Tuong_Mang_Cap", BuiltInCategory.OST_CableTrayFitting),
        };

        /// <summary>
        /// F1: shared parameter của bộ giá HT2 — GUID CỐ ĐỊNH (đổi GUID là Revit coi như tham số khác: View Filter / Schedule / Tag đã làm theo
        /// tham số này mất tác dụng). Text, instance, nhóm Identity Data. Lệnh ghi theo TÊN (LookupParameter) nên không phụ thuộc GUID.
        /// </summary>
        internal static readonly (string Ten, Guid Guid, string MoTa)[] ThamSoChung =
        {
            (DatGiaDo.TenHtHe, DatGiaDo.GuidHtHe, "HT2: tên hệ của ống / máng được đỡ"),
            (DatGiaDo.TenHtOng, DatGiaDo.GuidHtOng, "HT2: UniqueId ống / máng được đỡ (nhiều ống nối bằng ;)"),
        };

        /// <summary>
        /// F4: phiên bản bộ family (tham số type HT_Phien_ban, Integer) — lệnh nạp đè family HT2 trong dự án khi số trong tệp cài lớn hơn. MỘT nguồn:
        /// DatGiaDo.PhienBanFamily (lệnh so với số này).
        /// </summary>
        internal const int PhienBan = DatGiaDo.PhienBanFamily;
        internal const string TenPhienBan = "HT_Phien_ban";

        /// <summary>
        /// F3: family có vòng ôm ống theo BẬC ở v1 (57 / 51 khối vòng ẩn hiện theo dải Duong_kinh) → 1 vòng tham số. Dày đai (hướng kính) và rộng đai
        /// (dọc trục ống = Y family) như vòng v1 (CmdGdGen.Rings: cụm treo 3 × 25, đai ống gió tròn 1,5 × 30); Thu = các Duong_kinh thử (mm).
        /// </summary>
        static readonly Dictionary<string, (double DayDai, double RongDai, double[] Thu)> VongCua = new Dictionary<string, (double DayDai, double RongDai, double[] Thu)>
        {
            ["HT2_GD_Dai_Treo_Ong_Nuoc"] = (3, 25, new[] { 25.0, 300, 500 }),
            ["HT2_GD_Dai_Treo_Ong_Gio_Tron"] = (1.5, 30, new[] { 100.0, 600, 1200 }),
        };

        const double Ft = 304.8;

        /// <summary>Thép hình giữ theo family (giá V nhiều ống nước / máng cáp nặng hơn ống gió → thêm V63x6).</summary>
        static string[] ThepGiuCua(string ten) => ten == "HT2_GD_Trapeze_Ong_Gio" ? ThepGiu : new[] { "V40x4", "V50x5", "V63x6" };

        /// <summary>
        /// Cỡ ty BỎ (luật anh 22/11 19:30: "ty treo từ M6 đến M16, M16 là lớn nhất cho hệ MEP thường dùng") — MỌI family: chỉ bỏ M20 của v1. Ty làm
        /// THAM SỐ (TyThamSo) thì bỏ hết khối theo cỡ; tham số rớt thì còn khối M6 / M8 / M10 / M12 / M16.
        /// </summary>
        static string[] TyBoCua(string ten) => TyBo;

        /// <summary>Thép hình giữ lại ở giá ống gió (bảng mặc định: ≤ 1500 V40x4, &gt; 1500 V50x5).</summary>
        static readonly string[] ThepGiu = { "V40x4", "V50x5" };
        /// <summary>Cỡ ty v1 ngoài bộ M6–M16.</summary>
        static readonly string[] TyBo = { "M20" };

        /// <summary>Ty THAM SỐ (một bộ khối mọi cỡ) — thử nghiệm, tắt mặc định; HT2_GD_TY_THAM_SO=1 để bật.</summary>
        static bool TyThamSoBat => Environment.GetEnvironmentVariable("HT2_GD_TY_THAM_SO") == "1";

        enum KetQuaDung { Xong, Loi, VongRot }

        internal SoThu ChayThu(UIApplication app, out string tep)
        {
            var so = new SoThu("ThuFamilyGiaDo");
            var nguon = Environment.GetEnvironmentVariable("HT2_GD_NGUON");
            var dich = Environment.GetEnvironmentVariable("HT2_GD_DICH");
            if (string.IsNullOrEmpty(nguon) || string.IsNullOrEmpty(dich) || !Directory.Exists(nguon))
            {
                so.Bo("family giá đỡ", "thiếu HT2_GD_NGUON / HT2_GD_DICH");
                tep = so.Ghi();
                return so;
            }
            Directory.CreateDirectory(dich);
            var chi = (Environment.GetEnvironmentVariable("HT2_GD_CHI") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
            var tam = ThuApp.ThuMucTam("family_gd");
            var ud = app.Application;
            var spCu = ud.SharedParametersFilename;
            try
            {
                TaoTepThamSoChung(ud, tam);
                so.GhiChu("F1 shared parameter (tệp tạm " + ud.SharedParametersFilename + "): " + string.Join(" · ", MoDinhNghia(ud).Values.Select(d => d.Name + " " + d.GUID)));
                foreach (var (cu, moi, nhom) in Bo)
                {
                    if (chi.Count > 0 && !chi.Contains(moi)) continue;
                    bool vong = VongCua.ContainsKey(moi);
                    if (DungMot(app, nguon, dich, tam, cu, moi, nhom, vong, so) == KetQuaDung.VongRot)
                    {
                        so.GhiChu(moi + ": F3 vòng tham số RỚT → dựng lại GIỮ vòng bậc");
                        DungMot(app, nguon, dich, tam, cu, moi, nhom, false, so);
                    }
                }
            }
            finally { ud.SharedParametersFilename = spCu ?? ""; }   // trả tệp shared của Revit như cũ
            // ty M6–M16 hiện đúng đường kính trong dự án (mọi family có ty) — không cần bộ cũ
            KiemTyDuAn(app, dich, so);
            // ê ke V2: đặt thử 1 cái trong dự án, chụp 2 ảnh (3D + nhìn ngang) cho anh duyệt — nhóm giao dịch hoàn tác
            AnhEke(app, dich, so);
            var cuDir = Environment.GetEnvironmentVariable("HT2_GD_CU");
            if (string.IsNullOrEmpty(cuDir) || !Directory.Exists(cuDir)) so.Bo("F2 / F5 / nạp đè trong dự án", "thiếu HT2_GD_CU");
            else ThuTrongDuAn(app, cuDir, dich, so);
            tep = so.Ghi();
            return so;
        }

        /// <summary>Dựng 1 family HT2 từ bản v1. vong = làm F3 (vòng tham số); rớt F3 → VongRot (người gọi dựng lại giữ bậc).</summary>
        static KetQuaDung DungMot(UIApplication app, string nguon, string dich, string tam, string cu, string moi, BuiltInCategory nhom, bool vong, SoThu so)
        {
            var vao = Path.Combine(nguon, cu + ".rfa");
            var ra = Path.Combine(dich, moi + ".rfa");
            if (!File.Exists(vao)) { so.Kiem(moi, false, "không có " + vao); return KetQuaDung.Loi; }
            Document fd = null;
            try
            {
                fd = app.Application.OpenDocumentFile(vao);
                var fm = fd.FamilyManager;
                string nhomCu = fd.OwnerFamily.FamilyCategory?.Name;
                int khoiV1 = SoKhoi(fd);
                // ExternalDefinition lấy lại SAU khi mở family (lượt 22/11 15:24: định nghĩa lấy trước đó hết hiệu lực — InvalidObjectException)
                var dn = MoDinhNghia(app.Application, out var tepDn);
                GiaoDich(fd, "HT2 nhóm + tham số chung", () =>
                {
                    fd.OwnerFamily.FamilyCategory = Category.GetCategory(fd, nhom);
                    foreach (var (ten, guid, _) in ThamSoChung)
                    {
                        var p = fm.get_Parameter(ten);
                        if (p != null && p.IsShared && p.GUID == guid) continue;
                        if (p != null) fm.RemoveParameter(p);   // tham số thường cùng tên (bản HT2 trước 22/11) → thay bằng bản shared
                        fm.AddParameter(dn[ten], GroupTypeId.IdentityData, true);
                    }
                });
                GC.KeepAlive(tepDn);
                LamGon(fd, moi);
                if (moi.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal))
                    so.Kiem(moi + " V2 2 tay đối xứng", TayDoiXung(fd, so, moi), "");
                int khoiGon = SoKhoi(fd);
                if (vong)
                {
                    bool vongDat;
                    try { vongDat = VongThamSo(fd, moi, so); }
                    catch (Exception ex)   // lỗi giữa chừng F3 → ghi lý do, người gọi dựng lại family giữ vòng bậc (không bỏ dở cả family)
                    {
                        so.Kiem(moi + " F3 vòng tham số", false, ex.GetType().Name + ": " + ex.Message);
                        vongDat = false;
                    }
                    if (!vongDat) return KetQuaDung.VongRot;
                }
                // ty nằm ngay trong family (quang treo, đai tròn): giữ khối theo cỡ M6–M16 (LamGon bỏ M20). Ty THAM SỐ còn thử nghiệm (22/11 19:55 lỗi) —
                // chỉ chạy khi HT2_GD_TY_THAM_SO=1 (anh 20:00 "quá lâu": giao bản theo cỡ trước)
                if (TyThamSoBat && VongCua.ContainsKey(moi)) TyThamSo(fd, moi, "Z_ty", false, so);
                var dsLong = DoiNhomLong(fd, nhom, TyBoCua(moi), moi, so);
                if (moi.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal))
                {
                    LatBanMaPhai(fd, so, moi);
                    LienKetXien(fd);
                    BatTyTruoc(fd, so, moi);
                }
                DatPhienBan(fd);

                // ---- KIỂM ----
                var idNhom = new ElementId(nhom);
                so.Kiem(moi + " nhóm", fd.OwnerFamily.FamilyCategory?.Id.Equals(idNhom) == true, nhomCu + " → " + fd.OwnerFamily.FamilyCategory?.Name);
                var saiChung = new List<string>();
                foreach (var (ten, guid, _) in ThamSoChung)
                {
                    var p = fm.get_Parameter(ten);
                    if (p == null) saiChung.Add(ten + " không có");
                    else if (!p.IsShared || p.GUID != guid) saiChung.Add(ten + " không phải shared " + guid);
                    else if (!p.IsInstance || !p.Definition.GetGroupTypeId().Equals(GroupTypeId.IdentityData)) saiChung.Add(ten + " sai instance / nhóm");
                }
                so.Kiem(moi + " F1 shared HT_He / HT_Ong", saiChung.Count == 0, string.Join("; ", saiChung));
                var longSai = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                    .Select(fi => fi.Symbol.Family).GroupBy(f => f.Name).Select(g => g.First())
                    .Where(f => f.FamilyCategory?.Id.Equals(idNhom) != true).Select(f => f.Name + " (" + f.FamilyCategory?.Name + ")").ToList();
                if (dsLong.Count > 0) so.Kiem(moi + " F2 family lồng cùng nhóm", longSai.Count == 0, "lồng khác nhóm: " + string.Join(", ", longSai));
                var pv = fm.get_Parameter(TenPhienBan);
                var pbSai = fm.Types.Cast<FamilyType>().Where(ft => pv == null || ft.AsInteger(pv) != PhienBan).Select(ft => ft.Name).ToList();
                so.Kiem(moi + " F4 " + TenPhienBan + " = " + PhienBan, pv != null && !pv.IsInstance && pbSai.Count == 0, "type sai: " + string.Join(", ", pbSai));
                int khoiMoi = SoKhoi(fd);
                int longTruoc = dsLong.Sum(x => x.SoCai * x.KhoiTruoc), longSau = dsLong.Sum(x => x.SoCai * x.KhoiSau);
                so.GhiChu(moi + ": khối riêng v1 " + khoiV1 + " → làm gọn " + khoiGon + " → cuối " + khoiMoi
                    + (dsLong.Count == 0 ? "" : " · lồng " + string.Join(", ", dsLong.Select(x => x.Ten + " ×" + x.SoCai + " (" + x.NhomTruoc + " → " + fd.OwnerFamily.FamilyCategory?.Name + ", khối " + x.KhoiTruoc + " → " + x.KhoiSau + ")")))
                    + " · TỔNG khối dựng " + (khoiV1 + longTruoc) + " → " + (khoiMoi + longSau)
                    + " · type " + string.Join(", ", fm.Types.Cast<FamilyType>().Select(x => x.Name)));
                var ts = fm.GetParameters().OrderBy(p => p.Definition.Name)
                    .Select(p => p.Definition.Name + (p.IsInstance ? "(i)" : "(t)") + (p.IsShared ? "[shared]" : "") + (string.IsNullOrEmpty(p.Formula) ? "" : "=" + p.Formula)).ToList();
                so.GhiChu("   tham số: " + string.Join(" · ", ts));

                // lưu ra thư mục tạm của làn rồi chép đè vào thư viện (SaveAs đè tệp có sẵn sẽ sinh *.0001.rfa cạnh tệp)
                var tamRa = Path.Combine(tam, moi + ".rfa");
                fd.SaveAs(tamRa, new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 1, Compact = true });
                File.Copy(tamRa, ra, true);
                so.Kiem(moi + " lưu", File.Exists(ra) && new FileInfo(ra).Length == new FileInfo(tamRa).Length, ra);
                return KetQuaDung.Xong;
            }
            catch (Exception ex) { so.Kiem(moi, false, ex.GetType().Name + ": " + ex.Message + " @ " + NganXep(ex)); return KetQuaDung.Loi; }
            finally { fd?.Close(false); }
        }

        /// <summary>4 khung đầu của ngăn xếp (dò lỗi bộ thử — dòng ROT đủ biết chỗ hỏng).</summary>
        static string NganXep(Exception ex) => string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).Take(4));

        internal static int SoKhoi(Document d) => new FilteredElementCollector(d).OfClass(typeof(GenericForm)).GetElementCount();

        /// <summary>Một giao dịch có bắt thông báo Revit (cảnh báo: xoá + ghi; lỗi: hoàn tác) — Revit không lưu thì NÉM ra kèm câu Revit.</summary>
        static void GiaoDich(Document d, string ten, Action lam)
        {
            using (var t = new Transaction(d, ten))
            {
                t.Start();
                var bl = new BatLoiRevit();
                var o = t.GetFailureHandlingOptions();
                o.SetFailuresPreprocessor(bl);
                t.SetFailureHandlingOptions(o);
                lam();
                if (t.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException(ten + ": Revit không lưu — " + string.Join(" | ", bl.Loi.Select(x => x.NoiDung).Distinct()));
            }
        }

        /// <summary>
        /// F1: tệp shared parameter TẠM của lượt thử (thư mục tạm của làn) có nhóm HT2 với HT_He / HT_Ong đúng GUID — Revit chỉ thêm được shared
        /// parameter vào family từ một ExternalDefinition. Người gọi trả SharedParametersFilename của Revit về như cũ.
        /// </summary>
        static void TaoTepThamSoChung(Autodesk.Revit.ApplicationServices.Application ud, string tam)
        {
            var tep = Path.Combine(tam, "HT2_tham_so_chung.txt");
            File.WriteAllText(tep, "");   // tệp rỗng: Revit tự ghi phần đầu khi tạo nhóm đầu tiên
            ud.SharedParametersFilename = tep;
            var df = ud.OpenSharedParameterFile() ?? throw new InvalidOperationException("Revit không mở được tệp shared parameter " + tep);
            var nhom = df.Groups.Cast<DefinitionGroup>().FirstOrDefault(g => g.Name == "HT2") ?? df.Groups.Create("HT2");
            foreach (var (ten, guid, moTa) in ThamSoChung)
                if (!nhom.Definitions.Cast<Definition>().Any(x => x.Name == ten))
                    nhom.Definitions.Create(new ExternalDefinitionCreationOptions(ten, SpecTypeId.String.Text) { GUID = guid, Description = moTa, Visible = true, UserModifiable = true });
        }

        /// <summary>Mở lại tệp shared parameter đang đặt, lấy ExternalDefinition HT_He / HT_Ong (kiểm GUID). df: giữ sống tệp định nghĩa tới khi dùng xong.</summary>
        static Dictionary<string, ExternalDefinition> MoDinhNghia(Autodesk.Revit.ApplicationServices.Application ud) => MoDinhNghia(ud, out _);

        static Dictionary<string, ExternalDefinition> MoDinhNghia(Autodesk.Revit.ApplicationServices.Application ud, out DefinitionFile df)
        {
            df = ud.OpenSharedParameterFile() ?? throw new InvalidOperationException("Revit không mở được tệp shared parameter " + ud.SharedParametersFilename);
            var nhom = df.Groups.Cast<DefinitionGroup>().FirstOrDefault(g => g.Name == "HT2") ?? throw new InvalidOperationException("tệp shared parameter không có nhóm HT2");
            var kq = new Dictionary<string, ExternalDefinition>();
            foreach (var (ten, guid, _) in ThamSoChung)
            {
                var d = nhom.Definitions.Cast<Definition>().FirstOrDefault(x => x.Name == ten) as ExternalDefinition;
                if (d == null || d.GUID != guid) throw new InvalidOperationException("shared parameter " + ten + " không có / sai GUID (cần " + guid + ")");
                kq[ten] = d;
            }
            return kq;
        }

        /// <summary>
        /// LÀM GỌN family (đo thật 22/11): Revit dựng MỌI khối của family cho mỗi bộ số đo mới, kể cả khối đang ẩn — trapeze v1 có 13 khối thép hình
        /// + 2 ty ren lồng × 42 khối. Bỏ type / khối thép hình không dùng; đai tròn / quang treo: bỏ khối ty cỡ không dùng (ty nằm ngay trong family).
        /// Ty ren LỒNG làm gọn ở DoiNhomLong. Chỉ bỏ khối ẨN theo tham số hiển thị.
        /// </summary>
        static void LamGon(Document fd, string ten)
        {
            var fm = fd.FamilyManager;
            var thepGiu = ThepGiuCua(ten);
            var tyBo = TyBoCua(ten);
            if (ten.StartsWith("HT2_GD_Trapeze_", StringComparison.Ordinal))
                GiaoDich(fd, "HT2 làm gọn thép hình", () =>
                {
                    // bỏ type không dùng (giữ ít nhất 1)
                    foreach (var ft in fm.Types.Cast<FamilyType>().Where(x => !thepGiu.Contains(x.Name)).ToList())
                    {
                        if (fm.Types.Size <= 1) break;
                        fm.CurrentType = ft;
                        fm.DeleteCurrentType();
                    }
                    // bỏ khối thép hình hiện theo v_<thép> không giữ
                    var xoa = KhoiHienTheo(fd, tenV => tenV.StartsWith("v_", StringComparison.Ordinal) && !thepGiu.Any(x => tenV == "v_" + x));
                    if (xoa.Count > 0) fd.Delete(xoa);
                });
            else if (VongCua.ContainsKey(ten))
                GiaoDich(fd, "HT2 làm gọn ty đai tròn", () =>
                {
                    var xoa = KhoiHienTheo(fd, tenV => tyBo.Any(m => tenV == "v_" + m || tenV == "vt_" + m));
                    if (xoa.Count > 0) fd.Delete(xoa);
                });
            else if (LaOngDung(ten))
                // ê ke / khung ống đứng V2 (anh 22/11: V1 không đạt — bản chép V1 có 13 thép hình, 72 / 52 khối): chỉ giữ V40x4 / V50x5 / V63x6;
                // khối thép hình lồng bỏ ở DoiNhomLong
                GiaoDich(fd, "HT2 làm gọn type thép ống đứng", () =>
                {
                    foreach (var ft in fm.Types.Cast<FamilyType>().Where(x => !thepGiu.Contains(x.Name)).ToList())
                    {
                        if (fm.Types.Size <= 1) break;
                        fm.CurrentType = ft;
                        fm.DeleteCurrentType();
                    }
                });
        }

        /// <summary>Family khung V trên sàn / ê ke tường của ống đứng.</summary>
        static bool LaOngDung(string ten) => ten.StartsWith("HT2_GD_Khung_Dung_", StringComparison.Ordinal) || ten.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal);

        /// <summary>
        /// Cột / thanh xiên ê ke V2 = thép V CÙNG CỠ tay (anh 22/11 23:00 "thép V chống sửa lại đúng kiểu V"): mỗi cỡ một bộ khối, hiện theo v_&lt;mã&gt;
        /// (nối từ tham số type cùng tên của family chủ).
        /// </summary>
        static readonly (string Ma, double B, double T)[] CoThepEke = { ("V40x4", 40, 4), ("V50x5", 50, 5), ("V63x6", 63, 6) };

        /// <summary>
        /// Bu lông nở cột: tâm cách tim tay 50 ra ngoài (nằm trong cánh áp tường mọi cỡ V40–V63); trên cách mặt tay 40; dưới THẤP HƠN chỗ xiên gặp cột
        /// (như mẫu anh: dễ siết, không vướng xiên) — 35 dưới điểm tim xiên, cột dài quá điểm tim 70.
        /// </summary>
        const double BuLongXMm = -7, BuLongTrenMm = HT2.Core.Luat.LuatEkeTuong.BuLongTrenMm, BuLongDuoiXienMm = HT2.Core.Luat.LuatEkeTuong.BuLongDuoiXienMm,
                     CotKhongXienMm = HT2.Core.Luat.LuatEkeTuong.CotKhongXienMm, CotQuaXienMm = HT2.Core.Luat.LuatEkeTuong.CotQuaXienMm;

        /// <summary>
        /// Ê KE V2 THEO MẪU ANH (22/11 22:30 ảnh + 22:50 family mẫu SRF_M_Duct Vertical Support, mẫu vẽ xiên tấm phẳng chạm mặt là SAI — anh 23:00):
        /// mỗi bên là TAM GIÁC thép V cùng cỡ tay, MỌI cánh chìa RA NGOÀI như mẫu (anh 23:25 "từng mặt V ghép như nào, từng hướng quay như nào") —
        /// tay (thanh lồng có sẵn: cánh đứng ở TRONG phía ống, cánh ngang trên đỉnh chìa ra ngoài), CỘT V áp tường (cánh đứng áp mặt ngoài cánh đứng
        /// tay, cánh áp tường chìa ra ngoài bắt 2 bu lông, đỉnh ngay dưới cánh ngang tay), THANH XIÊN V thoải ~27° (cột thòng R/2 — anh 23/11; cánh áp cùng mặt phẳng cánh đứng cột,
        /// cánh chìa ra ngoài ở mép dưới)
        /// đặt THEO TIM: trục thanh xiên đi từ tim cột (giữa bề cánh đứng cột, R dưới mặt tay) tới tim tay (giữa bề cánh đứng tay, cách tường R).
        /// Làm trong family bản mã LỒNG (khoá vào mặt tường + mặt phẳng tay bằng mặt phẳng tham chiếu giữa — xoá khối không vỡ ràng buộc), dựng cho bên
        /// TRÁI (ra ngoài = −X); bản mã bên phải family chủ lật đối xứng (LatBanMaPhai). Bộ tầm với R (LuatEkeTuong.CacTamXien: 0 = cột 150 không
        /// xiên; 200 / 350 / 500 / 700 = cột R/2 + 70) hiện theo Xien_R; cỡ thép theo v_&lt;mã&gt;; cột 1 khối mỗi cỡ cao theo Cao_cot (công thức từ Xien_R).
        /// Toạ độ đo từ bản mã V1 (lưng = mặt tường, đỉnh − 20 = mặt trên tay, tâm = tim tay). Trả số khối mới.
        /// </summary>
        static int DungCotXien(Document nd)
        {
            var fm = nd.FamilyManager;
            double m = 1 / Ft;
            BoundingBoxXYZ bm = null;
            double dt = 0;
            foreach (var gf in new FilteredElementCollector(nd).OfClass(typeof(GenericForm)).Cast<GenericForm>())
            {
                var bb = gf.get_BoundingBox(null);
                if (bb == null || bb.Max.Y - bb.Min.Y > 20 * m) continue;
                double s = (bb.Max.X - bb.Min.X) * (bb.Max.Z - bb.Min.Z);
                if (s > dt) { dt = s; bm = bb; }
            }
            if (bm == null) throw new InvalidOperationException("bản mã: không thấy khối bản trong family lồng");
            double xG = (bm.Min.X + bm.Max.X) / 2, yW = bm.Min.Y, zT = bm.Max.Z - 20 * m;
            var cacR = HT2.Core.Luat.LuatEkeTuong.CacTamXien;
            int them = 0;
            GiaoDich(nd, "HT2 ê ke V2: cột V + thanh xiên V theo tim", () =>
            {
                fd_XoaKhoi(nd);
                FamilyParameter TS(string ten, ForgeTypeId nhom, ForgeTypeId kieu) => fm.get_Parameter(ten) ?? fm.AddParameter(ten, nhom, kieu, true);
                SketchPlane MP(XYZ n, XYZ o) => SketchPlane.Create(nd, Plane.CreateByNormalAndOrigin(n, o));
                GenericForm Da(IList<XYZ> g, SketchPlane sp, double sau)
                {
                    var vong = new CurveArray();
                    for (int i = 0; i < g.Count; i++) vong.Append(Line.CreateBound(g[i], g[(i + 1) % g.Count]));
                    var pr = new CurveArrArray();
                    pr.Append(vong);
                    them++;
                    return nd.FamilyCreate.NewExtrusion(true, pr, sp, sau);
                }
                void Hien(GenericForm f, FamilyParameter p) => fm.AssociateElementParameterToFamilyParameter(f.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM), p);

                // tham số: bộ tầm với Xien_R (mặc định 350), cỡ thép v_<mã> (mặc định V50x5 — family chủ nối vào type), cao cột theo bộ (công thức)
                var pX = new Dictionary<double, FamilyParameter>();
                foreach (var r in cacR)
                {
                    var p = TS("Xien_" + r, GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                    fm.Set(p, Math.Abs(r - 350) < 0.5 ? 1 : 0);
                    pX[r] = p;
                }
                var pV = new Dictionary<string, FamilyParameter>();
                foreach (var c in CoThepEke)
                {
                    var p = TS("v_" + c.Ma, GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                    fm.Set(p, c.Ma == "V50x5" ? 1 : 0);
                    pV[c.Ma] = p;
                }
                // cao cột theo bộ: LuatEkeTuong.CaoCotMm (anh 23/11: xiên thoải, cột thòng R/2 + 70 — không xiên 150)
                var tangDan = cacR.OrderBy(r => r).ToList();
                string congThuc = HT2.Core.Luat.LuatEkeTuong.CaoCotMm(tangDan.Last()).ToString(System.Globalization.CultureInfo.InvariantCulture) + " mm";
                foreach (var r in tangDan.Take(tangDan.Count - 1).Reverse())
                    congThuc = "if(Xien_" + r + ", " + HT2.Core.Luat.LuatEkeTuong.CaoCotMm(r).ToString(System.Globalization.CultureInfo.InvariantCulture) + " mm, " + congThuc + ")";
                var pCao = TS("Cao_cot", GroupTypeId.Geometry, SpecTypeId.Length);
                fm.SetFormula(pCao, congThuc);

                // CỘT V mỗi cỡ (như mẫu anh): cánh đứng áp MẶT NGOÀI cánh đứng tay (tay: cánh đứng ở TRONG x ∈ [B/2 − t, B/2], cánh ngang trên đỉnh chìa ra
                // ngoài) → x ∈ [B/2 − 2t, B/2 − t]; cánh áp tường chìa RA NGOÀI (−X) dài B; đỉnh cột ngay dưới cánh ngang tay (mặt tay − t), đùn XUỐNG theo Cao_cot
                foreach (var c in CoThepEke)
                {
                    double B = c.B * m, t = c.T * m, xo = xG + B / 2 - t, z0 = zT - t;
                    var cot = Da(new[]
                    {
                        new XYZ(xo, yW, z0), new XYZ(xo, yW + B, z0), new XYZ(xo - t, yW + B, z0), new XYZ(xo - t, yW + t, z0),
                        new XYZ(xo - B, yW + t, z0), new XYZ(xo - B, yW, z0),
                    }, MP(-XYZ.BasisZ, new XYZ(0, 0, z0)), CotKhongXienMm * m);
                    fm.AssociateElementParameterToFamilyParameter(cot.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), pCao);
                    Hien(cot, pV[c.Ma]);
                }

                // BU LÔNG mỗi bộ: 1 khối 2 ê cu Ø17 dày 10 trước cánh áp tường — trên (mặt tay − 40) + dưới (35 dưới điểm tim xiên R/2; không xiên: 110)
                var spBl = MP(XYZ.BasisY, new XYZ(0, yW + 5 * m, 0));
                foreach (var r in cacR)
                {
                    var pr = new CurveArrArray();
                    foreach (var z in new[] { zT - BuLongTrenMm * m, zT - HT2.Core.Luat.LuatEkeTuong.BuLongDuoiMm(r) * m })
                    {
                        var v = new CurveArray();
                        v.Append(Arc.Create(new XYZ(xG + BuLongXMm * m, yW + 5 * m, z), 8.5 * m, 0, 2 * Math.PI, XYZ.BasisX, XYZ.BasisZ));
                        pr.Append(v);
                    }
                    them++;
                    Hien(nd.FamilyCreate.NewExtrusion(true, pr, spBl, 10 * m), pX[r]);
                }

                // THANH XIÊN V mỗi bộ × cỡ: trục từ tim cột (y = B/2, z = −R/2) tới tim tay (y = R, z = −B/2) — xiên thoải ~27° (anh 23/11 12:50: "V xiên
                // đặt giữa, ê ke tính ngắn lại" — bản 22/11 45°, cột thòng R); tiết diện L đặt vuông góc trục: cánh áp (rộng B, giữa = trục) cùng mặt
                // phẳng cánh đứng cột / áp mặt ngoài cánh đứng tay, cánh chìa ra ngoài (−X) ở mép trên; đầu cắt vuông
                foreach (var r in cacR.Where(r => r > 0))
                    foreach (var c in CoThepEke)
                    {
                        double B = c.B * m, t = c.T * m, R = r * m, D = HT2.Core.Luat.LuatEkeTuong.DoXienMm(r) * m;
                        var a = new XYZ(xG, yW + B / 2, zT - D);
                        var b = new XYZ(xG, yW + R, zT - B / 2);
                        var d = (b - a).Normalize();
                        var nOut = new XYZ(0, d.Z, -d.Y);   // ⊥ trục trong mặt phẳng ê ke, hướng xuống / ra xa tường (mép ngoài tam giác)
                        XYZ P(double u, double v) => new XYZ(xG + u, a.Y + nOut.Y * v, a.Z + nOut.Z * v);
                        // cánh áp: CÙNG mặt phẳng cánh đứng cột, áp mặt ngoài cánh đứng tay (u ∈ [B/2 − 2t, B/2 − t]); cánh chìa RA NGOÀI (−X) ở MÉP
                        // TRÊN (anh 22/11 23:45 vẽ mũi tên "quay lên như này mới đúng": sống V ở mép phía góc tường – tay, cánh chìa nằm ngay dưới cánh
                        // ngang tay ở đầu trên); v âm = mép trên (−nOut = về tường + lên)
                        double uo = B / 2 - t;
                        var xien = Da(new[]
                        {
                            P(uo, B / 2), P(uo, -B / 2), P(uo - B, -B / 2), P(uo - B, -B / 2 + t), P(uo - t, -B / 2 + t), P(uo - t, B / 2),
                        }, MP(d, a), a.DistanceTo(b));
                        var ph = TS("h_" + r + "_" + c.Ma, GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                        fm.SetFormula(ph, "and(Xien_" + r + ", v_" + c.Ma + ")");
                        Hien(xien, ph);
                    }
            });
            return them;
        }

        /// <summary>
        /// Ê ke V2: bản mã lồng bên PHẢI (gốc x &gt; 0) lật đối xứng qua mặt phẳng tim tay của nó — cột + xiên dựng cho bên trái (ra ngoài = −X) thành ra
        /// ngoài = +X. Lật tại chỗ (không sao chép): mặt phẳng tham chiếu giữa của bản mã trùng mặt lật nên khoá vẫn đúng. Gọi TRƯỚC LienKetXien.
        /// </summary>
        static void LatBanMaPhai(Document fd, SoThu so, string ten)
        {
            var phai = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .Where(fi => fi.Symbol.Family.Name == "HT_GD_Ban_Ma" && (fi.Location as LocationPoint)?.Point.X > 0).ToList();
            if (phai.Count != 1) { so.Kiem(ten + " V2 lật cột + xiên bên phải", false, "bản mã phải: " + phai.Count); return; }
            var id = phai[0].Id;
            var goc = ((LocationPoint)phai[0].Location).Point;
            try
            {
                GiaoDich(fd, "HT2 ê ke V2: lật cột + xiên bên phải", () =>
                    ElementTransformUtils.MirrorElements(fd, new List<ElementId> { id }, Plane.CreateByNormalAndOrigin(XYZ.BasisX, goc), false));
                var sau = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                    .Where(fi => fi.Symbol.Family.Name == "HT_GD_Ban_Ma" && (fi.Location as LocationPoint)?.Point.X > 0).ToList();
                bool dat = sau.Count == 1 && sau[0].Mirrored && ((LocationPoint)sau[0].Location).Point.DistanceTo(goc) < 1e-6;
                so.Kiem(ten + " V2 lật cột + xiên bên phải", dat, sau.Count == 1 ? "mirrored " + sau[0].Mirrored + " · gốc " + Math.Round(((LocationPoint)sau[0].Location).Point.X * Ft) : "còn " + sau.Count);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Autodesk.Revit.Exceptions.ApplicationException)
            {
                so.Kiem(ten + " V2 lật cột + xiên bên phải", false, ex.Message);
            }
        }

        /// <summary>
        /// Ê KE V2 — TY REN NEO 2 ĐẦU TAY (anh 22/11 22:45: "ảnh mình gửi là dùng ty để neo 2 đầu eke lại"): thêm vào thanh LỒNG (thanh trước của ê ke
        /// đã khoá vào mặt phẳng thanh trước + dài theo Dai_truoc = mép ngoài tay trái → mép ngoài tay phải): ty Ø10 cùng trục thanh (cách đầu tay
        /// B/2, xuyên cánh đứng 2 tay ở 20 dưới mặt tay), thò Thua_ty (20) mỗi đầu + 2 ê cu (Ø17 dày 8) áp sát mặt ngoài cánh đứng tay; hiện khi
        /// La_ty = 1 (family chủ bật cho thanh trước), khối thép hình ẩn khi La_ty.
        /// Đùn trên CÙNG mặt phẳng phác + cùng chiều với khối thép hình có sẵn (đầu kia gắn tham số chiều dài) → ty dài theo thanh. Trả số khối mới.
        /// </summary>
        const double ThuaTyMm = 20, EcuDayMm = 8;

        static int ThemTyTruoc(Document nd)
        {
            var fm = nd.FamilyManager;
            Extrusion mau = null;
            FamilyParameter pDai = null;
            foreach (var ex in new FilteredElementCollector(nd).OfClass(typeof(Extrusion)).Cast<Extrusion>())
            {
                var pe = fm.GetAssociatedFamilyParameter(ex.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM));
                if (pe != null) { mau = ex; pDai = pe; break; }
            }
            if (mau == null) throw new InvalidOperationException("thanh lồng: không thấy khối thép hình có đầu gắn chiều dài");
            var sp = mau.Sketch.SketchPlane;
            var pl = sp.GetPlane();
            double m = 1 / Ft, dau = mau.StartOffset, cuoi = mau.EndOffset;
            if (cuoi <= dau || Math.Abs(dau) > 1e-9) throw new InvalidOperationException("thanh lồng: khối thép hình không đùn từ 0 tới chiều dài (đầu " + dau * Ft + ", cuối " + cuoi * Ft + ")");
            string L = pDai.Definition.Name;
            var cu = new FilteredElementCollector(nd).OfClass(typeof(GenericForm)).Cast<GenericForm>().ToList();
            int them = 0;
            GiaoDich(nd, "HT2 ê ke V2: ty ren thanh trước", () =>
            {
                FamilyParameter TS(string ten, ForgeTypeId nhom, ForgeTypeId kieu) => fm.get_Parameter(ten) ?? fm.AddParameter(ten, nhom, kieu, true);
                FamilyParameter CT(string ten, string congThuc) { var p = TS(ten, GroupTypeId.Geometry, SpecTypeId.Length); fm.SetFormula(p, congThuc); return p; }
                var pTy = TS("La_ty", GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                fm.Set(pTy, 0);
                // như mẫu anh: thanh trước dài mép ngoài tay → mép ngoài tay (Dai_truoc = Rong + 2B); cánh đứng tay ở TRONG → mặt ngoài cánh đứng cách đầu
                // thanh B − t (Lui_ty theo cỡ). Ty xuyên 2 cánh đứng, ê cu M10 (Ø17 dày 8) ÁP SÁT mặt ngoài cánh đứng (nằm dưới cánh ngang), ty thò 20
                var pThua = TS("Thua_ty", GroupTypeId.Geometry, SpecTypeId.Length);
                fm.Set(pThua, ThuaTyMm * m);
                var pEcu = TS("Ecu_day", GroupTypeId.Geometry, SpecTypeId.Length);
                fm.Set(pEcu, EcuDayMm * m);
                string lui = "if(v_V40x4, 36 mm, if(v_V50x5, 45 mm, 57 mm))";
                foreach (var c in CoThepEke)
                    if (Math.Abs(c.B - c.T - (c.Ma == "V40x4" ? 36 : c.Ma == "V50x5" ? 45 : 57)) > 1e-9) throw new InvalidOperationException("Lui_ty lệch bảng cỡ " + c.Ma);
                var pLui = CT("Lui_ty", lui);
                var pTyDau = CT("Ty_dau", "Lui_ty - Thua_ty");
                var pTyCuoi = CT("Ty_cuoi", L + " - Lui_ty + Thua_ty");
                var pT1 = CT("Ecu_trai_1", "Lui_ty - Ecu_day");
                var pT2 = CT("Ecu_trai_2", "Lui_ty");
                var pP1 = CT("Ecu_phai_1", L + " - Lui_ty");
                var pP2 = CT("Ecu_phai_2", L + " - Lui_ty + Ecu_day");
                nd.Regenerate();
                double l0 = fm.CurrentType.AsDouble(pLui) ?? 57 * m;
                if (l0 <= ThuaTyMm * m) l0 = 57 * m;
                // tâm ty: trục thanh (y 0), giữa bề cao thép V40 (z −20)
                var tam = new XYZ(pl.Origin.X, 0, -20 * m);
                tam = tam - pl.Normal * pl.Normal.DotProduct(tam - pl.Origin);
                CurveArrArray Tron(double r)
                {
                    var v = new CurveArray();
                    v.Append(Arc.Create(tam, r * m, 0, 2 * Math.PI, pl.XVec, pl.YVec));
                    var a = new CurveArrArray();
                    a.Append(v);
                    return a;
                }
                void Hien(GenericForm f) => fm.AssociateElementParameterToFamilyParameter(f.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM), pTy);
                GenericForm Dun(double r, double a0, double b0, FamilyParameter pa, FamilyParameter pb)
                {
                    var f = nd.FamilyCreate.NewExtrusion(true, Tron(r), sp, b0);
                    f.StartOffset = a0;
                    fm.AssociateElementParameterToFamilyParameter(f.get_Parameter(BuiltInParameter.EXTRUSION_START_PARAM), pa);
                    fm.AssociateElementParameterToFamilyParameter(f.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), pb);
                    Hien(f);
                    them++;
                    return f;
                }
                // ty: [Lui − thừa, L − Lui + thừa]; ê cu trái [Lui − 8, Lui]; ê cu phải [L − Lui, L − Lui + 8]
                Dun(5, l0 - ThuaTyMm * m, cuoi - l0 + ThuaTyMm * m, pTyDau, pTyCuoi);
                Dun(8.5, l0 - EcuDayMm * m, l0, pT1, pT2);
                Dun(8.5, cuoi - l0, cuoi - l0 + EcuDayMm * m, pP1, pP2);
                // khối thép hình cũ: ẩn khi La_ty — tham số hiển thị có công thức thì thêm not(La_ty); tham số trơn (gắn từ family chủ) thì qua tham số mới
                var daSua = new Dictionary<string, FamilyParameter>();
                foreach (var gf in cu)
                {
                    var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                    if (vis == null) continue;
                    var pv = fm.GetAssociatedFamilyParameter(vis);
                    if (pv == null)
                    {
                        if (!daSua.TryGetValue("", out var pAn))
                        {
                            pAn = TS("Hien_thep", GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                            fm.SetFormula(pAn, "not(La_ty)");
                            daSua[""] = pAn;
                        }
                        fm.AssociateElementParameterToFamilyParameter(vis, pAn);
                        continue;
                    }
                    if (daSua.ContainsKey(pv.Definition.Name)) { if (daSua[pv.Definition.Name] != pv) fm.AssociateElementParameterToFamilyParameter(vis, daSua[pv.Definition.Name]); continue; }
                    if (!string.IsNullOrEmpty(pv.Formula))
                    {
                        fm.SetFormula(pv, "and(" + pv.Formula + ", not(La_ty))");
                        daSua[pv.Definition.Name] = pv;
                    }
                    else
                    {
                        var pMoi = TS("h_" + pv.Definition.Name, GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo);
                        fm.SetFormula(pMoi, "and(" + pv.Definition.Name + ", not(La_ty))");
                        fm.AssociateElementParameterToFamilyParameter(vis, pMoi);
                        daSua[pv.Definition.Name] = pMoi;
                    }
                }
            });
            return them;
        }

        /// <summary>Ê ke V2: bật La_ty cho thanh TRƯỚC lồng (thanh dọc X) — mặt trước thành ty ren neo 2 đầu tay; 2 tay giữ thép V.</summary>
        static void BatTyTruoc(Document fd, SoThu so, string ten)
        {
            var truoc = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .Where(fi => fi.Symbol.Family.Name == "HT_GD_Thanh" && Math.Abs(fi.HandOrientation.X) > 0.9).ToList();
            if (truoc.Count != 1) { so.Kiem(ten + " V2 ty ren thanh trước", false, "thanh trước lồng: " + truoc.Count); return; }
            GiaoDich(fd, "HT2 ê ke V2: bật ty ren", () =>
            {
                var p = truoc[0].LookupParameter("La_ty") ?? throw new InvalidOperationException("thanh lồng chưa có La_ty");
                p.Set(1);
            });
        }

        /// <summary>Xoá mọi khối (GenericForm) của family — bản mã + bu lông V1 trước khi dựng cột ê ke V2.</summary>
        static void fd_XoaKhoi(Document nd)
        {
            var ids = new FilteredElementCollector(nd).OfClass(typeof(GenericForm)).ToElementIds();
            if (ids.Count > 0) nd.Delete(ids);
        }

        /// <summary>
        /// Ê ke V2: tham số Xien_R (instance, Yes/No) ở family CHỦ, nối vào Xien_R của 2 bản mã lồng (cột + thanh xiên) — lệnh ghi bộ theo chiều dài tay.
        /// Mặc định Xien_350.
        /// </summary>
        static void LienKetXien(Document fd)
        {
            var fm = fd.FamilyManager;
            GiaoDich(fd, "HT2 ê ke V2: nối tham số xiên", () =>
            {
                var banMa = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(fi => fi.Symbol.Family.Name == "HT_GD_Ban_Ma").ToList();
                foreach (var r in HT2.Core.Luat.LuatEkeTuong.CacTamXien)
                {
                    var p = fm.get_Parameter("Xien_" + r) ?? fm.AddParameter("Xien_" + r, GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo, true);
                    foreach (var ft in fm.Types.Cast<FamilyType>().ToList()) { fm.CurrentType = ft; fm.Set(p, Math.Abs(r - 350) < 0.5 ? 1 : 0); }
                    foreach (var fi in banMa)
                    {
                        var pl = fi.LookupParameter("Xien_" + r) ?? throw new InvalidOperationException("bản mã lồng chưa có Xien_" + r);
                        fm.AssociateElementParameterToFamilyParameter(pl, p);
                    }
                }
                // cỡ cột + xiên = cỡ tay: v_<mã> của bản mã lồng nối vào tham số TYPE cùng tên của family chủ
                foreach (var c in CoThepEke)
                {
                    var p = fm.get_Parameter("v_" + c.Ma) ?? throw new InvalidOperationException("family chủ không có v_" + c.Ma);
                    foreach (var fi in banMa)
                    {
                        var pl = fi.LookupParameter("v_" + c.Ma) ?? throw new InvalidOperationException("bản mã lồng chưa có v_" + c.Ma);
                        fm.AssociateElementParameterToFamilyParameter(pl, p);
                    }
                }
            });
        }

        /// <summary>
        /// Ê KE V2 — 2 TAY ĐỐI XỨNG (V1: cả 2 tay xoay +90° → cánh đứng thép V của tay trái quay vào trong, tay phải quay ra ngoài): xoay tay TRÁI
        /// (thanh lồng có hướng dọc Y, gốc x &lt; 0) 180° quanh trục đứng qua gốc của nó — thanh đối xứng theo chiều dài nên không dời, chỉ lật cánh ra
        /// ngoài. Revit từ chối (ràng buộc) → giữ nguyên, ghi chú. Trả true nếu đã xoay.
        /// </summary>
        static bool TayDoiXung(Document fd, SoThu so, string ten)
        {
            // THEO MẪU ANH (22/11 23:25 "từng hướng quay như nào"): cánh đứng 2 tay ở TRONG (phía ống), cánh ngang trên đỉnh chìa RA NGOÀI — V1 tay trái đã
            // đúng chiều này, chỉ xoay tay PHẢI
            var tay = new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .Where(fi => fi.Symbol.Family.Name == "HT_GD_Thanh" && Math.Abs(fi.HandOrientation.Y) > 0.9 && (fi.Location as LocationPoint)?.Point.X > 0).ToList();
            if (tay.Count != 1) { so.GhiChu(ten + ": tay phải không xác định (" + tay.Count + ") — giữ hướng V1"); return false; }
            var p = ((LocationPoint)tay[0].Location).Point;
            try
            {
                GiaoDich(fd, "HT2 tay ê ke đối xứng", () => ElementTransformUtils.RotateElement(fd, tay[0].Id, Line.CreateBound(p, p + XYZ.BasisZ), Math.PI));
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Autodesk.Revit.Exceptions.ApplicationException)
            {
                so.GhiChu(ten + ": xoay tay trái không được (" + ex.Message + ") — giữ hướng V1");
                return false;
            }
        }

        /// <summary>Khối (GenericForm) có tham số hiển thị gắn với tham số family có tên thoả điều kiện.</summary>
        static List<ElementId> KhoiHienTheo(Document d, Func<string, bool> tenThoa)
        {
            var fm = d.FamilyManager;
            var kq = new List<ElementId>();
            foreach (var gf in new FilteredElementCollector(d).OfClass(typeof(GenericForm)).Cast<GenericForm>())
            {
                var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                var tenV = (vis == null ? null : fm.GetAssociatedFamilyParameter(vis))?.Definition.Name ?? "";
                if (tenThoa(tenV)) kq.Add(gf.Id);
            }
            return kq;
        }

        /// <summary>
        /// F3: 1 khối vòng THAM SỐ thay các khối vòng bậc (v_NN, mặt vòng ⊥ Y): đùn 2 đường tròn đồng tâm (mỗi đường 1 cung kín) trong mặt XZ qua gốc,
        /// dày dọc Y như vòng v1; kích thước ĐƯỜNG KÍNH trên cung phác gắn nhãn (v1 spike 10/11 A3a: NewDiameterDimension ngoài SketchEditScope đổi
        /// được đường kính): trong = Duong_kinh, ngoài = DK_ngoai_dai = Duong_kinh + 2·Day_dai. Ty ở đỉnh vòng không đổi (bắt đầu ở Z_ty = Duong_kinh / 2).
        /// Khối bậc khác dùng chung v_NN (2 ty hai bên đai ống gió tròn D &gt; 1000, mặt ⊥ Z) giữ nguyên. Kiểm bằng cách đổi Duong_kinh theo dãy thử
        /// (giao dịch hoàn tác): bán kính trong / ngoài + tâm (mặt trụ), rộng (hộp), đầu dưới ty. Rớt → false, family không đổi.
        /// </summary>
        static bool VongThamSo(Document fd, string moi, SoThu so)
        {
            var (dayDai, rongDai, thu) = VongCua[moi];
            var fm = fd.FamilyManager;
            var pDk = fm.get_Parameter("Duong_kinh");
            if (pDk == null) { so.Kiem(moi + " F3 vòng tham số", false, "family không có Duong_kinh"); return false; }
            var reBac = new Regex(@"^v_\d+$");
            var vongBac = new List<ElementId>();
            foreach (var ex in new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).OfType<Extrusion>())
            {
                var vis = ex.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                var lk = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                if (lk != null && reBac.IsMatch(lk.Definition.Name) && Math.Abs(ex.Sketch.SketchPlane.GetPlane().Normal.Y) > 0.99) vongBac.Add(ex.Id);
            }
            // view đứng nhìn dọc Y (Front / Back) — kích thước đường kính phải nằm trong view song song mặt cung
            var dsView = new FilteredElementCollector(fd).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && v.ViewType == ViewType.Elevation && Math.Abs(v.ViewDirection.Y) > 0.9).ToList();
            if (vongBac.Count == 0 || dsView.Count == 0)
            {
                so.Kiem(moi + " F3 vòng tham số", false, "vòng bậc " + vongBac.Count + " khối, view Front/Back " + dsView.Count);
                return false;
            }
            int khoiTruoc = SoKhoi(fd);
            ElementId idVong = null;
            string cachGan = null;
            var thuLoi = new List<string>();
            int bacXoa = 0, tsXoa = 0;
            using (var t = new Transaction(fd, "HT2 vòng tham số"))
            {
                t.Start();
                var bl = new BatLoiRevit();
                var o = t.GetFailureHandlingOptions();
                o.SetFailuresPreprocessor(bl);
                t.SetFailureHandlingOptions(o);
                var pDay = fm.get_Parameter("Day_dai") ?? fm.AddParameter("Day_dai", GroupTypeId.Geometry, SpecTypeId.Length, false);
                foreach (var ft in fm.Types.Cast<FamilyType>().ToList()) { fm.CurrentType = ft; fm.Set(pDay, dayDai / Ft); }
                var pNgoai = fm.get_Parameter("DK_ngoai_dai") ?? fm.AddParameter("DK_ngoai_dai", GroupTypeId.Geometry, SpecTypeId.Length, true);
                fm.SetFormula(pNgoai, "Duong_kinh + 2 * Day_dai");
                double d0 = fm.CurrentType.AsDouble(pDk) ?? 100 / Ft;
                var sp = SketchPlane.Create(fd, Plane.CreateByNormalAndOrigin(XYZ.BasisY, XYZ.Zero));
                var mat = Plane.CreateByOriginAndBasis(XYZ.Zero, XYZ.BasisX, XYZ.BasisZ);
                var prof = new CurveArrArray();
                foreach (var r in new[] { d0 / 2 + dayDai / Ft, d0 / 2 })
                {
                    var ca = new CurveArray();
                    ca.Append(Arc.Create(mat, r, 0, 2 * Math.PI));
                    prof.Append(ca);
                }
                var vong = fd.FamilyCreate.NewExtrusion(true, prof, sp, rongDai / Ft);
                vong.StartOffset = -rongDai / 2 / Ft;
                vong.EndOffset = rongDai / 2 / Ft;
                fd.Regenerate();
                idVong = vong.Id;
                // cung phác: trong (bán kính nhỏ) → Duong_kinh; ngoài → DK_ngoai_dai
                var cung = new List<Arc>();
                foreach (CurveArray ca in vong.Sketch.Profile) foreach (Curve c in ca) if (c is Arc a) cung.Add(a);
                var ceCung = vong.Sketch.GetAllElements().Select(i => fd.GetElement(i)).OfType<CurveElement>().Where(ce => ce.GeometryCurve is Arc).ToList();
                bool gan = cung.Select(a => Math.Round(a.Radius * Ft, 2)).Distinct().Count() == 2
                    || ceCung.Select(x => Math.Round(((Arc)x.GeometryCurve).Radius * Ft, 2)).Distinct().Count() == 2;
                if (cung.Count != 2) thuLoi.Add("Sketch.Profile có " + cung.Count + " cung, đường phác " + ceCung.Count);
                foreach (var (laTrong, p) in new[] { (true, pDk), (false, pNgoai) })
                {
                    if (!gan) break;
                    gan = false;
                    // các cách lấy tham chiếu cung: cung của Sketch.Profile, hoặc phần tử đường phác (CurveElement) của sketch
                    var dsRef = new List<(string Ten, Reference Ref, double R)>();
                    var a1 = laTrong ? cung.OrderBy(a => a.Radius).FirstOrDefault() : cung.OrderByDescending(a => a.Radius).FirstOrDefault();
                    if (a1?.Reference != null) dsRef.Add(("cung Profile", a1.Reference, a1.Radius));
                    var ce = laTrong ? ceCung.OrderBy(x => ((Arc)x.GeometryCurve).Radius).FirstOrDefault() : ceCung.OrderByDescending(x => ((Arc)x.GeometryCurve).Radius).FirstOrDefault();
                    if (ce != null) dsRef.Add(("đường phác", ce.GeometryCurve.Reference ?? new Reference(ce), ((Arc)ce.GeometryCurve).Radius));
                    foreach (var v in dsView)
                    {
                        foreach (var (tenRef, rf, r) in dsRef)
                        {
                            Dimension dim = null;
                            try
                            {
                                dim = fd.FamilyCreate.NewDiameterDimension(v, rf, new XYZ(r * 0.7, 0, r * 0.7));
                                if (dim == null) { thuLoi.Add((laTrong ? "trong" : "ngoài") + " · " + v.Name + " · " + tenRef + ": Revit trả null"); continue; }
                                dim.FamilyLabel = p;
                            }
                            catch (Autodesk.Revit.Exceptions.ApplicationException ex)   // Revit từ chối tham chiếu / view / nhãn này → thử cách khác, ghi lý do
                            {
                                thuLoi.Add((laTrong ? "trong" : "ngoài") + " · " + v.Name + " · " + tenRef + ": " + ex.Message);
                                if (dim != null && dim.IsValidObject) fd.Delete(dim.Id);
                                continue;
                            }
                            cachGan = v.Name + " · " + tenRef;
                            gan = true;
                            break;
                        }
                        if (gan) break;
                    }
                }
                if (!gan)
                {
                    t.RollBack();
                    so.Kiem(moi + " F3 vòng tham số", false, "không gắn được kích thước đường kính: " + string.Join(" | ", thuLoi));
                    return false;
                }
                // bỏ vòng bậc + tham số v_NN không còn khối nào / công thức nào dùng (đọc hết công thức TRƯỚC khi xoá tham số)
                fd.Delete(vongBac);
                bacXoa = vongBac.Count;
                fd.Regenerate();
                var tatCa = fm.GetParameters();
                var congThuc = tatCa.Where(q => !string.IsNullOrEmpty(q.Formula)).Select(q => q.Formula).ToList();
                var tsBo = tatCa.Where(x => reBac.IsMatch(x.Definition.Name) && x.AssociatedParameters.IsEmpty
                    && !congThuc.Any(f => Regex.IsMatch(f, @"\b" + Regex.Escape(x.Definition.Name) + @"\b"))).ToList();
                foreach (var p in tsBo) fm.RemoveParameter(p);
                tsXoa = tsBo.Count;
                if (t.Commit() != TransactionStatus.Committed)
                {
                    so.Kiem(moi + " F3 vòng tham số", false, "Revit không lưu: " + string.Join(" | ", bl.Loi.Select(x => x.NoiDung).Distinct()));
                    return false;
                }
            }
            // ---- thử đổi Duong_kinh (hoàn tác) ----
            var ghi = new List<string>();
            bool dat = true;
            using (var t = new Transaction(fd, "HT2 thử vòng"))
            {
                t.Start();
                var vong = (Extrusion)fd.GetElement(idVong);
                var tyTheoZ = new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>()
                    .Where(g => g.get_Parameter(BuiltInParameter.EXTRUSION_START_PARAM) is Parameter ps && fm.GetAssociatedFamilyParameter(ps)?.Definition.Name == "Z_ty").ToList();
                var pTy = fm.get_Parameter("Chieu_dai_ty");
                foreach (var dMm in thu)
                {
                    fm.Set(pDk, dMm / Ft);
                    // Chieu_dai_ty đo từ TÂM ống → luôn > Duong_kinh / 2 khi dùng thật (mặc định 500 nhỏ hơn bán kính Ø1200: ty lật ngược)
                    if (pTy != null) fm.Set(pTy, (dMm / 2 + 500) / Ft);
                    fd.Regenerate();
                    var dv = DoVong(vong.get_Geometry(new Options()), XYZ.Zero);
                    var bb = vong.get_BoundingBox(null);
                    double rong = (bb.Max.Y - bb.Min.Y) * Ft, tamY = (bb.Max.Y + bb.Min.Y) / 2 * Ft;
                    double tyTu = tyTheoZ.Count == 0 ? double.NaN : tyTheoZ.Min(g => g.get_BoundingBox(null).Min.Z) * Ft;
                    bool ok = Math.Abs(2 * dv.Trong - dMm) <= 0.5 && Math.Abs(2 * dv.Ngoai - (dMm + 2 * dayDai)) <= 0.5 && dv.LechTam <= 0.5
                        && Math.Abs(rong - rongDai) <= 0.5 && Math.Abs(tamY) <= 0.5 && Math.Abs(tyTu - dMm / 2) <= 0.5;
                    if (!ok) dat = false;
                    ghi.Add("Ø" + S(dMm) + ": trong " + S(2 * dv.Trong) + " · ngoài " + S(2 * dv.Ngoai) + " (cần " + S(dMm + 2 * dayDai) + ") · lệch tâm " + S(dv.LechTam)
                        + " · rộng " + S(rong) + " · ty từ Z " + S(tyTu) + (ok ? "" : " → SAI"));
                }
                t.RollBack();
            }
            so.GhiChu(moi + ": F3 vòng tham số (gắn kích thước ở " + cachGan + "): bỏ " + bacXoa + " khối vòng bậc + " + tsXoa + " tham số v_NN · khối " + khoiTruoc + " → " + SoKhoi(fd)
                + (thuLoi.Count == 0 ? "" : " · cách không được: " + string.Join(" | ", thuLoi)));
            so.Kiem(moi + " F3 vòng tham số", dat, string.Join(" | ", ghi));
            if (dat) so.GhiChu("   " + string.Join(" | ", ghi));
            return dat;
        }

        static string S(double mm) => double.IsNaN(mm) ? "?" : Math.Round(mm, 1).ToString(CultureInfo.InvariantCulture);

        /// <summary>Đo vòng ôm ống (mặt trụ có trục ∥ Y) trong hình: bán kính trong / ngoài (mm), lệch tâm so với điểm tâm (mm, trong mặt XZ).</summary>
        static (double Trong, double Ngoai, double LechTam, int SoMat) DoVong(GeometryElement ge, XYZ tam)
        {
            double trong = double.MaxValue, ngoai = 0, lech = 0;
            int n = 0;
            foreach (var cf in MatTru(ge))
            {
                if (Math.Abs(cf.Axis.Normalize().Y) < 0.99) continue;
                double r = cf.get_Radius(0).GetLength() * Ft;
                trong = Math.Min(trong, r);
                ngoai = Math.Max(ngoai, r);
                var d = cf.Origin - tam;
                lech = Math.Max(lech, Math.Sqrt(d.X * d.X + d.Z * d.Z) * Ft);
                n++;
            }
            return n == 0 ? (double.NaN, double.NaN, double.NaN, 0) : (trong, ngoai, lech, n);
        }

        static IEnumerable<CylindricalFace> MatTru(GeometryElement ge)
        {
            if (ge == null) yield break;
            foreach (var go in ge)
            {
                if (go is GeometryInstance gi) { foreach (var x in MatTru(gi.GetInstanceGeometry())) yield return x; }
                else if (go is Solid s && s.Volume > 1e-9) foreach (Face f in s.Faces) if (f is CylindricalFace cf) yield return cf;
            }
        }

        // ================= TY THAM SỐ (anh 22/11 19:30: "ty treo từ M6 đến M16, M16 là lớn nhất cho hệ MEP thường dùng") =================

        /// <summary>Tham số ẩn hiện theo cỡ ty của v1: v_M{d} (thân ty, long đen, ê cu), vt_M{d} (tắc kê).</summary>
        static readonly Regex ReTyBac = new Regex(@"^vt?_M\d+$");
        /// <summary>Tham số cao độ ê cu theo cỡ của v1 (Zn_tren_M10, Zn_duoi_M10…).</summary>
        static readonly Regex ReTyCao = new Regex(@"^Zn_(tren|duoi)_M\d+$");
        /// <summary>Điều kiện thêm của khối ty v1 (đai ống gió tròn: ống lớn dùng 2 ty hai bên → ty giữa tắt khi Duong_kinh &gt; 1000).</summary>
        static readonly Regex ReTyThem = new Regex(@"not\(Duong_kinh > ([0-9]+) ?mm\)");

        /// <summary>
        /// Đường kính các khối ty vẽ theo DK_ty (tham số công thức; số NGUYÊN trong công thức — Revit đọc số lẻ theo locale máy) + hàm mm để kiểm.
        /// Như v1 (CmdGdGen.RodSolids): bích tắc kê r = d/2 + 6, ống nở r = d/2 + 3, long đen r = d + 1. Ê cu vẽ TRÒN Ø = 1,6·d + 1 ≈ 1,05 × cạnh đối
        /// cạnh ISO 4032 (cùng diện tích lục giác; lục giác không gắn nhãn đường kính được). DK_ty &lt; 4 vẽ 4 (DK_ty = 0 không làm hỏng hình).
        /// </summary>
        static readonly (string Ten, string CongThuc, Func<double, double> Mm)[] KichThuocTy =
        {
            ("DK_ty_ve", "if(DK_ty < 4 mm, 4 mm, DK_ty)", d => Math.Max(4, d)),
            ("DK_bich_tk", "DK_ty_ve + 12 mm", d => Math.Max(4, d) + 12),
            ("DK_ong_no", "DK_ty_ve + 6 mm", d => Math.Max(4, d) + 6),
            ("DK_long_den", "2 * DK_ty_ve + 2 mm", d => 2 * Math.Max(4, d) + 2),
            ("DK_dai_oc", "8 * DK_ty_ve / 5 + 1 mm", d => 1.6 * Math.Max(4, d) + 1),
        };

        static double DkVe(string tenTs, double dkTy) => KichThuocTy.First(k => k.Ten == tenTs).Mm(dkTy);

        /// <summary>
        /// TY THAM SỐ cho family có ty vẽ theo khối từng cỡ (v1: 5 khối / cỡ ở quang treo, đai tròn; 7 khối / cỡ ở ty ren lồng của giá V; 6 cỡ M6–M20
        /// ẩn hiện theo DK_ty): thay bằng MỘT bộ khối cho mọi cỡ — thân ty (từ <paramref name="zDau"/> lên Chieu_dai_ty), bích tắc kê + ống nở (theo
        /// Co_tac_ke), long đen + ê cu trên bản (+ dưới bản khi <paramref name="duoiBan"/>). Mỗi khối đùn 1 đường tròn trong mặt XY qua gốc, kích thước
        /// ĐƯỜNG KÍNH gắn nhãn tham số công thức theo DK_ty (cách vòng tham số F3); cao độ giữ như v1, cao ê cu = 0,8·d. Rồi bỏ khối + tham số theo cỡ.
        /// Kiểm (giao dịch hoàn tác): DK_ty M6…M16 → mọi khối đúng bán kính, thân ty đúng cao độ. Rớt → hoàn tác cả nhóm, family không đổi (người gọi
        /// giữ khối theo cỡ M6–M16). Trả true = đạt.
        /// </summary>
        static bool TyThamSo(Document fd, string nhan, string zDau, bool duoiBan, SoThu so)
        {
            var fm = fd.FamilyManager;
            FamilyParameter P(string t) => fm.get_Parameter(t);
            var can = new List<string> { "DK_ty", "Chieu_dai_ty", zDau, "Z_neo", "Z_neo_bich", "Co_tac_ke", "Zw_tren", "Zw_tren_3" };
            if (duoiBan) can.AddRange(new[] { "Zw_duoi", "Z_ban" });
            var thieu = can.Where(t => P(t) == null).ToList();
            if (thieu.Count > 0) { so.Kiem(nhan + ": ty tham số", false, "family thiếu tham số " + string.Join(", ", thieu)); return false; }
            // khối ty theo cỡ (hiện theo v_M{d} / vt_M{d}) + điều kiện thêm của v1 (đai tròn: tắt ty giữa khi ống lớn)
            var bac = new List<ElementId>();
            string them = null;
            foreach (var gf in new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>())
            {
                var vis = gf.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                var lk = vis == null ? null : fm.GetAssociatedFamilyParameter(vis);
                if (lk == null || !ReTyBac.IsMatch(lk.Definition.Name)) continue;
                bac.Add(gf.Id);
                var m = ReTyThem.Match(lk.Formula ?? "");
                if (m.Success) them = "not(Duong_kinh > " + m.Groups[1].Value + " mm)";
            }
            var mb = new FilteredElementCollector(fd).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan);
            if (bac.Count == 0 || mb == null)
            {
                so.Kiem(nhan + ": ty tham số", false, "khối ty theo cỡ " + bac.Count + ", mặt bằng " + (mb == null ? "không có" : mb.Name));
                return false;
            }
            int khoiTruoc = SoKhoi(fd);
            var moi = new List<(ElementId Id, string Ten, FamilyParameter Dk, FamilyParameter Dau, FamilyParameter Cuoi)>();
            var loiGan = new List<string>();
            var ghi = new List<string>();
            int tsBo = 0;
            bool dat = false;
            // MỘT giao dịch: dựng → bỏ khối / tham số theo cỡ → kiểm M6…M16 → trả DK_ty, Co_tac_ke → lưu (rớt: hoàn tác cả). Mọi FamilyParameter lấy
            // TRƯỚC khi bỏ tham số (lượt 22/11 19:55: FamilyManager.get_Parameter(tên) ném NullReference sau RemoveParameter trong nhóm giao dịch)
            using (var t = new Transaction(fd, "HT2 ty tham số"))
            {
                t.Start();
                var bl = new BatLoiRevit();
                var o = t.GetFailureHandlingOptions();
                o.SetFailuresPreprocessor(bl);
                t.SetFailureHandlingOptions(o);
                var ts = new Dictionary<string, FamilyParameter>();
                FamilyParameter Q(string ten) => ts.TryGetValue(ten, out var p) ? p : (ts[ten] = P(ten) ?? throw new InvalidOperationException("thiếu tham số " + ten));
                try
                {
                    FamilyParameter pDk = Q("DK_ty"), pTk = Q("Co_tac_ke");
                    double dk0 = fm.CurrentType.AsDouble(pDk) ?? 10 / Ft;
                    int tk0 = fm.CurrentType.AsInteger(pTk) ?? 1;
                    foreach (var ten in can) Q(ten);
                    foreach (var (ten, ct, _) in KichThuocTy)
                        fm.SetFormula(ts[ten] = P(ten) ?? fm.AddParameter(ten, GroupTypeId.Geometry, SpecTypeId.Length, true), ct);
                    fm.SetFormula(ts["Zn_tren"] = P("Zn_tren") ?? fm.AddParameter("Zn_tren", GroupTypeId.Geometry, SpecTypeId.Length, true), "Zw_tren_3 + 4 * DK_ty_ve / 5");
                    if (duoiBan) fm.SetFormula(ts["Zn_duoi"] = P("Zn_duoi") ?? fm.AddParameter("Zn_duoi", GroupTypeId.Geometry, SpecTypeId.Length, true), "Zw_duoi - 4 * DK_ty_ve / 5");
                    // ẩn hiện: không điều kiện thêm → thân / long đen / ê cu luôn hiện, tắc kê theo Co_tac_ke; có (đai tròn) → v_ty / vt_ty công thức
                    FamilyParameter vTy = null, vTk = pTk;
                    if (them != null)
                    {
                        vTy = P("v_ty") ?? fm.AddParameter("v_ty", GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo, true);
                        fm.SetFormula(vTy, them);
                        vTk = P("vt_ty") ?? fm.AddParameter("vt_ty", GroupTypeId.Visibility, SpecTypeId.Boolean.YesNo, true);
                        fm.SetFormula(vTk, "and(Co_tac_ke, " + them + ")");
                    }
                    fd.Regenerate();
                    double Gt(FamilyParameter p) => (fm.CurrentType.AsDouble(p) ?? 0) * Ft;   // mm, giá trị type hiện tại (công thức đã tính)
                    var sp = SketchPlane.Create(fd, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero));
                    var mat = Plane.CreateByOriginAndBasis(XYZ.Zero, XYZ.BasisX, XYZ.BasisY);
                    void Khoi(string tenKhoi, string dk, string dau, string cuoi, FamilyParameter hien)
                    {
                        FamilyParameter pd = Q(dk), p0 = Q(dau), p1 = Q(cuoi);
                        double r = Gt(pd) / 2, z0 = Gt(p0), z1 = Gt(p1);
                        var ca = new CurveArray();
                        ca.Append(Arc.Create(mat, r / Ft, 0, 2 * Math.PI));
                        var prof = new CurveArrArray();
                        prof.Append(ca);
                        var ext = fd.FamilyCreate.NewExtrusion(true, prof, sp, Math.Max(1, Math.Abs(z1 - z0)) / Ft);
                        ext.StartOffset = z0 / Ft;
                        ext.EndOffset = z1 / Ft;
                        fm.AssociateElementParameterToFamilyParameter(ext.get_Parameter(BuiltInParameter.EXTRUSION_START_PARAM), p0);
                        fm.AssociateElementParameterToFamilyParameter(ext.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), p1);
                        if (hien != null) fm.AssociateElementParameterToFamilyParameter(ext.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM), hien);
                        fd.Regenerate();
                        var cung = new List<Arc>();
                        foreach (CurveArray c in ext.Sketch.Profile) foreach (Curve cv in c) if (cv is Arc a && a.Reference != null) cung.Add(a);
                        foreach (var a in cung)
                        {
                            Dimension dim = null;
                            try
                            {
                                dim = fd.FamilyCreate.NewDiameterDimension(mb, a.Reference, new XYZ(a.Radius * 0.7, a.Radius * 0.7, 0));
                                if (dim == null) { loiGan.Add(tenKhoi + ": Revit trả null"); continue; }
                                dim.FamilyLabel = pd;
                                moi.Add((ext.Id, tenKhoi, pd, p0, p1));
                                return;
                            }
                            catch (Autodesk.Revit.Exceptions.ApplicationException ex)   // Revit từ chối tham chiếu / nhãn này → thử cung kia, ghi lý do
                            {
                                loiGan.Add(tenKhoi + ": " + ex.Message);
                                if (dim != null && dim.IsValidObject) fd.Delete(dim.Id);
                            }
                        }
                        throw new InvalidOperationException("không gắn được kích thước đường kính " + tenKhoi + " (" + cung.Count + " cung): " + string.Join(" | ", loiGan));
                    }
                    Khoi("thân ty", "DK_ty_ve", zDau, "Chieu_dai_ty", vTy);
                    Khoi("bích tắc kê", "DK_bich_tk", "Z_neo_bich", "Chieu_dai_ty", vTk);
                    Khoi("ống nở", "DK_ong_no", "Chieu_dai_ty", "Z_neo", vTk);
                    Khoi("long đen trên", "DK_long_den", "Zw_tren", "Zw_tren_3", vTy);
                    Khoi("ê cu trên", "DK_dai_oc", "Zw_tren_3", "Zn_tren", vTy);
                    if (duoiBan)
                    {
                        Khoi("long đen dưới", "DK_long_den", "Zw_duoi", "Z_ban", vTy);
                        Khoi("ê cu dưới", "DK_dai_oc", "Zn_duoi", "Zw_duoi", vTy);
                    }

                    // bỏ khối theo cỡ + tham số theo cỡ không còn khối / công thức nào dùng (đọc hết công thức TRƯỚC khi xoá); từ đây KHÔNG gọi get_Parameter
                    fd.Delete(bac);
                    fd.Regenerate();
                    // đọc MỘT lần (tên, công thức) rồi tính tập bỏ trong bộ nhớ: tham số theo cỡ không còn gắn khối, không công thức nào NGOÀI tập bỏ dùng
                    var tatCa = fm.GetParameters().Select(x => (P: x, Ten: x.Definition.Name, Ct: x.Formula ?? "", Gan: !x.AssociatedParameters.IsEmpty)).ToList();
                    bool Dung(string ten, string ct) => Regex.IsMatch(ct, @"\b" + Regex.Escape(ten) + @"\b");
                    var bo = tatCa.Where(x => (ReTyBac.IsMatch(x.Ten) || ReTyCao.IsMatch(x.Ten)) && !x.Gan).ToList();
                    for (bool doi = true; doi;)
                    {
                        doi = false;
                        foreach (var x in bo.ToList())
                            if (tatCa.Any(q => !bo.Contains(q) && q.Ten != x.Ten && Dung(x.Ten, q.Ct))) { bo.Remove(x); doi = true; }
                    }
                    // tham số được tham số khác TRONG tập bỏ dùng thì bỏ sau cùng
                    foreach (var x in bo.OrderBy(x => bo.Any(q => q.Ten != x.Ten && Dung(x.Ten, q.Ct)) ? 1 : 0).ToList())
                    {
                        fm.RemoveParameter(x.P);
                        tsBo++;
                    }
                    fd.Regenerate();

                    // ---- kiểm: DK_ty M6…M16 (tắc kê bật) → bán kính từng khối + cao độ đầu / cuối đúng tham số ----
                    dat = moi.Count == (duoiBan ? 7 : 5);
                    fm.Set(pTk, 1);
                    foreach (var d in HT2.Core.Luat.TyGiaDo.CacCo)
                    {
                        fm.Set(pDk, d / Ft);
                        fd.Regenerate();
                        var mo = new List<string>();
                        foreach (var k in moi)
                        {
                            var el = fd.GetElement(k.Id);
                            double r = MatTru(el.get_Geometry(new Options())).Where(cf => Math.Abs(cf.Axis.Normalize().Z) > 0.99)
                                .Select(cf => cf.get_Radius(0).GetLength() * Ft).DefaultIfEmpty(double.NaN).Max();
                            double can2 = DkVe(k.Dk.Definition.Name, d) / 2;
                            var bb = el.get_BoundingBox(null);
                            double z0 = Gt(k.Dau), z1 = Gt(k.Cuoi);
                            bool ok = Math.Abs(r - can2) <= 0.05 && bb != null && Math.Abs(bb.Min.Z * Ft - Math.Min(z0, z1)) <= 0.5 && Math.Abs(bb.Max.Z * Ft - Math.Max(z0, z1)) <= 0.5;
                            if (!ok) dat = false;
                            mo.Add(k.Ten + " Ø" + S(2 * r) + (ok ? "" : " (cần Ø" + S(2 * can2) + " · Z " + S(z0) + "→" + S(z1) + ", hình " + S((bb?.Min.Z ?? double.NaN) * Ft) + "→" + S((bb?.Max.Z ?? double.NaN) * Ft) + ") SAI"));
                        }
                        ghi.Add(HT2.Core.Luat.TyGiaDo.Ten(d) + ": " + string.Join(" · ", mo));
                    }
                    fm.Set(pDk, dk0);
                    fm.Set(pTk, tk0);
                    fd.Regenerate();
                }
                catch (Exception ex)   // dựng / gắn nhãn / kiểm hỏng giữa chừng → hoàn tác, ghi lý do; người gọi giữ khối theo cỡ M6–M16
                {
                    t.RollBack();
                    so.Kiem(nhan + ": ty tham số", false, ex.GetType().Name + ": " + ex.Message + " @ " + NganXep(ex));
                    return false;
                }
                if (!dat)
                {
                    t.RollBack();
                    so.Kiem(nhan + ": ty tham số M6–M16", false, string.Join(" | ", ghi));
                    return false;
                }
                if (t.Commit() != TransactionStatus.Committed)
                {
                    so.Kiem(nhan + ": ty tham số", false, "Revit không lưu — " + string.Join(" | ", bl.Ds.Where(x => x.LaLoi).Select(x => x.NoiDung).Distinct()));
                    return false;
                }
            }
            so.GhiChu(nhan + ": TY THAM SỐ — bỏ " + bac.Count + " khối ty theo cỡ + " + tsBo + " tham số theo cỡ, thêm " + moi.Count + " khối"
                + (them == null ? "" : " (ẩn hiện " + them + ")") + " · khối " + khoiTruoc + " → " + SoKhoi(fd));
            so.GhiChu("   " + string.Join(" | ", ghi));
            so.Kiem(nhan + ": ty tham số M6–M16", true, string.Join(" | ", ghi));
            return true;
        }

        /// <summary>
        /// F2: family lồng (ty ren, thanh, bu lông, bản mã) đổi NHÓM theo family chủ rồi nạp lại — family lồng không shared giữ nhóm của nó (v1:
        /// Generic Models) nên khối ty đi theo Generic Models trong Visibility/Graphics. Ty ren: bỏ luôn khối cỡ ty không dùng. Đệ quy lồng trong lồng.
        /// Trả về từng family lồng: tên, số cái, khối trước / sau, nhóm trước.
        /// </summary>
        static List<(string Ten, int SoCai, int KhoiTruoc, int KhoiSau, string NhomTruoc)> DoiNhomLong(Document chu, BuiltInCategory nhom, string[] tyBo, string tenChu, SoThu so)
        {
            var kq = new List<(string Ten, int SoCai, int KhoiTruoc, int KhoiSau, string NhomTruoc)>();
            var dem = new FilteredElementCollector(chu).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .GroupBy(fi => fi.Symbol.Family.Name).ToDictionary(g => g.Key, g => g.Count());
            foreach (var kv in dem)
            {
                var fam = new FilteredElementCollector(chu).OfClass(typeof(Family)).Cast<Family>().First(f => f.Name == kv.Key);
                var nhomTruoc = fam.FamilyCategory?.Name;
                if (!fam.IsEditable) { kq.Add((kv.Key, kv.Value, -1, -1, nhomTruoc + " (không sửa được)")); continue; }
                var nd = chu.EditFamily(fam);
                try
                {
                    int truoc = SoKhoi(nd);
                    DoiNhomLong(nd, nhom, tyBo, tenChu, so);
                    GiaoDich(nd, "HT2 nhóm family lồng", () =>
                    {
                        if (kv.Key == "HT_GD_Ty_Ren")
                        {
                            var xoa = KhoiHienTheo(nd, tenV => tyBo.Any(m => tenV == "v_" + m || tenV == "vt_" + m));
                            if (xoa.Count > 0) nd.Delete(xoa);
                        }
                        // ống đứng V2: thanh lồng chỉ giữ khối thép V40x4 / V50x5 / V63x6 (v_ / vA_ / vB_ <mã>) — 13 thép hình × khối của V1 → 3
                        if (kv.Key == "HT_GD_Thanh" && LaOngDung(tenChu))
                        {
                            var giu = ThepGiuCua(tenChu);
                            bool eke = tenChu.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal);
                            var xoa = KhoiHienTheo(nd, tenV =>
                            {
                                // ê ke: thanh không lật (Lat = 0, family chủ không nối) → bỏ luôn bản lật vB_ (Revit dựng cả khối ẩn)
                                if (eke && tenV.StartsWith("vB_", StringComparison.Ordinal)) return true;
                                var ma =tenV.StartsWith("vA_", StringComparison.Ordinal) || tenV.StartsWith("vB_", StringComparison.Ordinal) ? tenV.Substring(3)
                                       : tenV.StartsWith("v_", StringComparison.Ordinal) ? tenV.Substring(2) : null;
                                return ma != null && !giu.Contains(ma);
                            });
                            if (xoa.Count > 0) nd.Delete(xoa);
                        }
                        nd.OwnerFamily.FamilyCategory = Category.GetCategory(nd, nhom);
                    });
                    // ê ke V2 (mẫu anh 22/11 22:30): bản mã lồng → cột thép áp tường + thanh xiên thoải R/2 (bộ theo tầm với) + bu lông trên / dưới
                    if (kv.Key == "HT_GD_Ban_Ma" && tenChu.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal))
                        so.GhiChu(tenChu + ": cột + thanh xiên (" + DungCotXien(nd) + " khối) thay bản mã trong " + kv.Key);
                    // ê ke V2 (anh 22/11 22:45): thanh trước → TY REN neo 2 đầu tay (ẩn / hiện theo La_ty của thanh lồng; tay giữ thép V)
                    if (kv.Key == "HT_GD_Thanh" && tenChu.StartsWith("HT2_GD_Eke_Tuong_", StringComparison.Ordinal))
                        so.GhiChu(tenChu + ": ty ren thanh trước (" + ThemTyTruoc(nd) + " khối) trong " + kv.Key);
                    // ty ren lồng (giá V): ty THAM SỐ M6–M16 — thân từ Z_duoi, long đen + ê cu trên và dưới bản thép (rớt → giữ khối theo cỡ M6–M16)
                    if (TyThamSoBat && kv.Key == "HT_GD_Ty_Ren") TyThamSo(nd, tenChu + " · ty ren lồng", "Z_duoi", true, so);
                    int sau = SoKhoi(nd);
                    nd.LoadFamily(chu, new NapDe(false));
                    kq.Add((kv.Key, kv.Value, truoc, sau, nhomTruoc));
                }
                finally { nd.Close(false); }
            }
            return kq;
        }

        /// <summary>
        /// Ảnh ê ke V2 cho anh duyệt: nạp HT2_GD_Eke_Tuong_Ong_Nuoc (V50x5) + Khung_Dung, đặt 1 ê ke (Rong 200, Sau 150, Cach_tuong 300) ở chỗ xa, view
        /// 3D Fine tô bóng có cạnh — hộp cắt quanh ê ke — xuất PNG nhìn chéo + nhìn ngang (thấy chống xiên); kiểm: số khối family, hộp bao xuống dưới
        /// mặt thanh ≥ 150 (có chống xiên). Cả nhóm giao dịch hoàn tác.
        /// </summary>
        static void AnhEke(UIApplication app, string dich, SoThu so)
        {
            var doc = app.ActiveUIDocument?.Document;
            var tep = Path.Combine(dich, "HT2_GD_Eke_Tuong_Ong_Nuoc.rfa");
            if (doc == null || doc.IsFamilyDocument || !File.Exists(tep)) { so.Bo("ảnh ê ke V2", "không có dự án / không có " + tep); return; }
            var anhDir = Path.Combine(ThuApp.GocTam, "anh");
            Directory.CreateDirectory(anhDir);
            using (var tg = new TransactionGroup(doc, "HT2 ảnh ê ke V2"))
            {
                tg.Start();
                try
                {
                    FamilyInstance fi = null;
                    View3D v3 = null;
                    var lv = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.ProjectElevation).First();
                    var goc = new XYZ(3000, 3000, lv.ProjectElevation + 2000 / Ft);
                    GiaoDich(doc, "nạp + đặt ê ke", () =>
                    {
                        if (!doc.LoadFamily(tep, new NapDe(true), out Family fam) || fam == null)
                            fam = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().First(f => f.Name == "HT2_GD_Eke_Tuong_Ong_Nuoc");
                        var sym = fam.GetFamilySymbolIds().Select(id => (FamilySymbol)doc.GetElement(id)).OrderBy(s => s.Name == "V50x5" ? 0 : 1).First();
                        if (!sym.IsActive) sym.Activate();
                        fi = doc.Create.NewFamilyInstance(new XYZ(goc.X, goc.Y, goc.Z - lv.ProjectElevation), sym, lv, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                        fi.LookupParameter("Rong")?.Set(200 / Ft);
                        fi.LookupParameter("Sau")?.Set(150 / Ft);
                        fi.LookupParameter("Cach_tuong")?.Set(300 / Ft);
                    });
                    var bb = fi.get_BoundingBox(null);
                    double xuong = (goc.Z - bb.Min.Z) * Ft;
                    var symE = fi.Symbol;
                    int khoi = SoKhoiFamily(doc, symE.Family);
                    so.GhiChu("ê ke V2 " + symE.FamilyName + " : " + symE.Name + " · hộp " + Math.Round((bb.Max.X - bb.Min.X) * Ft) + " × " + Math.Round((bb.Max.Y - bb.Min.Y) * Ft)
                        + " × " + Math.Round((bb.Max.Z - bb.Min.Z) * Ft) + " · xuống dưới mặt thanh " + Math.Round(xuong) + " mm · khối (gồm lồng) " + khoi);
                    so.Kiem("ê ke V2 có chống xiên (hộp xuống dưới mặt thanh ≥ 150)", xuong >= 150, Math.Round(xuong) + " mm");
                    // mẫu anh 22/11 23:00: cột V + xiên V cùng cỡ tay (3 cỡ × 5 bộ tầm với, Revit dựng cả khối ẩn) + ty ren trước → 2 × 20 + 3 × 6 = 58; V1 72
                    so.Kiem("ê ke V2 gọn hơn V1 (≤ 60 khối gồm lồng — V1: 72)", khoi <= 60, khoi + " khối");
                    var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
                    var anh = new List<string>();
                    // 3D chéo trên · nhìn ngang (thấy tam giác cột – tay – xiên) · từ dưới mặt ngoài bên phải lên (thấy cánh chìa của xiên V + ty ren + ê cu)
                    foreach (var (ten, nhin) in new[] { ("eke_v2_3d", new XYZ(-1, 1, -0.7)), ("eke_v2_ngang", new XYZ(-1, 0, 0)), ("eke_v2_duoi", new XYZ(-1, -0.6, 0.45)),
                                                        ("eke_v2_truoc", new XYZ(0, -1, 0)), ("eke_v2_mau", new XYZ(1, -1, -0.35)) })
                    {
                        GiaoDich(doc, "view ảnh ê ke", () =>
                        {
                            v3 = View3D.CreateIsometric(doc, vft.Id);
                            v3.Name = "HT2_" + ten + "_" + DateTime.Now.ToString("HHmmss");
                            v3.Scale = 5;   // nét theo tỉ lệ view: 1:100 mặc định thì nét to lấn cả chi tiết nhỏ
                            v3.DetailLevel = ViewDetailLevel.Fine;
                            v3.DisplayStyle = DisplayStyle.ShadingWithEdges;
                            var hop = new BoundingBoxXYZ { Min = bb.Min - new XYZ(0.3, 0.3, 0.3), Max = bb.Max + new XYZ(0.3, 0.3, 0.3) };
                            v3.SetSectionBox(hop);
                            var f = nhin.Normalize();
                            var len = Math.Abs(f.Z) > 0.99 ? XYZ.BasisY : XYZ.BasisZ.Subtract(f.Multiply(f.DotProduct(XYZ.BasisZ))).Normalize();
                            v3.SetOrientation(new ViewOrientation3D((bb.Min + bb.Max) / 2 - f * 20, len, f));
                        });
                        var duong = Path.Combine(anhDir, ten);
                        var o = new ImageExportOptions
                        {
                            ExportRange = ExportRange.SetOfViews, ZoomType = ZoomFitType.FitToPage, PixelSize = 1100, FilePath = duong,
                            FitDirection = FitDirectionType.Horizontal, HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
                            ImageResolution = ImageResolution.DPI_150,
                        };
                        o.SetViewsAndSheets(new List<ElementId> { v3.Id });
                        doc.ExportImage(o);
                        var ra = Directory.GetFiles(anhDir, ten + "*.png").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
                        if (ra != null) anh.Add(ra);
                    }
                    so.Kiem("ảnh ê ke V2", anh.Count == 5, string.Join(" | ", anh));
                }
                catch (Exception ex) { so.Kiem("ảnh ê ke V2", false, ex.GetType().Name + ": " + ex.Message + " @ " + NganXep(ex)); }
                finally { if (tg.HasStarted() && !tg.HasEnded()) tg.RollBack(); }
            }
        }

        /// <summary>Tổng số khối (GenericForm) của family kể cả family lồng (mở bản sửa, đếm, đóng).</summary>
        static int SoKhoiFamily(Document doc, Family fam)
        {
            var fd = doc.EditFamily(fam);
            try
            {
                int n = SoKhoi(fd);
                foreach (var g in new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().GroupBy(x => x.Symbol.Family.Name))
                {
                    var nd = fd.EditFamily(g.First().Symbol.Family);
                    try { n += g.Count() * SoKhoi(nd); }
                    finally { nd.Close(false); }
                }
                return n;
            }
            finally { fd.Close(false); }
        }

        /// <summary>F4: HT_Phien_ban (type, Integer) = PhienBan cho MỌI type.</summary>
        static void DatPhienBan(Document fd)
        {
            var fm = fd.FamilyManager;
            GiaoDich(fd, "HT2 phiên bản", () =>
            {
                var pv = fm.get_Parameter(TenPhienBan) ?? fm.AddParameter(TenPhienBan, GroupTypeId.General, SpecTypeId.Int.Integer, false);
                if (pv.IsInstance) throw new InvalidOperationException(TenPhienBan + " đang là tham số instance");
                foreach (var ft in fm.Types.Cast<FamilyType>().ToList()) { fm.CurrentType = ft; fm.Set(pv, PhienBan); }
            });
        }

        // ================= THỬ TRÊN DỰ ÁN ĐANG MỞ (mọi phép: nhóm giao dịch HOÀN TÁC) =================

        const string HoQuangTreo = "HT2_GD_Dai_Treo_Ong_Nuoc";
        const string HoGiaVOngNuoc = "HT2_GD_Trapeze_Ong_Nuoc";
        /// <summary>F5: 12 Duong_kinh (OD ống thép DN20–DN250) × 5 Chieu_dai_ty = 60 bộ số đo, 200 quang treo.</summary>
        static readonly double[] DkDo = { 27, 34, 42, 49, 60, 76, 89, 114, 140, 168, 219, 273 };
        static readonly double[] TyDo = { 350, 500, 650, 800, 950 };
        const int SoGiaDo = 200;

        static void ThuTrongDuAn(UIApplication app, string cuDir, string dich, SoThu so)
        {
            var doc = app.ActiveUIDocument?.Document;
            if (doc == null || doc.IsFamilyDocument) { so.Bo("F2 / F5 / nạp đè trong dự án", "không có dự án thử đang mở"); return; }
            var lv = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).FirstOrDefault();
            if (lv == null) { so.Bo("F2 / F5 / nạp đè trong dự án", "dự án thử không có level"); return; }
            var qtCu = Path.Combine(cuDir, HoQuangTreo + ".rfa");
            var qtMoi = Path.Combine(dich, HoQuangTreo + ".rfa");

            // F5: tốc độ đặt quang treo — 3 lượt xen kẽ cũ / mới (máy đang chạy việc khác → lấy TRUNG VỊ), đo hình ở lượt đầu
            if (File.Exists(qtCu) && File.Exists(qtMoi))
            {
                var ds = new List<(string Ban, long Nap, long Tao, long DungLai, long Luu, int Khoi)>();
                for (int lan = 0; lan < 3; lan++)
                    foreach (var (ban, tep) in new[] { ("cũ", qtCu), ("mới", qtMoi) })
                    {
                        try { ds.Add(DoQuangTreo(doc, lv, tep, ban, lan == 0, so)); }
                        catch (Exception ex) { so.Kiem("F5 đo quang treo " + ban + " lượt " + (lan + 1), false, ex.GetType().Name + ": " + ex.Message); }
                    }
                foreach (var x in ds)
                    so.GhiChu("F5 quang treo " + x.Ban + " (" + x.Khoi + " khối): nạp " + x.Nap + " ms · đặt " + SoGiaDo + " giá + gán số đo " + x.Tao + " ms · dựng lại " + x.DungLai + " ms · lưu " + x.Luu + " ms");
                var cu2 = ds.Where(x => x.Ban == "cũ").Select(x => (double)(x.Tao + x.DungLai + x.Luu)).ToList();
                var moi2 = ds.Where(x => x.Ban == "mới").Select(x => (double)(x.Tao + x.DungLai + x.Luu)).ToList();
                if (cu2.Count > 0 && moi2.Count > 0)
                {
                    double tCu = TrungVi(cu2), tMoi = TrungVi(moi2), boSo = DkDo.Length * TyDo.Length;
                    so.GhiChu("F5 TÓM TẮT " + SoGiaDo + " quang treo / " + boSo + " bộ (Duong_kinh, Chieu_dai_ty), trung vị đặt + dựng lại + lưu: cũ " + Math.Round(tCu) + " ms ("
                        + S(tCu / boSo) + " ms / bộ số đo) → mới " + Math.Round(tMoi) + " ms (" + S(tMoi / boSo) + " ms / bộ) · nhanh " + S(tCu / Math.Max(1, tMoi)) + " lần");
                    so.Kiem("F5 quang treo mới nhanh hơn bản cũ", tMoi < tCu, "cũ " + Math.Round(tCu) + " ms, mới " + Math.Round(tMoi) + " ms");
                }
            }
            else so.Bo("F5 đo quang treo", "thiếu " + (File.Exists(qtCu) ? qtMoi : qtCu));

            // F5b: tốc độ đặt giá V ống nước (ty ren lồng ×2 — ty tham số ở lồng) cũ / mới, 3 lượt xen kẽ, trung vị
            var gvCu5 = Path.Combine(cuDir, HoGiaVOngNuoc + ".rfa");
            var gvMoi5 = Path.Combine(dich, HoGiaVOngNuoc + ".rfa");
            if (File.Exists(gvCu5) && File.Exists(gvMoi5))
            {
                var ds = new List<(string Ban, long Nap, long Tao, long DungLai, long Luu, int Khoi)>();
                for (int lan = 0; lan < 3; lan++)
                    foreach (var (ban, tep) in new[] { ("cũ", gvCu5), ("mới", gvMoi5) })
                    {
                        try { ds.Add(DoGiaV(doc, lv, tep, ban, so)); }
                        catch (Exception ex) { so.Kiem("F5b đo giá V " + ban + " lượt " + (lan + 1), false, ex.GetType().Name + ": " + ex.Message); }
                    }
                foreach (var x in ds)
                    so.GhiChu("F5b " + x.Ban + " (" + x.Khoi + " khối): nạp " + x.Nap + " ms · đặt " + SoGiaDo + " giá + gán số đo " + x.Tao + " ms · dựng lại " + x.DungLai + " ms · lưu " + x.Luu + " ms");
                var cu5 = ds.Where(x => x.Ban.EndsWith("cũ", StringComparison.Ordinal)).Select(x => (double)(x.Tao + x.DungLai + x.Luu)).ToList();
                var moi5 = ds.Where(x => x.Ban.EndsWith("mới", StringComparison.Ordinal)).Select(x => (double)(x.Tao + x.DungLai + x.Luu)).ToList();
                if (cu5.Count > 0 && moi5.Count > 0)
                {
                    double tCu = TrungVi(cu5), tMoi = TrungVi(moi5), boSo = ThanhDo.Length * TyDo.Length;
                    so.GhiChu("F5b TÓM TẮT " + SoGiaDo + " giá V ống nước / " + boSo + " bộ (thanh, ty), trung vị đặt + dựng lại + lưu: cũ " + Math.Round(tCu) + " ms ("
                        + S(tCu / boSo) + " ms / bộ) → mới " + Math.Round(tMoi) + " ms (" + S(tMoi / boSo) + " ms / bộ) · nhanh " + S(tCu / Math.Max(1, tMoi)) + " lần");
                }
            }
            else so.Bo("F5b đo giá V ống nước", "thiếu " + (File.Exists(gvCu5) ? gvMoi5 : gvCu5));

            // ảnh nhìn dọc trục ống: 3 quang treo Ø27 / 114 / 273 bản cũ và bản mới (soát bằng mắt: vòng ôm, ty, đai ốc)
            foreach (var (ban, tep) in new[] { ("cu", qtCu), ("moi", qtMoi) })
            {
                if (!File.Exists(tep)) continue;
                try { so.GhiChu("ẢNH quang treo " + ban + ": " + ChupQuangTreo(doc, lv, tep, ban)); }
                catch (Exception ex) { so.Kiem("ảnh quang treo " + ban, false, ex.GetType().Name + ": " + ex.Message); }
            }

            // F2: khối của ty lồng thuộc nhóm hình nào (giá V ống nước: ty ren lồng ×2)
            var gvCu = Path.Combine(cuDir, HoGiaVOngNuoc + ".rfa");
            var gvMoi = Path.Combine(dich, HoGiaVOngNuoc + ".rfa");
            foreach (var (ban, tep) in new[] { ("cũ", gvCu), ("mới", gvMoi) })
            {
                if (!File.Exists(tep)) { so.Bo("F2 nhóm khối lồng " + ban, "thiếu " + tep); continue; }
                try { ThuNhomKhoi(doc, lv, tep, ban, so); }
                catch (Exception ex) { so.Kiem("F2 nhóm khối lồng " + ban, false, ex.GetType().Name + ": " + ex.Message); }
            }

            // nạp đè: dự án có giá bản cũ (HT_He / HT_Ong tham số thường) → nạp bản mới (shared) đè lên. Giá V ống gió = loại ĐÃ đặt ở dự án thật.
            var dsNap = new[]
            {
                (Ten: HoQuangTreo, Type: (string)null, SoDo: new[] { ("Duong_kinh", 114.0), ("Chieu_dai_ty", 600.0) }),
                (Ten: "HT2_GD_Trapeze_Ong_Gio", Type: "V40x4", SoDo: new[] { ("Chieu_dai_thanh", 800.0), ("Chieu_dai_ty", 600.0) }),
            };
            foreach (var (ten, type, soDo) in dsNap)
            {
                var tCu = Path.Combine(cuDir, ten + ".rfa");
                var tMoi = Path.Combine(dich, ten + ".rfa");
                if (!File.Exists(tCu) || !File.Exists(tMoi)) { so.Bo("nạp đè " + ten, "thiếu tệp cũ / mới"); continue; }
                foreach (var ghiDe in new[] { false, true })
                {
                    try { ThuNapDe(doc, lv, tCu, tMoi, type, soDo, ghiDe, so); }
                    catch (Exception ex) { so.Kiem("nạp đè " + ten + " (overwriteParameterValues " + ghiDe + ")", false, ex.GetType().Name + ": " + ex.Message); }
                }
            }
        }

        /// <summary>Tên tệp không dấu (ảnh bộ thử).</summary>
        static string KhongDau(string s)
        {
            var d = s.Normalize(System.Text.NormalizationForm.FormD);
            return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Replace('đ', 'd').Replace('Đ', 'D').Replace(' ', '_');
        }

        static double TrungVi(List<double> ds)
        {
            var s = ds.OrderBy(x => x).ToList();
            return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
        }

        /// <summary>View 3D mới (Fine, tô bóng + cạnh), hộp cắt quanh hộp bao cho trước (+ lề), hướng nhìn tuỳ chọn — tạo trong giao dịch của người gọi.</summary>
        static View3D TaoView3D(Document doc, BoundingBoxXYZ hop, XYZ huongNhin)
        {
            var vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(x => x.ViewFamily == ViewFamily.ThreeDimensional);
            var v = View3D.CreateIsometric(doc, vft.Id);
            v.DetailLevel = ViewDetailLevel.Fine;
            v.DisplayStyle = DisplayStyle.ShadingWithEdges;
            var le = new XYZ(0.3, 0.3, 0.3);
            v.SetSectionBox(new BoundingBoxXYZ { Min = hop.Min - le, Max = hop.Max + le });
            v.IsSectionBoxActive = true;
            v.SetCategoryHidden(new ElementId(BuiltInCategory.OST_SectionBox), true);   // ảnh chỉ có hình giá (đếm điểm ảnh)
            if (huongNhin != null)
            {
                var tam = (hop.Min + hop.Max) / 2;
                v.SetOrientation(new ViewOrientation3D(tam - huongNhin * 50, XYZ.BasisZ, huongNhin));
            }
            return v;
        }

        /// <summary>Xuất ảnh PNG 1 view 3D vào &lt;GocTam&gt;\anh (luật anh: không dùng %TEMP%) — trả đường dẫn tệp Revit ghi.</summary>
        static string ChupAnh(Document doc, View v, string ten)
        {
            var dir = Path.Combine(ThuApp.GocTam, "anh");
            Directory.CreateDirectory(dir);
            var goc = ten + "_" + DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture);
            var o = new ImageExportOptions
            {
                ExportRange = ExportRange.SetOfViews, FilePath = Path.Combine(dir, goc), HLRandWFViewsFileType = ImageFileType.PNG,
                ShadowViewsFileType = ImageFileType.PNG, ImageResolution = ImageResolution.DPI_150, PixelSize = 900, ZoomType = ZoomFitType.FitToPage,
            };
            o.SetViewsAndSheets(new List<ElementId> { v.Id });
            doc.ExportImage(o);
            return Directory.GetFiles(dir, goc + "*.png").FirstOrDefault() ?? throw new InvalidOperationException("Revit không ghi ảnh " + goc);
        }

        /// <summary>Số điểm ảnh KHÔNG phải nền trắng (kênh nào &lt; 230) — so 2 ảnh cùng khung nhìn: hình bị ẩn thì ít điểm hơn.</summary>
        static int DemDiemAnh(string png)
        {
            using (var fs = File.OpenRead(png))
            {
                var dec = new System.Windows.Media.Imaging.PngBitmapDecoder(fs, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                var bmp = new System.Windows.Media.Imaging.FormatConvertedBitmap(dec.Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                int w = bmp.PixelWidth, h = bmp.PixelHeight, buoc = w * 4;
                var px = new byte[h * buoc];
                bmp.CopyPixels(px, buoc, 0);
                int n = 0;
                for (int i = 0; i < px.Length; i += 4) if (px[i] < 230 || px[i + 1] < 230 || px[i + 2] < 230) n++;
                return n;
            }
        }

        /// <summary>Ảnh 3 quang treo (Ø27 / 114 / 273, ty 400) nhìn dọc trục ống (+Y) — nhóm giao dịch hoàn tác. Trả đường dẫn ảnh.</summary>
        static string ChupQuangTreo(Document doc, Level lv, string tep, string ban)
        {
            using (var tg = new TransactionGroup(doc, "HT2 ảnh quang treo " + ban))
            {
                tg.Start();
                try
                {
                    View3D v = null;
                    GiaoDich(doc, "đặt 3 quang treo", () =>
                    {
                        var sym = Nap(doc, tep);
                        var ds = new List<FamilyInstance>();
                        double x = 0;
                        foreach (var d in new[] { 27.0, 114, 273 })
                        {
                            var fi = doc.Create.NewFamilyInstance(new XYZ(x / Ft, -180000 / Ft, 3000 / Ft), sym, lv, StructuralType.NonStructural);
                            Gan(fi, "Duong_kinh", d);
                            Gan(fi, "Chieu_dai_ty", 400);
                            Gan(fi, "DK_ty", d <= 60 ? 10 : d <= 168 ? 12 : 16);
                            ds.Add(fi);
                            x += d + 250;
                        }
                        doc.Regenerate();
                        var hop = ds.Select(f => f.get_BoundingBox(null)).Aggregate((a, b) => new BoundingBoxXYZ
                        {
                            Min = new XYZ(Math.Min(a.Min.X, b.Min.X), Math.Min(a.Min.Y, b.Min.Y), Math.Min(a.Min.Z, b.Min.Z)),
                            Max = new XYZ(Math.Max(a.Max.X, b.Max.X), Math.Max(a.Max.Y, b.Max.Y), Math.Max(a.Max.Z, b.Max.Z)),
                        });
                        v = TaoView3D(doc, hop, XYZ.BasisY);
                    });
                    return ChupAnh(doc, v, "F3_quang_treo_" + ban);
                }
                finally { tg.RollBack(); }
            }
        }

        static FamilySymbol Nap(Document doc, string tep, string ten = null)
        {
            if (!doc.LoadFamily(tep, new NapDe(true), out Family fam) || fam == null) throw new InvalidOperationException("không nạp được " + tep);
            var sym = fam.GetFamilySymbolIds().Select(i => doc.GetElement(i) as FamilySymbol).Where(s => s != null)
                .OrderBy(s => ten != null && s.Name == ten ? 0 : 1).First();
            if (!sym.IsActive) sym.Activate();
            return sym;
        }

        static void Gan(FamilyInstance fi, string ten, double mm)
        {
            var p = fi.LookupParameter(ten) ?? throw new InvalidOperationException(fi.Symbol.FamilyName + " không có " + ten);
            p.Set(mm / Ft);
        }

        /// <summary>
        /// Ty theo luật anh 22/11 19:30 cho số đo thử F5: quang treo theo Ø ngoài (≤ 34 M8 · ≤ 60 M10 · ≤ 114 M12 · lớn hơn M16); giá V theo thanh
        /// (≤ 400 M8 · ≤ 600 M10 · ≤ 900 M12 · lớn hơn M16) — đủ 4 cỡ hay dùng, bản cũ / mới cùng bộ số đo.
        /// </summary>
        static double TyDoQuangTreo(double dk) => dk <= 34 ? 8 : dk <= 60 ? 10 : dk <= 114 ? 12 : 16;
        static double TyDoGiaV(double thanh) => thanh <= 400 ? 8 : thanh <= 600 ? 10 : thanh <= 900 ? 12 : 16;

        /// <summary>F5b: 12 Chieu_dai_thanh × 5 Chieu_dai_ty = 60 bộ số đo giá V (ty theo thanh — TyDoGiaV).</summary>
        static readonly double[] ThanhDo = { 250, 300, 350, 400, 450, 500, 600, 700, 800, 900, 1000, 1200 };

        /// <summary>
        /// F5: nạp 1 bản quang treo → đặt 200 giá (60 bộ Duong_kinh × Chieu_dai_ty khác nhau, như dự án thật; DK_ty theo Ø — TyDoQuangTreo) → đo: tạo +
        /// gán, dựng lại, lưu. kiemHinh: đo vòng 3 giá mẫu (Ø 27 / 114 / 273) — bản mới phải ôm đúng Duong_kinh, tâm vòng = gốc family.
        /// </summary>
        static (string Ban, long Nap, long Tao, long DungLai, long Luu, int Khoi) DoQuangTreo(Document doc, Level lv, string tep, string ban, bool kiemHinh, SoThu so)
            => DoDat(doc, lv, tep, null, ban, i =>
            {
                int k = i % (DkDo.Length * TyDo.Length);
                double d = DkDo[k % DkDo.Length], l = TyDo[k / DkDo.Length];
                return new[] { ("Duong_kinh", d), ("Chieu_dai_ty", l), ("DK_ty", TyDoQuangTreo(d)) };
            }, kiemHinh ? (Action<List<FamilyInstance>>)(gia => KiemVongF5(gia, ban, so)) : null, so);

        /// <summary>F5b: như F5 cho giá V ống nước (V40x4, ty ren lồng ×2) — 200 giá, 60 bộ (Chieu_dai_thanh × Chieu_dai_ty), DK_ty theo thanh.</summary>
        static (string Ban, long Nap, long Tao, long DungLai, long Luu, int Khoi) DoGiaV(Document doc, Level lv, string tep, string ban, SoThu so)
            => DoDat(doc, lv, tep, "V40x4", ban, i =>
            {
                int k = i % (ThanhDo.Length * TyDo.Length);
                double th = ThanhDo[k % ThanhDo.Length], l = TyDo[k / ThanhDo.Length];
                return new[] { ("Chieu_dai_thanh", th), ("Chieu_dai_ty", l), ("DK_ty", TyDoGiaV(th)) };
            }, null, so);

        /// <summary>
        /// Đo tốc độ đặt (nhóm giao dịch HOÀN TÁC): nạp tệp → đặt <see cref="SoGiaDo"/> giá, mỗi giá bộ số đo <paramref name="soDo"/>(i) + HT_He / HT_Ong →
        /// đo tạo + gán, dựng lại, lưu (ms). <paramref name="kiem"/>: soát hình các giá trước khi hoàn tác (null = bỏ).
        /// </summary>
        static (string Ban, long Nap, long Tao, long DungLai, long Luu, int Khoi) DoDat(Document doc, Level lv, string tep, string type, string ban,
            Func<int, (string Ten, double Mm)[]> soDo, Action<List<FamilyInstance>> kiem, SoThu so)
        {
            const double B = 2000 / Ft, X0 = 0, Y0 = -150000 / Ft, Z0 = 3000 / Ft;
            int khoi = DemKhoiTep(doc.Application, tep);
            using (var tg = new TransactionGroup(doc, "HT2 đo " + ban))
            {
                tg.Start();
                try
                {
                    FamilySymbol sym = null;
                    var dh = Stopwatch.StartNew();
                    GiaoDich(doc, "nạp " + ban, () => sym = Nap(doc, tep, type));
                    long tNap = dh.ElapsedMilliseconds;
                    var gia = new List<FamilyInstance>();
                    long tTao, tDung, tLuu;
                    using (var t = new Transaction(doc, "đặt " + ban))
                    {
                        t.Start();
                        var bl = new BatLoiRevit();
                        var o = t.GetFailureHandlingOptions();
                        o.SetFailuresPreprocessor(bl);
                        t.SetFailureHandlingOptions(o);
                        dh.Restart();
                        for (int i = 0; i < SoGiaDo; i++)
                        {
                            var fi = doc.Create.NewFamilyInstance(new XYZ(X0 + (i % 20) * B, Y0 + (i / 20) * B, Z0), sym, lv, StructuralType.NonStructural);
                            foreach (var (ten, mm) in soDo(i)) Gan(fi, ten, mm);
                            fi.LookupParameter("HT_He")?.Set("ĐO");
                            fi.LookupParameter("HT_Ong")?.Set("ĐO-" + i.ToString(CultureInfo.InvariantCulture));
                            gia.Add(fi);
                        }
                        tTao = dh.ElapsedMilliseconds; dh.Restart();
                        doc.Regenerate();
                        tDung = dh.ElapsedMilliseconds; dh.Restart();
                        var kq = t.Commit();
                        tLuu = dh.ElapsedMilliseconds;
                        if (kq != TransactionStatus.Committed) throw new InvalidOperationException("Revit không lưu: " + string.Join(" | ", bl.Loi.Select(x => x.NoiDung).Distinct()));
                        if (bl.CanhBao.Any()) so.GhiChu("F5 " + ban + ": cảnh báo Revit " + string.Join(" | ", bl.CanhBao.Select(x => x.NoiDung).Distinct()));
                    }
                    kiem?.Invoke(gia);
                    return (ban, tNap, tTao, tDung, tLuu, khoi);
                }
                finally { tg.RollBack(); }
            }
        }

        /// <summary>F3 trong dự án: vòng 3 quang treo mẫu (Ø 27 / 114 / 273 — giá thứ 0 / 7 / 11 của F5) ôm đúng Duong_kinh, tâm vòng = gốc family.</summary>
        static void KiemVongF5(List<FamilyInstance> gia, string ban, SoThu so)
        {
            var ghi = new List<string>();
            bool dat = true;
            foreach (int i in new[] { 0, 7, 11 })
            {
                var fi = gia[i];
                double d = DkDo[i % DkDo.Length];
                var goc = ((LocationPoint)fi.Location).Point;
                var dv = DoVong(fi.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }), goc);
                var bb = fi.get_BoundingBox(null);
                double day = (goc.Z - bb.Min.Z) * Ft;
                bool ok = Math.Abs(2 * dv.Trong - d) <= 0.5 && Math.Abs(2 * dv.Ngoai - (d + 6)) <= 0.5 && dv.LechTam <= 0.5 && Math.Abs(day - (d / 2 + 3)) <= 0.5;
                if (!ok) dat = false;
                ghi.Add("Ø" + S(d) + ": vòng trong " + S(2 * dv.Trong) + " · ngoài " + S(2 * dv.Ngoai) + " · lệch tâm " + S(dv.LechTam) + " · đáy dưới tâm " + S(day));
            }
            so.GhiChu("F3 trong dự án, quang treo " + ban + ": " + string.Join(" | ", ghi));
            if (ban == "mới") so.Kiem("F3 quang treo mới ôm đúng Duong_kinh trong dự án", dat, string.Join(" | ", ghi));
        }

        /// <summary>Family có ty, đặt thử trong dự án (KiemTyDuAn): quang treo, đai tròn (gốc tâm ống) + 3 giá V (ty ren lồng ×2).</summary>
        static readonly (string Ten, string Type, (string Ten, double Mm)[] SoDo)[] CoTy =
        {
            ("HT2_GD_Dai_Treo_Ong_Nuoc", null, new[] { ("Duong_kinh", 114.0) }),
            ("HT2_GD_Dai_Treo_Ong_Gio_Tron", null, new[] { ("Duong_kinh", 400.0) }),
            ("HT2_GD_Trapeze_Ong_Gio", "V40x4", new[] { ("Chieu_dai_thanh", 800.0) }),
            ("HT2_GD_Trapeze_Ong_Nuoc", "V50x5", new[] { ("Chieu_dai_thanh", 600.0) }),
            ("HT2_GD_Trapeze_Mang_Cap", "V40x4", new[] { ("Chieu_dai_thanh", 500.0) }),
        };

        /// <summary>
        /// "HIỆN TY ĐÚNG ĐƯỜNG KÍNH" trong DỰ ÁN (cái anh thấy — khối ẩn theo tham số không có hình): mỗi family có ty — nạp bản mới, đặt 1 giá (ty 600,
        /// tắc kê bật), DK_ty M6…M16 → các mặt trụ ĐỨNG của giá (gồm ty ren lồng) phải có đủ thân ty Ø d, bích tắc kê Ø d+12, ống nở Ø d+6, long đen
        /// Ø 2d+2 và KHÔNG có Ø nào khác ngoài ê cu tròn Ø 1,6d+1 (khối cỡ khác lọt ra / ty sai cỡ). Mỗi family một nhóm giao dịch hoàn tác.
        /// </summary>
        static void KiemTyDuAn(UIApplication app, string dich, SoThu so)
        {
            var doc = app.ActiveUIDocument?.Document;
            if (doc == null || doc.IsFamilyDocument) { so.Bo("ty M6–M16 trong dự án", "không có dự án thử đang mở"); return; }
            var lv = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).FirstOrDefault();
            if (lv == null) { so.Bo("ty M6–M16 trong dự án", "dự án thử không có level"); return; }
            foreach (var (ten, type, soDo) in CoTy)
            {
                var tep = Path.Combine(dich, ten + ".rfa");
                if (!File.Exists(tep)) { so.Bo(ten + ": ty M6–M16 trong dự án", "thiếu " + tep); continue; }
                using (var tg = new TransactionGroup(doc, "HT2 kiểm ty " + ten))
                {
                    tg.Start();
                    try
                    {
                        FamilyInstance fi = null;
                        GiaoDich(doc, "đặt " + ten, () =>
                        {
                            var sym = Nap(doc, tep, type);
                            fi = doc.Create.NewFamilyInstance(new XYZ(0, -190000 / Ft, 3000 / Ft), sym, lv, StructuralType.NonStructural);
                            foreach (var (t, mm) in soDo) Gan(fi, t, mm);
                            Gan(fi, "Chieu_dai_ty", 600);
                            fi.LookupParameter("Co_tac_ke")?.Set(1);
                        });
                        var ghi = new List<string>();
                        bool dat = true;
                        foreach (var d in HT2.Core.Luat.TyGiaDo.CacCo)
                        {
                            GiaoDich(doc, "DK_ty " + d, () => Gan(fi, "DK_ty", d));
                            var r = MatTru(fi.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine })).Where(cf => Math.Abs(cf.Axis.Normalize().Z) > 0.99)
                                .Select(cf => Math.Round(2 * cf.get_Radius(0).GetLength() * Ft, 1)).Distinct().OrderBy(x => x).ToList();
                            var can = new[] { d, d + 12, d + 6, 2 * d + 2 };   // thân, bích tắc kê, ống nở, long đen
                            double ecu = 1.6 * d + 1;
                            var thieu = can.Where(c => !r.Any(x => Math.Abs(x - c) <= 0.2)).ToList();
                            var la = r.Where(x => !can.Any(c => Math.Abs(x - c) <= 0.2) && Math.Abs(x - ecu) > 0.2).ToList();
                            bool ok = thieu.Count == 0 && la.Count == 0;
                            if (!ok) dat = false;
                            ghi.Add(HT2.Core.Luat.TyGiaDo.Ten(d) + ": Ø " + string.Join("/", r.Select(S)) + (ok ? "" : " · thiếu " + string.Join("/", thieu.Select(S)) + " · lạ " + string.Join("/", la.Select(S)) + " SAI"));
                        }
                        if (dat) so.GhiChu(ten + " trong dự án — Ø mặt trụ đứng theo cỡ ty: " + string.Join(" | ", ghi));
                        so.Kiem(ten + ": hiện ty M6…M16 đúng đường kính (dự án)", dat, string.Join(" | ", ghi));
                    }
                    catch (Exception ex) { so.Kiem(ten + ": ty M6–M16 trong dự án", false, ex.GetType().Name + ": " + ex.Message); }
                    finally { tg.RollBack(); }
                }
            }
        }

        /// <summary>Số khối dựng của tệp family (khối riêng + khối family lồng × số cái) — mở tệp đọc rồi đóng không lưu.</summary>
        static int DemKhoiTep(Autodesk.Revit.ApplicationServices.Application ud, string tep)
        {
            var fd = ud.OpenDocumentFile(tep);
            try { return DemKhoiDung(fd); }
            finally { fd.Close(false); }
        }

        internal static int DemKhoiDung(Document fd)
        {
            int n = SoKhoi(fd);
            foreach (var g in new FilteredElementCollector(fd).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().GroupBy(x => x.Symbol.Family.Name))
            {
                var nd = fd.EditFamily(g.First().Symbol.Family);
                try { n += g.Count() * DemKhoiDung(nd); }
                finally { nd.Close(false); }
            }
            return n;
        }

        /// <summary>
        /// F2 trong dự án — cái THẤY trong view: đặt 1 giá V ống nước (ty ren lồng ×2), view 3D có hộp cắt quanh giá, xuất view bằng CustomExporter
        /// (đi đúng đường hiển thị của Revit, chỉ lấy phần tử giá) và đếm mặt / tam giác: (1) hiện hết, (2) ẩn Generic Models, (3) ẩn nhóm của giá
        /// (Pipe Accessories). Ty lồng theo Generic Models → (2) mất phần ty; đúng luật → (2) = (1) và (3) = 0. Thêm: khối theo GraphicsStyle.
        /// </summary>
        static void ThuNhomKhoi(Document doc, Level lv, string tep, string ban, SoThu so)
        {
            if (!CustomExporter.IsRenderingSupported()) { so.Bo("F2 nhóm khối lồng " + ban, "Revit thử không hỗ trợ CustomExporter 3D"); return; }
            using (var tg = new TransactionGroup(doc, "HT2 thử nhóm khối lồng " + ban))
            {
                tg.Start();
                try
                {
                    FamilyInstance fi = null;
                    View3D v3 = null;
                    GiaoDich(doc, "đặt giá V " + ban, () =>
                    {
                        var sym = Nap(doc, tep, "V50x5");
                        fi = doc.Create.NewFamilyInstance(new XYZ(0, -160000 / Ft, 3000 / Ft), sym, lv, StructuralType.NonStructural);
                        Gan(fi, "Chieu_dai_thanh", 600);
                        Gan(fi, "Chieu_dai_ty", 500);
                    });
                    GiaoDich(doc, "view 3D", () => v3 = TaoView3D(doc, fi.get_BoundingBox(null), null));
                    var c1 = DemHienThi(doc, v3, fi.Id);
                    int a1 = DemDiemAnh(ChupAnh(doc, v3, "F2_" + KhongDau(ban) + "_hien_het"));
                    var idGm = new ElementId(BuiltInCategory.OST_GenericModel);
                    GiaoDich(doc, "ẩn Generic Models", () => v3.SetCategoryHidden(idGm, true));
                    var c2 = DemHienThi(doc, v3, fi.Id);
                    int a2 = DemDiemAnh(ChupAnh(doc, v3, "F2_" + KhongDau(ban) + "_an_generic"));
                    var idChu = fi.Category.Id;
                    GiaoDich(doc, "ẩn nhóm giá", () => { v3.SetCategoryHidden(idGm, false); v3.SetCategoryHidden(idChu, true); });
                    var c3 = DemHienThi(doc, v3, fi.Id);
                    int a3 = DemDiemAnh(ChupAnh(doc, v3, "F2_" + KhongDau(ban) + "_an_nhom_gia"));
                    var nhomHinh = DemTheoNhomHinh(doc, fi.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }));
                    var mo = "hiện hết " + c1.Mat + " mặt / " + c1.TamGiac + " tam giác / ảnh " + a1 + " điểm · ẩn Generic Models " + c2.Mat + " / " + c2.TamGiac + " / " + a2
                        + " · ẩn " + fi.Category.Name + " " + c3.Mat + " / " + c3.TamGiac + " / " + a3 + " · khối theo GraphicsStyle: " + string.Join(" · ", nhomHinh.Select(x => x.Key + " " + x.Value));
                    so.GhiChu("F2 giá V ống nước " + ban + ": " + mo);
                    if (ban == "mới")
                        so.Kiem("F2 giá V ống nước mới: ẩn Generic Models không mất ty, ẩn " + fi.Category.Name + " mất hết",
                            c1.Mat > 0 && c2.Mat == c1.Mat && c2.TamGiac == c1.TamGiac && c3.Mat == 0 && c3.TamGiac == 0, mo);
                }
                finally { tg.RollBack(); }
            }
        }

        /// <summary>Xuất view bằng CustomExporter, chỉ đếm mặt + tam giác của 1 phần tử (phần tử khác bỏ qua, không tam giác hoá).</summary>
        static (int Mat, long TamGiac) DemHienThi(Document doc, View3D v, ElementId id)
        {
            var ctx = new DemHinh(id);
            using (var ex = new CustomExporter(doc, ctx) { IncludeGeometricObjects = true, ShouldStopOnError = true })
                ex.Export(v);
            return (ctx.SoMat, ctx.SoTamGiac);
        }

        sealed class DemHinh : IExportContext
        {
            readonly ElementId _id;
            bool _trong;
            public int SoMat;
            public long SoTamGiac;
            public DemHinh(ElementId id) { _id = id; }
            public bool Start() => true;
            public void Finish() { }
            public bool IsCanceled() => false;
            public RenderNodeAction OnViewBegin(ViewNode node) => RenderNodeAction.Proceed;
            public void OnViewEnd(ElementId elementId) { }
            public RenderNodeAction OnElementBegin(ElementId elementId)
            {
                _trong = elementId.Equals(_id);
                return _trong ? RenderNodeAction.Proceed : RenderNodeAction.Skip;
            }
            public void OnElementEnd(ElementId elementId) { _trong = false; }
            public RenderNodeAction OnInstanceBegin(InstanceNode node) => RenderNodeAction.Proceed;
            public void OnInstanceEnd(InstanceNode node) { }
            public RenderNodeAction OnLinkBegin(LinkNode node) => RenderNodeAction.Skip;
            public void OnLinkEnd(LinkNode node) { }
            public RenderNodeAction OnFaceBegin(FaceNode node) { if (_trong) SoMat++; return RenderNodeAction.Proceed; }
            public void OnFaceEnd(FaceNode node) { }
            public void OnRPC(RPCNode node) { }
            public void OnLight(LightNode node) { }
            public void OnMaterial(MaterialNode node) { }
            public void OnPolymesh(PolymeshTopology node) { if (_trong) SoTamGiac += node.NumberOfFacets; }
        }

        static Dictionary<string, int> DemTheoNhomHinh(Document doc, GeometryElement ge)
        {
            var kq = new Dictionary<string, int>();
            void Duyet(GeometryElement g)
            {
                if (g == null) return;
                foreach (var go in g)
                {
                    if (go is GeometryInstance gi) { Duyet(gi.GetInstanceGeometry()); continue; }
                    if (!(go is Solid s) || s.Volume <= 1e-9) continue;
                    string ten = "(theo phần tử)";
                    if (s.GraphicsStyleId != ElementId.InvalidElementId && doc.GetElement(s.GraphicsStyleId) is GraphicsStyle gs && gs.GraphicsStyleCategory != null)
                        ten = (gs.GraphicsStyleCategory.Parent ?? gs.GraphicsStyleCategory).Name;
                    kq[ten] = kq.TryGetValue(ten, out var n) ? n + 1 : 1;
                }
            }
            Duyet(ge);
            return kq;
        }

        /// <summary>
        /// Nạp đè (hợp đồng cho lệnh): dự án đang có giá bản CŨ (HT_He / HT_Ong tham số thường, HT_Phien_ban cũ), 1 giá đã ghi số liệu → nạp bản MỚI
        /// với IFamilyLoadOptions overwriteParameterValues = ghiDe → đọc lại: giá còn không, số đo giữ không, HT_He / HT_Ong đã shared + CÒN giá trị
        /// không, HT_Phien_ban của type đã lên PhienBan chưa. Kiểm (đạt / rớt) chỉ phần family phải bảo đảm; mất giá trị HT_He / HT_Ong là hành vi
        /// Revit (tham số thường → shared cùng tên) — ghi chú cho lệnh (đọc trước khi nạp, ghi lại sau khi nạp).
        /// </summary>
        static void ThuNapDe(Document doc, Level lv, string tepCu, string tepMoi, string type, (string Ten, double Mm)[] soDo, bool ghiDe, SoThu so)
        {
            var ho = Path.GetFileNameWithoutExtension(tepMoi);
            using (var tg = new TransactionGroup(doc, "HT2 thử nạp đè"))
            {
                tg.Start();
                try
                {
                    FamilyInstance fi = null;
                    GiaoDich(doc, "đặt bản cũ", () =>
                    {
                        var sym = Nap(doc, tepCu, type);
                        fi = doc.Create.NewFamilyInstance(new XYZ(0, -170000 / Ft, 3000 / Ft), sym, lv, StructuralType.NonStructural);
                        foreach (var (ten, mm) in soDo) Gan(fi, ten, mm);
                        fi.LookupParameter("HT_He").Set("HE_THU");
                        fi.LookupParameter("HT_Ong").Set("ONG_THU");
                    });
                    int? pbCu = fi.Symbol.LookupParameter(TenPhienBan)?.AsInteger();
                    var heCu = fi.LookupParameter("HT_He");
                    bool heCuShared = heCu.IsShared;
                    bool daNap = false;
                    var bl = new BatLoiRevit();
                    using (var t = new Transaction(doc, "nạp đè"))
                    {
                        t.Start();
                        var o = t.GetFailureHandlingOptions();
                        o.SetFailuresPreprocessor(bl);
                        t.SetFailureHandlingOptions(o);
                        daNap = doc.LoadFamily(tepMoi, new NapDe(ghiDe), out Family _);
                        var kq = t.Commit();
                        if (kq != TransactionStatus.Committed) throw new InvalidOperationException("Revit không lưu nạp đè: " + string.Join(" | ", bl.Loi.Select(x => x.NoiDung).Distinct()));
                    }
                    var con = fi.IsValidObject;
                    var he = con ? fi.LookupParameter("HT_He") : null;
                    var ong = con ? fi.LookupParameter("HT_Ong") : null;
                    int? pbMoi = con ? fi.Symbol.LookupParameter(TenPhienBan)?.AsInteger() : null;
                    var soDoSau = soDo.Select(x => (x.Ten, x.Mm, Sau: con ? (fi.LookupParameter(x.Ten)?.AsDouble() ?? double.NaN) * Ft : double.NaN)).ToList();
                    bool giuSoDo = soDoSau.All(x => Math.Abs(x.Sau - x.Mm) < 0.5);
                    string vong = "";
                    if (con && ho == HoQuangTreo) vong = " · vòng trong " + S(2 * DoVong(fi.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }), ((LocationPoint)fi.Location).Point).Trong);
                    bool giuGiaTri = he?.AsString() == "HE_THU" && ong?.AsString() == "ONG_THU";
                    var mo = "nạp " + daNap + " · giá còn " + con + " · HT_He 'HE_THU' (shared " + heCuShared + ") → '" + he?.AsString() + "' (shared " + he?.IsShared + ") · HT_Ong 'ONG_THU' → '"
                        + ong?.AsString() + "' (shared " + ong?.IsShared + ") · " + string.Join(" · ", soDoSau.Select(x => x.Ten + " " + S(x.Mm) + " → " + S(x.Sau))) + vong
                        + " · " + TenPhienBan + " " + pbCu + " → " + pbMoi + (giuGiaTri ? "" : " · MẤT giá trị HT_He / HT_Ong")
                        + (bl.Ds.Count == 0 ? "" : " · Revit báo: " + string.Join(" | ", bl.Ds.Select(x => x.NoiDung).Distinct()));
                    so.GhiChu("NẠP ĐÈ " + ho + " cũ → mới (overwriteParameterValues = " + ghiDe + "): " + mo);
                    so.Kiem("nạp đè " + ho + " (overwriteParameterValues " + ghiDe + "): giá còn, số đo giữ, HT_He / HT_Ong thành shared",
                        con && daNap && he?.IsShared == true && ong?.IsShared == true && giuSoDo, mo);
                    if (ghiDe) so.Kiem("nạp đè " + ho + " (overwriteParameterValues True): " + TenPhienBan + " lên " + PhienBan, pbMoi == PhienBan, pbCu + " → " + pbMoi);
                }
                finally { tg.RollBack(); }
            }
        }

        /// <summary>Nạp đè family (lồng vào family chủ, hoặc vào dự án thử). ghiDe = overwriteParameterValues (giá trị tham số TYPE lấy theo tệp).</summary>
        sealed class NapDe : IFamilyLoadOptions
        {
            readonly bool _ghiDe;
            public NapDe(bool ghiDe) { _ghiDe = ghiDe; }
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = _ghiDe; return true; }
            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = _ghiDe;
                return true;
            }
        }
    }
}
