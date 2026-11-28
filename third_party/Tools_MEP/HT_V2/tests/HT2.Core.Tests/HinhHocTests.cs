using System;
using System.Collections.Generic;
using HT2.Core.HinhHoc;
using Xunit;

namespace HT2.Core.Tests
{
    public class HinhHocTests
    {
        const double E = 1e-6;

        [Fact]
        public void Diem_gan_nhat_tren_doan_va_ket_dau_mut()
        {
            var d = new Doan2(new Diem2(0, 0), new Diem2(1000, 0));
            Assert.Equal(new Diem2(400, 0), d.DiemGanNhat(new Diem2(400, 300), out var t));
            Assert.Equal(0.4, t, 9);
            Assert.Equal(300, d.KhoangCach(new Diem2(400, 300)), 9);
            Assert.Equal(500, d.KhoangCach(new Diem2(-300, 400)), 9);    // ngoài đầu A: tới A (3-4-5)
            Assert.Equal(500, d.KhoangCach(new Diem2(1300, -400)), 9);   // ngoài đầu B
        }

        [Fact]
        public void Doan_suy_bien_thanh_diem()
        {
            var d = new Doan2(new Diem2(5, 5), new Diem2(5, 5));
            Assert.Equal(5, d.KhoangCach(new Diem2(8, 9)), 9);
        }

        [Fact]
        public void Da_giac_co_lo_va_diem_tren_canh()
        {
            var vuong = new[] { new Diem2(0, 0), new Diem2(10000, 0), new Diem2(10000, 10000), new Diem2(0, 10000) };
            var lo = new[] { new Diem2(4000, 4000), new Diem2(6000, 4000), new Diem2(6000, 6000), new Diem2(4000, 6000) };
            var dg = new DaGiac2(vuong, new[] { lo });
            Assert.True(dg.Chua(new Diem2(1000, 1000)));
            Assert.False(dg.Chua(new Diem2(5000, 5000)));    // trong lỗ mở sàn
            Assert.False(dg.Chua(new Diem2(-1, 5000)));
            Assert.True(dg.Chua(new Diem2(10000, 5000)));    // trên cạnh
            Assert.True(dg.Chua(new Diem2(4000, 5000)));     // trên cạnh lỗ: coi là trong (sát mép)
        }

        [Fact]
        public void Da_giac_vong_khep_kin_lap_diem_dau_duoc_chap_nhan()
        {
            var dg = new DaGiac2(new[] { new Diem2(0, 0), new Diem2(10, 0), new Diem2(10, 10), new Diem2(0, 0) });
            Assert.True(dg.Chua(new Diem2(8, 2)));
            Assert.False(dg.Chua(new Diem2(2, 8)));
        }

        [Fact]
        public void Luoi_tim_mat_tuong_gan_nhat_tru_nua_be_day()
        {
            var luoi = new LuoiDoan<string>(2000);
            luoi.Them(new Doan2(new Diem2(0, 0), new Diem2(10000, 0)), "T1", 100);       // tường dày 200, tim y = 0
            luoi.Them(new Doan2(new Diem2(0, 1500), new Diem2(10000, 1500)), "T2", 50);  // tường dày 100, tim y = 1500
            Assert.True(luoi.TimGanNhat(new Diem2(5000, 600), 0, 3000, null, out var kq));
            Assert.Equal("T1", kq.GiaTri);                 // tới mặt T1 = 600 − 100 = 500; tới mặt T2 = 900 − 50 = 850
            Assert.Equal(500, kq.KhoangCachMat, 9);
            Assert.Equal(0, kq.Huong.X, 9);
            Assert.Equal(-1, kq.Huong.Y, 9);               // nhìn xuống phía T1
        }

        [Fact]
        public void Luoi_ton_trong_khoang_rMin_rMax_va_bo_loc()
        {
            var luoi = new LuoiDoan<int>(1000);
            luoi.Them(new Doan2(new Diem2(0, 0), new Diem2(0, 5000)), 1, 100);   // mặt cách 300 với x = 400
            luoi.Them(new Doan2(new Diem2(2000, 0), new Diem2(2000, 5000)), 2, 100); // mặt cách 1500
            var p = new Diem2(400, 2500);
            Assert.True(luoi.TimGanNhat(p, 0, 3000, null, out var a));
            Assert.Equal(1, a.GiaTri);
            Assert.True(luoi.TimGanNhat(p, 300, 3000, null, out var b));     // 300 không > rMin → bỏ tường 1
            Assert.Equal(2, b.GiaTri);
            Assert.False(luoi.TimGanNhat(p, 0, 299, null, out _));          // không mặt nào ≤ 299
            Assert.True(luoi.TimGanNhat(p, 0, 3000, v => v != 1, out var c)); // lọc (vd khác khoảng cao độ)
            Assert.Equal(2, c.GiaTri);
        }

