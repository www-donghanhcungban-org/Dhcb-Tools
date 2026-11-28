using System;
using System.Collections.Generic;
using System.Linq;
using HT2.Core.HinhHoc;
using HT2.Core.KhoiLuong;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>
    /// Bốc KL ống gió (anh 23/11): luật số (làm tròn J, kiểu lệch côn, bán kính cút), diễn giải đúng công thức file KL tổng, và bộ xếp 2 cấp trên
    /// mạng dựng giả có số đo đã biết — mỗi dòng so với số tính tay.
    /// </summary>
    public class KhoiLuongTests
    {
        // ---------------- luật số ----------------

        [Theory]
        [InlineData(1105, 1110)]
        [InlineData(965, 960)]
        [InlineData(925, 920)]
        [InlineData(395, 390)]
        [InlineData(1005, 1000)]
        [InlineData(999.5, 1000)]
        [InlineData(1098, 1100)]
        [InlineData(1104.6, 1110)]
        [InlineData(1104.4, 1100)]
        [InlineData(1175, 1180)]
        [InlineData(1176, 1180)]
        [InlineData(1174, 1170)]
        [InlineData(566, 570)]
        [InlineData(317.2, 320)]
        public void Lam_tron_J_theo_quy_dinh(double vao, double ra)
            => Assert.Equal(ra, LuatKL.LamTronJ(vao, new[] { 1110.0, 1180.0 }));

        [Theory]
        [InlineData(1116, 1110, 1110)]
        [InlineData(1120, 1110, 1110)]
        [InlineData(1121, 1110, 1120)]
        [InlineData(1110, 1110, 1110)]
        [InlineData(1186, 1180, 1180)]
        public void J_dot_trong_10mm_tren_L_max_ghi_L_max(double vao, double lMax, double ra)
            => Assert.Equal(ra, LuatKL.JDot(vao, lMax, new[] { 1110.0, 1180.0 }));

        [Fact]
        public void Ong_bu_45_lam_tron_xuong_chuc()
        {
            // Đơn 17 r163–165: E700, R = H = 300 → s = (700 − 2·300·(1 − cos45)) / sin45 = 741,4 → 740
            Assert.Equal(740, LuatKL.XuongChuc(LuatKL.OngBu45(700, 300)));
        }

        [Theory]
        [InlineData(90, 500)]
        [InlineData(45, 300)]
        [InlineData(30, 750)]
        public void Ban_kinh_tam_cut_tu_dau_noi(double gocDo, double rTam)
        {
            // cút đi +X rồi quay lên +Y một góc gocDo, dựng bằng tiếp tuyến t = R·tan(θ/2)
            double th = gocDo * Math.PI / 180, t = rTam * Math.Tan(th / 2);
            var d1 = new Diem3(1, 0, 0);
            var d2 = new Diem3(Math.Cos(th), Math.Sin(th), 0);
            var vao = new Diem3(0, 0, 0);
            var ra = vao + d1 * t + d2 * t;
            Assert.Equal(rTam, LuatKL.BanKinhTam(vao, -d1, ra, d2), 6);
            Assert.Equal(gocDo, LuatKL.GocUon(d1, d2), 6);
        }

        [Theory]
        // Đơn 21 r9: 1800x1200 → 1600x600 bằng đáy, mặt bằng đối xứng: chỉ 1 phương bằng → "Bằng Đáy" (KHÔNG Đồng Tâm — anh 16/11)
        [InlineData(1800, 1200, 0, 0, 1600, 600, 0, -300, "Bằng Đáy")]
        // Đơn 17 r22: 1550x700 → 1200x400 bằng cạnh phải + bằng đáy
        [InlineData(1550, 700, 0, 0, 1200, 400, 175, -150, "Bằng Cạnh Phải, Bằng Đáy")]
        // Đơn 22 r13: 1500x600 → 1400x500 đồng tâm
        [InlineData(1500, 600, 0, 0, 1400, 500, 0, 0, "Đồng Tâm")]
        // W giữ → chỉ phương đứng
        [InlineData(600, 600, 0, 0, 600, 400, 0, 100, "Bằng Đỉnh")]
        // H giữ → chỉ mặt bằng
        [InlineData(800, 400, 0, 0, 600, 400, -100, 0, "Bằng Cạnh Trái")]
        // đổi cả 2, chỉ mặt bằng bằng
        [InlineData(1000, 500, 0, 0, 800, 400, 100, 0, "Bằng Cạnh Phải")]
        public void Kieu_lech_con_theo_luat_16_11(double w1, double h1, double r1, double u1, double w2, double h2, double r2, double u2, string kieu)
        {
            var len = new Diem3(0, 0, 1);
            var phai = new Diem3(0, -1, 0);   // đi +X, lên +Z → phải là −Y
            var t1 = len * u1 + phai * r1;
            var t2 = new Diem3(400, 0, 0) + len * u2 + phai * r2;
            Assert.Equal(kieu, LuatKL.KieuLech(t1, w1, h1, t2, w2, h2, len, phai, out _));
        }

        [Fact]
        public void Dien_giai_dung_cong_thuc_file_tong()
        {
            Assert.Equal("Ống thẳng 1500x600/L1110", new DongKL { Ma = "T", D = 1500, E = 600, J = 1110 }.MoTa);
            Assert.Equal("Ống thẳng 1900x500/L390 bịt đầu ", new DongKL { Ma = "B", D = 1900, E = 500, J = 390 }.MoTa);
            Assert.Equal("Côn thu 1550x700/1200x400/L400", new DongKL { Ma = "G", D = 1550, E = 700, F = 1200, G = 400, J = 400 }.MoTa);
            Assert.Equal("Chân rẽ 600x750/400x750/L150", new DongKL { Ma = "G1", D = 600, E = 750, F = 400, G = 750, J = 150 }.MoTa);
            Assert.Equal("Côn vuông tròn 400x300/D295 L300", new DongKL { Ma = "G2", D = 400, E = 300, K = 295, J = 300 }.MoTa);
            Assert.Equal("Chân rẽ tròn 500x300/D295 L150", new DongKL { Ma = "G3", D = 500, E = 300, K = 295, J = 150 }.MoTa);
            Assert.Equal("Cút 90 độ 1550x700/R380", new DongKL { Ma = "C", D = 1550, E = 700, K = 380, L = 90 }.MoTa);
            Assert.Equal("Cút 90 độ 800x400/600x300/R200", new DongKL { Ma = "C", D = 800, E = 400, F = 600, G = 300, K = 200, L = 90 }.MoTa);
            Assert.Equal("Zét 600x2300/L950/E460", new DongKL { Ma = "Z", D = 600, E = 2300, J = 950, L = 460 }.MoTa);
            Assert.Equal("Ống gió tròn D295, L100", new DongKL { Ma = "D", K = 295, J = 100 }.MoTa);
            Assert.Equal("Cút tròn 90 độ, D295 R100", new DongKL { Ma = "D1", D = 295, K = 100, L = 90 }.MoTa);
            Assert.Equal("Côn tròn D350/D250, L300", new DongKL { Ma = "D2", K = 350, L = 250, J = 300 }.MoTa);
            Assert.Equal("Zet tròn D350/L740/H450", new DongKL { Ma = "D4", K = 350, J = 740, L = 450 }.MoTa);
            Assert.Equal("Dữ liệu không đúng", new DongKL { Ma = "?" }.MoTa);
        }

        // ---------------- dựng mạng giả ----------------

        sealed class Mang
        {
            long _id = 100;
            public readonly List<NutKL> Nut = new List<NutKL>();

            static Diem3 RongNgang(Diem3 truc) => Math.Abs(truc.Z) > 0.9 ? new Diem3(1, 0, 0) : Diem3.TrucZ.Cross(truc).DonVi();

            public NutKL Ong(Diem3 p0, Diem3 p1, double w, double h, out CongKL c0, out CongKL c1)
            {
                var n = new NutKL { Id = _id++, Loai = LoaiNutKL.Ong, HinhOng = HinhCong.ChuNhat, RongMm = w, CaoMm = h, TenHe = "SAD-01", VietTatHe = "SAD", UniqueId = "u" + _id };
                var a = (p1 - p0).DonVi();
                var wd = RongNgang(a);
                c0 = n.Them(new CongKL { Goc = p0, Huong = -a, TrucRong = wd, Hinh = HinhCong.ChuNhat, RongMm = w, CaoMm = h });
                c1 = n.Them(new CongKL { Goc = p1, Huong = a, TrucRong = wd, Hinh = HinhCong.ChuNhat, RongMm = w, CaoMm = h });
                Nut.Add(n);
                return n;
            }

            public NutKL OngTron(Diem3 p0, Diem3 p1, double d, out CongKL c0, out CongKL c1)
            {
                var n = new NutKL { Id = _id++, Loai = LoaiNutKL.Ong, HinhOng = HinhCong.Tron, DuongKinhMm = d, TenHe = "SAD-01", VietTatHe = "SAD" };
                var a = (p1 - p0).DonVi();
                c0 = n.Them(new CongKL { Goc = p0, Huong = -a, Hinh = HinhCong.Tron, DuongKinhMm = d });
                c1 = n.Them(new CongKL { Goc = p1, Huong = a, Hinh = HinhCong.Tron, DuongKinhMm = d });
                Nut.Add(n);
                return n;
            }

            public NutKL Nut1(LoaiNutKL loai, string ho = null)
            {
                var n = new NutKL { Id = _id++, Loai = loai, Ho = ho, Kieu = "Standard" };
                Nut.Add(n);
                return n;
            }

            /// <summary>Đầu nối của phụ kiện ĐỐI DIỆN đầu ống <paramref name="c"/> (cùng chỗ, ngược hướng, cùng cỡ) + nối luôn.</summary>
            public static CongKL Doi(NutKL pk, CongKL c)
            {
                var k = pk.Them(new CongKL { Goc = c.Goc, Huong = -c.Huong, TrucRong = c.TrucRong, Hinh = c.Hinh, RongMm = c.RongMm, CaoMm = c.CaoMm, DuongKinhMm = c.DuongKinhMm });
                NoiKL.Noi(k, c);
                return k;
            }

            public static CongKL Cong(NutKL n, Diem3 goc, Diem3 huong, double w, double h, Diem3 trucRong)
                => n.Them(new CongKL { Goc = goc, Huong = huong.DonVi(), TrucRong = trucRong, Hinh = HinhCong.ChuNhat, RongMm = w, CaoMm = h });

            public static CongKL CongTron(NutKL n, Diem3 goc, Diem3 huong, double d)
                => n.Them(new CongKL { Goc = goc, Huong = huong.DonVi(), Hinh = HinhCong.Tron, DuongKinhMm = d });

            /// <summary>Tap trên thân ống <paramref name="ong"/> tại <paramref name="mat"/> (điểm trên mặt ống), nhánh theo <paramref name="huong"/>, cổ <paramref name="co"/>.</summary>
            public NutKL Tap(NutKL ong, Diem3 mat, Diem3 huong, double co, double w, double h, Diem3 trucRong, out CongKL nhanh, bool tron = false, double d = 0)
            {
                var t = Nut1(LoaiNutKL.Tap, tron ? "Spud" : "Rectangular Tap");
                var than = ong.Them(new CongKL { Goc = mat, Huong = huong, TrucRong = trucRong, Hinh = tron ? HinhCong.Tron : HinhCong.ChuNhat, RongMm = w, CaoMm = h, DuongKinhMm = d, LaThan = true });
                var vao = t.Them(new CongKL { Goc = mat, Huong = -huong, TrucRong = trucRong, Hinh = than.Hinh, RongMm = w, CaoMm = h, DuongKinhMm = d });
                NoiKL.Noi(vao, than);
                nhanh = t.Them(new CongKL { Goc = mat + huong * co, Huong = huong, TrucRong = trucRong, Hinh = than.Hinh, RongMm = w, CaoMm = h, DuongKinhMm = d });
                return t;
            }
        }

        static Diem3 P(double x, double y, double z) => new Diem3(x, y, z);
        static readonly Diem3 X = new Diem3(1, 0, 0), Y = new Diem3(0, 1, 0), Z = new Diem3(0, 0, 1);

        /// <summary>
        /// AHU → ống A 1000x500 L1110 → bích → ống B → côn 1000x500 → 800x400 bằng đáy L400 → ống C 800x400 L1110 → cút 90 ngang R tâm 600 → ống D
        /// L500 bịt đầu. Nhánh: tap 400x300 cổ 200 trên A → ống 400x300 L1110 → miệng gió; tap 600x300 cổ 150 trên C → ống 600x300 L900 hở; spud Ø250
        /// trên B → ống mềm → miệng gió.
        /// </summary>
        static Mang MangChuan()
        {
            var m = new Mang();
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-01";
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out var a0, out var a1);
            var ca = Mang.Cong(ahu, P(0, 0, 3000), X, 1000, 500, Y);
            NoiKL.Noi(ca, a0);
            var b = m.Ong(P(1110, 0, 3000), P(2220, 0, 3000), 1000, 500, out var b0, out var b1);
            var u = m.Nut1(LoaiNutKL.Bich);
            Mang.Doi(u, a1);
            Mang.Doi(u, b0);
            // côn: vào 1000x500 tâm z 3000 (đáy 2750); ra 800x400 tâm z 2950 (đáy 2750) — bằng đáy, mặt bằng đối xứng
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, b1);
            var conRa = Mang.Cong(con, P(2620, 0, 2950), X, 800, 400, Y);
            var c = m.Ong(P(2620, 0, 2950), P(3730, 0, 2950), 800, 400, out var c0, out var c1);
            NoiKL.Noi(conRa, c0);
            // cút 90 ngang: vào (3730, 0) theo +X, ra theo +Y, R tâm 600 → ra (4330, 600)
            var cut = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut, c1);
            var cutRa = Mang.Cong(cut, P(4330, 600, 2950), Y, 800, 400, -X);
            var d = m.Ong(P(4330, 600, 2950), P(4330, 1100, 2950), 800, 400, out var d0, out var d1);
            NoiKL.Noi(cutRa, d0);
            var nap = m.Nut1(LoaiNutKL.Nap);
            Mang.Doi(nap, d1);
            // nhánh trên A: tap 400x300 (cạnh 400 dọc trục ống chính) cổ 200 → ống E → miệng gió
            m.Tap(a, P(555, -500, 3000), -Y, 200, 400, 300, X, out var tA);
            var e = m.Ong(P(555, -700, 3000), P(555, -1810, 3000), 400, 300, out var e0, out var e1);
            NoiKL.Noi(tA, e0);
            var mg = m.Nut1(LoaiNutKL.MiengGio);
            Mang.Doi(mg, e1);
            // nhánh trên C: tap 600x300 cổ 150 → ống F L900 hở
            m.Tap(c, P(3175, -400, 2950), -Y, 150, 600, 300, X, out var tC);
            var f = m.Ong(P(3175, -550, 2950), P(3175, -1450, 2950), 600, 300, out var f0, out _);
            NoiKL.Noi(tC, f0);
            // spud Ø250 trên B → ống mềm → miệng gió
            m.Tap(b, P(1665, -500, 3000), -Y, 150, 0, 0, X, out var tB, tron: true, d: 250);
            var mem = m.Nut1(LoaiNutKL.OngMem);
            Mang.Doi(mem, tB);
            return m;
        }

        static string[] MoTa(MucKL m) => m.Dong.Select(d => d.MoTa).ToArray();

        [Fact]
        public void Xep_2_cap_truc_chinh_roi_nhanh_lon_truoc_dong_gom_cuoi_muc()
        {
            var kq = XepKL.Chay(MangChuan().Nut);
            var muc = Assert.Single(kq.Muc);
            Assert.Equal("AHU-01_ SAD", muc.Ten);
            Assert.Equal(new[]
            {
                // cấp 1: trục chính từ AHU, lớn → nhỏ
                "Ống thẳng 1000x500/L1110",
                "Ống thẳng 1000x500/L1110",
                "Côn thu 1000x500/800x400/L400",
                "Ống thẳng 800x400/L1110",
                "Cút 90 độ 800x400/R200",
                "Ống thẳng 800x400/L500 bịt đầu ",
                // cấp 2: nhánh LỚN trước — 600x300 (trên C) rồi 400x300 (trên A)
                "Chân rẽ 800x300/600x300/L150",
                "Ống thẳng 600x300/L900",
                "Chân rẽ 600x300/400x300/L200",
                "Ống thẳng 400x300/L1110",
                // dòng gom cuối mục: G3 cùng cỡ
                "Chân rẽ tròn 450x250/D245 L150",
            }, MoTa(muc));
            Assert.Equal(LuatKL.BangDay, muc.Dong[2].T);
            Assert.Equal(Enumerable.Range(1, 11), muc.Dong.Select(x => x.Stt));
            Assert.Equal(new[] { 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 1 }, muc.Dong.Select(x => x.Cap));
            Assert.Equal(1.0, muc.Dong[10].N);
            Assert.True(muc.Dong[10].Gom);
            Assert.All(muc.Dong, x => Assert.Null(x.CanKiem));
            Assert.Equal(3, muc.Khoi.Count);   // trục + 2 khối nhánh có dòng (spud ra ống mềm chỉ gom G3)
            // khối "Trục chính" chỉ gồm dòng trục (soát 23/11 #19: trước đây DongCuoi lấy sau khi đã thêm cả các khối nhánh → bao trọn mạng)
            Assert.Equal(new[] { (0, 5), (6, 7), (8, 9) }, muc.Khoi.Select(k => (k.DongDau, k.DongCuoi)));
        }

        [Fact]
        public void Xep_nhanh_doc_truc_khi_chon()
        {
            var kq = XepKL.Chay(MangChuan().Nut, new TuyChonKL { NhanhLonTruoc = false });
            var mo = MoTa(kq.Muc[0]);
            Assert.Equal("Chân rẽ 600x300/400x300/L200", mo[6]);   // nhánh trên A (gần gốc) trước
            Assert.Equal("Chân rẽ 800x300/600x300/L150", mo[8]);
        }

        [Fact]
        public void Co_nhanh_dung_sat_mat_ong_khong_tap_ra_G1_L200_tru_200()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            // cổ 400x300 dừng đúng mặt −Y của ống (y = −500), không nối
            m.Ong(P(555, -500, 3000), P(555, -1610, 3000), 400, 300, out _, out _);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ 600x300/400x300/L200", "Ống thẳng 400x300/L910" }, MoTa(muc));
            Assert.Contains("trừ 200 miệng G1 (ống Revit 1110)", muc.Dong[2].U);
            Assert.All(muc.Dong, x => Assert.Null(x.CanKiem));
        }

        [Fact]
        public void Co_nhanh_ve_lan_vao_hop_tinh_tu_mat_hop()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            // cổ lấn 100 vào trong hộp: dài 1210, tính từ mặt hộp 1110, trừ 200 → 910
            m.Ong(P(555, -400, 3000), P(555, -1610, 3000), 400, 300, out _, out _);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal("Ống thẳng 400x300/L910", muc.Dong[2].MoTa);
            Assert.Contains("vẽ lấn 100 vào hộp", muc.Dong[2].U);
        }

        [Fact]
        public void Cap_cut_45_lech_dung_E_nho_hon_500_gop_Zet()
        {
            var m = new Mang();
            double c = Math.Cos(Math.PI / 4), t = 300 * Math.Tan(Math.PI / 8);
            var dx = new Diem3(c, 0, -c);
            var p = m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var p1);
            var i1 = P(1000, 0, 3000);
            var o1 = i1 + X * t + dx * t;
            var cut1 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut1, p1);
            var c1Ra = Mang.Cong(cut1, o1, dx, 600, 300, Y);
            var i2 = o1 + dx * 200;
            var giua = m.Ong(o1, i2, 600, 300, out var g0, out var g1);
            NoiKL.Noi(c1Ra, g0);
            var cut2 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut2, g1);
            var o2 = i2 + dx * t + X * t;
            var c2Ra = Mang.Cong(cut2, o2, X, 600, 300, Y);
            m.Ong(o2, o2 + X * 1000, 600, 300, out var q0, out _);
            NoiKL.Noi(c2Ra, q0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            // E = 2·300·(1 − cos45) + 200·sin45 = 317,2 → 320; J = 2·300·sin45 + 200·cos45 = 565,7 → 570; D = H (cạnh trong mặt lệch đứng)
            Assert.Equal(new[] { "Ống thẳng 600x300/L1000", "Zét 300x600/L570/E320", "Ống thẳng 600x300/L1000" }, MoTa(muc));
            Assert.Equal(3, muc.Dong[1].Ids.Count);   // 2 cút + ống giữa
        }

        [Fact]
        public void Phu_kien_lech_E_tu_500_tach_2_cut_45_ong_bu_xuong_chuc_can_kiem()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var a1);
            var lech = m.Nut1(LoaiNutKL.LechTam);
            Mang.Doi(lech, a1);
            var ra = Mang.Cong(lech, P(1800, 0, 2400), X, 600, 300, Y);
            m.Ong(P(1800, 0, 2400), P(2800, 0, 2400), 600, 300, out var b0, out _);
            NoiKL.Noi(ra, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            // E600, R = H = 300: s = (600 − 2·300·(1 − cos45)) / sin45 = 600,0 → 600
            Assert.Equal(new[] { "Ống thẳng 600x300/L1000", "Cút 45 độ 300x600/R150", "Ống thẳng 600x300/L600", "Cút 45 độ 300x600/R150", "Ống thẳng 600x300/L1000" }, MoTa(muc));
            Assert.NotNull(muc.Dong[2].CanKiem);
        }

        [Fact]
        public void Cut_90_canh_trong_mat_uon_tu_1600_tach_2_dong_45()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 1800, 600, out _, out var a1);
            var cut = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut, a1);
            // ngang, R tâm 1500 (R trong 600)
            var ra = Mang.Cong(cut, P(2500, 1500, 3000), Y, 1800, 600, -X);
            m.Ong(P(2500, 1500, 3000), P(2500, 2500, 3000), 1800, 600, out var b0, out _);
            NoiKL.Noi(ra, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1800x600/L1000", "Cút 45 độ 1800x600/R600", "Cút 45 độ 1800x600/R600", "Ống thẳng 1800x600/L1000" }, MoTa(muc));
            Assert.Contains("tách 2 cút 45", muc.Dong[1].U);
        }

        [Fact]
        public void Ong_dai_chua_chia_dot_va_doan_ngan_can_kiem_khong_bo_dong()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(2500, 0, 3000), 800, 400, out _, out var a1);
            var u = m.Nut1(LoaiNutKL.Bich);
            Mang.Doi(u, a1);
            var b = m.Ong(P(2500, 0, 3000), P(2530, 0, 3000), 800, 400, out var b0, out _);
            Mang.Doi(u, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut, new TuyChonKL { DaiDotTheoCanh = canh => canh < 600 ? 1180 : 1110 }).Muc);
            Assert.Equal(2, muc.Dong.Count);
            Assert.Contains("chưa chia đốt", muc.Dong[0].CanKiem);
            Assert.Contains("Đoạn ống ngắn 30", muc.Dong[1].CanKiem);
        }

        [Fact]
        public void Mang_cung_he_tach_roi_thanh_muc_rieng_khong_noi_lech_size()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            // ống khác cỡ, cùng hệ, nằm xa (không chạm mặt ống nào) — mạng tách rời
            m.Ong(P(0, 5000, 3000), P(900, 5000, 3000), 600, 300, out _, out _);
            var kq = XepKL.Chay(m.Nut);
            // tên hệ "SAD-01" đã chứa viết tắt SAD → không ghép thêm "_ SAD"
            Assert.Equal(new[] { "SAD-01", "SAD-01 (phần 2)" }, kq.Muc.Select(x => x.Ten));
            Assert.Equal("Ống thẳng 600x300/L900", kq.Muc[1].Dong[0].MoTa);
            Assert.Equal(1, kq.Muc[1].Dong[0].Stt);
        }

        [Fact]
        public void Phan_khong_ra_dong_khong_chiem_so_phan()
        {
            // thử thật T7 23/11: "128 (phần 2)" đứng một mình — phần lớn nhất của hệ không ra dòng nào (ở đây: van 1200x600 đứng riêng) vẫn chiếm số 1
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var van = m.Nut1(LoaiNutKL.PhuKienOng, "Damper");
            van.TenHe = "SAD-01";
            van.VietTatHe = "SAD";
            Mang.Cong(van, P(0, 5000, 3000), -X, 1200, 600, Y);
            Mang.Cong(van, P(300, 5000, 3000), X, 1200, 600, Y);
            var kq = XepKL.Chay(m.Nut);
            Assert.Equal(new[] { "SAD-01" }, kq.Muc.Select(x => x.Ten));
            Assert.Equal("Ống thẳng 1000x500/L1110", kq.Muc[0].Dong[0].MoTa);
            Assert.DoesNotContain(kq.ThongTin, t => t.Contains("phần 2"));
        }

        // ---------------- soát 23/11: luật Zét / côn lệch tâm / gốc thiết bị / đoạn gót – VCD ----------------

        [Fact]
        public void Ong_dung_lech_tuyen_2_cut_20_giu_C_T_C_khong_gop_Zet()
        {
            // Đơn 21 TF_02 r93–95 của anh: ống đứng 1900x500 lệch tuyến bằng 2 cút 20 + ống xiên 650 → C + T + C (E ≈ 337 < 500 vẫn KHÔNG Zét)
            var m = new Mang();
            double g = 20 * Math.PI / 180, t = 950 * Math.Tan(g / 2);
            var xien = new Diem3(0, Math.Sin(g), Math.Cos(g));
            m.Ong(P(0, 0, 0), P(0, 0, 2000), 1900, 500, out _, out var a1);
            var cut1 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut1, a1);
            var o1 = P(0, 0, 2000) + Z * t + xien * t;
            var c1Ra = Mang.Cong(cut1, o1, xien, 1900, 500, X);
            var i2 = o1 + xien * 650;
            m.Ong(o1, i2, 1900, 500, out var g0, out var g1);
            NoiKL.Noi(c1Ra, g0);
            var cut2 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut2, g1);
            var o2 = i2 + xien * t + Z * t;
            var c2Ra = Mang.Cong(cut2, o2, Z, 1900, 500, X);
            m.Ong(o2, o2 + Z * 1000, 1900, 500, out var q0, out _);
            NoiKL.Noi(c2Ra, q0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "T", "C", "T", "C", "T" }, muc.Dong.Select(d => d.Ma));
            Assert.Equal(650.0, muc.Dong[2].J);
            Assert.Equal(20.0, muc.Dong[1].L);
        }

        [Fact]
        public void Hai_cut_90_dung_ong_dung_ngan_khong_gop_Zet()
        {
            // anh 13/11: "2 cái co 90 độ mà" — 2 cút 90 dựng đứng + ống đứng là đổi cao độ bằng cút 90, không phải Zét dù E = 460 < 500
            // (R tâm 200, R trong 50 → mã C; ống đứng giữa 60)
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var a1);
            var cut1 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut1, a1);
            var c1Ra = Mang.Cong(cut1, P(1200, 0, 2800), -Z, 600, 300, Y);
            m.Ong(P(1200, 0, 2800), P(1200, 0, 2740), 600, 300, out var g0, out var g1);
            g0.TrucRong = Y;   // ống đứng: cạnh 600 vẫn theo Y như đoạn ngang
            g1.TrucRong = Y;
            NoiKL.Noi(c1Ra, g0);
            var cut2 = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut2, g1);
            var c2Ra = Mang.Cong(cut2, P(1400, 0, 2540), X, 600, 300, Y);
            m.Ong(P(1400, 0, 2540), P(2400, 0, 2540), 600, 300, out var q0, out _);
            NoiKL.Noi(c2Ra, q0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "T", "C", "T", "C", "T" }, muc.Dong.Select(d => d.Ma));
            Assert.Equal(new double?[] { 90, 90 }, new[] { muc.Dong[1].L, muc.Dong[3].L });
            Assert.Equal(muc.Dong[1].D, muc.Dong[3].D);   // 2 cút cùng D / E — chỉ còn luật góc chặn gộp Zét
        }

        [Theory]
        [InlineData(200, 0)]     // tâm lệch 200: không đồng tâm, không bằng mép → côn + Z
        [InlineData(8, 1)]       // lệch 8 ≤ 10: vẫn Đồng Tâm
        [InlineData(0, 1)]
        [InlineData(-100, 2)]    // đáy trùng → Bằng Đáy, không báo lệch tâm
        public void Con_lech_tam_khong_bang_mep_bao_lech(double u2, int ca)
        {
            var kieu = LuatKL.KieuLech(new Diem3(0, 0, 0), 800, 600, new Diem3(400, 0, u2), 800, 400, new Diem3(0, 0, 1), new Diem3(0, -1, 0), out _, out double lech);
            Assert.Equal(ca == 2 ? LuatKL.BangDay : LuatKL.DongTam, kieu);
            Assert.Equal(ca == 0 ? 200.0 : 0.0, lech, 3);
        }

        [Fact]
        public void Con_lech_tam_ra_can_kiem_con_cong_Z()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 800, 600, out _, out var a1);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var ra = Mang.Cong(con, P(1400, 0, 3200), X, 800, 400, Y);
            m.Ong(P(1400, 0, 3200), P(2400, 0, 3200), 800, 400, out var b0, out _);
            NoiKL.Noi(ra, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal("G", muc.Dong[1].Ma);
            Assert.Contains("Côn lệch tâm E200", muc.Dong[1].CanKiem);
        }

        [Fact]
        public void Thiet_bi_cuoi_nhanh_nho_hon_dau_ho_truc_khong_lam_goc()
        {
            // trục 1400x600 hở ra ngoài view (ống đứng ngoài view) → côn → VAV 650x450 cuối tuyến: gốc là đầu hở lớn, trục lớn → nhỏ
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1400, 600, out _, out var a1);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var conRa = Mang.Cong(con, P(1510, 0, 3000), X, 650, 450, Y);
            m.Ong(P(1510, 0, 3000), P(2510, 0, 3000), 650, 450, out var b0, out var b1);
            NoiKL.Noi(conRa, b0);
            var vav = m.Nut1(LoaiNutKL.ThietBi);
            vav.TenThietBi = "VAV-2.05";
            Mang.Doi(vav, b1);
            var kq = XepKL.Chay(m.Nut);
            var muc = Assert.Single(kq.Muc);
            Assert.Equal("Ống thẳng 1400x600/L1110", muc.Dong[0].MoTa);
            Assert.Equal("Côn thu 1400x600/650x450/L400", muc.Dong[1].MoTa);
            Assert.DoesNotContain("VAV", muc.Ten);
            Assert.Contains(kq.ThongTin, x => x.Contains("Gốc mạng lấy ĐẦU HỞ"));
            Assert.Null(muc.Dong[0].CanKiem);   // VAV là hộp cuối nhánh: đầu hở thắng là bình thường, không Cần kiểm
        }

        [Fact]
        public void Thiet_bi_ahu_co_con_mo_sau_mieng_van_lam_goc()
        {
            // AHU miệng 800x400 → côn MỞ ngay sau miệng → trục 1000x500 hở 1000x500 ở cuối: bằng nhau → thiết bị thắng
            var m = new Mang();
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-09";
            var con = m.Nut1(LoaiNutKL.Con);
            var conVao = Mang.Cong(con, P(0, 0, 3000), -X, 800, 400, Y);
            var ca = Mang.Cong(ahu, P(0, 0, 3000), X, 800, 400, Y);
            NoiKL.Noi(ca, conVao);
            var conRa = Mang.Cong(con, P(400, 0, 3000), X, 1000, 500, Y);
            m.Ong(P(400, 0, 3000), P(1510, 0, 3000), 1000, 500, out var a0, out _);
            NoiKL.Noi(conRa, a0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.StartsWith("AHU-09", muc.Ten);
            Assert.Equal("G", muc.Dong[0].Ma);
        }

        [Fact]
        public void Doan_ong_ngan_giua_got_giay_va_VCD_khong_tinh()
        {
            // QĐ G.2: VCD ngay sau gót giày lắp thẳng vào gót — đoạn Revit vẽ 130 không ra dòng (Id gắn vào G1 để bấm vẫn tới)
            var m = new Mang();
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            m.Tap(a, P(555, -500, 3000), -Y, 150, 400, 300, X, out var t);
            var ngan = m.Ong(P(555, -650, 3000), P(555, -780, 3000), 400, 300, out var n0, out var n1);
            NoiKL.Noi(t, n0);
            var van = m.Nut1(LoaiNutKL.PhuKienOng, "VCD");
            Mang.Doi(van, n1);
            var vanRa = Mang.Cong(van, P(555, -980, 3000), -Y, 400, 300, X);
            m.Ong(P(555, -980, 3000), P(555, -1980, 3000), 400, 300, out var e0, out _);
            NoiKL.Noi(vanRa, e0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L1000" }, MoTa(muc));
            Assert.Contains(ngan.Id, muc.Dong[1].Ids);
            Assert.Contains("bỏ đoạn ống Revit L130", muc.Dong[1].U);
        }

        [Fact]
        public void Doan_ong_dai_giua_got_va_VCD_van_tinh()
        {
            var m = new Mang();
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            m.Tap(a, P(555, -500, 3000), -Y, 150, 400, 300, X, out var t);
            m.Ong(P(555, -650, 3000), P(555, -950, 3000), 400, 300, out var n0, out var n1);
            NoiKL.Noi(t, n0);
            var van = m.Nut1(LoaiNutKL.PhuKienOng, "Volume Control Damper");
            Mang.Doi(van, n1);
            var vanRa = Mang.Cong(van, P(555, -1150, 3000), -Y, 400, 300, X);
            m.Ong(P(555, -1150, 3000), P(555, -2150, 3000), 400, 300, out var e0, out _);
            NoiKL.Noi(vanRa, e0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L300", "Ống thẳng 400x300/L1000" }, MoTa(muc));
        }

        [Fact]
        public void Noi_ao_voi_tim_co_dung_sat_mat_ong_ngoai_phan_da_doc()
        {
            var m = new Mang();
            var chinh = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var co = m.Ong(P(555, -500, 3000), P(555, -1610, 3000), 400, 300, out _, out _);
            var xa = m.Ong(P(5000, 5000, 3000), P(6000, 5000, 3000), 400, 300, out _, out _);
            // chọn ống chính → cổ dừng sát mặt nó (không đầu nối) phải được đọc thêm; ống xa thì không
            Assert.Equal(new[] { co }, XepKL.NoiAoVoi(new[] { chinh }, new[] { co, xa }));
            // chọn cổ → ống chính (mặt mà cổ dừng sát) phải được đọc thêm
            Assert.Equal(new[] { chinh }, XepKL.NoiAoVoi(new[] { co }, new[] { chinh, xa }));
        }

        [Fact]
        public void Co_ahu_dung_sat_giua_hop_BTB_di_lien_mot_mach_nhanh_cung_cap()
        {
            // quy-dinh D++: ống đứng → G1 ống đứng → hộp (B, T, B) → từng nhánh. Cổ AHU dừng sát mặt ĐỐT GIỮA hộp bịt 2 đầu (cách vẽ đã chốt)
            var m = new Mang();
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-T2";
            m.Ong(P(1665, -1500, 3000), P(1665, -500, 3000), 600, 300, out var k0, out _);
            NoiKL.Noi(Mang.Cong(ahu, P(1665, -1500, 3000), Y, 600, 300, X), k0);
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out var a0, out var a1);
            Mang.Doi(m.Nut1(LoaiNutKL.Nap), a0);
            var u1 = m.Nut1(LoaiNutKL.Bich);
            Mang.Doi(u1, a1);
            m.Ong(P(1110, 0, 3000), P(2220, 0, 3000), 1000, 500, out var b0, out var b1);
            Mang.Doi(u1, b0);
            var u2 = m.Nut1(LoaiNutKL.Bich);
            Mang.Doi(u2, b1);
            var c = m.Ong(P(2220, 0, 3000), P(3330, 0, 3000), 1000, 500, out var c0, out var c1);
            Mang.Doi(u2, c0);
            Mang.Doi(m.Nut1(LoaiNutKL.Nap), c1);
            // nhánh: 400x300 trên đốt cuối C, 300x200 trên đốt đầu A
            m.Tap(c, P(2775, 500, 3000), Y, 150, 400, 300, X, out var tC);
            m.Ong(P(2775, 650, 3000), P(2775, 1650, 3000), 400, 300, out var n0, out _);
            NoiKL.Noi(tC, n0);
            m.Tap(a, P(555, 500, 3000), Y, 150, 300, 200, X, out var tA);
            m.Ong(P(555, 650, 3000), P(555, 1650, 3000), 300, 200, out var q0, out _);
            NoiKL.Noi(tA, q0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[]
            {
                "Ống thẳng 600x300/L800", "Chân rẽ 800x300/600x300/L200",
                "Ống thẳng 1000x500/L1110 bịt đầu ", "Ống thẳng 1000x500/L1110", "Ống thẳng 1000x500/L1110 bịt đầu ",
                "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L1000",
                "Chân rẽ 500x200/300x200/L150", "Ống thẳng 300x200/L1000",
            }, MoTa(muc));
            Assert.Equal(new[] { 1, 1, 1, 1, 1, 2, 2, 2, 2 }, muc.Dong.Select(x => x.Cap));
            Assert.All(muc.Dong, x => Assert.Null(x.CanKiem));
        }

        [Fact]
        public void G3_gom_theo_o_va_lop_boc()
        {
            var m = new Mang();
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            m.Tap(a, P(300, -500, 3000), -Y, 150, 0, 0, X, out var t1, tron: true, d: 250);
            Mang.Doi(m.Nut1(LoaiNutKL.OngMem), t1);
            var s2 = m.Tap(a, P(800, -500, 3000), -Y, 150, 0, 0, X, out var t2, tron: true, d: 250);
            s2.LopBoc = "Cách nhiệt 25mm";
            Mang.Doi(m.Nut1(LoaiNutKL.OngMem), t2);
            var g3 = Assert.Single(XepKL.Chay(m.Nut).Muc).Dong.Where(d => d.Ma == "G3").ToList();
            Assert.Equal(2, g3.Count);
            Assert.All(g3, d => Assert.Equal(1.0, d.N));
            Assert.Contains(g3, d => d.R == "Cách nhiệt 25mm");
            Assert.Contains(g3, d => d.R == null);
        }

        [Fact]
        public void Khuc_lech_E_tu_500_phan_mat_bang_con_du_thanh_doan_thang()
        {
            // quy-dinh E.4: dài khúc lệch 1200 − hình chiếu 2 cút 45 + bù (2·300·sin45 + 600·cos45 = 848,5) = 351,5 → đoạn thẳng L350
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var a1);
            var lech = m.Nut1(LoaiNutKL.LechTam);
            Mang.Doi(lech, a1);
            var ra = Mang.Cong(lech, P(2200, 0, 2400), X, 600, 300, Y);
            m.Ong(P(2200, 0, 2400), P(3200, 0, 2400), 600, 300, out var b0, out _);
            NoiKL.Noi(ra, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[]
            {
                "Ống thẳng 600x300/L1000", "Cút 45 độ 300x600/R150", "Ống thẳng 600x300/L600", "Cút 45 độ 300x600/R150", "Ống thẳng 600x300/L350",
                "Ống thẳng 600x300/L1000",
            }, MoTa(muc));
        }

        [Theory]
        [InlineData("Cút vuông góc bán kính", "C")]   // "vuông góc" = 90°, cút có bán kính → C
        [InlineData("Rectangular Elbow - Square Throat", "C")]
        [InlineData("Co vuông có cánh", "C1")]
        [InlineData("Rectangular Elbow - Mitered", "C1")]
        public void Ten_cut_chi_ep_C1_khi_noi_ro_co_vuong(string ho, string ma)
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 800, 400, out _, out var a1);
            var cut = m.Nut1(LoaiNutKL.Cut, ho);
            Mang.Doi(cut, a1);
            var ra = Mang.Cong(cut, P(1600, 600, 3000), Y, 800, 400, -X);
            m.Ong(P(1600, 600, 3000), P(1600, 1100, 3000), 800, 400, out var b0, out _);
            NoiKL.Noi(ra, b0);
            Assert.Equal(ma, Assert.Single(XepKL.Chay(m.Nut).Muc).Dong[1].Ma);
        }

        [Fact]
        public void Tap_roi_nam_tren_mat_ong_chi_mot_G1_can_kiem()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var tap = m.Nut1(LoaiNutKL.Tap, "Rectangular Tap");
            Mang.Cong(tap, P(555, -500, 3000), Y, 400, 300, X);   // đầu chính sát mặt ống, KHÔNG nối
            var nhanh = Mang.Cong(tap, P(555, -650, 3000), -Y, 400, 300, X);
            m.Ong(P(555, -650, 3000), P(555, -1650, 3000), 400, 300, out var n0, out _);
            NoiKL.Noi(nhanh, n0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L1000" }, MoTa(muc));
            Assert.Contains("Tap chưa nối", muc.Dong[1].CanKiem);
        }

        [Fact]
        public void Ong_tron_cam_thang_mieng_gio_bao_thong_tin()
        {
            var m = new Mang();
            m.OngTron(P(0, 0, 3000), P(1000, 0, 3000), 250, out _, out var a1);
            Mang.Doi(m.Nut1(LoaiNutKL.MiengGio), a1);
            var kq = XepKL.Chay(m.Nut);
            Assert.Contains(kq.ThongTin, t => t.Contains("ống tròn cứng cắm thẳng miệng gió"));
        }

        [Fact]
        public void Co_ong_le_cua_mo_hinh_lam_tron_mm()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 500.11, 1239.6, out _, out _);
            Assert.Equal("Ống thẳng 500x1240/L1110", Assert.Single(XepKL.Chay(m.Nut).Muc).Dong[0].MoTa);
        }

        [Fact]
        public void Ong_tron_ra_ong_mem_gom_dong_noi_cuoi_muc()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 600, 300, out _, out var a1);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var conRa = Mang.CongTron(con, P(1410, 0, 3000), X, 300);
            m.OngTron(P(1410, 0, 3000), P(2410, 0, 3000), 300, out var r0, out var r1);
            NoiKL.Noi(conRa, r0);
            var mem = m.Nut1(LoaiNutKL.OngMem);
            Mang.Doi(mem, r1);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 600x300/L1110", "Côn vuông tròn 600x300/D295 L300", "Ống gió tròn D300, L1000", "Ống gió tròn D295, L100" }, MoTa(muc));
            Assert.True(muc.Dong[3].Gom);
        }

        // ---------------- soát 23/11 đợt 2 (#12–#19): cổ tròn ngắn trong G3, ống 2 đầu cổ ảo, chạy lại lõi, gốc AHU qua phụ kiện ống,
        // côn xoay hướng, gót nhánh tê, khối trục ----------------

        [Theory]
        [InlineData(-500.0)]   // cổ Ø250 dài 100 dừng đúng mặt ống
        [InlineData(-400.0)]   // cổ vẽ lấn 100 vào hộp (Revit L200, tính từ mặt hộp 100)
        public void Co_tron_ngan_dung_sat_mat_ong_tinh_trong_G3(double yDau)
        {
            // #12 — QĐ D++ ý 5: ống mềm cắm thẳng mặt ống qua cổ tròn ngắn, không khối gót vuông tròn → vẫn là 1 G3 (QĐ F.4: không ống tròn cứng,
            // không nối ống mềm). Trước đây ra thêm "Ống gió tròn D250, L100" + nối ống mềm, không Cần kiểm.
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var co = m.OngTron(P(555, yDau, 3000), P(555, -600, 3000), 250, out _, out var c1);
            Mang.Doi(m.Nut1(LoaiNutKL.OngMem), c1);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ tròn 450x250/D245 L150" }, MoTa(muc));
            Assert.Equal(1.0, muc.Dong[1].N);
            Assert.Contains(co.Id, muc.Dong[1].Ids);
            Assert.Contains("cổ tròn ngắn", muc.Dong[1].U);
            Assert.All(muc.Dong, x => Assert.Null(x.CanKiem));
        }

        [Fact]
        public void Co_tron_dai_dung_sat_mat_ong_tru_150_mieng_G3()
        {
            // #12 — cổ tròn dài hơn miệng G3: ống tròn trừ 150 miệng G3 (cùng nguyên tắc cổ chữ nhật trừ 200 miệng G1), vẫn nối ống mềm + G3
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            m.OngTron(P(555, -500, 3000), P(555, -1500, 3000), 250, out _, out var c1);
            Mang.Doi(m.Nut1(LoaiNutKL.OngMem), c1);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Ống gió tròn D250, L850", "Ống gió tròn D245, L100", "Chân rẽ tròn 450x250/D245 L150" }, MoTa(muc));
            Assert.Contains("trừ 150 miệng G3", muc.Dong[1].U);
            Assert.Equal(1, muc.Dong[1].SoMiengAo);
            Assert.Equal(new[] { 1.0, 1.0 }, new[] { muc.Dong[2].N, muc.Dong[3].N });
            Assert.All(muc.Dong, x => Assert.Null(x.CanKiem));
        }

        /// <summary>2 hộp 1000x500 trục X bịt 2 đầu (z 3000 và <paramref name="zHop2"/>) + ống đứng x = 555 vẽ dừng sát mặt CẢ 2 hộp (không tap).</summary>
        static Mang HaiHopOngDung(double zHop2, double zDuoi, double zTren, double tron = 0)
        {
            var m = new Mang();
            foreach (var z in new[] { 3000.0, zHop2 })
            {
                m.Ong(P(0, 0, z), P(1110, 0, z), 1000, 500, out var h0, out var h1);
                Mang.Doi(m.Nut1(LoaiNutKL.Nap), h0);
                Mang.Doi(m.Nut1(LoaiNutKL.Nap), h1);
            }
            if (tron > 0) m.OngTron(P(555, 0, zDuoi), P(555, 0, zTren), tron, out _, out _);
            else m.Ong(P(555, 0, zDuoi), P(555, 0, zTren), 600, 300, out _, out _);
            return m;
        }

        [Theory]
        [InlineData(4500, 3250, 4250, 600, null)]          // L1000 dừng đúng 2 mặt hộp: trừ 2 × 200
        [InlineData(4500, 3200, 4300, 600, null)]          // vẽ lấn 50 cả 2 đầu (Revit L1100)
        [InlineData(3920, 3250, 3670, 20, "còn 20 mm")]   // ống ngắn L420 → còn 20, Cần kiểm
        public void Ong_hai_dau_co_dung_sat_mat_hop_tru_du_2_mieng_G1(double zHop2, double zDuoi, double zTren, double j, string canKiem)
        {
            // #13 — 2 dòng G1 thì ống cổ trừ 2 lần 200 (trước đây chỉ trừ 1 lần: G1 + T + G1 dài hơn khe thật 200, không Cần kiểm)
            var m = HaiHopOngDung(zHop2, zDuoi, zTren);
            var muc = Assert.Single(XepKL.Chay(m.Nut, new TuyChonKL { DaiDotTheoCanh = _ => 1110 }).Muc);
            var mo = MoTa(muc);
            int i = Array.FindIndex(mo, s => s.StartsWith("Ống thẳng 600x300"));
            Assert.True(i > 0, string.Join(" | ", mo));
            Assert.Equal(new[] { "Chân rẽ 800x300/600x300/L200", "Ống thẳng 600x300/L" + MoTaKL.So(j), "Chân rẽ 800x300/600x300/L200" }, mo.Skip(i - 1).Take(3));
            Assert.Equal(zHop2 - 250 - 3250, muc.Dong.Skip(i - 1).Take(3).Sum(d => d.J.Value));   // G1 + T + G1 = khe thật giữa 2 mặt hộp
            Assert.Equal(2, muc.Dong[i].SoMiengAo);
            if (canKiem == null) Assert.Null(muc.Dong[i].CanKiem);
            else Assert.Contains(canKiem, muc.Dong[i].CanKiem);
        }

        [Fact]
        public void Ong_tron_hai_dau_co_dung_sat_mat_hop_2_G3_tru_ca_2_mieng()
        {
            // #13 + #12 — Ø300 vẽ lấn 20 cả 2 đầu (Revit L1040): 2 G3 (N = 2); ống tròn = 1040 − 2 × 20 lấn − 2 × 150 miệng G3 = 700
            var m = HaiHopOngDung(4500, 3230, 4270, tron: 300);
            var muc = Assert.Single(XepKL.Chay(m.Nut, new TuyChonKL { DaiDotTheoCanh = _ => 1110 }).Muc);
            Assert.Equal(2.0, Assert.Single(muc.Dong, x => x.Ma == "G3").N);
            var d = Assert.Single(muc.Dong, x => x.Ma == "D" && !x.Gom);
            Assert.Equal("Ống gió tròn D300, L700", d.MoTa);
            Assert.Equal(2, d.SoMiengAo);
        }

        [Fact]
        public void Ong_hai_dau_co_ao_vao_qua_tap_tren_than_van_du_2_G1()
        {
            // #13 — mạng đi VÀO ống đứng (2 đầu cổ ảo) qua tap trên thân (gốc AHU ở đầu nhánh): đầu ống đứng còn lại thành nhánh phải mở bằng G1,
            // số G1 = số lần trừ 200 (trước đây trừ 400 mà chỉ ra 1 G1)
            var m = HaiHopOngDung(4500, 3250, 4250);
            var dung = m.Nut.Last();
            m.Tap(dung, P(555, 150, 3750), Y, 150, 400, 300, X, out var tN);
            m.Ong(P(555, 300, 3750), P(555, 1300, 3750), 400, 300, out var n0, out var n1);
            NoiKL.Noi(tN, n0);
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-05";
            Mang.Doi(ahu, n1);
            var muc = Assert.Single(XepKL.Chay(m.Nut, new TuyChonKL { DaiDotTheoCanh = _ => 1110 }).Muc);
            Assert.StartsWith("AHU-05", muc.Ten);
            Assert.Equal(2, muc.Dong.Count(d => d.Ma == "G1" && d.Ids.Contains(dung.Id)));
            Assert.Contains("Ống thẳng 600x300/L600", MoTa(muc));
        }

        static Mang MangTapRoi()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var tap = m.Nut1(LoaiNutKL.Tap, "Rectangular Tap");
            Mang.Cong(tap, P(555, -500, 3000), Y, 400, 300, X);   // đầu chính sát mặt ống, KHÔNG nối
            var nhanh = Mang.Cong(tap, P(555, -650, 3000), -Y, 400, 300, X);
            m.Ong(P(555, -650, 3000), P(555, -1650, 3000), 400, 300, out var n0, out _);
            NoiKL.Noi(nhanh, n0);
            return m;
        }

        [Fact]
        public void Tap_roi_xep_lai_lan_2_van_can_kiem()
        {
            // #14 — bấm "Dọc trục" / "Lớn trước" chạy lại lõi trên CHÍNH mạng đã nối ảo: cảnh báo tap rời phải còn (trước đây mất, G1 hết hồng)
            var m = MangTapRoi();
            XepKL.Chay(m.Nut);
            var muc2 = Assert.Single(XepKL.Chay(m.Nut, new TuyChonKL { NhanhLonTruoc = false }).Muc);
            Assert.Equal(new[] { "Ống thẳng 1000x500/L1110", "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L1000" }, MoTa(muc2));
            Assert.Contains("Tap chưa nối", muc2.Dong[1].CanKiem);
        }

        [Fact]
        public void Spud_roi_xep_lai_lan_2_van_bao_va_G3_khong_nhan_doi()
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out _);
            var spud = m.Nut1(LoaiNutKL.Tap, "Spud");
            Mang.CongTron(spud, P(555, -500, 3000), Y, 250);   // đầu chính sát mặt ống, KHÔNG nối
            Mang.Doi(m.Nut1(LoaiNutKL.OngMem), Mang.CongTron(spud, P(555, -650, 3000), -Y, 250));
            for (int lan = 1; lan <= 2; lan++)
            {
                var kq = XepKL.Chay(m.Nut);
                Assert.Contains(kq.ThongTin, t => t.Contains("chưa nối vào ống"));
                Assert.Equal(1.0, Assert.Single(Assert.Single(kq.Muc).Dong, d => d.Ma == "G3").N);
            }
        }

        [Fact]
        public void Xep_lai_lan_2_tren_cung_mang_ra_y_nhu_lan_dau()
        {
            foreach (var tao in new Func<Mang>[] { MangChuan, MangTapRoi, () => HaiHopOngDung(4500, 3200, 4300) })
            {
                var m = tao();
                string[] Chup() => XepKL.Chay(m.Nut).Muc.SelectMany(x => x.Dong).Select(d => d.MoTa + " ×" + d.N + " | " + d.CanKiem).ToArray();
                Assert.Equal(Chup(), Chup());
            }
        }

        [Theory]
        [InlineData(false)]   // AHU → nối mềm (phụ kiện ống) → côn mở → trục
        [InlineData(true)]    // AHU → mặt bích → VCD → côn mở → trục
        public void Ahu_qua_phu_kien_ong_toi_con_mo_van_lam_goc(bool bichVaVan)
        {
            // #15 — cổ thiết bị tính qua phụ kiện đi xuyên (nối mềm / van / bích) tới hết côn đầu tiên: côn mở sau miệng AHU vẫn để AHU làm gốc
            // (trước đây chỉ tính phần tử nối NGAY vào AHU → đầu hở thắng, mục mất tên AHU, côn ghi ngược)
            var m = new Mang();
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-01";
            var truoc = Mang.Cong(ahu, P(0, 0, 3000), X, 800, 400, Y);
            double x = 0;
            var chuoi = bichVaVan
                ? new[] { m.Nut1(LoaiNutKL.Bich), m.Nut1(LoaiNutKL.PhuKienOng, "VCD") }
                : new[] { m.Nut1(LoaiNutKL.PhuKienOng, "Flexible Connector") };
            foreach (var pk in chuoi)
            {
                NoiKL.Noi(Mang.Cong(pk, P(x, 0, 3000), -X, 800, 400, Y), truoc);
                if (pk.Loai != LoaiNutKL.Bich) x += 200;
                truoc = Mang.Cong(pk, P(x, 0, 3000), X, 800, 400, Y);
            }
            var con = m.Nut1(LoaiNutKL.Con);
            NoiKL.Noi(Mang.Cong(con, P(x, 0, 3000), -X, 800, 400, Y), truoc);
            var conRa = Mang.Cong(con, P(x + 400, 0, 3000), X, 1000, 500, Y);
            m.Ong(P(x + 400, 0, 3000), P(x + 1510, 0, 3000), 1000, 500, out var a0, out _);
            NoiKL.Noi(conRa, a0);
            var kq = XepKL.Chay(m.Nut);
            var muc = Assert.Single(kq.Muc);
            Assert.StartsWith("AHU-01", muc.Ten);
            Assert.Equal("Côn thu 800x400/1000x500/L400", muc.Dong[0].MoTa);
            Assert.Contains("côn mở", muc.Dong[0].U);
            Assert.DoesNotContain(kq.ThongTin, t => t.Contains("Gốc mạng lấy ĐẦU HỞ"));
        }

        [Fact]
        public void Vav_qua_noi_mem_toi_con_mo_truc_ho_van_de_dau_ho_lam_goc()
        {
            // #15 chốt chặn — hộp cuối nhánh không đi xuyên phụ kiện ống: VAV 650x450 → nối mềm → côn → trục 1400x600 hở vẫn lấy đầu hở làm gốc
            var m = new Mang();
            var vav = m.Nut1(LoaiNutKL.ThietBi);
            vav.TenThietBi = "VAV-2.05";
            var noiMem = m.Nut1(LoaiNutKL.PhuKienOng, "Flexible Connector");
            NoiKL.Noi(Mang.Cong(noiMem, P(0, 0, 3000), -X, 650, 450, Y), Mang.Cong(vav, P(0, 0, 3000), X, 650, 450, Y));
            var raMem = Mang.Cong(noiMem, P(200, 0, 3000), X, 650, 450, Y);
            var con = m.Nut1(LoaiNutKL.Con);
            NoiKL.Noi(Mang.Cong(con, P(200, 0, 3000), -X, 650, 450, Y), raMem);
            var conRa = Mang.Cong(con, P(600, 0, 3000), X, 1400, 600, Y);
            m.Ong(P(600, 0, 3000), P(1710, 0, 3000), 1400, 600, out var a0, out _);
            NoiKL.Noi(conRa, a0);
            var kq = XepKL.Chay(m.Nut);
            var muc = Assert.Single(kq.Muc);
            Assert.DoesNotContain("VAV", muc.Ten);
            Assert.Equal("Ống thẳng 1400x600/L1110", muc.Dong[0].MoTa);
            Assert.Null(muc.Dong[0].CanKiem);
            Assert.Contains(kq.ThongTin, x => x.Contains("Gốc mạng lấy ĐẦU HỞ"));
        }

        [Fact]
        public void Thiet_bi_khong_phai_hop_cuoi_nhanh_thua_dau_ho_thi_can_kiem_dong_dau()
        {
            // #15 — AHU → đoạn ống 300 → côn mở 1000x500 → 1600x800 → trục hở: cổ thiết bị (không đi qua ống) nhỏ hơn đầu hở quá 1,5 lần → gốc
            // vẫn là đầu hở, nhưng AHU không phải hộp cuối nhánh (VAV / CAV / FCU) → Cần kiểm dòng đầu mục (trước đây chỉ 1 dòng thông tin)
            var m = new Mang();
            var ahu = m.Nut1(LoaiNutKL.ThietBi);
            ahu.TenThietBi = "AHU-01";
            m.Ong(P(0, 0, 3000), P(300, 0, 3000), 1000, 500, out var a0, out var a1);
            NoiKL.Noi(Mang.Cong(ahu, P(0, 0, 3000), X, 1000, 500, Y), a0);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var conRa = Mang.Cong(con, P(700, 0, 3000), X, 1600, 800, Y);
            m.Ong(P(700, 0, 3000), P(1810, 0, 3000), 1600, 800, out var b0, out _);
            NoiKL.Noi(conRa, b0);
            var kq = XepKL.Chay(m.Nut);
            var muc = Assert.Single(kq.Muc);
            Assert.Equal("Ống thẳng 1600x800/L1110", muc.Dong[0].MoTa);
            Assert.Contains("thay thiết bị AHU-01", muc.Dong[0].CanKiem);
            Assert.Contains(kq.ThongTin, x => x.Contains("Gốc mạng lấy ĐẦU HỞ"));
        }

        [Theory]
        [InlineData(3150, "Bằng Đáy")]   // đáy giữ 2850: 600x300 (W ngang) → 300x600 (W đứng) để lách dầm
        [InlineData(3000, "Đồng Tâm")]
        public void Con_xoay_huong_ra_G_khong_ra_Zet(double zRa, string kieu)
        {
            // #16 — 2 đầu cùng cặp cạnh nhưng ĐỔI hướng W/H là côn (G + cột T), không phải "cùng cỡ" → Zét / ống thẳng
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var a1);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var conRa = Mang.Cong(con, P(1400, 0, zRa), X, 300, 600, Y);
            m.Ong(P(1400, 0, zRa), P(2400, 0, zRa), 300, 600, out var b0, out _);
            NoiKL.Noi(conRa, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal("Côn thu 600x300/300x600/L400", muc.Dong[1].MoTa);
            Assert.Equal(kieu, muc.Dong[1].T);
            Assert.Null(muc.Dong[1].CanKiem);
        }

        [Fact]
        public void Con_cung_co_he_truc_dau_ra_xoay_90_van_ra_Zet()
        {
            // #16 hồi quy — côn 2 đầu CÙNG cỡ thật (600 ngang × 300 đứng) nhưng family đặt hệ trục đầu ra xoay 90° (ghi W 300 theo phương đứng)
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 600, 300, out _, out var a1);
            var con = m.Nut1(LoaiNutKL.Con);
            Mang.Doi(con, a1);
            var conRa = Mang.Cong(con, P(1400, 0, 3150), X, 300, 600, Z);
            m.Ong(P(1400, 0, 3150), P(2400, 0, 3150), 600, 300, out var b0, out _);
            NoiKL.Noi(conRa, b0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal("Zét 300x600/L400/E150", muc.Dong[1].MoTa);
        }

        /// <summary>
        /// Ống 1000x500 → tê (thân 500) → đầu chạy <paramref name="wChay"/>x<paramref name="hChay"/> → ống tiếp; nhánh tê <paramref name="wNhanh"/>x
        /// <paramref name="hNhanh"/> cổ 150 theo −Y → ống <paramref name="lNgan"/> → VCD dài 200 → ống L1000.
        /// </summary>
        static Mang TeNhanhToiVan(double lNgan, out NutKL ngan, double wNhanh = 400, double hNhanh = 300, double wChay = 1000, double hChay = 500)
        {
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out _, out var a1);
            var te = m.Nut1(LoaiNutKL.Te);
            Mang.Doi(te, a1);
            var chay = Mang.Cong(te, P(1610, 0, 3000), X, wChay, hChay, Y);
            m.Ong(P(1610, 0, 3000), P(2720, 0, 3000), wChay, hChay, out var b0, out _);
            NoiKL.Noi(chay, b0);
            var nh = Mang.Cong(te, P(1360, -650, 3000), -Y, wNhanh, hNhanh, X);
            double y = -650 - lNgan;
            ngan = m.Ong(P(1360, -650, 3000), P(1360, y, 3000), wNhanh, hNhanh, out var n0, out var n1);
            NoiKL.Noi(nh, n0);
            var van = m.Nut1(LoaiNutKL.PhuKienOng, "VCD");
            Mang.Doi(van, n1);
            var vanRa = Mang.Cong(van, P(1360, y - 200, 3000), -Y, wNhanh, hNhanh, X);
            m.Ong(P(1360, y - 200, 3000), P(1360, y - 1200, 3000), wNhanh, hNhanh, out var e0, out _);
            NoiKL.Noi(vanRa, e0);
            return m;
        }

        [Fact]
        public void Nhanh_te_doan_ngan_toi_VCD_khong_tinh()
        {
            // #17 — QĐ G.2: VCD ngay sau chân rẽ G1 lắp thẳng gót; nhánh tê cũng mở bằng G1 → đoạn Revit 130 không ra dòng, như tap
            var m = TeNhanhToiVan(130, out var ngan);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal(new[]
            {
                "Ống thẳng 1000x500/L1110", "Ống thẳng 1000x500/L500", "Ống thẳng 1000x500/L1110",
                "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L1000",
            }, MoTa(muc));
            Assert.Contains(ngan.Id, muc.Dong[3].Ids);
            Assert.Contains("bỏ đoạn ống Revit L130", muc.Dong[3].U);
        }

        [Fact]
        public void Nhanh_te_doan_dai_toi_VCD_van_tinh()
        {
            var m = TeNhanhToiVan(300, out _);
            var mo = MoTa(Assert.Single(XepKL.Chay(m.Nut).Muc));
            Assert.Equal(new[] { "Chân rẽ 600x300/400x300/L150", "Ống thẳng 400x300/L300", "Ống thẳng 400x300/L1000" }, mo.Skip(3));
        }

        [Fact]
        public void Tuyen_re_theo_nhanh_te_doan_ngan_toi_VCD_gop_vao_G1()
        {
            // #17 — nhánh 800x400 lớn hơn đầu chạy 400x300 → tuyến rẽ theo nhánh (G1 tại chỗ + Cần kiểm "Tê: ống chính rẽ…") → ống 130 → VCD
            var m = TeNhanhToiVan(130, out var ngan, 800, 400, 400, 300);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            var g1 = Assert.Single(muc.Dong, d => d.Ma == "G1");
            Assert.Contains(ngan.Id, g1.Ids);
            Assert.Contains("bỏ đoạn ống Revit L130", g1.U);
            Assert.Contains("Tê: ống chính rẽ", g1.CanKiem);
            Assert.DoesNotContain("Ống thẳng 800x400/L130", MoTa(muc));
        }

        [Fact]
        public void Cut_doan_ngan_toi_FD_van_tinh_khong_can_kiem()
        {
            // #17 chốt chặn — QĐ G.3 "FD ngay sau cút nằm trong khe" là luật đọc CAD; Revit vẽ ống 120 giữa cút và FD vẫn tính (QĐ C.5)
            var m = new Mang();
            m.Ong(P(0, 0, 3000), P(1000, 0, 3000), 800, 400, out _, out var a1);
            var cut = m.Nut1(LoaiNutKL.Cut);
            Mang.Doi(cut, a1);
            var ra = Mang.Cong(cut, P(1600, 600, 3000), Y, 800, 400, -X);
            m.Ong(P(1600, 600, 3000), P(1600, 720, 3000), 800, 400, out var b0, out var b1);
            NoiKL.Noi(ra, b0);
            var fd = m.Nut1(LoaiNutKL.PhuKienOng, "FD");
            Mang.Doi(fd, b1);
            var fdRa = Mang.Cong(fd, P(1600, 1020, 3000), Y, 800, 400, -X);
            m.Ong(P(1600, 1020, 3000), P(1600, 2020, 3000), 800, 400, out var c0, out _);
            NoiKL.Noi(fdRa, c0);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Null(Assert.Single(muc.Dong, d => d.MoTa == "Ống thẳng 800x400/L120").CanKiem);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Khoi_cay_khong_chong_nhau_phu_du_dong(bool lonTruoc)
        {
            // #19 — mỗi dòng thuộc đúng 1 khối (trục / nhánh) hoặc là dòng gom; khối không chồng nhau
            var muc = Assert.Single(XepKL.Chay(MangChuan().Nut, new TuyChonKL { NhanhLonTruoc = lonTruoc }).Muc);
            int phu = 0, cuoiTruoc = -1;
            foreach (var k in muc.Khoi.OrderBy(k => k.DongDau))
            {
                Assert.True(k.DongDau > cuoiTruoc && k.DongCuoi >= k.DongDau, k.Ten + " chồng khối trước");
                for (int i = k.DongDau; i <= k.DongCuoi; i++) Assert.Equal(k.So, muc.Dong[i].Khoi);
                phu += k.DongCuoi - k.DongDau + 1;
                cuoiTruoc = k.DongCuoi;
            }
            Assert.Equal(muc.Dong.Count, phu + muc.Dong.Count(d => d.Gom));
        }

        [Fact]
        public void Mang_khep_vong_dong_hoi_nam_trong_khoi_truc_khong_lan_nhanh()
        {
            // #19 — mạch vòng (không đầu hở / bịt / thiết bị → gốc lớp 9, dòng "?"): dòng "?" thuộc khối Trục chính, khối này không chứa dòng nhánh
            var m = new Mang();
            var a = m.Ong(P(0, 0, 3000), P(1110, 0, 3000), 1000, 500, out var a0, out var a1);
            var b = m.Ong(P(1110, 0, 3000), P(2220, 0, 3000), 1000, 500, out var b0, out var b1);
            NoiKL.Noi(a1, b0);
            NoiKL.Noi(b1, a0);   // khép vòng (chỉ về liên kết)
            m.Tap(a, P(555, -500, 3000), -Y, 150, 400, 300, X, out var t1);
            m.Ong(P(555, -650, 3000), P(555, -1650, 3000), 400, 300, out var c0, out var c1);
            NoiKL.Noi(t1, c0);
            m.Tap(b, P(1665, -500, 3000), -Y, 150, 400, 300, X, out var t2);
            NoiKL.Noi(t2, c1);
            var muc = Assert.Single(XepKL.Chay(m.Nut).Muc);
            Assert.Equal("?", muc.Dong[0].Ma);
            Assert.Equal("Trục chính", muc.Khoi[0].Ten);
            Assert.Equal((0, 2), (muc.Khoi[0].DongDau, muc.Khoi[0].DongCuoi));
            Assert.All(muc.Dong.Take(3), d => Assert.Equal(1, d.Cap));
            Assert.Equal(3, muc.Khoi[1].DongDau);
        }
    }
}
