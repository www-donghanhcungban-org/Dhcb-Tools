using HT2.Core.GiaoDien;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Tỷ lệ hộp thoại: Tự động theo màn + người dùng chọn % (anh 23/11 — dùng được trên mọi máy / màn cho cộng đồng).</summary>
    public class CoCuaSoTests
    {
        // vùng làm việc DIP: laptop 2560×1600 @150 % ≈ 1706,7×1018,7; màn 1366×768 @100 % ≈ 1366×728; màn 4K @150 % ≈ 2560×1392
        [Fact]
        public void Tu_dong_hop_thoai_giu_nhu_cu()
        {
            Assert.Equal(CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860), CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860, 0, false));
            Assert.Equal(1.15, CoCuaSo.TiLe(2560, 1392, 1010, 860, 0, false));
            Assert.Equal(0.72, CoCuaSo.TiLe(1280, 720, 1010, 860, 0, false));
        }

        [Fact]
        public void Nguoi_dung_chon_dung_ti_le_nhung_lot_man()
        {
            Assert.Equal(1.0, CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860, 100, false));
            Assert.Equal(0.8, CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860, 80, false));
            // 125 % trên laptop: cao 860 × 1,25 vượt 96 % vùng → co về vừa lọt (0,96 × 1018,7 / 860 = 1,137)
            Assert.Equal(1.137, CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860, 125, false));
            Assert.Equal(1.25, CoCuaSo.TiLe(2560, 1392, 1010, 860, 125, false));
            // không đo được vùng (lỗi Win32): dùng đúng mức chọn
            Assert.Equal(1.25, CoCuaSo.TiLe(0, 0, 1010, 860, 125, false));
            // ngoài khoảng: kẹp 60–200 %
            Assert.Equal(2.0, CoCuaSo.TiLe(0, 0, 1010, 860, 900, false));
        }

        [Fact]
        public void Cua_so_lon_tu_dong_khong_phong_qua_co_thiet_ke_man_nho_thi_co()
        {
            // danh sách bốc KL 1460×940: màn 2K không phóng to (≤ 1), màn 1366×768 co tối thiểu 0,72 cho lọt
            Assert.Equal(1.0, CoCuaSo.TiLe(2560, 1392, 1460, 940, 0, true));
            Assert.Equal(0.72, CoCuaSo.TiLe(1366, 728, 1460, 940, 0, true));
            // bảng kết quả 840×700 trên laptop: giữ cỡ thiết kế
            Assert.Equal(1.0, CoCuaSo.TiLe(1706.7, 1018.7, 840, 700, 0, true));
        }

        [Theory]
        [InlineData(0.8, 1, 90)]
        [InlineData(1.137, 1, 125)]
        [InlineData(1.137, -1, 110)]
        [InlineData(0.8, -1, 80)]      // đã ở mức nhỏ nhất
        [InlineData(1.75, 1, 175)]     // đã ở mức lớn nhất
        [InlineData(1.0, -1, 90)]
        public void Buoc_ctrl_cong_tru(double dangDung, int huong, int mong)
        {
            Assert.Equal(mong, CoCuaSo.Buoc(dangDung, huong));
        }

        [Theory]
        // soát 23/11 #22: hộp bị kẹp cho lọt màn (1366×768 chọn 100 %: hộp Giá đỡ 0,813, Bốc KL 0,743; laptop 150 %: 1,137) — Ctrl + lăn LÊN
        // không được HẠ mức đã chọn (trước đây 100 → 90, 150 → 125 làm mọi hộp thoại khác nhỏ lại)
        [InlineData(0.813, 1, 100, 100)]
        [InlineData(0.743, 1, 100, 100)]
        [InlineData(1.137, 1, 150, 150)]
        [InlineData(1.137, -1, 150, 110)]   // lăn XUỐNG tính từ tỉ lệ đang dùng → đổi thấy ngay
        [InlineData(0.853, 1, 0, 90)]       // Tự động: như cũ
        [InlineData(1.0, 1, 100, 110)]
        [InlineData(1.0, -1, 100, 90)]
        [InlineData(0.6, -1, 60, 60)]       // mức 60 đọc từ GiaoDien.xml: Ctrl − không nâng lên 80
        [InlineData(2.0, 1, 200, 200)]      // mức 200: Ctrl + không hạ xuống 175
        public void Buoc_ctrl_khong_ha_muc_nguoi_dung_da_chon(double dangDung, int huong, int phanTramDat, int mong)
            => Assert.Equal(mong, CoCuaSo.Buoc(dangDung, huong, phanTramDat));

        [Fact]
        public void Nhan_muc()
        {
            Assert.Equal("Tự động", CoCuaSo.Nhan(0));
            Assert.Equal("110 %", CoCuaSo.Nhan(110));
            Assert.Equal(0, CoCuaSo.MucChon[0]);
        }
    }
}