        [Fact]
        public void Luoi_doan_cheo_dai_va_ung_vien_khong_trung()
        {
            var luoi = new LuoiDoan<int>(500);
            luoi.Them(new Doan2(new Diem2(0, 0), new Diem2(20000, 20000)), 7, 0);
            Assert.True(luoi.TimGanNhat(new Diem2(10000, 9000), 0, 1000, null, out var kq));
            Assert.Equal(1000 / Math.Sqrt(2), kq.KhoangCachMat, 6);
            var dem = 0;
            foreach (var _ in luoi.UngVien(new Diem2(10000, 10000), 3000)) dem++;
            Assert.Equal(1, dem);
        }

        [Fact]
        public void Luoi_doan_xien_cat_goc_o_khong_sot_o()
        {
            // rà soát 21/11 (giao_dich#3), ĐÚNG toạ độ kịch bản: ô 2000 (như HinhHocMoHinh), tường dày 200, tim y = x + 1500
            // từ (−221,21; 1278,79) tới (6849,15; 8349,15) cắt góc ô (1,1) = [2000;4000)² ở x ∈ [2000; 2500) — trước đây ô này không được ghi
            var luoi = new LuoiDoan<string>(2000);
            luoi.Them(new Doan2(new Diem2(-221.21, 1278.79), new Diem2(6849.15, 8349.15)), "T", 100);
            Assert.True(luoi.TimGanNhat(new Diem2(2450, 3550), 0, 300, null, out var kq));
            Assert.Equal("T", kq.GiaTri);
            Assert.Equal(400 / Math.Sqrt(2) - 100, kq.KhoangCachMat, 6);   // ≈ 182,84 mm
            Assert.Equal(2250, kq.DiemTrenTim.X, 6);                        // chân vuông góc (2250; 3750) nằm trên đoạn
            Assert.Equal(3750, kq.DiemTrenTim.Y, 6);
        }

        [Fact]
        public void Luoi_doan_ngan_cat_goc_o_dac_ta_387()
        {
            // hinh_hoc.md ca 387: ô 2000; đoạn (−500;1200)→(300;2000) dày 0; hỏi (150;1800), rMax 40 → d = 50/√2 (trước đây trả false)
            var luoi = new LuoiDoan<int>(2000);
            luoi.Them(new Doan2(new Diem2(-500, 1200), new Diem2(300, 2000)), 1, 0);
            Assert.True(luoi.TimGanNhat(new Diem2(150, 1800), 0, 40, null, out var kq));
            Assert.Equal(50 / Math.Sqrt(2), kq.KhoangCachMat, 6);
        }

