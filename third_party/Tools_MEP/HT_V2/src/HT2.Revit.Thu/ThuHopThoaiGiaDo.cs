using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Serialization;
using HT2.Core.Luat;
using HT2.Revit.Khung;
using HT2.Revit.Lenh;

namespace HT2.Revit.Thu
{
    /// <summary>
    /// Hộp thoại Đặt giá đỡ 3 VÙNG (22/11 "các hệ", THIET_KE mục 1–2). Chạy trên file bất kỳ (không cần ống, KHÔNG sửa mô hình, không mở hộp modal):
    ///  a) ảnh sáng + tối mỗi vùng (kiem_thu\tam\&lt;làn&gt;\anh\gia_do_3vung_*.png); 3 thẻ bấm được cả thẻ; chip chỉ ở vùng ống nước; bảng mặc định
    ///     sẵn sàng; "Sẽ nạp" theo vùng; chữ chip bật đọc được; màn thật: thân dài thì cuộn, nút Chạy luôn thấy;
    ///  b) chip: bảng thiếu PCCC + chip PCCC bật → chặn; tắt PCCC → chạy được; tắt hệ → nhóm của hệ ẩn (dòng vẫn trong bảng); ≥ 1 chip;
    ///  c) chuyển vùng giữ chữ đang gõ; ngưỡng khoảng theo vùng; Chạy ống nước trả đúng Vung / NhomOng / Bang (dòng hệ tắt giữ nguyên);
    ///  d) Mặc định ống nước = DatGiaDo.MacDinhCua, chỉ các hệ đang hiện; "Sẽ nạp" theo bảng vùng; Chạy máng cáp;
    ///  e) vùng ống gió cho kết quả Y HỆT hộp thoại cũ một vùng (cùng thao tác → cùng câu báo, cùng bảng XML); dòng loại lạ giữ nguyên (điểm A);
    ///  f) lưu / đọc bảng theo khoá từng vùng + nhớ vùng / chip trong HT2_CAI_DAT TẠM (không đụng cài đặt anh);
    ///  g) bảng chia NHÓM theo loại giá (anh 23/11 "ô Loại dư"): nhóm + tiêu đề từng vùng / phần, Thêm dòng theo nhóm, chồng cỡ báo theo nhóm,
    ///     dòng cuối nhóm giá ngang không xoá, khung / ê ke xoá hết được; máng ngang một nhóm không tiêu đề; "Khung trên sàn" thay "Ống đứng".
    /// </summary>
    public sealed class ThuHopThoaiGiaDo
    {
        static readonly VungGiaDo[] BaVung = { VungGiaDo.OngGio, VungGiaDo.OngNuoc, VungGiaDo.MangCap };
        const string GiaDuAn = "Pipe Hanger : Standard";

        internal SoThu ChayThu(Autodesk.Revit.UI.UIApplication app, out string tep)
        {
            var so = new SoThu(nameof(ThuHopThoaiGiaDo));
            var anhDir = Path.Combine(ThuApp.GocTam, "anh");
            Directory.CreateDirectory(anhDir);
            so.GhiChu("ảnh: " + anhDir);
            foreach (var toi in new[] { false, true }) CaAnh(so, anhDir, toi);
            CaChip(so, anhDir);
            CaChuyenVungChay(so);
            CaMacDinhMang(so);
            CaVatLieuTy(so, anhDir);
            CaOngGioNhuCu(so);
            CaLoaiLa(so);
            CaNhom(so, anhDir);
            CaTiLeNguoiDung(so);
            var doc = app?.ActiveUIDocument?.Document;
            if (doc == null) so.Bo("lưu / đọc bảng theo vùng", "không có tài liệu đang mở");
            else CaLuuDoc(so, doc);
            tep = so.Ghi();
            return so;
        }

        // ================= dữ liệu mẫu =================

        static Dictionary<VungGiaDo, BangGiaDo> BangMacDinh() => BaVung.ToDictionary(v => v, DatGiaDo.MacDinhCua);

        /// <summary>Danh sách giá mỗi vùng = giá bảng mặc định của vùng + một type "của dự án" (không dùng DanhSachGia — cần tài liệu, lệnh đang đổi).</summary>
        static Dictionary<VungGiaDo, IList<string>> DsGia(IDictionary<VungGiaDo, BangGiaDo> bang)
            => bang.ToDictionary(kv => kv.Key, kv => (IList<string>)kv.Value.Dong.Select(d => d.Gia).Concat(new[] { GiaDuAn }).Distinct().ToList());

        /// <summary>Family HT2 "chưa có trong dự án" của mỗi vùng (như dự án mới chưa nạp gì).</summary>
        static Dictionary<VungGiaDo, IList<string>> Thieu() => new Dictionary<VungGiaDo, IList<string>>
        {
            // giá ngang + khung V ống đứng + ê ke tường của vùng (DatGiaDo.HoCua)
            [VungGiaDo.OngGio] = new List<string> { BangGiaDo.HoTrapeze, BangGiaDo.HoDaiTron, BangGiaDo.HoKhungDungOngGio, BangGiaDo.HoEkeTuongOngGio },
            [VungGiaDo.OngNuoc] = new List<string> { BangGiaDo.HoTreoOngNuoc, BangGiaDo.HoTrapezeOngNuoc, BangGiaDo.HoKhungDungOngNuoc, BangGiaDo.HoEkeTuongOngNuoc },
            [VungGiaDo.MangCap] = new List<string> { BangGiaDo.HoTrapezeMangCap, BangGiaDo.HoKhungDungMangCap, BangGiaDo.HoEkeTuongMangCap },
        };

        static string TenVung(VungGiaDo v) => v == VungGiaDo.OngNuoc ? "ong_nuoc" : v == VungGiaDo.MangCap ? "mang_cap" : "ong_gio";

        /// <summary>Dòng phần Đứng (khung V trên sàn + ê ke tường) — anh 23/11 tách phần Ngang / Đứng.</summary>
        static bool LaDung(LoaiGiaDo l) => l == LoaiGiaDo.KhungDung || l == LoaiGiaDo.EkeTuong;

        static int SoPhan(BangGiaDo b, bool dung) => b.Dong.Count(d => LaDung(d.Loai) == dung);

        /// <summary>"Sẽ nạp" của một phần: family HT2 chưa có của vùng thuộc phần đó.</summary>
        static string NapPhan(VungGiaDo v, bool dung)
            => "Sẽ nạp: " + string.Join(", ", Thieu()[v].Where(h => (h.Contains("Khung_Dung") || h.Contains("Eke_Tuong")) == dung));

        static CuaSoGiaDo.CuaSo Mo(VungGiaDo vungMo, bool toi, Dictionary<VungGiaDo, BangGiaDo> bang = null, IEnumerable<LoaiGiaDo> chip = null)
        {
            bang = bang ?? BangMacDinh();
            return CuaSoGiaDo.TaoThu(bang, vungMo, DsGia(bang), Thieu(), "TẦNG 7", toi, chip);
        }

        /// <summary>Đóng cửa sổ thử nếu còn mở (cửa sổ đã tự đóng sau Chạy thì thôi — không gọi Close lần 2).</summary>
        sealed class GiuCuaSo : IDisposable
        {
            public readonly CuaSoGiaDo.CuaSo W;
            bool _daDong;
            public GiuCuaSo(CuaSoGiaDo.CuaSo w) { W = w; w.Closed += (s, e) => _daDong = true; }
            public void Dispose() { if (!_daDong) W.Close(); }
        }

        // ================= a) ảnh + mặc định mỗi vùng =================

