using System;
using System.Linq;
using HT2.Core.KetQua;
using Xunit;

namespace HT2.Core.Tests
{
    public class BaoCaoTests
    {
        [Fact]
        public void CanKiem_va_KhongLam_bat_buoc_co_ly_do()
        {
            var bc = new BaoCao("Thử");
            Assert.Throws<ArgumentException>(() => bc.CanKiem("Ống 1", ""));
            Assert.Throws<ArgumentException>(() => bc.KhongLam("Ống 1", "   "));
            Assert.Throws<ArgumentException>(() => bc.KhongCoGiDeLam(null));
        }

        [Fact]
        public void Sua_tu_ket_qua_tach_dong_dung_cho_va_dem_lai()
        {
            // anh 21/11: Chọn → Sửa / Bỏ qua ngay trên bảng kết quả (sau khi báo cáo đã đóng)
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2, 3, 4, 5, 6 });
            bc.Xong("Ống 1", new long[] { 1 });
            var tap = bc.CanKiem("Giữ nguyên 3 cổ lấy gió", "Tap gắn mặt ống", new long[] { 2, 3, 4 });
            bc.DatMaSua(tap, "DoiTap");
            var roi = bc.KhongLam("2 phần tử", "Đổi type làm rời kết nối", new long[] { 5, 6 });
            bc.DongLai();
            Assert.Equal("DoiTap", tap.MaSua);
            Assert.Null(roi.MaSua);
            Assert.Equal(5, bc.SoViecConLai());

            // sửa được 2 / 3 tap: 1 dòng Xong mới + 1 dòng Cần kiểm "Sửa không được", đúng chỗ dòng gốc, không còn mã sửa
            var moi = bc.ApKetQuaSua(tap, new long[] { 2, 4, 99 }, "Đã sửa: đổi type 2 cổ lấy gió", new System.Collections.Generic.Dictionary<long, string> { { 3, "tap rời ống" } });
            Assert.Equal(2, moi.Count);
            Assert.Equal(Muc.Xong, moi[0].Muc);
            Assert.Equal(new long[] { 2, 4 }, moi[0].Ids.ToArray());
            Assert.Equal(Muc.CanKiem, moi[1].Muc);
            Assert.Equal("Sửa không được: tap rời ống", moi[1].LyDo);
            Assert.Null(moi[1].MaSua);
            Assert.Same(moi[0], bc.Dongs[1]);
            Assert.DoesNotContain(tap, bc.Dongs);
            Assert.Equal(3, bc.SoLuong(Muc.Xong));
            Assert.Equal(3, bc.SoViecConLai());
            Assert.Equal(6, bc.SoLuong(Muc.Xong) + bc.SoLuong(Muc.CanKiem) + bc.SoLuong(Muc.KhongLam));

            // bỏ qua: không tính vào "còn N việc"; dòng Xong không bỏ qua được; hoàn lại thì tính lại
            bc.BoQua(roi, true);
            bc.BoQua(moi[0], true);
            Assert.True(roi.DaBoQua);
            Assert.False(moi[0].DaBoQua);
            Assert.Equal(1, bc.SoViecConLai());
            Assert.Equal(1, bc.SoBoQua);
            bc.BoQua(roi, false);
            Assert.Equal(3, bc.SoViecConLai());

