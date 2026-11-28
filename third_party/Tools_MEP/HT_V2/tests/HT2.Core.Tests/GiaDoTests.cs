using System.Linq;
using HT2.Core.Luat;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Rải giá đỡ dọc tuyến — quy cách bản tầng 5 của anh (cách phụ kiện 500, khoảng 1700) + luật 13/11 (né bích 150, ống ngắn).</summary>
    public class GiaDoTests
    {
        static double[] Rai(double dai, params VungCam[] cam) => RaiGiaDo.Rai(dai, new LuatRaiGiaDo(), cam).ViTriMm.Select(x => System.Math.Round(x)).ToArray();

        [Theory]
        [InlineData(5000, new double[] { 500, 2200, 3900, 4500 })]   // khoảng đúng 1700, khoảng cuối ngắn hơn, giá cuối cách phụ kiện 500
        [InlineData(2000, new double[] { 500, 1500 })]
        [InlineData(1400, new double[] { 500, 900 })]
        [InlineData(1200, new double[] { 600 })]                     // chưa đủ chỗ 2 giá (cách nhau ≥ 300) → 1 giá giữa
        [InlineData(800, new double[] { 400 })]                      // ≤ 1000: 1 giá giữa
        [InlineData(400, new double[] { 200 })]
        [InlineData(10000, new double[] { 500, 2200, 3900, 5600, 7300, 9000, 9500 })]
        public void Khong_vung_cam(double dai, double[] mong) => Assert.Equal(mong, Rai(dai));

        [Fact]
        public void Ong_ngan_hon_400_khong_dat()
        {
            var kq = RaiGiaDo.Rai(350, new LuatRaiGiaDo());
            Assert.Empty(kq.ViTriMm);
            Assert.Contains("ống bên đỡ", kq.KhongDat);
        }

        [Fact]
        public void Ne_moi_bich_dich_lui_giu_khoang_khong_vuot()
        {
            // mối bích ở 2200 → vùng cấm 2050–2350: giá dời lùi về 2050, các giá sau tính tiếp từ đó
            Assert.Equal(new double[] { 500, 2050, 3750, 4500 }, Rai(5000, RaiGiaDo.VungMoi(new[] { 2200.0 }, 150).ToArray()));
        }

        [Fact]
        public void Tuyen_nhieu_moi_TDC_moi_gia_nam_giua_2_moi()
        {
            // mối 1110 mỗi đốt (± 150): mọi giá phải ngoài vùng cấm, khoảng ≤ 1700
            var moi = Enumerable.Range(1, 8).Select(i => i * 1110.0).ToArray();
            var cam = RaiGiaDo.VungMoi(moi, 150).ToArray();
            var kq = RaiGiaDo.Rai(9500, new LuatRaiGiaDo(), cam);
            Assert.Null(kq.CanKiem);
            Assert.All(kq.ViTriMm, x => Assert.DoesNotContain(cam, v => x > v.TuMm + 1e-6 && x < v.DenMm - 1e-6));
            for (int i = 1; i < kq.ViTriMm.Count; i++) Assert.InRange(kq.ViTriMm[i] - kq.ViTriMm[i - 1], 300, 1700);
            Assert.InRange(kq.ViTriMm[0], 150, 600);
            Assert.InRange(9500 - kq.ViTriMm.Last(), 150, 600);
        }

        [Fact]
        public void Vung_cam_dai_hon_khoang_toi_da_bao_can_kiem()
        {
            var kq = RaiGiaDo.Rai(6000, new LuatRaiGiaDo(), new[] { new VungCam(1000, 3000) });
            Assert.Equal(new double[] { 500, 1000, 3000, 4700, 5500 }, kq.ViTriMm.Select(x => System.Math.Round(x)).ToArray());
            Assert.NotNull(kq.CanKiem);
        }

        [Fact]
        public void Ong_ngan_1_gia_ne_vung_cam()
        {
            Assert.Equal(new double[] { 300 }, Rai(800, new VungCam(300, 500)));   // hoà → phía thấp
        }

        [Fact]
        public void Cach_toi_thieu_0_khong_treo_va_bao_can_kiem()
        {
            // anh đặt CachGiaToiThieuMm = 0 + vùng cấm phủ cả khoảng sau giá đầu: trước đây vòng lặp không tiến (treo Revit)
            var luat = new LuatRaiGiaDo { CachGiaToiThieuMm = 0 };
            var kq = RaiGiaDo.Rai(6000, luat, new[] { new VungCam(600, 4000) });
            Assert.NotEmpty(kq.ViTriMm);
            Assert.True(kq.ViTriMm.Zip(kq.ViTriMm.Skip(1), (a, b) => b > a).All(x => x));
            Assert.NotNull(kq.CanKiem);
        }

        [Fact]
        public void Gia_dau_bi_day_xa_bao_doan_dau_khong_gia()
        {
            // vùng cấm 100–2500 nuốt cả khung tìm giá đầu → giá đầu ở 2500, đoạn đầu 2500 > 1700 không giá → phải báo
            var kq = RaiGiaDo.Rai(6000, new LuatRaiGiaDo(), new[] { new VungCam(100, 2500) });
            Assert.Equal(2500, System.Math.Round(kq.ViTriMm[0]));
            Assert.NotNull(kq.CanKiem);
        }

        [Theory]
        [InlineData(10, 1073.6, 1070)]   // làm tròn XUỐNG: ty không dài quá chỗ đo
        [InlineData(10, 1070, 1070)]
        [InlineData(50, 1099, 1050)]
        [InlineData(50, 30, 50)]          // ít nhất 1 bước
        [InlineData(0, 1073.6, 1073)]     // bước 0 → 1 mm
        public void Lam_tron_ty_xuong_theo_buoc(double buoc, double ty, double mong)
            => Assert.Equal(mong, new BangGiaDo { TyLamTronMm = buoc }.LamTronTy(ty), 6);

        [Fact]
        public void Hai_lop_thanh_chung_phu_mep_ngoai_ca_2_ong()
        {
            // ống trên 400 (nhỏ), ống dưới 800 (lớn), cùng tim: thanh theo ống lớn = 800 + 2×25 + 2×40, tâm 0
            var t = HaiLop.ThanhChung(0, 200, 0, 400, 25, 40);
            Assert.Equal(0, t.TamMm, 6);
            Assert.Equal(930, t.DaiMm, 6);
            // ống trên 800, ống dưới 400 LỆCH sang phải 300: mép ngoài −400 … +500 → thanh 900 + 130, tâm +50
            var l = HaiLop.ThanhChung(0, 400, 300, 200, 25, 40);
            Assert.Equal(50, l.TamMm, 6);
            Assert.Equal(1030, l.DaiMm, 6);
            // ty (tâm ± (dài/2 − 40)) nằm NGOÀI cả 2 ống
            double tyTrai = l.TamMm - (l.DaiMm / 2 - 40), tyPhai = l.TamMm + (l.DaiMm / 2 - 40);
            Assert.True(tyTrai < -400 && tyPhai > 500);
        }

        [Theory]
        [InlineData(0, 200, 0, 400, 50, true)]      // cùng tim
        [InlineData(0, 200, 640, 400, 50, true)]    // mép cách 40 < 50 → ty vướng
        [InlineData(0, 200, 700, 400, 50, false)]   // mép cách 100 → 2 ống nằm cạnh nhau, giá riêng
        public void Hai_lop_chong_ngang(double u1, double r1, double u2, double r2, double sat, bool mong)
            => Assert.Equal(mong, HaiLop.ChongNgang(u1, r1, u2, r2, sat));

        [Fact]
        public void Hai_lop_doan_chung()
        {
            var c = HaiLop.DoanChung(0, 6000, 1500, 9000, 300);
            Assert.Equal(1500, c.TuMm, 6);
            Assert.Equal(6000, c.DenMm, 6);
            Assert.Null(HaiLop.DoanChung(0, 6000, 5800, 9000, 300));   // chồng 200 < 300
        }

        [Fact]
        public void Bang_mac_dinh_va_thanh_trapeze()
        {
            var b = BangGiaDo.MacDinh();
            Assert.Equal("HT2_GD_Trapeze_Ong_Gio : V40x4", b.DongCho(LoaiGiaDo.OngGioChuNhat, 600).Gia);
            Assert.Equal("HT2_GD_Trapeze_Ong_Gio : V40x4", b.DongCho(LoaiGiaDo.OngGioChuNhat, 1500).Gia);
            Assert.Equal("HT2_GD_Trapeze_Ong_Gio : V50x5", b.DongCho(LoaiGiaDo.OngGioChuNhat, 1600).Gia);
            Assert.Equal("HT2_GD_Dai_Treo_Ong_Gio_Tron : Chuan", b.DongCho(LoaiGiaDo.OngGioTron, 400).Gia);
            Assert.Equal(730, b.DaiThanhMm(600));           // 600 + 2×25 + 2×40 (anh chốt 13/11)
            Assert.Equal(1700, b.LuatRai(b.DongCho(LoaiGiaDo.OngGioChuNhat, 600)).KhoangMaxMm);
        }

        // ---- soát 23/11 #11: khoảng < 2 × cách tối thiểu (thoát nước ≤ DN42 = 500, cách phụ kiện 300) — không báo nhầm "Khoảng giá vượt" ----

        static readonly LuatRaiGiaDo Luat500 = new LuatRaiGiaDo { KhoangMaxMm = 500, CachPhuKienMm = 300 };

        [Theory]
        [InlineData(1650, new double[] { 300, 800, 1300 })]
        [InlineData(1150, new double[] { 300, 800 })]
        [InlineData(2150, new double[] { 300, 800, 1300, 1800 })]
        public void Khoang_500_khong_bao_nham_khoang_vuot(double dai, double[] mong)
        {
            var kq = RaiGiaDo.Rai(dai, Luat500);
            Assert.Equal(mong, kq.ViTriMm.Select(x => System.Math.Round(x)).ToArray());
            Assert.Null(kq.CanKiem);
        }

        [Fact]
        public void Khoang_500_quet_moi_chieu_dai_khong_can_kiem_khoang_deu_khong_vuot()
        {
            for (double L = 401; L <= 6000; L += 5)
            {
                var kq = RaiGiaDo.Rai(L, Luat500);
                Assert.True(kq.CanKiem == null, "L = " + L + ": " + kq.CanKiem);
                var ds = kq.ViTriMm;
                Assert.NotEmpty(ds);
                Assert.True(ds[0] <= 500 + 1e-6 && L - ds[ds.Count - 1] <= 500 + 1e-6, "L = " + L + ": đầu / cuối");
                for (int i = 1; i < ds.Count; i++) Assert.True(ds[i] - ds[i - 1] <= 500 + 1e-6, "L = " + L + ": khoảng " + (ds[i] - ds[i - 1]));
            }
        }

        [Fact]
        public void Khoang_500_van_bao_khoang_vuot_that()
        {
            // vùng cấm 800–1500: giá 800 → 1500 cách 700 > 500 — lỗi thật, vẫn phải báo
            var kq = RaiGiaDo.Rai(3000, Luat500, new[] { new VungCam(800, 1500) });
            Assert.NotNull(kq.CanKiem);
            Assert.StartsWith("Khoảng giá vượt", kq.CanKiem);
        }

        [Fact]
        public void Khoang_500_sua_goc_lui_ne_duoc_vung_cam()
        {
            // trước: kéo giá giữa về 1050 < 800 + 300 → nhảy qua vùng cấm tới 1450 (khoảng 650 vượt); nay bước thường 1300 → lùi né về 1150
            var kq = RaiGiaDo.Rai(1650, Luat500, new[] { new VungCam(1150, 1450) });
            Assert.Equal(new double[] { 300, 800, 1150 }, kq.ViTriMm.Select(x => System.Math.Round(x)).ToArray());
            Assert.Null(kq.CanKiem);
        }

        [Fact]
        public void Khoang_300_doan_cuoi_vuot_bao_dau_cuoi_khong_phai_khoang_vuot()
        {
            // khoảng 300: đoạn cuối 500 > 300 là đáng báo — nhưng đúng lý do (đầu / cuối), không phải "Khoảng giá vượt"
            var kq = RaiGiaDo.Rai(1100, new LuatRaiGiaDo { KhoangMaxMm = 300, CachPhuKienMm = 300 });
            Assert.Equal(new double[] { 300, 600 }, kq.ViTriMm.Select(x => System.Math.Round(x)).ToArray());
            Assert.NotNull(kq.CanKiem);
            Assert.StartsWith("Đầu / cuối tuyến", kq.CanKiem);
        }

        // ---- soát 23/11 #6: vùng cấm chỗ ống xuyên tường ----

        [Fact]
        public void Vung_tuong_vuong_goc()
        {
            // tường 200 cắt vuông góc tại 2200, thanh V40 (bề 40), lề 0 → 2200 ± (100 + 20)
            var v = RaiGiaDo.VungTuong(2200, 200, 1, 0, 465, 40, 0);
            Assert.Equal(2080, v.TuMm, 6);
            Assert.Equal(2320, v.DenMm, 6);
        }

        [Fact]
        public void Vung_tuong_xien_45_rong_hon_theo_nua_thanh()
        {
            double s = System.Math.Sqrt(0.5);
            var v = RaiGiaDo.VungTuong(2200, 200, s, s, 465, 40, 0);
            double r = (100 + 465 * s) / s + 20;   // ≈ 626,4: đầu thanh dài 465 quét qua dải tường xiên
            Assert.Equal(2200 - r, v.TuMm, 6);
            Assert.Equal(2200 + r, v.DenMm, 6);
            Assert.Null(RaiGiaDo.VungTuong(2200, 200, 0.1, 0.995, 465, 40, 0));   // gần song song (< 10°): ống chạy dọc tường, không phải xuyên
        }

        [Fact]
        public void Rai_ne_vung_tuong_khoang_khong_vuot()
        {
            var cam = RaiGiaDo.VungTuong(2200, 200, 1, 0, 465, 40, 30);
            var kq = RaiGiaDo.Rai(6000, new LuatRaiGiaDo(), new[] { cam });
            Assert.Null(kq.CanKiem);
            Assert.All(kq.ViTriMm, x => Assert.False(x > cam.TuMm + 1e-6 && x < cam.DenMm - 1e-6, "giá " + x + " trong tường"));
            for (int i = 1; i < kq.ViTriMm.Count; i++) Assert.InRange(kq.ViTriMm[i] - kq.ViTriMm[i - 1], 300, 1700);
            Assert.True(kq.ViTriMm[0] <= 1700 && 6000 - kq.ViTriMm.Last() <= 1700);
        }

        [Fact]
        public void Vung_tuong_ep_khoang_vuot_bao_ly_do_co_tuong()
        {
            // tường xiên ~11,5° (sin 0,2): vùng cấm ~5,6 m nuốt gần hết tuyến → khoảng vượt, lý do nêu cả tường
            var cam = RaiGiaDo.VungTuong(3000, 200, 0.2, System.Math.Sqrt(1 - 0.04), 465, 40, 30);
            var kq = RaiGiaDo.Rai(6000, new LuatRaiGiaDo(), new[] { cam });
            Assert.NotNull(kq.CanKiem);
            Assert.Contains("tường", kq.CanKiem);
        }

        // ---- soát 23/11 #1: hành lang "giá của chính ống" cho ống / máng nhỏ ----

        [Theory]
        [InlineData(0, 25, true)]        // giá trên trục chính ống
        [InlineData(75, 25, false)]      // PPR DN20 (Ø25) cạnh nhau tâm cách 75 — giá ống bên KHÔNG phải của ống này
        [InlineData(80, 33.7, false)]    // DN25 cạnh PCCC DN25 tâm cách 80
        [InlineData(5, 0, true)]         // Ø không đọc được → hành lang tối thiểu 10
        [InlineData(90, 75, false)]      // 2 máng 75 tâm cách 90
        [InlineData(100, 400, true)]     // ống lớn: như ống gió ±100
        [InlineData(101, 400, false)]
        public void Hanh_lang_hep_ong_nho(double lechMm, double ngoaiMm, bool mong)
            => Assert.Equal(mong, HanhLangGiaDo.Trong(lechMm, HanhLangGiaDo.HepMm(ngoaiMm)));

        [Fact]
        public void Hanh_lang_ong_gio_giu_100()
        {
            Assert.Equal(100, HanhLangGiaDo.RongMm);
            Assert.Equal(100, HanhLangGiaDo.HepMm(1000));
            Assert.Equal(12.5, HanhLangGiaDo.HepMm(25), 9);
            Assert.Equal(10, HanhLangGiaDo.HepMm(0));
        }
    }
}