        static void CaAnh(SoThu so, string anhDir, bool toi)
        {
            var nhan = toi ? "tối" : "sáng";
            var duoi = toi ? "toi" : "sang";
            try
            {
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngGio, toi)))
                {
                    var w = g.W;
                    w.Show();
                    so.Kiem("3 vùng " + nhan + ": 3 thẻ, bấm được cả thẻ (kể cả dải kéo 44 px)", w.SoThe == 3 && w.BaTheBamDuocCaThe, "thẻ " + w.SoThe);
                    so.Kiem("3 vùng " + nhan + ": tiêu đề phụ", w.TieuDePhu == "Ống gió · ống nước · máng cáp — ngang và đứng", w.TieuDePhu);
                    // anh 23/11: hộp thoại GIỮA màn đang có Revit, co / giãn theo màn (100 % / 150 %) — cửa sổ thử ở màn laptop
                    ChoGiaoDien(w, 300);
                    KiemGiua(so, w, "3 vùng " + nhan + " (ống gió, Ngang)");
                    foreach (var v in BaVung)
                    {
                        w.ChonVungThu(v);
                        var md = DatGiaDo.MacDinhCua(v);
                        int soNgang = SoPhan(md, false), soDung = SoPhan(md, true);
                        so.Kiem("3 vùng " + nhan + " · " + TenVung(v) + ": phần Ngang — chỉ dòng ngang, có Thông số, chip chỉ ở ống nước",
                            w.VungDangChon == v && !w.PhanDung && w.ChayDuoc && w.SoCanSua == 0 && w.SoDong == soNgang && w.HienThongSo
                            && !w.LoaiDongHien.Any(LaDung) && w.HienChip == (v == VungGiaDo.OngNuoc),
                            w.VungDangChon + " · " + w.SoDong + "/" + soNgang + " dòng · chip " + w.HienChip + " · " + w.CamXuc + " / " + w.VanDeChu);
                        so.Kiem("3 vùng " + nhan + " · " + TenVung(v) + ": 'Sẽ nạp' phần Ngang", w.ChuNap == NapPhan(v, false), w.ChuNap + " ≠? " + NapPhan(v, false));
                        so.Kiem("3 vùng " + nhan + " · " + TenVung(v) + ": ảnh minh hoạ thông số (gói icon anh duyệt 23/11)", w.CoMinhHoa, "");
                        Chup(w, anhDir, "gia_do_3vung_" + TenVung(v) + "_" + duoi);
                        // phần Đứng: chỉ dòng Ống đứng + Ê ke tường, ẩn Thông số, "Sẽ nạp" khung + ê ke, chạy được
                        double topTruoc = w.Top;
                        w.ChonPhanThu(true);
                        so.Kiem("3 vùng " + nhan + " · " + TenVung(v) + ": phần Đứng — chỉ khung + ê ke, ẩn Thông số",
                            w.PhanDung && w.ChayDuoc && w.SoDong == soDung && w.LoaiDongHien.All(LaDung) && !w.HienThongSo && w.ChuNap == NapPhan(v, true),
                            w.SoDong + "/" + soDung + " dòng · thông số " + w.HienThongSo + " · " + w.ChuNap + " · " + w.CamXuc + " / " + w.VanDeChu);
                        Chup(w, anhDir, "gia_do_3vung_" + TenVung(v) + "_dung_" + duoi);
                        ChoGiaoDien(w, 150);
                        // đã hiện: đổi phần (thấp đi) GIỮ mép trên — không nhảy dưới con trỏ (soát 23/11); vẫn trọn vùng làm việc
                        var vungMh = w.VungManHinh;
                        so.Kiem("3 vùng " + nhan + " · " + TenVung(v) + ": đổi phần giữ mép trên, trọn vùng làm việc",
                            Math.Abs(w.Top - topTruoc) <= 1 && w.Top >= vungMh.Top - 1 && w.Top + w.ActualHeight <= vungMh.Bottom + 1,
                            "top " + topTruoc.ToString("0") + " → " + w.Top.ToString("0") + " · cao " + w.ActualHeight.ToString("0") + " · đáy vùng " + vungMh.Bottom.ToString("0"));
                        w.ChonPhanThu(false);
                    }

                    // chữ chip bật đọc được trên nền thân (nền chip có alpha → trộn với nền cửa sổ)
                    w.ChonVungThu(VungGiaDo.OngNuoc);
                    var yeu = new List<string>();
                    foreach (var l in NhomHe.OngNuoc)
                    {
                        var nut = w.NutChipThu(l);
                        double tp = TuongPhan(Tron(nut.Background, w.Background), nut.Foreground);
                        if (tp < 4.5) yeu.Add(NhomHe.Ten(l) + " " + tp.ToString("0.0"));
                    }
                    so.Kiem("3 vùng " + nhan + ": chữ chip bật đọc được (tương phản ≥ 4,5)", yeu.Count == 0, string.Join(", ", yeu));

                    // màn thật (MaxHeight = vùng làm việc): thân dài hơn màn thì cuộn, nút Chạy vẫn nằm trong cửa sổ
                    ChoGiaoDien(w, 300);
                    so.Kiem("3 vùng " + nhan + ": nút Chạy luôn thấy (thân cuộn khi dài hơn màn)", w.NutChayThayDuoc,
                        "cao " + w.ActualHeight.ToString("0") + " / tối đa " + w.MaxHeight.ToString("0") + (w.ThanCuon ? " · thân đang cuộn" : ""));
                }
                so.Kiem("3 vùng " + nhan + ": đủ ảnh 3 vùng", BaVung.All(v => File.Exists(Path.Combine(anhDir, "gia_do_3vung_" + TenVung(v) + "_" + duoi + ".png"))), anhDir);
            }
            catch (Exception ex) { so.Kiem("3 vùng " + nhan, false, ex.ToString()); }
        }

        // ================= b) chip nhóm hệ =================

        static void CaChip(SoThu so, string anhDir)
        {
            try
            {
                var bang = BangMacDinh();
                bang[VungGiaDo.OngNuoc].Dong.RemoveAll(d => d.Loai == LoaiGiaDo.OngPCCC);   // bảng thiếu dòng PCCC
                int tong = bang[VungGiaDo.OngNuoc].Dong.Count;
                int soChiller = bang[VungGiaDo.OngNuoc].Dong.Count(d => d.Loai == LoaiGiaDo.OngChiller);
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngNuoc, true, bang)))
                {
                    var w = g.W;
                    w.Show();
                    var chuaCoPccc = "Chưa có dòng " + NhomHe.Ten(LoaiGiaDo.OngPCCC);
                    so.Kiem("chip: mọi hệ bật + bảng thiếu PCCC → chặn Chạy", w.ChipBat.Count == 5 && !w.ChayDuoc && w.VanDeChu.Contains(chuaCoPccc),
                        string.Join(",", w.ChipBat) + " / " + w.CamXuc + " / " + w.VanDeChu);

                    w.DatChipThu(LoaiGiaDo.OngPCCC, false);
                    so.Kiem("chip: tắt PCCC → không bắt 'có dòng' PCCC, chạy được", w.ChayDuoc && !w.VanDeChu.Contains(chuaCoPccc) && !w.ChipBat.Contains(LoaiGiaDo.OngPCCC),
                        w.CamXuc + " / " + w.VanDeChu);

                    int truoc = w.SoDong;
                    w.DatChipThu(LoaiGiaDo.OngChiller, false);
                    so.Kiem("chip: tắt nước lạnh / GN → nhóm đó ẩn (dòng vẫn trong bảng), còn nhóm Nhiều ống",
                        w.SoDong == truoc - soChiller && !w.LoaiDongHien.Contains(LoaiGiaDo.OngChiller) && w.SoDongTong == tong
                        && !w.NhomHien.Contains(LoaiGiaDo.OngChiller) && w.NhomHien.Contains(LoaiGiaDo.OngNuocChung),
                        w.SoDong + "/" + w.SoDongTong + " dòng (trước " + truoc + ") · nhóm: " + string.Join(", ", w.NhomHien) + " · " + w.VanDeChu);
                    Chup(w, anhDir, "gia_do_3vung_ong_nuoc_chip_tat_toi");

                    w.DatChipThu(LoaiGiaDo.OngChiller, true);
                    so.Kiem("chip: bật lại → nhóm + dòng hiện lại", w.SoDong == truoc && w.LoaiDongHien.Contains(LoaiGiaDo.OngChiller) && w.NhomHien.Contains(LoaiGiaDo.OngChiller),
                        w.SoDong + " dòng · nhóm: " + string.Join(", ", w.NhomHien));

                    // nhóm vùng ống nước (phần Ngang) = các hệ chip bật (một ống · quang treo) + Nhiều ống — không có nhóm ống gió / máng / phần Đứng
                    var nhomDung = w.ChipBat.Concat(new[] { LoaiGiaDo.OngNuocChung }).ToList();
                    so.Kiem("chip: nhóm = hệ đang bật + Nhiều ống, đúng thứ tự, mỗi nhóm có tiêu đề", w.NhomHien.SequenceEqual(nhomDung)
                        && w.TieuDeNhomHien.SequenceEqual(nhomDung.Select(NhomHe.Ten)) && !w.CoNutThemChung,
                        string.Join(", ", w.NhomHien) + " · tiêu đề: " + string.Join(", ", w.TieuDeNhomHien));

                    // anh 23/11 "bấm chọn các hệ bị lác chậm": bấm chip phản hồi NGAY (chip đổi màu, lưới dựng sau khung vẽ, chỉ ẩn / hiện ô)
                    int truocBam = w.SoDong;
                    var dh = System.Diagnostics.Stopwatch.StartNew();
                    w.BamChipThu(LoaiGiaDo.OngCapNuoc, false);
                    long msBam = dh.ElapsedMilliseconds;
                    bool chipDoiNgay = !w.ChipBat.Contains(LoaiGiaDo.OngCapNuoc) && !w.NutChipThu(LoaiGiaDo.OngCapNuoc).IsChecked.GetValueOrDefault();
                    ChoGiaoDien(w, 250);
                    bool anCap = !w.LoaiDongHien.Contains(LoaiGiaDo.OngCapNuoc) && w.SoDong < truocBam;
                    dh.Restart();
                    w.BamChipThu(LoaiGiaDo.OngCapNuoc, true);
                    long msBam2 = dh.ElapsedMilliseconds;
                    ChoGiaoDien(w, 250);
                    bool hienCap = w.LoaiDongHien.Contains(LoaiGiaDo.OngCapNuoc) && w.SoDong == truocBam;
                    so.Kiem("chip: bấm phản hồi ngay (≤ 40 ms), bảng ẩn / hiện dòng sau khung vẽ", chipDoiNgay && msBam <= 40 && msBam2 <= 40 && anCap && hienCap,
                        "bấm tắt " + msBam + " ms · bật " + msBam2 + " ms · đổi màu ngay " + chipDoiNgay + " · ẩn " + anCap + " · hiện lại " + hienCap);

                    // ít nhất 1 chip: tắt hết theo thứ tự → còn đúng 1, có câu nhắc
                    foreach (var l in NhomHe.OngNuoc) w.DatChipThu(l, false);
                    so.Kiem("chip: không tắt được chip cuối", w.ChipBat.Count == 1 && w.VanDeChu.Contains("ít nhất 1 hệ"),
                        string.Join(", ", w.ChipBat) + " / " + w.VanDeChu);
                }
            }
            catch (Exception ex) { so.Kiem("chip nhóm hệ", false, ex.ToString()); }
        }

        // ================= c) chuyển vùng giữ chữ, ngưỡng khoảng, Chạy ống nước =================

        static void CaChuyenVungChay(SoThu so)
        {
            try
            {
                var md = DatGiaDo.MacDinhCua(VungGiaDo.OngNuoc);
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngNuoc, false)))
                {
                    var w = g.W;
                    w.Show();
                    int i0 = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngChiller);
                    int i1 = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngChiller, i0 + 1);
                    // gõ dở (chưa rời ô) ở ống nước + máng, đi vòng qua các vùng → chữ còn nguyên
                    w.OKhoang(i0).Text = "2.500";
                    w.OThongSo("Dốc tối đa").Text = "2,5";
                    w.OThongSo("Nhiều ống: khe tối đa").Text = "200";
                    w.ChonVungThu(VungGiaDo.MangCap);
                    w.OKhoang(0).Text = "1.200";
                    w.ChonVungThu(VungGiaDo.OngGio);
                    w.ChonVungThu(VungGiaDo.OngNuoc);
                    bool giuNuoc = w.OKhoang(i0).Text == "2.500" && w.OThongSo("Dốc tối đa").Text == "2,5" && w.OThongSo("Nhiều ống: khe tối đa").Text == "200";
                    w.ChonVungThu(VungGiaDo.MangCap);
                    bool giuMang = w.OKhoang(0).Text == "1.200";
                    so.Kiem("chuyển vùng giữ chữ đang sửa (ống nước + máng)", giuNuoc && giuMang,
                        "nước " + w.OKhoang(0).Text + " · máng " + giuMang);

                    // ngưỡng cảnh báo khoảng theo vùng: máng > 3000 vàng; ống nước 4000 không vàng, > 6000 vàng
                    w.OKhoang(0).Text = "3500";
                    bool vangMang = w.VanDeChu.Contains("Khoảng > 3000") && w.ChayDuoc;
                    w.OKhoang(0).Text = "1.200";
                    w.ChonVungThu(VungGiaDo.OngNuoc);
                    var khoang1 = w.OKhoang(i1).Text;
                    w.OKhoang(i1).Text = "4000";
                    bool khongVang = w.SoCanXem == 0 && !w.VanDeChu.Contains("Khoảng >");
                    w.OKhoang(i1).Text = "7000";
                    bool vangNuoc = w.VanDeChu.Contains("Khoảng > 6000") && w.ChayDuoc;
                    w.OKhoang(i1).Text = khoang1;
                    so.Kiem("ngưỡng khoảng theo vùng (máng > 3000, ống nước > 6000)", vangMang && khongVang && vangNuoc,
                        "máng " + vangMang + " · nước 4000 không vàng " + khongVang + " · nước 7000 vàng " + vangNuoc);

                    // tắt PCCC → Chạy: vùng ống nước, nhóm = 4 chip còn bật, bảng ĐỦ dòng (dòng PCCC đang ẩn trả lại nguyên)
                    w.DatChipThu(LoaiGiaDo.OngPCCC, false);
                    w.ChayThu();
                    var kq = w.KetQua;
                    var nhomDung = NhomHe.OngNuoc.Where(l => l != LoaiGiaDo.OngPCCC).ToList();
                    string loi = null;
                    if (kq == null) loi = "không chạy: " + w.VanDeChu;
                    else if (kq.Vung != VungGiaDo.OngNuoc) loi = "vùng " + kq.Vung;
                    else if (!kq.NhomOng.SequenceEqual(nhomDung)) loi = "nhóm " + string.Join(",", kq.NhomOng);
                    else if (!kq.Bang.Dong.Select(d => d.Loai).SequenceEqual(md.Dong.Select(d => d.Loai))) loi = "dòng " + string.Join(",", kq.Bang.Dong.Select(d => d.Loai));
                    else if (Math.Abs(kq.Bang.Dong[i0].KhoangMaxMm - 2500) > 1e-6) loi = "khoảng dòng sửa " + kq.Bang.Dong[i0].KhoangMaxMm;
                    else if (Math.Abs(kq.Bang.DocToiDaPhanTram - 2.5) > 1e-6 || Math.Abs(kq.Bang.NhomKheMaxMm - 200) > 1e-6)
                        loi = "thông số dốc " + kq.Bang.DocToiDaPhanTram + " / khe " + kq.Bang.NhomKheMaxMm;
                    else
                    {
                        // mọi dòng khác (kể cả PCCC đang tắt) y nguyên mặc định
                        var khac = Enumerable.Range(0, md.Dong.Count).Where(i => i != i0 && Xml(kq.Bang.Dong[i]) != Xml(md.Dong[i])).ToList();
                        if (khac.Count > 0) loi = "dòng " + (khac[0] + 1) + " đổi: " + kq.Bang.Dong[khac[0]] + " ≠ " + md.Dong[khac[0]];
                    }
                    so.Kiem("Chạy ống nước → Vung / NhomOng / Bang đúng (dòng PCCC đang tắt giữ nguyên)", loi == null, loi ?? "");
                }
            }
            catch (Exception ex) { so.Kiem("chuyển vùng / chạy ống nước", false, ex.ToString()); }
        }

        // ================= d) Mặc định ống nước, Sẽ nạp theo bảng, Chạy máng =================

        static void CaMacDinhMang(SoThu so)
        {
            try
            {
                var mdNuoc = DatGiaDo.MacDinhCua(VungGiaDo.OngNuoc);
                using (var g = new GiuCuaSo(Mo(VungGiaDo.MangCap, true)))
                {
                    var w = g.W;
                    w.Show();
                    so.Kiem("mở ở vùng máng: không chip, phần Ngang chỉ nạp giá V máng", w.VungDangChon == VungGiaDo.MangCap && !w.HienChip
                        && w.ChuNap == "Sẽ nạp: " + BangGiaDo.HoTrapezeMangCap, w.VungDangChon + " · " + w.ChuNap);

                    // Mặc định (DatGiaDo.MacDinhCua): chỉ các hệ đang hiện; hệ đang tắt giữ nguyên chữ anh đã sửa
                    w.ChonVungThu(VungGiaDo.OngNuoc);
                    int iP = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngPCCC);
                    w.OKhoang(iP).Text = "2950";
                    w.DatChipThu(LoaiGiaDo.OngPCCC, false);
                    int iC = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngChiller);
                    w.OKhoang(iC).Text = "999";
                    w.MacDinhThu();
                    iC = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngChiller);
                    var khoangMd = So(mdNuoc.Dong.First(d => d.Loai == LoaiGiaDo.OngChiller).KhoangMaxMm);
                    bool veMd = w.OKhoang(iC).Text == khoangMd && w.ChayDuoc;
                    w.DatChipThu(LoaiGiaDo.OngPCCC, true);
                    iP = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngPCCC);
                    bool giuPccc = iP >= 0 && w.OKhoang(iP).Text == "2950";
                    so.Kiem("Mặc định ống nước theo MacDinhCua, hệ đang tắt giữ nguyên", veMd && giuPccc && w.SoDong == SoPhan(mdNuoc, false),
                        "nước lạnh " + w.OKhoang(iC).Text + " (mặc định " + khoangMd + ") · PCCC " + (iP >= 0 ? w.OKhoang(iP).Text : "-") + " · " + w.SoDong + " dòng");

                    // "Sẽ nạp" theo bảng vùng: Nhiều ống đổi sang giá của dự án → chỉ còn nạp quang treo
                    var chung = Enumerable.Range(0, w.SoDong).Where(i => w.LoaiDongHien[i] == LoaiGiaDo.OngNuocChung).ToList();
                    foreach (var i in chung) w.OGia(i).Text = GiaDuAn;
                    so.Kiem("'Sẽ nạp' theo bảng vùng đang chọn (phần Ngang)", chung.Count > 0 && w.ChuNap == "Sẽ nạp: " + BangGiaDo.HoTreoOngNuoc, w.ChuNap);

                    // Chạy máng: vùng máng, không nhóm ống, bảng máng (khoảng đã sửa)
                    w.ChonVungThu(VungGiaDo.MangCap);
                    w.OKhoang(0).Text = "1.400";
                    w.ChayThu();
                    var kq = w.KetQua;
                    so.Kiem("Chạy máng → Vung MangCap, bảng máng", kq != null && kq.Vung == VungGiaDo.MangCap && kq.NhomOng.Count == 0
                        && kq.Bang.Dong.Count == DatGiaDo.MacDinhCua(VungGiaDo.MangCap).Dong.Count
                        && kq.Bang.Dong.All(d => d.Loai == LoaiGiaDo.MangCap || d.Loai == LoaiGiaDo.KhungDung || d.Loai == LoaiGiaDo.EkeTuong)
                        && Math.Abs(kq.Bang.Dong[0].KhoangMaxMm - 1400) < 1e-6,
                        kq == null ? w.VanDeChu : kq.Vung + " · " + string.Join(" ; ", kq.Bang.Dong.Select(d => d.ToString())));
                }
            }
            catch (Exception ex) { so.Kiem("mặc định / máng", false, ex.ToString()); }
        }

        // ================= d2) cột Vật liệu (ống nước) + ô Ty M6–M16 (luật anh 22/11 19:30) =================

        static void CaVatLieuTy(SoThu so, string anhDir)
        {
            try
            {
                var cacTy = TyGiaDo.CacCo.Select(TyGiaDo.Ten).ToList();
                // anh 23/11 "vật liệu bỏ — vô nghĩa": không vùng nào có cột Vật liệu; bảng đã lưu có dòng vật liệu (PPR…) → bỏ khỏi bảng khi Chạy
                var bangVl = BangMacDinh();
                var dongPpr = new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 99999, Gia = BangGiaDo.HoTreoOngNuoc + " : Chuan", KhoangMaxMm = 800, DkTyMm = 8, VatLieu = "PPR" };
                bangVl[VungGiaDo.OngNuoc].Dong.Insert(0, dongPpr);
                int soNuoc = bangVl[VungGiaDo.OngNuoc].Dong.Count;
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngNuoc, false, bangVl)))
                {
                    var w = g.W;
                    w.Show();
                    var tyLech = new List<string>();
                    foreach (var v in BaVung)
                    {
                        w.ChonVungThu(v);
                        for (int i = 0; i < w.SoDong; i++)
                            if (!w.CacTyTrongO(i).SequenceEqual(cacTy)) { tyLech.Add(TenVung(v) + " dòng " + (i + 1) + ": " + string.Join(",", w.CacTyTrongO(i))); break; }
                        // mỗi dòng chỉ còn ô chọn Giá + Ty (không ô Loại, không cột Vật liệu)
                        var thua = Enumerable.Range(0, w.SoDong).Where(i => w.SoOChon(i) != 2).ToList();
                        if (thua.Count > 0) tyLech.Add(TenVung(v) + " dòng " + (thua[0] + 1) + " có " + w.SoOChon(thua[0]) + " ô chọn");
                    }
                    w.ChonVungThu(VungGiaDo.OngNuoc);
                    bool boDong = w.SoDongTong == soNuoc - 1;
                    so.Kiem("không ô Loại / cột Vật liệu (mỗi dòng 2 ô chọn); dòng vật liệu bảng cũ bỏ; ô Ty mọi vùng = M6, M8, M10, M12, M16", tyLech.Count == 0 && boDong,
                        "bỏ dòng PPR " + boDong + " (" + w.SoDongTong + "/" + soNuoc + ")" + (tyLech.Count == 0 ? "" : " · " + string.Join(" | ", tyLech)));
                    Chup(w, anhDir, "gia_do_vat_lieu_ty");
                    w.ChayThu();
                    var kq = w.KetQua;
                    so.Kiem("Chạy ống nước: bảng ghi lại không còn dòng vật liệu", kq != null && kq.Bang.Dong.Count == soNuoc - 1 && kq.Bang.Dong.All(d => string.IsNullOrEmpty(d.VatLieu))
                        && kq.Phan == PhanGiaDo.Ngang, kq == null ? "không chạy: " + w.VanDeChu : kq.Bang.Dong.Count + " dòng · phần " + kq.Phan);
                }

                // Chạy ở phần Đứng: KetQua.Phan = Đứng, bảng ĐỦ dòng (dòng ngang ẩn giữ nguyên); thông số sai ở phần Ngang không chặn phần Đứng
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngGio, false)))
                {
                    var w = g.W;
                    w.Show();
                    w.OThongSo("Làm tròn ty").Text = "abc";
                    bool chanNgang = !w.ChayDuoc;
                    w.ChonPhanThu(true);
                    bool duocDung = w.ChayDuoc;
                    w.ChayThu();
                    var kq = w.KetQua;
                    var md = DatGiaDo.MacDinhCua(VungGiaDo.OngGio);
                    so.Kiem("Chạy phần Đứng: Phan = Đứng, bảng đủ dòng, thông số sai (ẩn) không chặn + giữ số gốc", chanNgang && duocDung && kq != null && kq.Phan == PhanGiaDo.Dung
                        && kq.Bang.Dong.Count == md.Dong.Count && Math.Abs(kq.Bang.TyLamTronMm - md.TyLamTronMm) < 1e-6,
                        "Ngang chặn " + chanNgang + " · Đứng chạy " + duocDung + " · " + (kq == null ? w.VanDeChu : kq.Phan + " · " + kq.Bang.Dong.Count + " dòng · làm tròn ty " + kq.Bang.TyLamTronMm));
                }

                // bảng đã lưu có ty M20 (trước luật 22/11 19:30): ô Ty GIỮ M20 (thêm vào danh sách), vàng — vẫn chạy được, không tự đổi
                var bang = BangMacDinh();
                var dong20 = bang[VungGiaDo.OngNuoc].Dong.First(d => d.Loai == LoaiGiaDo.OngChiller && d.TuMm >= 100);
                dong20.DkTyMm = 20;
                int i20 = bang[VungGiaDo.OngNuoc].Dong.IndexOf(dong20);
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngNuoc, false, bang)))
                {
                    var w = g.W;
                    w.Show();
                    bool giu = Equals(w.OTy(i20).SelectedItem, "M20") && w.CacTyTrongO(i20).SequenceEqual(cacTy.Concat(new[] { "M20" }));
                    bool vang = w.ChayDuoc && w.SoCanXem >= 1 && w.VanDeChu.Contains("ty M20 ngoài M6–M16");
                    w.ChayThu();
                    var kq = w.KetQua;
                    bool khongDoi = kq != null && Math.Abs(kq.Bang.Dong[i20].DkTyMm - 20) < 1e-6;
                    so.Kiem("bảng cũ ty M20: ô Ty giữ M20, vàng (vẫn chạy), kết quả giữ 20", giu && vang && khongDoi,
                        "giữ " + giu + " (" + string.Join(",", w.CacTyTrongO(i20)) + ") · vàng " + vang + " · kết quả " + (kq == null ? "không chạy" : kq.Bang.Dong[i20].DkTyMm.ToString()));
                }
            }
            catch (Exception ex) { so.Kiem("vật liệu / ty", false, ex.ToString()); }
        }

        // ================= e) vùng ống gió y hệt hộp cũ =================

        static void CaOngGioNhuCu(SoThu so)
        {
            try
            {
                // so hộp cũ trên đúng 4 dòng ống gió NGANG của hộp cũ (dòng "Ống đứng" có sau, hộp cũ chưa có) — cùng bảng cho cả 2 hộp
                var bang = BangMacDinh();
                bang[VungGiaDo.OngGio].Dong.RemoveAll(d => d.Loai == LoaiGiaDo.KhungDung || d.Loai == LoaiGiaDo.EkeTuong);
                var bangCu = BangGiaDo.MacDinh();
                bangCu.Dong.RemoveAll(d => d.Loai == LoaiGiaDo.KhungDung || d.Loai == LoaiGiaDo.EkeTuong);
                var ds = DsGia(bang);
                var th = Thieu();
                using (var gCu = new GiuCuaSo((CuaSoGiaDo.CuaSo)CuaSoGiaDo.TaoThu(bangCu, ds[VungGiaDo.OngGio], th[VungGiaDo.OngGio], "TẦNG 7", true)))
                using (var gMoi = new GiuCuaSo(CuaSoGiaDo.TaoThu(bang, VungGiaDo.OngGio, ds, th, "TẦNG 7", true)))
                {
                    var cu = gCu.W;
                    var moi = gMoi.W;
                    cu.Show();
                    moi.Show();
                    // nhãn thông số + câu trạng thái của hộp thoại 22/11 (trước "các hệ") — ghi cứng để bắt lệch so với hộp cũ thật
                    var nhanCu = new[] { "Cách phụ kiện", "Né mối bích", "Tim ty cách mép ống", "Ty cách đầu thanh", "Ty dài nhất (dò sàn)", "Ty mặc định",
                                         "Làm tròn ty", "2 lớp: khe đứng tối đa", "2 lớp: chồng tối thiểu", "2 lớp: mép lệch tối đa" };
                    so.Kiem("ống gió: mở giống hộp cũ (trạng thái, câu báo, thông số); hộp cũ không thẻ vùng",
                        cu.SoThe == 0 && moi.SoThe == 3 && cu.CamXuc == moi.CamXuc && moi.CamXuc == "Bảng ổn — sẵn sàng đặt giá" && cu.VanDeChu == moi.VanDeChu
                        && cu.SoDong == moi.SoDong && cu.ChayDuoc == moi.ChayDuoc && moi.NhanThongSo.SequenceEqual(nhanCu) && cu.NhanThongSo.SequenceEqual(nhanCu)
                        && cu.ChuNap == moi.ChuNap,
                        cu.CamXuc + " | " + moi.CamXuc + " · " + string.Join(",", moi.NhanThongSo));

                    foreach (var w in new[] { cu, moi })
                    {
                        w.OKhoang(0).Text = "abc";
                        w.ODen(0).Text = "2000";
                        w.ChayThu();
                    }
                    // bảng chia nhóm (anh 23/11): câu báo mang tên nhóm, dòng đánh số trong nhóm
                    const string cauLoiCu = "Ống chữ nhật · dòng 1: Khoảng phải là số · Ống chữ nhật · dòng 1 và 2: cỡ chồng nhau";
                    so.Kiem("ống gió: gõ sai → cùng câu báo hộp cũ, khoá Chạy, không đóng",
                        cu.VanDeChu == moi.VanDeChu && moi.VanDeChu == cauLoiCu && cu.CamXuc == moi.CamXuc && moi.CamXuc == "Bảng còn 2 chỗ cần sửa"
                        && !cu.ChayDuoc && !moi.ChayDuoc && cu.KetQua == null && moi.KetQua == null && moi.IsVisible,
                        cu.VanDeChu + " ≠? " + moi.VanDeChu + " (hộp cũ: " + cauLoiCu + ")");

                    foreach (var w in new[] { cu, moi })
                    {
                        w.OKhoang(0).Text = "1.500";
                        w.ODen(0).Text = "1500";
                        w.ChonTuChonThu();
                        w.OThongSo("Làm tròn ty").Text = "50";
                        w.OTy(2).SelectedItem = "M12";
                        w.ThemDongThu();
                        w.XoaDongThu(4);
                    }
                    // hộp cũ: thêm dòng cắt dòng 2 lớp ở mốc tạm 1000, xoá dòng mới → lưu ý hở cỡ + câu xoá
                    // cỡ hở là VÀNG từ 23/11 (dòng cảnh báo riêng, trước dòng lưu ý)
                    bool cauGiong = cu.VanDeChu == moi.VanDeChu && moi.VanDeChu == "2 lớp > 1000: chưa có giá | Đã xoá 1 dòng 2 lớp.";
                    foreach (var w in new[] { cu, moi }) w.ChayThu();
                    so.Kiem("ống gió: sửa xong → kết quả Y HỆT hộp cũ (bảng XML, phạm vi), Vung = ống gió",
                        cauGiong && cu.KetQua != null && moi.KetQua != null && Xml(cu.KetQua.Bang) == Xml(moi.KetQua.Bang)
                        && cu.KetQua.CaView == moi.KetQua.CaView && !moi.KetQua.CaView && moi.KetQua.Vung == VungGiaDo.OngGio && moi.KetQua.NhomOng.Count == 0
                        && Math.Abs(moi.KetQua.Bang.TyLamTronMm - 50) < 1e-6 && Math.Abs(moi.KetQua.Bang.Dong[0].KhoangMaxMm - 1500) < 1e-6
                        && moi.KetQua.Bang.Dong.Count == 4 && Math.Abs(moi.KetQua.Bang.Dong[3].DenMm - 1000) < 1e-6 && Math.Abs(moi.KetQua.Bang.Dong[2].DkTyMm - 12) < 1e-6,
                        moi.KetQua == null ? "mới không chạy: " + moi.VanDeChu
                            : "cũ: " + (cu.KetQua == null ? "null" : string.Join(" ; ", cu.KetQua.Bang.Dong)) + " | mới: " + string.Join(" ; ", moi.KetQua.Bang.Dong)
                              + (cauGiong ? "" : " | câu báo khác: " + cu.VanDeChu + " ≠ " + moi.VanDeChu));
                }
            }
            catch (Exception ex) { so.Kiem("ống gió như hộp cũ", false, ex.ToString()); }
        }

        /// <summary>Điểm A (ht2_kien_truc 2.8): dòng loại KHÔNG thuộc vùng không bị ép thành "Ống chữ nhật" — ẩn, trả lại nguyên vị trí khi chạy.</summary>
        static void CaLoaiLa(SoThu so)
        {
            try
            {
                var bangLa = BangGiaDo.MacDinh();
                var la = new DongGiaDo { Loai = LoaiGiaDo.OngPCCC, TuMm = 0, DenMm = 99999, Gia = "Gia PCCC : X", KhoangMaxMm = 2000, DkTyMm = 10 };
                bangLa.Dong.Insert(2, la);
                using (var g = new GiuCuaSo((CuaSoGiaDo.CuaSo)CuaSoGiaDo.TaoThu(bangLa, new List<string>(), new List<string>(), "TẦNG 7", false)))
                {
                    var w = g.W;
                    w.Show();
                    int soMd = BangGiaDo.MacDinh().Dong.Count;
                    bool an = w.SoDong == SoPhan(BangGiaDo.MacDinh(), false) && w.SoDongTong == soMd + 1 && w.ChayDuoc && !w.LoaiDongHien.Contains(LoaiGiaDo.OngPCCC);
                    w.OKhoang(0).Text = "1600";
                    w.ChayThu();
                    var b = w.KetQua?.Bang;
                    so.Kiem("dòng loại lạ: ẩn, trả lại nguyên vị trí (không ép thành Ống chữ nhật)",
                        an && b != null && b.Dong.Count == soMd + 1 && Xml(b.Dong[2]) == Xml(la) && b.Dong.Count(d => d.Loai == LoaiGiaDo.OngGioChuNhat) == 2
                        && Math.Abs(b.Dong[0].KhoangMaxMm - 1600) < 1e-6,
                        "ẩn " + an + " · " + (b == null ? w.VanDeChu : string.Join(" ; ", b.Dong)));
                }
            }
            catch (Exception ex) { so.Kiem("dòng loại lạ", false, ex.ToString()); }
        }

        // ================= g) bảng chia NHÓM (anh 23/11: "ô Loại dư", "chữ Ống đứng sai với máng") =================

        static void CaNhom(SoThu so, string anhDir)
        {
            try
            {
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngGio, false)))
                {
                    var w = g.W;
                    w.Show();
                    // ống gió Ngang: 3 nhóm có tiêu đề + nút Thêm dòng riêng, không nút Thêm dòng chung
                    var ngangGio = new[] { LoaiGiaDo.OngGioChuNhat, LoaiGiaDo.OngGioTron, LoaiGiaDo.OngGio2Lop };
                    so.Kiem("nhóm ống gió Ngang: Ống chữ nhật / Ống tròn / 2 lớp, mỗi nhóm tiêu đề + nút Thêm dòng riêng",
                        w.NhomHien.SequenceEqual(ngangGio) && w.TieuDeNhomHien.SequenceEqual(ngangGio.Select(NhomHe.Ten)) && !w.CoNutThemChung,
                        string.Join(", ", w.TieuDeNhomHien) + " · nút chung " + w.CoNutThemChung);
                    Chup(w, anhDir, "gia_do_nhom_ong_gio");

                    // Thêm dòng nhóm Ống tròn: dòng mới NGAY DƯỚI dòng tròn (không xuống cuối bảng), dòng cũ cắt ở mốc tạm 1000, không chồng cỡ
                    int truoc = w.SoDong;
                    w.ThemDongThu(LoaiGiaDo.OngGioTron);
                    var loai = w.LoaiDongHien;
                    int i0 = loai.IndexOf(LoaiGiaDo.OngGioTron);
                    bool dungCho = w.SoDong == truoc + 1 && loai.Count(l => l == LoaiGiaDo.OngGioTron) == 2 && i0 >= 0 && loai[i0 + 1] == LoaiGiaDo.OngGioTron;
                    bool noiTiep = dungCho && w.ODen(i0).Text == "1000" && w.OTu(i0 + 1).Text == "1000" && w.ODen(i0 + 1).Text == "";
                    so.Kiem("Thêm dòng nhóm Ống tròn: dòng mới ngay dưới dòng tròn, cỡ nối tiếp (1000 → ∞), chạy được",
                        dungCho && noiTiep && w.ChayDuoc && w.VanDeChu.Contains("Đã thêm dòng Ống tròn"),
                        string.Join(",", loai) + " · " + (dungCho ? w.ODen(i0).Text + " | " + w.OTu(i0 + 1).Text : "-") + " · " + w.VanDeChu);

                    // chồng cỡ TRONG nhóm: câu báo mang tên nhóm + số dòng trong nhóm
                    if (dungCho)
                    {
                        w.OTu(i0 + 1).Text = "500";
                        bool chong = !w.ChayDuoc && w.VanDeChu.Contains("Ống tròn · dòng 1 và 2: cỡ chồng nhau");
                        var cau = w.VanDeChu;
                        w.OTu(i0 + 1).Text = "1000";
                        so.Kiem("chồng cỡ báo theo nhóm (\"Ống tròn · dòng 1 và 2: cỡ chồng nhau\")", chong && w.ChayDuoc, cau);
                    }

                    // dòng cuối của nhóm giá ngang: không có nút xoá, gọi xoá cũng không xoá (xoá là cả loại đó không có giá)
                    int i2 = w.LoaiDongHien.IndexOf(LoaiGiaDo.OngGio2Lop);
                    bool anXoa = i2 >= 0 && !w.CoNutXoa(i2);
                    if (i2 >= 0) w.XoaDongThu(i2);
                    so.Kiem("dòng cuối nhóm 2 lớp: không có nút xoá, không xoá được", anXoa && w.LoaiDongHien.Contains(LoaiGiaDo.OngGio2Lop) && w.SoDong == truoc + 1,
                        "nút xoá ẩn " + anXoa + " · " + w.SoDong + " dòng");

                    // Chạy: bảng ghi ra theo nhóm — dòng tròn mới ngay sau dòng tròn cũ
                    w.ChayThu();
                    var b = w.KetQua?.Bang;
                    int iTron = b == null ? -1 : b.Dong.FindIndex(d => d.Loai == LoaiGiaDo.OngGioTron);
                    so.Kiem("Chạy: dòng tròn mới ghi ngay sau dòng tròn cũ (0–1000 · 1000–∞)",
                        iTron >= 0 && iTron + 1 < b.Dong.Count && b.Dong[iTron + 1].Loai == LoaiGiaDo.OngGioTron && Math.Abs(b.Dong[iTron].DenMm - 1000) < 1e-6
                        && Math.Abs(b.Dong[iTron + 1].TuMm - 1000) < 1e-6 && b.Dong[iTron + 1].DenMm >= 99999 - 1e-6,
                        b == null ? "không chạy: " + w.VanDeChu : string.Join(" ; ", b.Dong));
                }

                using (var g = new GiuCuaSo(Mo(VungGiaDo.MangCap, false)))
                {
                    var w = g.W;
                    w.Show();
                    // máng Ngang: MỘT nhóm → không tiêu đề nhóm, không chữ "Loại"; nút Thêm dòng ở tiêu đề bảng; chữ phụ = giá dùng khi nào + cỡ tính theo gì
                    so.Kiem("máng cáp Ngang: một nhóm, không tiêu đề nhóm, nút Thêm dòng ở tiêu đề bảng, chữ phụ nói cỡ = bề rộng máng",
                        w.NhomHien.SequenceEqual(new[] { LoaiGiaDo.MangCap }) && w.TieuDeNhomHien.Count == 0 && w.CoNutThemChung && w.ChuPhuBang.Contains("bề rộng máng"),
                        string.Join(", ", w.NhomHien) + " · tiêu đề " + w.TieuDeNhomHien.Count + " · nút chung " + w.CoNutThemChung + " · " + w.ChuPhuBang);
                    Chup(w, anhDir, "gia_do_nhom_mang_ngang");
                    w.OKhoang(0).Text = "x";
                    var cauMot = w.VanDeChu;
                    w.OKhoang(0).Text = "1500";
                    so.Kiem("máng một nhóm: câu báo \"Dòng 1: …\" (không tên nhóm)", cauMot.StartsWith("Dòng 1: Khoảng phải là số", StringComparison.Ordinal) && w.ChayDuoc, cauMot);

                    // phần Đứng: 2 nhóm "Khung trên sàn" + "Ê ke tường" (bỏ chữ "Ống đứng" — sai với máng)
                    w.ChonPhanThu(true);
                    so.Kiem("máng cáp Đứng: nhóm \"Khung trên sàn\" + \"Ê ke tường\"",
                        w.NhomHien.SequenceEqual(new[] { LoaiGiaDo.KhungDung, LoaiGiaDo.EkeTuong })
                        && w.TieuDeNhomHien.SequenceEqual(new[] { "Khung trên sàn", "Ê ke tường" }) && !w.CoNutThemChung,
                        string.Join(", ", w.TieuDeNhomHien));
                    Chup(w, anhDir, "gia_do_nhom_mang_dung");
                    // khung / ê ke: xoá hết dòng khung được (= không đặt khung), vẫn chạy được
                    for (int lan = 0; lan < 5 && w.LoaiDongHien.Contains(LoaiGiaDo.KhungDung); lan++)
                        w.XoaDongThu(w.LoaiDongHien.IndexOf(LoaiGiaDo.KhungDung));
                    so.Kiem("Đứng: xoá hết dòng Khung trên sàn được, không chặn Chạy (còn Ê ke)",
                        !w.LoaiDongHien.Contains(LoaiGiaDo.KhungDung) && w.NhomHien.Contains(LoaiGiaDo.KhungDung) && w.ChayDuoc,
                        string.Join(",", w.LoaiDongHien) + " · " + w.CamXuc + " / " + w.VanDeChu);
                    // nhóm trống: Thêm dòng → dòng đầu mặc định của loại đó, về đúng nhóm (đầu phần Đứng)
                    w.ThemDongThu(LoaiGiaDo.KhungDung);
                    var md = DatGiaDo.MacDinhCua(VungGiaDo.MangCap).Dong.First(d => d.Loai == LoaiGiaDo.KhungDung);
                    int ik = w.LoaiDongHien.IndexOf(LoaiGiaDo.KhungDung);
                    so.Kiem("nhóm trống: Thêm dòng → dòng mặc định đầu của nhóm, đứng đầu phần Đứng",
                        ik == 0 && w.OGia(ik).Text == md.Gia && w.ODen(ik).Text == So(md.DenMm) && w.ChayDuoc,
                        string.Join(",", w.LoaiDongHien) + " · " + (ik >= 0 ? w.OGia(ik).Text + " " + w.ODen(ik).Text : "-") + " · " + w.VanDeChu);
                }
            }
            catch (Exception ex) { so.Kiem("bảng chia nhóm", false, ex.ToString()); }
        }

        // ================= f) lưu / đọc theo khoá từng vùng + nhớ vùng / chip =================

        static void CaLuuDoc(SoThu so, Autodesk.Revit.DB.Document doc)
        {
            var cu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
            try
            {
                // thư mục cài đặt TẠM, mới — không đụng bảng / lựa chọn anh đã lưu
                var tam = ThuApp.ThuMucTam("cai_dat_hop_thoai_gia_do");
                Environment.SetEnvironmentVariable("HT2_CAI_DAT", tam);
                so.GhiChu("cài đặt tạm: " + tam);

                var chuaCo = BaVung.Where(v => Xml(DatGiaDo.DocBang(doc, v, out var l0)) != Xml(DatGiaDo.MacDinhCua(v)) || l0 != null).ToList();
                so.Kiem("chưa lưu → mỗi vùng đọc ra mặc định CỦA vùng", chuaCo.Count == 0, string.Join(", ", chuaCo));

                var khoa = BaVung.Select(DatGiaDo.KhoaCua).ToList();
                so.Kiem("mỗi vùng một khoá bảng riêng (ống gió giữ 'BangGiaDo')", khoa.Distinct().Count() == 3 && khoa[0] == DatGiaDo.KhoaBang, string.Join(", ", khoa));

                // bảng qua hộp thoại (Chạy từng vùng) → lưu theo khoá vùng → đọc lại đúng từng vùng, không đè nhau
                var daLuu = new Dictionary<VungGiaDo, BangGiaDo>();
                foreach (var v in BaVung)
                {
                    using (var g = new GiuCuaSo(Mo(v, false)))
                    {
                        var w = g.W;
                        w.OKhoang(0).Text = (1234 + 11 * (int)v).ToString();
                        w.OThongSo("Làm tròn ty").Text = (20 + (int)v).ToString();
                        w.ChayThu();
                        if (w.KetQua == null) { so.Kiem("lưu bảng " + TenVung(v), false, "hộp thoại không chạy: " + w.VanDeChu); continue; }
                        daLuu[v] = w.KetQua.Bang;
                        CaiDat.Luu(DatGiaDo.KhoaCua(w.KetQua.Vung), w.KetQua.Bang, doc, true);
                    }
                }
                var sai = new List<string>();
                foreach (var kv in daLuu)
                {
                    var lai = DatGiaDo.DocBang(doc, kv.Key, out var l);
                    if (l != null || Xml(lai) != Xml(kv.Value)) sai.Add(TenVung(kv.Key) + (l ?? (" khoảng " + lai.Dong[0].KhoangMaxMm + " ty " + lai.TyLamTronMm)));
                }
                so.Kiem("bảng lưu theo khoá từng vùng → đọc lại đúng, không đè nhau", daLuu.Count == 3 && sai.Count == 0, string.Join(" | ", sai));

                // nhớ vùng + chip (cấp người dùng)
                var nho0 = CuaSoGiaDo.DocNho();
                so.Kiem("nhớ: chưa có lần trước → mở vùng lệnh đề nghị", nho0 == null && CuaSoGiaDo.VungMoDau(null, VungGiaDo.MangCap, BaVung) == VungGiaDo.MangCap,
                    nho0 == null ? "" : "đã có " + nho0.Vung);
                var luu = new NhoGiaDo { Vung = VungGiaDo.OngNuoc };
                luu.NhomOng.Add(LoaiGiaDo.OngChiller);
                luu.NhomOng.Add(LoaiGiaDo.OngPCCC);
                CuaSoGiaDo.LuuNho(luu);
                var nho = CuaSoGiaDo.DocNho();
                var vungMo = CuaSoGiaDo.VungMoDau(nho, VungGiaDo.OngGio, BaVung);
                bool dungNho = nho != null && nho.Vung == VungGiaDo.OngNuoc && nho.NhomOng.SequenceEqual(new[] { LoaiGiaDo.OngChiller, LoaiGiaDo.OngPCCC })
                               && vungMo == VungGiaDo.OngNuoc;
                bool dungMo = false;
                if (nho != null)
                    using (var g = new GiuCuaSo(Mo(vungMo, false, null, nho.NhomOng)))
                        dungMo = g.W.VungDangChon == VungGiaDo.OngNuoc && g.W.ChipBat.SequenceEqual(new[] { LoaiGiaDo.OngChiller, LoaiGiaDo.OngPCCC })
                                 && !g.W.LoaiDongHien.Contains(LoaiGiaDo.OngCapNuoc);
                so.Kiem("nhớ: lưu / đọc vùng + chip, hộp thoại mở lại đúng vùng + chip", dungNho && dungMo,
                    nho == null ? "không đọc được" : nho.Vung + " · " + string.Join(",", nho.NhomOng) + " · mở " + vungMo + " · hộp " + dungMo);
            }
            catch (Exception ex) { so.Kiem("lưu / đọc bảng theo vùng", false, ex.ToString()); }
            finally { Environment.SetEnvironmentVariable("HT2_CAI_DAT", cu); }
        }

        // ================= h) tỷ lệ hộp thoại do người dùng chọn (anh 23/11: "tỷ lệ mặc định hoặc tự động … cho cộng đồng") =================

        static void CaTiLeNguoiDung(SoThu so)
        {
            var cu = Environment.GetEnvironmentVariable("HT2_CAI_DAT");
            var tam = Path.Combine(ThuApp.GocTam, "cai_dat_ti_le_" + DateTime.Now.ToString("HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(tam);
            Environment.SetEnvironmentVariable("HT2_CAI_DAT", tam);
            TiLeGiaoDien.QuenDaDoc();
            try
            {
                so.Kiem("tỷ lệ: mặc định Tự động (chưa có cài đặt)", TiLeGiaoDien.PhanTram == 0, TiLeGiaoDien.PhanTram.ToString());
                using (var g = new GiuCuaSo(Mo(VungGiaDo.OngGio, false)))
                {
                    var w = g.W;
                    w.Show();
                    ChoGiaoDien(w, 300);
                    var vung = w.VungManHinh;
                    double tuDong = HT2.Core.GiaoDien.CoCuaSo.TiLe(vung.Width, vung.Height, w.RongChuan, CuaSoGiaDo.CuaSo.CaoChuan, 0, false);
                    so.Kiem("tỷ lệ Tự động: đúng tỉ lệ theo màn", Math.Abs(w.TiLeManHinh - tuDong) < 1e-6, w.TiLeManHinh.ToString("0.000") + " / " + tuDong.ToString("0.000"));

                    // chọn 125 % khi hộp thoại ĐANG MỞ → áp lại ngay, vẫn trọn vùng làm việc
                    TiLeGiaoDien.Dat(125);
                    ChoGiaoDien(w, 400);
                    double tay = HT2.Core.GiaoDien.CoCuaSo.TiLe(vung.Width, vung.Height, w.RongChuan, CuaSoGiaDo.CuaSo.CaoChuan, 125, false);
                    bool trong = w.Left >= vung.Left - 1 && w.Top >= vung.Top - 1 && w.Left + w.ActualWidth <= vung.Right + 1 && w.Top + w.ActualHeight <= vung.Bottom + 1;
                    so.Kiem("tỷ lệ 125 %: áp ngay cho hộp thoại đang mở, rộng theo tỉ lệ, trọn vùng làm việc",
                        Math.Abs(w.TiLeManHinh - tay) < 1e-6 && Math.Abs(w.ActualWidth - Math.Round(w.RongChuan * tay)) <= 2 && trong,
                        "tỉ lệ " + w.TiLeManHinh.ToString("0.000") + " / " + tay.ToString("0.000") + " · rộng " + w.ActualWidth.ToString("0") + " · " + (trong ? "trong vùng" : "TRÀN vùng"));

                    // Ctrl − (một bước) → mức nhỏ hơn kế tiếp (đúng hàm phím tắt dùng)
                    int buoc = ViTriCuaSo.BuocTiLe(w, -1);
                    TiLeGiaoDien.Dat(buoc);
                    ChoGiaoDien(w, 400);
                    so.Kiem("tỷ lệ Ctrl −: xuống mức kế tiếp", TiLeGiaoDien.PhanTram == buoc && w.TiLeManHinh < tay - 1e-6,
                        "mức " + buoc + " · tỉ lệ " + w.TiLeManHinh.ToString("0.000"));

                    // nhớ cho lần sau (cấp người dùng): đọc lại từ tệp
                    TiLeGiaoDien.QuenDaDoc();
                    so.Kiem("tỷ lệ: nhớ cho lần sau (GiaoDien.xml cấp người dùng)", TiLeGiaoDien.PhanTram == buoc && File.Exists(Path.Combine(tam, TiLeGiaoDien.Khoa + ".xml")),
                        TiLeGiaoDien.PhanTram + " · " + tam);

                    // hộp thoại MỚI mở theo mức đã chọn
                    using (var g2 = new GiuCuaSo(Mo(VungGiaDo.OngNuoc, true)))
                    {
                        g2.W.Show();
                        ChoGiaoDien(g2.W, 300);
                        double moi = HT2.Core.GiaoDien.CoCuaSo.TiLe(vung.Width, vung.Height, g2.W.RongChuan, CuaSoGiaDo.CuaSo.CaoChuan, buoc, false);
                        so.Kiem("tỷ lệ: hộp thoại mở sau dùng mức đã chọn", Math.Abs(g2.W.TiLeManHinh - moi) < 1e-6, g2.W.TiLeManHinh.ToString("0.000") + " / " + moi.ToString("0.000"));
                    }

                    // Ctrl + khi hộp đang bị KẸP cho lọt màn (laptop: chọn 150 % mà hộp Giá đỡ cao 860 chỉ được 1,137): lăn LÊN không hạ mức chung đã
                    // chọn (soát 23/11 #22: trước đây 150 → 125, mọi hộp thoại khác nhỏ lại theo)
                    TiLeGiaoDien.Dat(150);
                    ChoGiaoDien(w, 400);
                    double s150 = w.TiLeManHinh;
                    bool kep = s150 < 1.5 - 0.005;
                    int len = ViTriCuaSo.BuocTiLe(w, +1);
                    TiLeGiaoDien.Dat(len);
                    ChoGiaoDien(w, 400);
                    so.Kiem("tỷ lệ Ctrl + khi hộp bị kẹp cho lọt màn: không hạ mức đã chọn" + (kep ? " (đang kẹp)" : " (màn đủ lớn, không kẹp)"),
                        len >= 150 && TiLeGiaoDien.PhanTram >= 150 && (!kep || TiLeGiaoDien.PhanTram == 150 && Math.Abs(w.TiLeManHinh - s150) < 1e-6),
                        "đặt 150 · tỉ lệ " + s150.ToString("0.000") + " · Ctrl + → " + len + " · mức " + TiLeGiaoDien.PhanTram + " · tỉ lệ sau " + w.TiLeManHinh.ToString("0.000"));

                    // hộp Đổi kiểu / Chia đốt ở tỷ lệ chọn tay lớn (175 %: trần 0,96 × vùng / 720 → ~750 DIP trên mọi màn) + bảng thêm 12 dòng: thân CUỘN,
                    // chân (Cả view / Tự chọn, Huỷ / Chạy) luôn thấy; bảng mặc định 3 dòng thì không cuộn (soát 23/11 #23)
                    TiLeGiaoDien.Dat(175);
                    foreach (int themDong in new[] { 0, 12 })
                    {
                        var wc = new CuaSoChayDoiKieu(new TuyChonDoiKieu { Viec = ViecOngGio.ChiaDot }, 0, "THỬ", null, new List<string> { "Tap_C Flanged", "Tap_TDC Flanged" },
                            new List<string>(), b => "thu_du_an.xml", b => "thu_mac_dinh.xml", BangMau.MauToi);
                        try
                        {
                            ViTriCuaSo.CanGiua(wc, (FrameworkElement)wc.Content, IntPtr.Zero, CuaSoChayDoiKieu.RongThietKe, CuaSoChayDoiKieu.CaoThietKe);
                            for (int i = 0; i < themDong; i++) wc.BangSua.BamThemThu();
                            wc.Show();
                            ChoGiaoDien(wc, 400);
                            bool chanThay = wc.NutChayThayDuoc && wc.CaViewThayDuoc && wc.ActualHeight <= wc.MaxHeight + 1;
                            so.Kiem("hộp Đổi kiểu 175 % + " + (3 + themDong) + " dòng bảng: chân (Cả view, Chạy) luôn thấy, " + (themDong == 0 ? "không cuộn" : "thân cuộn"),
                                chanThay && wc.ThanCuon == (themDong > 0),
                                "Chạy thấy " + wc.NutChayThayDuoc + " · Cả view thấy " + wc.CaViewThayDuoc + " · cao " + wc.ActualHeight.ToString("0") + " / tối đa "
                                + wc.MaxHeight.ToString("0") + " · cuộn " + wc.ThanCuon + " · tỉ lệ " + ViTriCuaSo.LayTiLe(wc).ToString("0.000"));
                        }
                        finally { wc.Close(); }
                    }

                    // Ctrl 0 → về Tự động, hộp thoại đang mở trở lại tỉ lệ theo màn
                    TiLeGiaoDien.Dat(0);
                    ChoGiaoDien(w, 400);
                    so.Kiem("tỷ lệ Ctrl 0: về Tự động, hộp thoại đang mở trở lại tỉ lệ theo màn", TiLeGiaoDien.PhanTram == 0 && Math.Abs(w.TiLeManHinh - tuDong) < 1e-6,
                        w.TiLeManHinh.ToString("0.000") + " / " + tuDong.ToString("0.000"));
                    KiemGiua(so, w, "tỷ lệ sau khi về Tự động");
                }
            }
            catch (Exception ex) { so.Kiem("tỷ lệ hộp thoại người dùng chọn", false, ex.ToString()); }
            finally
            {
                Environment.SetEnvironmentVariable("HT2_CAI_DAT", cu);
                TiLeGiaoDien.QuenDaDoc();
            }
        }

        // ================= tiện ích =================

        static string So(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        static string Xml<T>(T o)
        {
            if (o == null) return "(null)";
            var sb = new StringBuilder();
            using (var w = XmlWriter.Create(sb, new XmlWriterSettings { OmitXmlDeclaration = true }))
                new XmlSerializer(typeof(T)).Serialize(w, o);
            return sb.ToString();
        }

        /// <summary>Hộp thoại nằm GIỮA vùng làm việc của màn đang có Revit (± 2 DIP), trọn trong vùng; tỉ lệ co / giãn trong [0,72; 1,15].</summary>
        static void KiemGiua(SoThu so, CuaSoGiaDo.CuaSo w, string nhan)
        {
            var vung = w.VungManHinh;
            double cx = w.Left + w.ActualWidth / 2, cy = w.Top + w.ActualHeight / 2;
            bool giua = Math.Abs(cx - (vung.Left + vung.Width / 2)) <= 2 && (Math.Abs(cy - (vung.Top + vung.Height / 2)) <= 2 || w.ActualHeight >= vung.Height - 2)
                        && w.Left >= vung.Left - 1 && w.Top >= vung.Top - 1 && w.Left + w.ActualWidth <= vung.Right + 1 && w.Top + w.ActualHeight <= vung.Bottom + 1;
            bool tiLe = w.TiLeManHinh >= HT2.Core.GiaoDien.CoCuaSo.TiLeMin - 1e-9 && w.TiLeManHinh <= HT2.Core.GiaoDien.CoCuaSo.TiLeMax + 1e-9;
            so.Kiem(nhan + ": giữa màn đang có Revit, trọn vùng làm việc, co / giãn theo màn", giua && tiLe,
                "cửa sổ " + w.Left.ToString("0") + "," + w.Top.ToString("0") + " " + w.ActualWidth.ToString("0") + "×" + w.ActualHeight.ToString("0")
                + " · vùng " + vung.Left.ToString("0") + "," + vung.Top.ToString("0") + " " + vung.Width.ToString("0") + "×" + vung.Height.ToString("0")
                + " · tỉ lệ " + w.TiLeManHinh.ToString("0.000"));
        }

        /// <summary>Bơm vòng thông điệp WPF <paramref name="ms"/> ms (hiệu ứng / bố cục chạy xong).</summary>
        static void ChoGiaoDien(Window w, int ms)
        {
            var khung = new System.Windows.Threading.DispatcherFrame();
            var hen = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, w.Dispatcher) { Interval = TimeSpan.FromMilliseconds(ms) };
            hen.Tick += (s, e) => { hen.Stop(); khung.Continue = false; };
            hen.Start();
            System.Windows.Threading.Dispatcher.PushFrame(khung);
        }

        /// <summary>
        /// Ảnh hộp thoại như anh thấy trên màn này (GiaoDien.ChupAnh → &lt;tên&gt;.png); màn nhỏ mà thân đang cuộn thì thêm &lt;tên&gt;_day_du.png
        /// (đầu + thân đầy đủ + chân) để xem cả thiết kế.
        /// </summary>
        static void Chup(CuaSoGiaDo.CuaSo w, string anhDir, string ten)
        {
            GiaoDien.ChupAnh(w, Path.Combine(anhDir, ten + ".png"), 1.5, 700);
            if (w.ThanCuon) ChupDayDu(w, Path.Combine(anhDir, ten + "_day_du.png"));
        }

        /// <summary>Ảnh CẢ hộp thoại (đầu + thân đầy đủ + chân), kể cả phần thân đang cuộn khuất trên màn nhỏ.</summary>
        static void ChupDayDu(CuaSoGiaDo.CuaSo w, string tep)
        {
            w.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            w.UpdateLayout();
            var phan = new[] { w.PhanDau, w.PhanThan, w.PhanChan };
            double rong = phan.Max(p => p.ActualWidth + p.Margin.Left + p.Margin.Right);
            double cao = phan.Sum(p => p.ActualHeight + p.Margin.Top + p.Margin.Bottom);
            const double tiLe = 1.5;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background, null, new Rect(0, 0, rong, cao));
                double y = 0;
                foreach (var p in phan)
                {
                    y += p.Margin.Top;
                    var br = new VisualBrush(p)
                    {
                        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, p.ActualWidth, p.ActualHeight), Stretch = Stretch.None,
                        AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                    };
                    dc.DrawRectangle(br, null, new Rect(p.Margin.Left, y, p.ActualWidth, p.ActualHeight));
                    y += p.ActualHeight + p.Margin.Bottom;
                }
            }
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(rong * tiLe), (int)Math.Ceiling(cao * tiLe), 96 * tiLe, 96 * tiLe, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(tep)) enc.Save(f);
        }

        /// <summary>Màu đặc khi phủ <paramref name="tren"/> (có alpha) lên <paramref name="duoi"/> (đặc).</summary>
        static Brush Tron(Brush tren, Brush duoi)
        {
            if (!(tren is SolidColorBrush a) || !(duoi is SolidColorBrush b)) return null;
            double t = a.Color.A / 255.0 * a.Opacity;
            byte K(byte x, byte y) => (byte)Math.Round(x * t + y * (1 - t));
            return new SolidColorBrush(Color.FromRgb(K(a.Color.R, b.Color.R), K(a.Color.G, b.Color.G), K(a.Color.B, b.Color.B)));
        }

        /// <summary>Tỉ lệ tương phản WCAG giữa nền và chữ (màu đặc); 0 nếu không phải màu đặc.</summary>
        static double TuongPhan(Brush nen, Brush chu)
        {
            if (!(nen is SolidColorBrush a) || !(chu is SolidColorBrush b)) return 0;
            double Kenh(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            double Sang(Color c) => 0.2126 * Kenh(c.R) + 0.7152 * Kenh(c.G) + 0.0722 * Kenh(c.B);
            double l1 = Sang(a.Color), l2 = Sang(b.Color);
            return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
        }
    }
}