        [Fact]
        public void Luoi_khop_duyet_het_moi_huong_moi_co()
        {
            // so với duyệt hết (không lưới): đoạn mọi hướng / mọi dài, dày 0–400, bán kính hỏi nhỏ 5–600 — lưới không được bỏ sót đoạn nào
            var rd = new Random(2111);
            foreach (var o in new[] { 500.0, 2000.0 })
            {
                var luoi = new LuoiDoan<int>(o);
                var ds = new List<KeyValuePair<Doan2, double>>();
                for (int i = 0; i < 400; i++)
                {
                    var a = new Diem2(rd.NextDouble() * 40000 - 20000, rd.NextDouble() * 40000 - 20000);
                    double goc = rd.NextDouble() * 2 * Math.PI;
                    double dai = rd.NextDouble() < 0.3 ? rd.NextDouble() * 300 : rd.NextDouble() * 12000;
                    double dem = rd.NextDouble() < 0.2 ? 0 : rd.NextDouble() * 200;
                    var doan = new Doan2(a, a + new Diem2(Math.Cos(goc), Math.Sin(goc)) * dai);
                    luoi.Them(doan, i, dem);
                    ds.Add(new KeyValuePair<Doan2, double>(doan, dem));
                }
                int co = 0;
                for (int k = 0; k < 3000; k++)
                {
                    var p = new Diem2(rd.NextDouble() * 44000 - 22000, rd.NextDouble() * 44000 - 22000);
                    double rMax = 5 + rd.NextDouble() * 595;
                    double tot = double.MaxValue;
                    foreach (var kv in ds)
                    {
                        double kc = kv.Key.KhoangCach(p) - kv.Value;
                        if (kc > 0 && kc <= rMax && kc < tot) tot = kc;   // cùng luật với TimGanNhat (rMin = 0)
                    }
                    bool coLuoi = luoi.TimGanNhat(p, 0, rMax, null, out var kq);
                    Assert.True((tot < double.MaxValue) == coLuoi, "ô " + o + ", điểm " + p + ", rMax " + rMax + ": duyệt hết " + (tot < double.MaxValue ? tot.ToString() : "không có") + " / lưới " + coLuoi);
                    if (coLuoi) { co++; Assert.Equal(tot, kq.KhoangCachMat, 9); }
                }
                Assert.True(co > 100, "quá ít điểm có tường gần (" + co + ") — ca thử không đủ mạnh");
            }
        }

        [Fact]
        public void Diem_nam_tren_tim_thi_huong_vuong_goc_tuong()
        {
            var luoi = new LuoiDoan<int>(1000);
            luoi.Them(new Doan2(new Diem2(0, 0), new Diem2(1000, 0)), 1, 0);
            Assert.True(luoi.TimGanNhat(new Diem2(500, 0), -1, 100, null, out var kq));
            Assert.Equal(0, kq.KhoangCachMat, 9);
            Assert.Equal(1, Math.Abs(kq.Huong.Y), 9);
        }

        [Fact]
        public void Toc_do_5000_tuong_20000_lan_hoi_duoi_1_giay()
        {
            // lưới phòng 4 m x 4 m (≈ 5.000 đoạn tường dày 200) — cỡ một tầng lớn + link
            var luoi = new LuoiDoan<int>(2000);
            int n = 0;
            for (int i = 0; i <= 50; i++)
                for (int j = 0; j < 50; j++)
                {
                    luoi.Them(new Doan2(new Diem2(i * 4000, j * 4000), new Diem2(i * 4000, (j + 1) * 4000)), n++, 100);
                    luoi.Them(new Doan2(new Diem2(j * 4000, i * 4000), new Diem2((j + 1) * 4000, i * 4000)), n++, 100);
                }
            Assert.True(luoi.SoDoan > 5000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int co = 0;
            for (int k = 0; k < 20000; k++)
            {
                // điểm giả ngẫu nhiên tất định trong các phòng
                double x = (k * 7919 % 200000) + 1234.5, y = (k * 104729 % 200000) + 2345.5;
                if (luoi.TimGanNhat(new Diem2(x, y), 0, 3000, null, out var kq)) { co++; Assert.True(kq.KhoangCachMat <= 3000); }
            }
            sw.Stop();
            Assert.True(co > 15000, "phần lớn điểm phải có tường trong 3 m (phòng 4 m)");
            Assert.True(sw.ElapsedMilliseconds < 1000, "20.000 lần hỏi mất " + sw.ElapsedMilliseconds + " ms");
        }

        [Fact]
        public void Tham_so_sai_bi_chan()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LuoiDoan<int>(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LuoiDoan<int>(100).Them(new Doan2(), 1, -1));
            Assert.Throws<ArgumentException>(() => new DaGiac2(new List<Diem2> { new Diem2(0, 0), new Diem2(1, 1) }));
        }

        [Fact]
        public void Don_vi_va_lam_tron()
        {
            Assert.Equal(1, DonVi.MmSangFt(304.8), 12);
            Assert.Equal(1180, DonVi.LamTron(1182.4, 5), 9);
            Assert.Equal(1185, DonVi.LamTron(1182.5, 5), 9);   // đúng nửa → ra xa 0
            Assert.True(DonVi.Gan(1110, 1110.0004, 0.001));
            Assert.Throws<ArgumentOutOfRangeException>(() => DonVi.LamTron(1, 0));
        }
    }
}
