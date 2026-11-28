using System.Linq;
using HT2.Core.Luat;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Ca thử lấy từ luật anh chốt (tai_lieu\dac_ta_v1\luat_chia_ong.md, mục Ca thử).</summary>
    public class ChiaDotTests
    {
        static LuatChia L(double lmax = 1110, double t = 0) => new LuatChia { LMaxMm = lmax, BeDayMoiNoiMm = t };

        static double[] Dot(double dai, double lmax = 1110, double t = 0, bool duODau = false, params VungCam[] cam)
            => ChiaDot.Chia(dai, L(lmax, t), cam, duODau).DotMm.Select(d => System.Math.Round(d, 1)).ToArray();

        [Theory]
        [InlineData(5000, new double[] { 1110, 1110, 1110, 1110, 560 })]    // dư 560 ≥ 300 → đốt riêng
        [InlineData(3850, new double[] { 1110, 1110, 1110, 520 })]
        [InlineData(3400, new double[] { 1110, 1110, 590, 590 })]           // dư 70 < 300 → cộng đốt bên, chia đôi
        [InlineData(2400, new double[] { 1110, 645, 645 })]                 // 1110 + 1290 → 1110 + 645 + 645
        [InlineData(2254, new double[] { 1110, 572, 572 })]
        [InlineData(1177, new double[] { 588.5, 588.5 })]
        [InlineData(1120, new double[] { 1120 })]                           // dài hơn L max không quá 10 → không chia
        [InlineData(1115, new double[] { 1115 })]
        [InlineData(1121, new double[] { 560.5, 560.5 })]
        [InlineData(2230, new double[] { 1110, 1120 })]                     // dư 10 dồn đốt cuối
        [InlineData(10600, new double[] { 1110, 1110, 1110, 1110, 1110, 1110, 1110, 1110, 1110, 610 })]
        [InlineData(2545, new double[] { 1110, 1110, 325 })]                // ống đứng: từ dưới lên, dư sát cút trên
        [InlineData(2300, new double[] { 1110, 595, 595 })]                 // ống đứng dư 80: chia đôi, KHÔNG bỏ dư
        public void TDC_1110(double dai, double[] mong) => Assert.Equal(mong, Dot(dai));

        [Theory]
        [InlineData(5000, new double[] { 1180, 1180, 1180, 730, 730 })]     // bích C / V5 1180
        [InlineData(6000, new double[] { 1180, 1180, 1180, 1180, 640, 640 })] // V 2600x600 L6000 (v1 sai: 1110)
        [InlineData(4440, new double[] { 1180, 1180, 1180, 900 })]          // Mr. Vĩnh 500x250
        public void C_V_1180(double dai, double[] mong) => Assert.Equal(mong, Dot(dai, 1180));

        [Fact]
        public void Tam_moi_noi_tinh_tu_dau_chia_va_be_day_bich()
        {
            Assert.Equal(new double[] { 1110, 2220, 2810 }, ChiaDot.Chia(3400, L()).MoiNoiMm.ToArray());
            // đốt không tính bích: 3350 với bích 10 → 3 đốt 1110, tâm mối 1115 / 2235
            var k = ChiaDot.Chia(3350, L(t: 10));
            Assert.Equal(new double[] { 1110, 1110, 1110 }, k.DotMm.Select(d => System.Math.Round(d, 1)).ToArray());
            Assert.Equal(new double[] { 1115, 2235 }, k.MoiNoiMm.Select(d => System.Math.Round(d, 1)).ToArray());
            Assert.Equal(new double[] { 1110, 1110, 575, 575 }, Dot(3400, t: 10));
        }

        [Fact]
        public void Du_o_dau_khi_noi_tiep_dot_truoc() => Assert.Equal(new double[] { 880, 1110, 1110, 1110, 1110 }, Dot(5320, duODau: true));

        [Fact]
        public void Ne_tap_dua_du_len_truoc()
        {
            Assert.Equal(new double[] { 620, 1110 }, Dot(1730, cam: new VungCam(1050, 1150)));
            Assert.Equal(new double[] { 320, 1110 }, Dot(1430, cam: new VungCam(1080, 1140)));
            // n ≥ 2: dư đặt ngay TRƯỚC đốt cuối (như v1 SplitLens), không phải về đầu tuyến
            var k = ChiaDot.Chia(2840, L(), new[] { new VungCam(2170, 2270) });
            Assert.Equal(new double[] { 1110, 620, 1110 }, k.DotMm.ToArray());
            Assert.Equal(CachChia.DuLenTruoc, k.Cach);
            Assert.Null(k.CanKiem);
        }

        [Fact]
        public void Moi_chia_doi_trung_tap_doi_moi_it_nhat_khong_bao()
        {
            // Revit: mặt bích không đặt được trên thân tap (giữ 680 + 680 thì Revit báo tap rời ống, cả tuyến không chia — TTXN 21/11)
            // → dời mối ra mép vùng tap, lệch chuẩn ít nhất: 640 + 720; đốt vẫn đúng luật nên không báo cần kiểm (anh 21/11)
            var k = ChiaDot.Chia(1360, L(), new[] { new VungCam(640, 720) });
            Assert.Equal(new double[] { 640, 720 }, k.DotMm.ToArray());
            Assert.Equal(CachChia.DoiMoi, k.Cach);
            Assert.Null(k.CanKiem);
        }

        [Fact]
        public void Doi_moi_ne_tap_giu_dot_du_dai_va_dot_trong_gioi_han()
        {
            // 3330 = 3 đốt đủ; tap che mối chuẩn 1110 / 2220 và các chỗ chia đều (832,5 · 1332) → dời mối: mọi đốt trong [300, 1120], không mối nào trúng tap
            var cam = new[] { new VungCam(1080, 1140), new VungCam(800, 870), new VungCam(2190, 2250), new VungCam(1300, 1360) };
            var k = ChiaDot.Chia(3330, L(), cam);
            Assert.Equal(CachChia.DoiMoi, k.Cach);
            Assert.All(k.DotMm, d => Assert.InRange(d, 300, 1120));
            Assert.Equal(3330, k.DotMm.Sum(), 6);
            Assert.DoesNotContain(k.MoiNoiMm, m => cam.Any(v => v.Cham(m, 0)));
        }

        [Fact]
        public void Tap_rong_cho_dot_ngan_hon_L_nho_nhat_va_bao()
        {
            // tap che 250–950 của ống 1200: đốt ≥ 300 không né được → cho đốt ngắn (≥ 100) thay vì để nguyên ống dài hơn L max, báo cần kiểm
            var k = ChiaDot.Chia(1200, L(), new[] { new VungCam(250, 950) });
            Assert.Equal(new double[] { 250, 950 }, k.DotMm.ToArray());   // mối đặt sát mép vùng cấm (mép không tính là trúng)
            Assert.Equal(CachChia.DoiMoi, k.Cach);
            Assert.Equal(ChiaDot.CAN_KIEM_DOT_NGAN, k.CanKiem);
        }

        [Fact]
        public void Tap_kin_ong_khong_chia_va_bao_chia_tay()
        {
            // tap chiếm gần hết ống: mọi chỗ đặt mối đều trúng hoặc đốt < 100 → KHÔNG chia (chia trúng tap thì Revit bỏ cả tuyến)
            var k = ChiaDot.Chia(1200, L(), new[] { new VungCam(50, 1150) });
            Assert.Equal(CachChia.KhongChia, k.Cach);
            Assert.Equal(0, k.SoMoi);
            Assert.Equal(ChiaDot.CAN_KIEM_TRUNG_TAP, k.CanKiem);
        }

        [Fact]
        public void Chia_doi_ne_tap_o_moi_khac_bang_cach_dua_nhom_doi_len_truoc()
        {
            // 3400 → 1110, 1110, 590, 590: tap ở 1110 (mối đốt đủ) → đưa cặp 590 lên trước (lùi dần tới khi né được), vẫn giữ chia đôi
            var k = ChiaDot.Chia(3400, L(), new[] { new VungCam(1080, 1140) });
            Assert.Equal(new double[] { 590, 590, 1110, 1110 }, k.DotMm.ToArray());
            Assert.Null(k.CanKiem);
        }

        [Fact]
        public void Gop_moi_cu_giu_moi_gan_cho_ke_hoach_nhat()
        {
            // 2000 TDC có sẵn mối ở 200 / 1100 (đốt 200 < 300) → kế hoạch 1 mối ở 1110: giữ mối 1100 (dời 10), bỏ mối 200
            Assert.Equal(new[] { 0 }, ChiaDot.ChonMoiBo(new double[] { 200, 1100 }, new double[] { 1110 }).ToArray());
            // 4 mối cũ, cần 2: giữ 1000 + 2000 (dời 110 + 220), bỏ 500 / 1500
            Assert.Equal(new[] { 0, 2 }, ChiaDot.ChonMoiBo(new double[] { 500, 1000, 1500, 2000 }, new double[] { 1110, 2220 }).ToArray());
            // không cần mối nào → bỏ hết; đủ / thiếu mối → không bỏ
            Assert.Equal(new[] { 0, 1 }, ChiaDot.ChonMoiBo(new double[] { 400, 800 }, new double[0]).ToArray());
            Assert.Empty(ChiaDot.ChonMoiBo(new double[] { 1110 }, new double[] { 1110, 2220 }));
        }

        [Fact]
        public void Moi_co_san_giu_khi_dung_luat()
        {
            var c = L(1180);
            Assert.True(ChiaDot.DotCoSanHopLe(new double[] { 1110, 1110 }, new double[] { 1110 }, c, null, out _));
            Assert.False(ChiaDot.DotCoSanHopLe(new double[] { 1300, 900 }, new double[] { 1300 }, c, null, out var ly1));
            Assert.Equal("Đốt 1300 > 1180", ly1);
            Assert.False(ChiaDot.DotCoSanHopLe(new double[] { 1110, 200 }, new double[] { 1110 }, c, null, out var ly2));
            Assert.Equal("Đốt 200 < 300", ly2);
            Assert.False(ChiaDot.DotCoSanHopLe(new double[] { 1000, 1000 }, new double[] { 1000 }, c, new[] { new VungCam(980, 1020) }, out var ly3));
            Assert.Equal("Mối nối trúng tap", ly3);
        }
    }
}
