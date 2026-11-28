using System.Collections.Generic;
using System.Linq;
using HT2.Core.KhoiLuong;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Chia bản xuất KL ra nhiều sheet theo số NHÓM GỘP (TỔNG DỰ ÁN chỉ cộng bảng gộp tới hàng 400 = 396 nhóm).</summary>
    public class ChiaSheetKLTests
    {
        static DongKL T(double d, double e, double j) => new DongKL { Ma = "T", D = d, E = e, J = j };

        static MucKL Muc(string ten, params DongKL[] dong)
        {
            var m = new MucKL { Ten = ten };
            m.Dong.AddRange(dong);
            return m;
        }

        static string Ve(List<List<HangXuatKL>> s) => string.Join(" || ", s.Select(x => string.Join(", ", x.Select(h => h.LaTieuDe ? "[" + h.TieuDe + "]" : h.Dong.MoTa))));

        [Fact]
        public void Du_cho_thi_mot_sheet_giu_thu_tu()
        {
            var s = ChiaSheetKL.Chia(new[] { Muc("A", T(500, 300, 1110), T(500, 300, 1110)), Muc("B", T(400, 300, 900)) });
            Assert.Single(s);
            Assert.Equal("[A], Ống thẳng 500x300/L1110, Ống thẳng 500x300/L1110, [B], Ống thẳng 400x300/L900", Ve(s));
        }

        [Fact]
        public void Nhom_trung_dem_mot_lan_muc_khong_vua_sang_sheet_moi()
        {
            // A: 2 nhóm; B: 1 nhóm mới + 1 trùng A → 3 nhóm ≤ 3 → chung sheet; C: 2 nhóm mới → sheet 2
            var a = Muc("A", T(500, 300, 1110), T(400, 300, 1110));
            var b = Muc("B", T(400, 300, 1110), T(300, 300, 1110));
            var c = Muc("C", T(200, 200, 1180), T(250, 200, 1180));
            var s = ChiaSheetKL.Chia(new[] { a, b, c }, 3);
            Assert.Equal(2, s.Count);
            Assert.Equal(new[] { "A", "B" }, s[0].Where(h => h.LaTieuDe).Select(h => h.TieuDe));
            Assert.Equal(new[] { "C" }, s[1].Where(h => h.LaTieuDe).Select(h => h.TieuDe));
            Assert.All(s, x => Assert.True(x.Where(h => !h.LaTieuDe).Select(h => ChiaSheetKL.KhoaNhom(h.Dong)).Distinct().Count() <= 3));
        }

        [Fact]
        public void Muc_qua_gioi_han_cat_giua_tieu_de_tiep()
        {
            var m = Muc("SAD 1", T(500, 300, 100), T(500, 300, 200), T(500, 300, 300), T(500, 300, 400), T(500, 300, 500));
            var s = ChiaSheetKL.Chia(new[] { m }, 2);
            Assert.Equal("[SAD 1], Ống thẳng 500x300/L100, Ống thẳng 500x300/L200 || [SAD 1 (tiếp)], Ống thẳng 500x300/L300, Ống thẳng 500x300/L400 || "
                         + "[SAD 1 (tiếp)], Ống thẳng 500x300/L500", Ve(s));
            // không mất / lặp dòng
            Assert.Equal(m.Dong, s.SelectMany(x => x).Where(h => !h.LaTieuDe).Select(h => h.Dong));
        }

        [Fact]
        public void Khoa_nhom_phan_biet_lop_boc()
        {
            var a = T(500, 300, 1110);
            var b = T(500, 300, 1110);
            b.R = "Cách nhiệt 25mm";
            Assert.NotEqual(ChiaSheetKL.KhoaNhom(a), ChiaSheetKL.KhoaNhom(b));
        }
    }
}
