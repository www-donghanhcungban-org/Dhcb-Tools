using HT2.Core.HinhHoc;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Soát 23/11 #8: dò ty sát mép dầm lấy cao độ MẶT PHẲNG tam giác tại chỗ ty (mái dốc / dầm kèo xiên), không lấy đỉnh thấp nhất.</summary>
    public class TamGiacTests
    {
        static Diem3 D(double x, double y, double z) => new Diem3(x, y, z);

        [Fact]
        public void Z_mat_phang_tam_giac_doc_tai_cho_hoi()
        {
            // mặt dốc 20 % theo Y: A, B ở 6000, C ở 8000 → tại (7000, 3000) là 6600 (đỉnh thấp nhất 6000 là sai)
            var z = TamGiac3.ZMatPhang(D(0, 0, 6000), D(10000, 0, 6000), D(10000, 10000, 8000), 7000, 3000);
            Assert.NotNull(z);
            Assert.Equal(6600, z.Value, 6);
            Assert.Null(TamGiac3.ZMatPhang(D(0, 0, 0), D(1000, 0, 0), D(2000, 0, 500), 500, 0));   // thẳng hàng trên mặt bằng
        }

        [Fact]
        public void Hai_nua_cung_tam_doc_45_khong_bao_nham_sat_mep()
        {
            // tấm dốc 45° (z = x) chia 2 tam giác theo đường chéo; ty nằm ở nửa T2, cách đường chéo 20 mm → T1 cũng "gần" nhưng cho ĐÚNG cao độ tại ty
            Diem3 a = D(0, 0, 0), b = D(1000, 0, 1000), c = D(1000, 1000, 1000), d = D(0, 1000, 0);
            double lech = 20 / System.Math.Sqrt(2);
            var p = D(500 - lech, 500 + lech, -3000);
            double zThat = p.X;
            var z1 = TamGiac3.ZGan(a, b, c, p, 30, 6000, 0.03);
            var z2 = TamGiac3.ZGan(a, c, d, p, 30, 6000, 0.03);
            Assert.Equal(0, TamGiac3.CachMatBang(a, c, d, p.X, p.Y), 9);
            Assert.Equal(20, TamGiac3.CachMatBang(a, b, c, p.X, p.Y), 6);
            Assert.Equal(zThat, z1.Value, 6);
            Assert.Equal(zThat, z2.Value, 6);
            Assert.False(System.Math.Min(z1.Value, z2.Value) < zThat - 10);   // SatMep: không có mặt nào thấp hơn mặt tại ty quá 10
        }

        [Fact]
        public void San_ngang_va_day_dam_canh_ty_van_bao_sat_mep()
        {
            // sàn đáy 7000 phủ chỗ ty; dầm đáy 6300, mép dầm cách ty 20 mm → mặt thấp nhất gần ty = 6300 (ty cọ cạnh dầm)
            var p = D(500, 500, 3000);
            var san = TamGiac3.ZGan(D(0, 0, 7000), D(2000, 0, 7000), D(0, 2000, 7000), p, 30, 6000, 0.03);
            var dam = TamGiac3.ZGan(D(520, 0, 6300), D(820, 0, 6300), D(520, 2000, 6300), p, 30, 6000, 0.03);
            Assert.Equal(7000, san.Value, 6);
            Assert.Equal(6300, dam.Value, 6);
            Assert.True(System.Math.Min(san.Value, dam.Value) < 7000 - 10);
            // dầm xa hơn 30 mm → không tính
            Assert.Null(TamGiac3.ZGan(D(540, 0, 6300), D(840, 0, 6300), D(540, 2000, 6300), p, 30, 6000, 0.03));
        }

        [Fact]
        public void Dam_xien_dau_thap_duoi_day_ong_van_xet_tai_cho_ty()
        {
            // đáy dầm xiên: một đầu ở 2000 (dưới gốc 3000), tại chỗ ty là 4500 → phải tính (trước: đỉnh thấp nhất 2000 ≤ gốc → bị bỏ)
            var p = D(1000, 500, 3000);
            var z = TamGiac3.ZGan(D(0, 0, 2000), D(2000, 0, 7000), D(0, 1000, 2000), p, 30, 6000, 0.03);
            Assert.NotNull(z);
            Assert.Equal(4500, z.Value, 6);
            Assert.Null(TamGiac3.ZGan(D(0, 0, 2000), D(2000, 0, 7000), D(0, 1000, 2000), D(200, 500, 3000), 30, 6000, 0.03));   // mặt tại ty dưới gốc
        }
    }
}