            // dòng không còn trong báo cáo: không làm gì
            Assert.Empty(bc.ApKetQuaSua(tap, new long[] { 3 }, "x", null));
        }

        [Fact]
        public void Ghi_lai_ket_cuc_go_id_khoi_dong_cu_va_them_mot_dong()
        {
            var bc = new BaoCao("Chia đốt ống gió");
            bc.DauVao(new long[] { 1, 2, 3, 4 });
            bc.Xong("Chia 1 tuyến", new long[] { 4 });
            bc.KhongLam("Ống 300x250", "Revit báo: tap rời ống", new long[] { 1 });
            bc.KhongLam("2 ống", "Không gắn lại được tap", new long[] { 2, 3 });
            bc.GhiLaiKetCuc(new long[] { 1, 2 }, Muc.KhongLam, "Tuyến", "Tap \"X\" hỏng — chưa chia");
            Assert.DoesNotContain(bc.Dongs, d => d.LyDo == "Revit báo: tap rời ống");                       // dòng hết phần tử → bỏ
            Assert.Equal(new long[] { 3 }, bc.Dongs.Single(d => d.LyDo == "Không gắn lại được tap").Ids);    // dòng còn phần tử khác → giữ phần còn lại
            Assert.Equal(new long[] { 1, 2 }, bc.Dongs.Single(d => d.LyDo == "Tap \"X\" hỏng — chưa chia").Ids);
            Assert.Single(bc.Dongs, d => d.Muc == Muc.Xong);                                                  // dòng Xong không đụng
        }

        [Fact]
        public void Gop_dong_cung_ly_do_mot_dong_tieu_de_theo_phan_tu()
        {
            // anh 21/11: "không cần ghi ID, chỉ vài chữ đúng trọng tâm" → cùng lý do thì một dòng, tiêu đề là phần tử gì (vd "3 côn, 2 cút")
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2, 3, 4, 5, 6, 7 });
            bc.Xong("Đổi 1 ống", new long[] { 1 });
            bc.KhongLam("Côn", "Tap đang lỗi sẵn", new long[] { 2 });
            bc.KhongLam("Cút", "Lệch tâm 50 mm", new long[] { 3 });
            bc.KhongLam("2 phần tử", "Tap đang lỗi sẵn", new long[] { 4, 5 });
            var tap = bc.CanKiem("Giữ nguyên tap", "Tap đang lỗi sẵn", new long[] { 6 });
            bc.DatMaSua(tap, "DoiTap");
            bc.CanKiem("Revit cảnh báo", "ống hơi lệch trục", new long[] { 7 }, chiKhiGiuThayDoi: true);
            bc.CanKiem("Bảng kiểu nối có vấn đề", "Hở 500–601 mm");
            bc.GopDong(d => d.Muc != Muc.Xong && !d.ChiKhiGiuThayDoi, ids => ids.Count + " cái");

            Assert.Equal(6, bc.Dongs.Count);
            Assert.Equal("Đổi 1 ống", bc.Dongs[0].NoiDung);                  // Xong: không lọc → giữ nguyên
            Assert.Equal("3 cái", bc.Dongs[1].NoiDung);                       // gộp ở chỗ dòng đầu
            Assert.Equal(new long[] { 2, 4, 5 }, bc.Dongs[1].Ids.ToArray());
            Assert.Equal("1 cái", bc.Dongs[2].NoiDung);                       // một mình: tiêu đề vẫn tính lại
            Assert.Equal("1 cái", bc.Dongs[3].NoiDung);                       // khác mức (Cần kiểm) + có mã sửa: không gộp, giữ mã
            Assert.Equal("DoiTap", bc.Dongs[3].MaSua);
            Assert.Equal("Revit cảnh báo", bc.Dongs[4].NoiDung);              // bị lọc ra: giữ nguyên
            Assert.Equal("Bảng kiểu nối có vấn đề", bc.Dongs[5].NoiDung);     // dòng chung (không phần tử): giữ nguyên
            Assert.Equal(4, bc.SoLuong(Muc.KhongLam));                         // số đếm theo phần tử không đổi
            Assert.Equal(2, bc.SoLuong(Muc.CanKiem));
        }

        [Fact]
        public void Pham_vi_va_chi_nhat_ky_khong_vao_thong_tin_hien()
        {
            var bc = new BaoCao("Thử");
            bc.PhamVi = "Cả view \"TẦNG 7\" · có phụ kiện";
            bc.GhiChiNhatKy("Bảng kiểu nối: dự án (BangKieuOng@x.xml)");
            Assert.Empty(bc.ThongTin);
            Assert.Single(bc.ChiNhatKy);
            bc.DongLai();
            Assert.Throws<InvalidOperationException>(() => bc.GhiChiNhatKy("muộn"));
        }

        [Fact]
        public void Phan_tu_dau_vao_bi_bo_sot_thanh_dong_loi_tool()
        {
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2, 3 });
            bc.Xong("Ống 1", new long[] { 1 });
            bc.CanKiem("Ống 2", "Thiếu type", new long[] { 2 });
            bc.DongLai();

            var loi = bc.Dongs.Single(d => d.LyDo == BaoCao.LoiToolBoSot);
            Assert.Equal(Muc.KhongLam, loi.Muc);
            Assert.Equal(new long[] { 3 }, loi.Ids.ToArray());
            Assert.Single(bc.LoiTool);
        }

        [Fact]
        public void Bao_cao_rong_khong_ly_do_la_loi_tool()
        {
            var bc = new BaoCao("Thử");
            bc.DongLai();
            Assert.Equal(BaoCao.LoiToolRong, bc.Dongs.Single().LyDo);
            Assert.Single(bc.LoiTool);
        }

        [Fact]
        public void Bao_cao_rong_co_ly_do_thi_hop_le()
        {
            var bc = new BaoCao("Thử");
            bc.KhongCoGiDeLam("Không có ống gió nào trong vùng chọn");
            bc.DongLai();
            Assert.Empty(bc.Dongs);
            Assert.Empty(bc.LoiTool);
            Assert.StartsWith("Không có gì để làm: Không có ống gió nào", bc.TomTat());
        }

        [Fact]
        public void Hoan_tac_bo_dong_Xong_giu_dong_ly_do_va_noi_toi_moi_dau_vao()
        {
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2 });
            bc.Xong("Ống 1", new long[] { 1 });
            bc.KhongLam("Ống 2", "Đang do người khác giữ", new long[] { 2 });
            bc.HoanTacToanBo("Anh bấm Esc");
            bc.DongLai();

            Assert.True(bc.DaHuy);
            Assert.DoesNotContain(bc.Dongs, d => d.Muc == Muc.Xong);
            Assert.Contains(bc.Dongs, d => d.LyDo == "Đang do người khác giữ");
            var hoanTac = bc.Dongs.Single(d => d.NoiDung == BaoCao.DaHoanTac);
            Assert.Equal(new long[] { 1, 2 }, hoanTac.Ids.OrderBy(i => i).ToArray());
            Assert.Empty(bc.LoiTool);
        }

        [Fact]
        public void Dem_theo_phan_tu_dau_vao_moi_phan_tu_mot_muc_nang_nhat()
        {
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2, 3, 4 });
            bc.Xong("Nhóm A", new long[] { 1, 2, 3 });
            bc.Xong("Nhóm B", new long[] { 3, 4 });
            bc.CanKiem("Ống 2 bị Revit cảnh báo", "cảnh báo", new long[] { 2 });
            bc.Xong("Việc chung không có Id");
            Assert.Equal(3, bc.SoLuong(Muc.Xong));       // 1, 3, 4
            Assert.Equal(1, bc.SoLuong(Muc.CanKiem));    // 2 (nặng nhất)
            Assert.Equal(0, bc.SoLuong(Muc.KhongLam));
            Assert.Equal(bc.SoDauVao, bc.SoLuong(Muc.Xong) + bc.SoLuong(Muc.CanKiem) + bc.SoLuong(Muc.KhongLam));
            Assert.Equal(3, bc.SoDong(Muc.Xong));        // số dòng vẫn đếm riêng
        }

        [Fact]
        public void Khong_dang_ky_dau_vao_thi_dem_theo_dong()
        {
            var bc = new BaoCao("Thử");
            bc.Xong("Việc 1");
            bc.Xong("Việc 2", new long[] { 7, 8 });
            Assert.Equal(2, bc.SoLuong(Muc.Xong));
        }

        [Fact]
        public void Lien_quan_va_ghi_chu_chung_dem_rieng()
        {
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1, 2 });
            bc.Xong("Đổi 2 ống", new long[] { 1, 2 });
            bc.CanKiem("3 phụ kiện đang nối", "giữ family cũ", null, new long[] { 10, 11, 12 }, chiKhiGiuThayDoi: true);
            bc.CanKiem("Bảng kiểu ống có vấn đề", "hở 500–601");
            bc.GhiThongTin("Bảng kiểu ống: dự án");
            Assert.Equal(2, bc.SoLuong(Muc.Xong));
            Assert.Equal(0, bc.SoLuong(Muc.CanKiem));
            Assert.Equal(2, bc.SoDongChung(Muc.CanKiem));
            Assert.Equal(3, bc.SoLienQuan);
            Assert.Single(bc.ThongTin);
            bc.ThoiGian = TimeSpan.FromMilliseconds(100);
            Assert.Equal("Xong 2 · Cần kiểm 0 · Không làm được 0 · 2 ghi chú chung cần xem · 3 phần tử liên quan · 0,10 s", bc.TomTat());
        }

        [Fact]
        public void Hoan_tac_bo_dong_chi_dung_khi_giu_thay_doi()
        {
            var bc = new BaoCao("Thử");
            bc.DauVao(new long[] { 1 });
            bc.Xong("Đổi ống 1", new long[] { 1 });
            bc.CanKiem("Revit cảnh báo", "ống lệch", new long[] { 1 }, null, chiKhiGiuThayDoi: true);
            bc.CanKiem("Bảng kiểu ống có vấn đề", "hở 500–601");
            bc.HoanTacToanBo("Anh bấm Esc");
            bc.DongLai();
            Assert.DoesNotContain(bc.Dongs, d => d.NoiDung == "Revit cảnh báo");
            Assert.Contains(bc.Dongs, d => d.NoiDung == "Bảng kiểu ống có vấn đề");
            Assert.Equal(1, bc.SoLuong(Muc.CanKiem));
        }

        [Fact]
        public void Dong_roi_thi_khong_ghi_them()
        {
            var bc = new BaoCao("Thử");
            bc.KhongCoGiDeLam("Không có gì");
            bc.DongLai();
            Assert.Throws<InvalidOperationException>(() => bc.Xong("x"));
        }

        [Fact]
        public void Tom_tat_dung_dau_phay_thap_phan()
        {
            var bc = new BaoCao("Thử");
            bc.Xong("Ống 1", new long[] { 1 });
            bc.ThoiGian = TimeSpan.FromMilliseconds(420);
            Assert.Equal("Xong 1 · Cần kiểm 0 · Không làm được 0 · 0,42 s", bc.TomTat());
        }
    }
}
