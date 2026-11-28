using System.Linq;
using HT2.Core.Luat;
using Xunit;

namespace HT2.Core.Tests
{
    /// <summary>Giá đỡ "các hệ" (anh 22/11): phân nhóm hệ ống, gom nhiều ống / máng song song lên giá chung theo đoạn.</summary>
    public class GiaDoHeTests
    {
        [Theory]
        [InlineData("SupplyHydronic", LoaiGiaDo.OngChiller)]
        [InlineData("ReturnHydronic", LoaiGiaDo.OngChiller)]
        [InlineData("DomesticColdWater", LoaiGiaDo.OngCapNuoc)]
        [InlineData("DomesticHotWater", LoaiGiaDo.OngCapNuoc)]
        [InlineData("Sanitary", LoaiGiaDo.OngThoatNuoc)]
        [InlineData("Vent", LoaiGiaDo.OngThoatNuoc)]
        [InlineData("FireProtectWet", LoaiGiaDo.OngPCCC)]
        [InlineData("FireProtectOther", LoaiGiaDo.OngPCCC)]
        [InlineData("OtherPipe", LoaiGiaDo.OngNuocKhac)]
        [InlineData("", LoaiGiaDo.OngNuocKhac)]
        [InlineData(null, LoaiGiaDo.OngNuocKhac)]
        public void Phan_nhom_theo_phan_loai_he(string phanLoai, LoaiGiaDo mong) => Assert.Equal(mong, NhomHe.TheoPhanLoai(phanLoai));

        [Theory]
        // phân loại mạnh dùng thẳng (tên file TTXN thật — ThuDemHe_L1)
        [InlineData("SupplyHydronic", LoaiGiaDo.OngChiller, "CHWS 1", "Hydronic Supply")]
        [InlineData("ReturnHydronic", LoaiGiaDo.OngChiller, "CWR 4", "M_CONDENSER WATER RETURN")]
        [InlineData("DomesticColdWater", LoaiGiaDo.OngCapNuoc, "CW 179", "Domestic Cold Water")]
        [InlineData("Sanitary", LoaiGiaDo.OngThoatNuoc, "SP 12", "Nuoc - SP")]
        [InlineData("Vent", LoaiGiaDo.OngThoatNuoc, "VP 37", "Vent")]
        [InlineData("FireProtectWet", LoaiGiaDo.OngPCCC, "FSP 696", "F_FIRE FIGHTING SPRINKLER")]
        // phân loại yếu → theo tên: "chileer SHWS" bị người vẽ xếp FireProtectOther
        [InlineData("FireProtectOther", LoaiGiaDo.OngChiller, "chileer SHWS 1", "chileer SHWS")]
        [InlineData("FireProtectOther", LoaiGiaDo.OngChiller, "chileer CDWS 1", "chileer CDWS")]
        [InlineData("FireProtectOther", LoaiGiaDo.OngPCCC, "PCCC 3", "PCCC")]
        [InlineData("OtherPipe", LoaiGiaDo.OngThoatNuoc, "Ống thoát sàn", "Thoát nước")]
        [InlineData("OtherPipe", LoaiGiaDo.OngCapNuoc, "Nước nóng sinh hoạt", "")]
        [InlineData("", LoaiGiaDo.OngChiller, "CWS 2", "")]          // CWS (giải nhiệt) KHÁC CW (cấp nước) — so nguyên token
        [InlineData("", LoaiGiaDo.OngCapNuoc, "CW 2", "")]
        public void Nhan_dien_he(string phanLoai, LoaiGiaDo mong, string tenHe, string tenLoaiHe)
            => Assert.Equal(mong, NhomHe.NhanDien(phanLoai, tenHe, tenLoaiHe));

        [Fact]
        public void Khong_nhan_ra_thi_null_khong_doan()
            => Assert.Null(NhomHe.NhanDien("OtherPipe", "XYZ 1", "Other"));

        // tên kiểu ống trong file TTXN (ThuDemHe_L1) — lệnh so mẫu vật liệu với "tên kiểu ống + vật liệu ống"
        const string PPR = "PPR_Tien Phong - PN10 PP-R", UPVC = "uPVC_Tien Phong - PN10 PVC", THEP = "Black Steel Pipe(Tee) Carbon Steel", HDPE = "HDPE Tiền Phong PE100";

        [Fact]
        public void Bang_mac_dinh_ong_nuoc_du_moi_nhom_va_mang_cap()
        {
            var b = BangGiaDoHe.MacDinhOngNuoc();
            foreach (var l in NhomHe.OngNuoc.Concat(new[] { LoaiGiaDo.OngNuocChung }))
                Assert.NotNull(b.DongCho(l, 50));
            Assert.Equal("HT2_GD_Dai_Treo_Ong_Nuoc : Chuan", b.DongCho(LoaiGiaDo.OngPCCC, 25).Gia);
            Assert.True(b.DongCho(LoaiGiaDo.OngCapNuoc, 20, PPR).KhoangMaxMm < b.DongCho(LoaiGiaDo.OngChiller, 20).KhoangMaxMm);   // PPR dày giá hơn thép
            Assert.Equal(5, b.DocToiDaPhanTram);
            Assert.Equal(300, b.CachPhuKienMm);   // giá ≤ 300 mm từ mối nối chỗ đổi hướng (UFGS / USask / MSU)
            var m = BangGiaDoHe.MacDinhMangCap();
            Assert.Equal("HT2_GD_Trapeze_Mang_Cap : V40x4", m.DongCho(LoaiGiaDo.MangCap, 200).Gia);
            Assert.Equal(1500, m.DongCho(LoaiGiaDo.MangCap, 600).KhoangMaxMm);
            // bảng ống gió: 4 dòng ống ngang như cũ + dòng ống đứng (khung V trên sàn, 22/11 20:20) + ê ke tường (21h); mọi vùng có cả 2 loại
            Assert.Equal(4, BangGiaDo.MacDinh().Dong.Count(d => d.Loai != LoaiGiaDo.KhungDung && d.Loai != LoaiGiaDo.EkeTuong));
            foreach (var bang in new[] { BangGiaDo.MacDinh(), b, m })
                Assert.True(bang.DongCho(LoaiGiaDo.EkeTuong, 200) != null && bang.DongCho(LoaiGiaDo.EkeTuong, 200).KhoangMaxMm > 0);
            Assert.Equal(BangGiaDo.HoKhungDungOngGio + " : V40x4", BangGiaDo.MacDinh().DongCho(LoaiGiaDo.KhungDung, 520).Gia);
            Assert.Equal(BangGiaDo.HoKhungDungOngNuoc + " : V40x4", b.DongCho(LoaiGiaDo.KhungDung, 200).Gia);
            Assert.Equal(BangGiaDo.HoKhungDungMangCap + " : V40x4", m.DongCho(LoaiGiaDo.KhungDung, 420).Gia);
        }

        [Theory]
        // 7.1 ống thép (nước lạnh / GN, ống khác, cấp nước thép): khoảng USask / MSS; ty theo luật anh 22/11 19:30 — ≤ DN50 M10, DN65–DN100 M12,
        // ≥ DN125 M16 (MSS ghi M20 / M24 cho thép lớn → M16 là cỡ lớn nhất)
        [InlineData(LoaiGiaDo.OngChiller, 25, null, 2100, 10)]
        [InlineData(LoaiGiaDo.OngChiller, 32, null, 2100, 10)]
        [InlineData(LoaiGiaDo.OngChiller, 40, null, 2400, 10)]
        [InlineData(LoaiGiaDo.OngChiller, 50, null, 3000, 10)]
        [InlineData(LoaiGiaDo.OngChiller, 65, null, 3300, 12)]
        [InlineData(LoaiGiaDo.OngChiller, 80, null, 3600, 12)]
        [InlineData(LoaiGiaDo.OngChiller, 100, null, 3600, 12)]
        [InlineData(LoaiGiaDo.OngChiller, 125, null, 4200, 16)]
        [InlineData(LoaiGiaDo.OngChiller, 150, null, 4200, 16)]
        [InlineData(LoaiGiaDo.OngChiller, 200, null, 4200, 16)]
        [InlineData(LoaiGiaDo.OngChiller, 250, null, 4800, 16)]
        [InlineData(LoaiGiaDo.OngChiller, 350, null, 4800, 16)]
        [InlineData(LoaiGiaDo.OngNuocKhac, 100, null, 3600, 12)]
        [InlineData(LoaiGiaDo.OngNuocKhac, 150, null, 4200, 16)]
        // 7.3 cấp nước (anh 23/11 bỏ vật liệu): MỘT bộ dòng theo DN = PP-R nước lạnh — mọi vật liệu ống như nhau; ≤ Ø63 ty M8, lớn hơn M10
        [InlineData(LoaiGiaDo.OngCapNuoc, 20, PPR, 600, 8)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 25, PPR, 750, 8)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 63, PPR, 1400, 8)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 75, PPR, 1500, 10)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 110, PPR, 1800, 10)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 250, PPR, 1800, 10)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 27, UPVC, 900, 8)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 90, UPVC, 1600, 10)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 40, THEP, 1000, 8)]
        [InlineData(LoaiGiaDo.OngCapNuoc, 100, null, 1800, 10)]
        // 7.3 thoát nước: uPVC (BS EN 12056) — một bộ dòng, vật liệu khác (HDPE, PPR) cùng dòng; ≤ Ø63 M8
        [InlineData(LoaiGiaDo.OngThoatNuoc, 42, UPVC, 500, 8)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 60, UPVC, 600, 8)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 75, UPVC, 700, 10)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 110, UPVC, 1000, 10)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 140, UPVC, 1200, 10)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 110, PPR, 1000, 10)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 110, HDPE, 1000, 10)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, 315, HDPE, 1200, 10)]
        // 7.2 PCCC (NFPA 13; DN32–50 chặn 4 m theo SP 5.13130)
        [InlineData(LoaiGiaDo.OngPCCC, 25, null, 3700, 10)]
        [InlineData(LoaiGiaDo.OngPCCC, 32, null, 3700, 10)]
        [InlineData(LoaiGiaDo.OngPCCC, 40, null, 4000, 10)]
        [InlineData(LoaiGiaDo.OngPCCC, 65, null, 4600, 10)]
        [InlineData(LoaiGiaDo.OngPCCC, 150, null, 4600, 12)]
        [InlineData(LoaiGiaDo.OngPCCC, 250, null, 4600, 16)]
        public void So_mac_dinh_theo_chuan(LoaiGiaDo loai, double dn, string vatLieu, double khoang, double ty)
        {
            var d = BangGiaDoHe.MacDinhOngNuoc().DongCho(loai, dn, vatLieu);
            Assert.NotNull(d);
            Assert.Equal(khoang, d.KhoangMaxMm);
            Assert.Equal(ty, d.DkTyMm);
        }

        [Fact]
        public void Bang_mac_dinh_lien_tuc_khong_chong_moi_loai_vat_lieu_toi_vo_han()
        {
            foreach (var b in new[] { BangGiaDoHe.MacDinhOngNuoc(), BangGiaDoHe.MacDinhMangCap(), BangGiaDo.MacDinh() })
            {
                Assert.Empty(b.CoChongNhau());
                foreach (var g in b.Dong.GroupBy(d => BangGiaDo.KhoaKiemCo(d.Loai, d.VatLieu)))
                {
                    var s = g.OrderBy(d => d.TuMm).ToList();
                    Assert.Equal(0, s[0].TuMm);
                    for (int i = 1; i < s.Count; i++) Assert.Equal(s[i - 1].DenMm, s[i].TuMm);   // không hở cỡ
                    Assert.Equal(99999, s[s.Count - 1].DenMm);
                }
            }
        }

        [Fact]
        public void Ty_chi_M6_den_M16()
        {
            // anh 22/11 19:30: "ty treo từ M6 đến M16, M16 là lớn nhất cho hệ MEP thường dùng"
            Assert.Equal(new double[] { 6, 8, 10, 12, 16 }, TyGiaDo.CacCo);
            Assert.Equal(16, TyGiaDo.LonNhatMm);
            Assert.Equal(TyGiaDo.LonNhatMm, TyGiaDo.CacCo.Max());
            Assert.True(TyGiaDo.LaCoChuan(16));
            Assert.True(TyGiaDo.LaCoChuan(6.2));
            Assert.False(TyGiaDo.LaCoChuan(20));   // M20 (MSS ống thép lớn) không dùng
            Assert.False(TyGiaDo.LaCoChuan(24));
            Assert.False(TyGiaDo.LaCoChuan(14));
            Assert.False(TyGiaDo.LaCoChuan(0));
            Assert.Equal("M10", TyGiaDo.Ten(10));
            Assert.Equal("M16", TyGiaDo.Ten(15.6));
        }

        [Fact]
        public void Bang_mac_dinh_moi_vung_chi_ty_M6_den_M16()
        {
            foreach (var b in new[] { BangGiaDoHe.MacDinhOngNuoc(), BangGiaDoHe.MacDinhMangCap(), BangGiaDo.MacDinh() })
                foreach (var d in b.Dong)
                {
                    Assert.True(TyGiaDo.LaCoChuan(d.DkTyMm), d.ToString());
                    Assert.True(d.DkTyMm <= TyGiaDo.LonNhatMm, d.ToString());
                }
        }

        [Theory]
        [InlineData(LoaiGiaDo.OngCapNuoc, PPR)]
        [InlineData(LoaiGiaDo.OngCapNuoc, UPVC)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, UPVC)]
        [InlineData(LoaiGiaDo.OngThoatNuoc, HDPE)]
        public void Ong_nhua_toi_phi_63_ty_M8_lon_hon_M10(LoaiGiaDo loai, string vatLieu)
        {
            var b = BangGiaDoHe.MacDinhOngNuoc();
            foreach (var d in new double[] { 20, 25, 32, 40, 50, 63 }) Assert.Equal(8, b.DongCho(loai, d, vatLieu).DkTyMm);
            foreach (var d in new double[] { 75, 90, 110, 160 }) Assert.Equal(10, b.DongCho(loai, d, vatLieu).DkTyMm);
        }

        [Theory]
        [InlineData("PP-R Tiền Phong", "PPRTIENPHONG")]
        [InlineData(" uPVC_Đệ nhất - PN10 ", "UPVCDENHATPN10")]
        [InlineData(null, "")]
        public void Vat_lieu_chuan_hoa_khong_dau_chi_chu_so(string s, string mong) => Assert.Equal(mong, VatLieuGiaDo.ChuanHoa(s));

        [Theory]
        [InlineData("PPR", PPR, true)]
        [InlineData("pp-r", "PPR_Tien Phong - PN10", true)]       // không phân biệt hoa thường, bỏ dấu gạch
        [InlineData("PVC", UPVC, true)]                           // uPVC chứa PVC
        [InlineData("PVC", PPR, false)]
        [InlineData("HDPE", UPVC, false)]
        [InlineData("PPR / HDPE", HDPE, true)]                    // nhiều mẫu nối "/"
        [InlineData("PPR, HDPE", PPR, true)]
        [InlineData("", PPR, false)]                              // ô rỗng không "khớp" — dòng mọi vật liệu xét riêng
        [InlineData(" - ", PPR, false)]
        [InlineData("PPR", "", false)]
        [InlineData("Thép", "Thep den", true)]
        public void Vat_lieu_khop_mau(string mau, string vatLieu, bool mong) => Assert.Equal(mong, VatLieuGiaDo.Khop(mau, vatLieu));

        [Fact]
        public void Dong_co_vat_lieu_khop_uu_tien_roi_dong_moi_vat_lieu()
        {
            var b = new BangGiaDo
            {
                Dong =
                {
                    new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 99999, Gia = "Thep", KhoangMaxMm = 2100, DkTyMm = 10 },
                    new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 50, Gia = "PPR nho", KhoangMaxMm = 800, DkTyMm = 10, VatLieu = "ppr" },
                },
            };
            Assert.Equal("PPR nho", b.DongCho(LoaiGiaDo.OngCapNuoc, 25, PPR).Gia);
            Assert.Equal("Thep", b.DongCho(LoaiGiaDo.OngCapNuoc, 63, PPR).Gia);    // dòng PPR không phủ cỡ → dòng mọi vật liệu
            Assert.Equal("Thep", b.DongCho(LoaiGiaDo.OngCapNuoc, 25, THEP).Gia);
            Assert.Equal("Thep", b.DongCho(LoaiGiaDo.OngCapNuoc, 25).Gia);          // không rõ vật liệu → chỉ dòng mọi vật liệu
            b.Dong.RemoveAt(0);
            Assert.Null(b.DongCho(LoaiGiaDo.OngCapNuoc, 25, THEP));                 // không dòng nào cho thép → null (lệnh báo "Bảng chưa có dòng")
            Assert.Equal("PPR nho", b.DongCho(LoaiGiaDo.OngCapNuoc, 25, PPR).Gia);
        }

        [Fact]
        public void Co_chong_tinh_theo_loai_va_vat_lieu()
        {
            var b = new BangGiaDo
            {
                Dong =
                {
                    new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 99999, Gia = "a", KhoangMaxMm = 2100 },
                    new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 50, Gia = "b", KhoangMaxMm = 800, VatLieu = "PPR" },
                    new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 40, DenMm = 99999, Gia = "c", KhoangMaxMm = 1200, VatLieu = "pp-r" },   // cùng PPR, chồng 40–50
                    new DongGiaDo { Loai = LoaiGiaDo.OngChiller, TuMm = 0, DenMm = 99999, Gia = "d", KhoangMaxMm = 2100 },
                },
            };
            var c = Assert.Single(b.CoChongNhau());
            Assert.Equal(1, c.Item1);
            Assert.Equal(2, c.Item2);
            Assert.Equal(BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, "PPR"), BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, " pp-r "));
            Assert.NotEqual(BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, "PPR"), BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, null));
            Assert.Equal(BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, "PVC / PPR"), BangGiaDo.KhoaKiemCo(LoaiGiaDo.OngCapNuoc, "ppr,pvc"));
        }

        [Fact]
        public void Bang_luu_truoc_khong_co_vat_lieu_doc_van_dung()
        {
            // bảng ống nước lưu trước 22/11 (chưa có trường VatLieu) → đọc ra null = mọi vật liệu
            const string cu = "<?xml version=\"1.0\"?><BangGiaDo xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">"
                + "<Dong><DongGiaDo><Loai>OngCapNuoc</Loai><TuMm>0</TuMm><DenMm>99999</DenMm><Gia>HT2_GD_Dai_Treo_Ong_Nuoc : Chuan</Gia><KhoangMaxMm>750</KhoangMaxMm><DkTyMm>10</DkTyMm></DongGiaDo></Dong>"
                + "<CachPhuKienMm>400</CachPhuKienMm></BangGiaDo>";
            var ser = new System.Xml.Serialization.XmlSerializer(typeof(BangGiaDo));
            var b = (BangGiaDo)ser.Deserialize(new System.IO.StringReader(cu));
            Assert.Null(b.Dong[0].VatLieu);
            Assert.Equal(750, b.DongCho(LoaiGiaDo.OngCapNuoc, 25, PPR).KhoangMaxMm);
            Assert.Equal(400, b.CachPhuKienMm);
            // ghi lại: dòng không vật liệu không sinh phần tử VatLieu (bảng cũ / mới giống nhau) — bảng mặc định từ 23/11 không còn dòng vật liệu
            var sw = new System.IO.StringWriter();
            ser.Serialize(sw, BangGiaDoHe.MacDinhOngNuoc());
            var x = sw.ToString();
            Assert.DoesNotContain("<VatLieu>", x);
            var lai = (BangGiaDo)ser.Deserialize(new System.IO.StringReader(x));
            Assert.Equal(BangGiaDoHe.MacDinhOngNuoc().Dong.Select(d => d.ToString()), lai.Dong.Select(d => d.ToString()));
            Assert.Equal(BangGiaDoHe.MacDinhOngNuoc().Dong.Count(d => d.VatLieu == null), lai.Dong.Count(d => d.VatLieu == null));
        }

        [Fact]
        public void Ee_ke_tuong_chia_deu_giua_cac_moc_nhu_v1()
        {
            // v1 thử (dung_test.log): sàn 0 / 5000 / 9500, ống −400…10000, K 3000 → ê ke 2500 + 7250 (2 đầu ống là mốc đỡ)
            var a = LuatEkeTuong.CaoDo(-400, 10000, new double[] { 0, 5000, 9500 }, 3000, 1000);
            Assert.Equal(new[] { 2500.0, 7250.0 }, a.Select(x => System.Math.Round(x.Item1, 6)));
            Assert.Equal(0, a[0].Item2);
            Assert.Equal(5000, a[0].Item3);
            // 2 sàn cách 4100, K 3000 → 1 ê ke giữa; K 4500 → không
            Assert.Equal(new[] { 2050.0 }, LuatEkeTuong.CaoDo(-1500, 5600, new double[] { 0, 4100 }, 3000, 1000).Select(x => x.Item1));
            Assert.Empty(LuatEkeTuong.CaoDo(-1500, 5600, new double[] { 0, 4100 }, 4500, 1000));
            // khoảng 4100 với K 1200 (uPVC) → ⌈3,4⌉ − 1 = 3 ê ke đều nhau 1025
            Assert.Equal(new[] { 1025.0, 2050.0, 3075.0 }, LuatEkeTuong.CaoDo(-100, 4200, new double[] { 0, 4100 }, 1200, 1000).Select(x => x.Item1));
            // đã có ê ke ở 2050 (mốc) → chạy lại không thêm
            Assert.Empty(LuatEkeTuong.CaoDo(-1500, 5600, new double[] { 0, 2050, 4100 }, 3000, 1000));
            // ống KHÔNG qua sàn: dài 2500 ≤ K vẫn 1 ê ke giữa (giá duy nhất); 7000 với K 3000 → 2; ngắn 800 → không
            Assert.Equal(new[] { 1250.0 }, LuatEkeTuong.CaoDo(0, 2500, null, 3000, 1000).Select(x => x.Item1));
            Assert.Equal(2, LuatEkeTuong.CaoDo(0, 7000, null, 3000, 1000).Count);
            Assert.Empty(LuatEkeTuong.CaoDo(0, 800, null, 3000, 1000));
            // mốc ngoài ống bỏ qua; K 0 → không ê ke
            Assert.Equal(new[] { 1250.0 }, LuatEkeTuong.CaoDo(0, 2500, new double[] { -300, 2600 }, 3000, 1000).Select(x => x.Item1));
            Assert.Empty(LuatEkeTuong.CaoDo(0, 7000, null, 0, 1000));
        }

        [Fact]
        public void Ee_ke_V2_chon_bo_cot_xien_theo_tay()
        {
            Assert.Equal(0, LuatEkeTuong.TamXien(180));      // tay ngắn: chỉ cột, không xiên
            Assert.Equal(200, LuatEkeTuong.TamXien(255));    // 200 + 45 ≤ 255 − 10 (bộ nhỏ nhất vừa tay)
            Assert.Equal(0, LuatEkeTuong.TamXien(254));
            // anh 23/11 "V xiên đặt giữa": bộ gần NỬA tay nhất, không phải bộ lớn nhất vừa tay
            Assert.Equal(350, LuatEkeTuong.TamXien(725));    // ống gió 600x300 cách tường 400 (thử Revit): tay 725 → giữa 362 → 350 (bản 22/11: 500)
            Assert.Equal(350, LuatEkeTuong.TamXien(600));    // giữa 300: 350 gần hơn 200
            Assert.Equal(500, LuatEkeTuong.TamXien(1000));   // giữa 500
            Assert.Equal(500, LuatEkeTuong.TamXien(850));    // giữa 425: 350 / 500 cách bằng nhau → bộ lớn
            Assert.Equal(700, LuatEkeTuong.TamXien(2000));   // giữa 1000: bộ lớn nhất 700
        }

        [Fact]
        public void Ee_ke_V2_xien_thoai_cot_ngan()
        {
            // anh 23/11 12:50 vẽ lại: cột thòng R / 2 (xiên ~27°) thay R (45°) — "dài quá, tính ngắn lại để tiết kiệm"
            Assert.Equal(0, LuatEkeTuong.DoXienMm(0));
            Assert.Equal(100, LuatEkeTuong.DoXienMm(200));
            Assert.Equal(175, LuatEkeTuong.DoXienMm(350));
            Assert.Equal(250, LuatEkeTuong.DoXienMm(500));
            Assert.Equal(350, LuatEkeTuong.DoXienMm(700));
            Assert.Equal(150, LuatEkeTuong.CaoCotMm(0));
            Assert.Equal(320, LuatEkeTuong.CaoCotMm(500));   // bản 45°: 570
            // tổng thép một bên (cột + xiên) bộ 500 ngắn hơn bản 45° ít nhất 300 mm
            double xien45 = System.Math.Sqrt(2) * 500, xienMoi = System.Math.Sqrt(500 * 500 + 250 * 250);
            Assert.True((570 + xien45) - (LuatEkeTuong.CaoCotMm(500) + xienMoi) > 300);
        }

        [Fact]
        public void Bang_cu_co_dong_vat_lieu_thay_ca_loai_bang_mac_dinh_moi()
        {
            // bảng lưu bản 22/11: cấp nước = PP-R + PVC + bộ THÉP dự phòng; chỉ xoá dòng vật liệu thì còn bộ thép (DN25 2100) — phải thay cả loại
            var cu = BangGiaDoHe.MacDinhOngNuoc();
            cu.Dong.RemoveAll(d => d.Loai == LoaiGiaDo.OngCapNuoc);
            cu.Dong.Insert(0, new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 99999, Gia = "thep", KhoangMaxMm = 2100, DkTyMm = 10 });
            cu.Dong.Insert(0, new DongGiaDo { Loai = LoaiGiaDo.OngCapNuoc, TuMm = 0, DenMm = 99999, Gia = "ppr", KhoangMaxMm = 750, DkTyMm = 8, VatLieu = "PPR" });
            int soChiller = cu.Dong.Count(d => d.Loai == LoaiGiaDo.OngChiller);
            var daThay = cu.BoDongVatLieu(BangGiaDoHe.MacDinhOngNuoc());
            Assert.Equal(new[] { LoaiGiaDo.OngCapNuoc }, daThay);
            Assert.DoesNotContain(cu.Dong, d => !string.IsNullOrEmpty(d.VatLieu));
            Assert.Equal(750, cu.DongCho(LoaiGiaDo.OngCapNuoc, 25).KhoangMaxMm);          // bộ PP-R mặc định mới, không phải bộ thép 2100
            Assert.Equal(soChiller, cu.Dong.Count(d => d.Loai == LoaiGiaDo.OngChiller)); // loại khác giữ nguyên
            Assert.Empty(cu.BoDongVatLieu(BangGiaDoHe.MacDinhOngNuoc()));               // lần 2: không còn gì để thay
        }

        [Fact]
        public void Hop_thoai_can_doi_theo_man_hinh()
        {
            // anh 23/11: laptop 2560×1600 150 % (vùng làm việc DIP ≈ 1707×1019) → co; màn 2560×1440 100 % (2560×1392) → giãn, tối đa 1,15
            double laptop = HT2.Core.GiaoDien.CoCuaSo.TiLe(1706.7, 1018.7, 1010, 860);
            Assert.InRange(laptop, 0.84, 0.86);
            Assert.Equal(1.15, HT2.Core.GiaoDien.CoCuaSo.TiLe(2560, 1392, 1010, 860));
            Assert.Equal(0.72, HT2.Core.GiaoDien.CoCuaSo.TiLe(1280, 720, 1010, 860));   // màn nhỏ: không co quá 0,72 (chữ đọc được — thân cuộn)
            Assert.Equal(1, HT2.Core.GiaoDien.CoCuaSo.TiLe(0, 0, 1010, 860));
            Assert.Equal(30, HT2.Core.GiaoDien.CoCuaSo.Giua(0, 100, 40));
            Assert.Equal(0, HT2.Core.GiaoDien.CoCuaSo.Giua(0, 100, 140));             // dài hơn vùng: sát đầu
        }

        [Fact]
        public void Ee_ke_V2_ha_bo_xien_va_chan_cot()
        {
            // lệnh hạ bộ khi tường thấp / sàn, ê ke dưới: không vượt trần, không vượt bộ theo tay
            Assert.Equal(350, LuatEkeTuong.TamXien(2000, 400));
            Assert.Equal(350, LuatEkeTuong.TamXien(725, 700));
            Assert.Equal(200, LuatEkeTuong.TamXien(725, 300));
            Assert.Equal(0, LuatEkeTuong.TamXien(2000, 150));
            // cột: không xiên 150, có xiên R/2 + 70 (+ dày thép — đỉnh cột dưới cánh ngang tay); bu lông dưới 35 dưới điểm tim xiên, không xiên 110
            Assert.Equal(155, LuatEkeTuong.ChanCotMm(0, 5));
            Assert.Equal(326, LuatEkeTuong.ChanCotMm(500, 6));
            Assert.Equal(110, LuatEkeTuong.BuLongDuoiMm(0));
            Assert.Equal(210, LuatEkeTuong.BuLongDuoiMm(350));
        }

        [Fact]
        public void Bang_ee_ke_ong_nuoc_theo_vat_lieu_va_DN()
        {
            var b = BangGiaDoHe.MacDinhOngNuoc();
            Assert.Equal(4000, b.DongCho(LoaiGiaDo.EkeTuong, 50, "Black Steel").KhoangMaxMm);   // thép ≤ DN80: 4 m
            Assert.Equal(4500, b.DongCho(LoaiGiaDo.EkeTuong, 100, null).KhoangMaxMm);
            Assert.Equal(BangGiaDo.HoEkeTuongOngNuoc + " : V63x6", b.DongCho(LoaiGiaDo.EkeTuong, 200, null).Gia);
            // anh 23/11 bỏ vật liệu: một bộ dòng ê ke theo DN (ống nhựa đứng: lệnh lấy khoảng ≤ giá ngang cùng hệ + cỡ)
            Assert.Equal(4000, b.DongCho(LoaiGiaDo.EkeTuong, 20, "PPR_Tien Phong - PN10").KhoangMaxMm);
            Assert.Equal(3, b.Dong.Count(d => d.Loai == LoaiGiaDo.EkeTuong));
            Assert.DoesNotContain(b.Dong, d => !string.IsNullOrEmpty(d.VatLieu));
            Assert.All(b.Dong.Where(d => d.Loai == LoaiGiaDo.EkeTuong), d => Assert.Equal(10, d.DkTyMm));
            Assert.Equal(1500, BangGiaDoHe.MacDinhMangCap().DongCho(LoaiGiaDo.EkeTuong, 320).KhoangMaxMm);
            Assert.Equal(3000, BangGiaDo.MacDinh().DongCho(LoaiGiaDo.EkeTuong, 620).KhoangMaxMm);
        }

        [Fact]
        public void Bang_da_luu_thieu_loai_ong_dung_thi_bo_sung_khong_dung_dong_cu()
        {
            // bảng ống gió anh lưu trước khi có dòng "Ống đứng": 2 dòng đã sửa (khoảng 1500) — bổ sung đúng 2 dòng khung đứng, không đổi dòng cũ
            var cu = new BangGiaDo
            {
                Dong = new System.Collections.Generic.List<DongGiaDo>
                {
                    new DongGiaDo { Loai = LoaiGiaDo.OngGioChuNhat, TuMm = 0, DenMm = 99999, Gia = "X : A", KhoangMaxMm = 1500, DkTyMm = 10 },
                    new DongGiaDo { Loai = LoaiGiaDo.OngGioTron, TuMm = 0, DenMm = 99999, Gia = "X : B", KhoangMaxMm = 1500, DkTyMm = 10 },
                },
            };
            int soKhung = BangGiaDo.MacDinh().Dong.Count(d => d.Loai == LoaiGiaDo.KhungDung), soEke = BangGiaDo.MacDinh().Dong.Count(d => d.Loai == LoaiGiaDo.EkeTuong);
            Assert.True(soKhung > 0 && soEke > 0);
            int them = cu.BoSungLoai(BangGiaDo.MacDinh());
            // chỉ loại MỚI "Ống đứng" + "Ê ke tường"; "2 lớp" là loại cũ anh có thể đã xoá — không thêm lại
            Assert.Equal(soKhung + soEke, them);
            Assert.DoesNotContain(cu.Dong, d => d.Loai == LoaiGiaDo.OngGio2Lop);
            Assert.Equal(1500, cu.Dong[0].KhoangMaxMm);
            Assert.Contains(cu.Dong, d => d.Loai == LoaiGiaDo.KhungDung && d.Gia == BangGiaDo.HoKhungDungOngGio + " : V40x4");
            Assert.Contains(cu.Dong, d => d.Loai == LoaiGiaDo.EkeTuong && d.Gia.StartsWith(BangGiaDo.HoEkeTuongOngGio + " : "));
            Assert.Equal(BangGiaDo.DoiHienTai, cu.Doi);
            Assert.Equal(0, cu.BoSungLoai(BangGiaDo.MacDinh()));   // chạy lại không thêm

            // bảng đời mới, anh đã XOÁ dòng ống đứng / ê ke → giữ xoá
            var daXoa = BangGiaDo.MacDinh();
            daXoa.Dong.RemoveAll(d => d.Loai == LoaiGiaDo.KhungDung || d.Loai == LoaiGiaDo.EkeTuong);
            Assert.Equal(0, daXoa.BoSungLoai(BangGiaDo.MacDinh()));
            Assert.DoesNotContain(daXoa.Dong, d => d.Loai == LoaiGiaDo.KhungDung || d.Loai == LoaiGiaDo.EkeTuong);

            // bảng ĐỜI 1 (đã có "Ống đứng", anh xoá 1 dòng của nó) → chỉ thêm "Ê ke tường", không thêm lại dòng ống đứng
            var doi1 = BangGiaDo.MacDinh();
            doi1.Doi = 1;
            doi1.Dong.RemoveAll(d => d.Loai == LoaiGiaDo.EkeTuong);
            doi1.Dong.Remove(doi1.Dong.Last(d => d.Loai == LoaiGiaDo.KhungDung));
            Assert.Equal(soEke, doi1.BoSungLoai(BangGiaDo.MacDinh()));
            Assert.Equal(soKhung - 1, doi1.Dong.Count(d => d.Loai == LoaiGiaDo.KhungDung));

            // XML bảng cũ (không có trường Doi) đọc ra đời 0 → được bổ sung cả 2 loại
            var ser = new System.Xml.Serialization.XmlSerializer(typeof(BangGiaDo));
            var sw = new System.IO.StringWriter();
            ser.Serialize(sw, new BangGiaDo { Dong = { new DongGiaDo { Loai = LoaiGiaDo.OngGioChuNhat, DenMm = 99999, Gia = "X : A", KhoangMaxMm = 1700, DkTyMm = 10 } } });
            var xml = System.Text.RegularExpressions.Regex.Replace(sw.ToString(), @"\s*<Doi>\d+</Doi>", "");
            var docLai = (BangGiaDo)ser.Deserialize(new System.IO.StringReader(xml));
            Assert.Equal(0, docLai.Doi);
            Assert.Equal(soKhung + soEke, docLai.BoSungLoai(BangGiaDo.MacDinh()));

            // 3 vùng: mỗi bảng mặc định có dòng ê ke của ĐÚNG family vùng
            Assert.All(BangGiaDoHe.MacDinhOngNuoc().Dong.Where(d => d.Loai == LoaiGiaDo.EkeTuong), d => Assert.StartsWith(BangGiaDo.HoEkeTuongOngNuoc + " : ", d.Gia));
            Assert.All(BangGiaDoHe.MacDinhMangCap().Dong.Where(d => d.Loai == LoaiGiaDo.EkeTuong), d => Assert.StartsWith(BangGiaDo.HoEkeTuongMangCap + " : ", d.Gia));
            Assert.Contains(BangGiaDoHe.MacDinhOngNuoc().Dong, d => d.Loai == LoaiGiaDo.EkeTuong);
            Assert.Contains(BangGiaDoHe.MacDinhMangCap().Dong, d => d.Loai == LoaiGiaDo.EkeTuong);
        }

        static ThanhVienNhom T(int ma, string khoa, double u, double r, double day, double tu, double den)
            => new ThanhVienNhom { Ma = ma, Khoa = khoa, U = u, R = r, Day = day, Tu = tu, Den = den };

        [Fact]
        public void Cap_CHW_cung_day_sat_nhau_chung_gia_ca_tuyen()
        {
            var d = NhomOng.ChiaDoan(new[] { T(1, "CH", 0, 60, 3000, 0, 10000), T(2, "CH", 220, 60, 3000, 0, 10000) }, 300, 20, 1000);
            var n = Assert.Single(d);
            Assert.Equal(0, n.Tu, 6);
            Assert.Equal(10000, n.Den, 6);
            Assert.Equal(new[] { 1, 2 }, n.Ma);
        }

        [Theory]
        [InlineData("PCCC", 3000, 220)]    // khác nhóm hệ — anh bác dùng chung giá cho nhiều hệ
        [InlineData("CH", 3050, 220)]      // đáy lệch 50 > 20
        [InlineData("CH", 3000, 520)]      // khe 400 > 300
        [InlineData("CH", 3000, 60)]       // chồng nhau trên mặt bằng (khe −60) — không phải nằm cạnh
        public void Khong_du_dieu_kien_thi_moi_ong_gia_rieng(string khoa2, double day2, double u2)
            => Assert.Empty(NhomOng.ChiaDoan(new[] { T(1, "CH", 0, 60, 3000, 0, 10000), T(2, khoa2, u2, 60, day2, 0, 10000) }, 300, 20, 1000));

        [Fact]
        public void Chong_mot_phan_chi_chung_gia_tren_doan_chung_phan_con_lai_gia_rieng()
        {
            var a = T(1, "CH", 0, 60, 3000, 0, 10000);
            var b = T(2, "CH", 200, 60, 3000, 3000, 8000);
            var d = NhomOng.ChiaDoan(new[] { a, b }, 300, 20, 1000);
            var n = Assert.Single(d);
            Assert.Equal(3000, n.Tu, 6);
            Assert.Equal(8000, n.Den, 6);
            var ra = NhomOng.PhanRieng(a, d, 300);
            Assert.Equal(2, ra.Count);
            Assert.Equal(0, ra[0].TuMm, 6);
            Assert.Equal(2700, ra[0].DenMm, 6);
            Assert.Equal(8300, ra[1].TuMm, 6);
            Assert.Equal(10000, ra[1].DenMm, 6);
            Assert.Empty(NhomOng.PhanRieng(b, d, 300));
        }

        [Fact]
        public void Ong_thu_ba_vao_giua_chung_thi_doan_tach_theo_tap_ong()
        {
            var d = NhomOng.ChiaDoan(new[]
            {
                T(1, "CH", 0, 60, 3000, 0, 10000),
                T(2, "CH", 200, 60, 3000, 0, 10000),
                T(3, "CH", 400, 60, 3000, 0, 5000),
            }, 300, 20, 1000);
            Assert.Equal(2, d.Count);
            Assert.Equal(new[] { 1, 2, 3 }, d[0].Ma);
            Assert.Equal(5000, d[0].Den, 6);
            Assert.Equal(new[] { 1, 2 }, d[1].Ma);
            Assert.Equal(5000, d[1].Tu, 6);
            Assert.Equal(10000, d[1].Den, 6);
        }

        [Fact]
        public void Ong_khac_he_chen_giua_dut_chuoi()
        {
            var d = NhomOng.ChiaDoan(new[]
            {
                T(1, "CH", 0, 60, 3000, 0, 10000),
                T(2, "PCCC", 200, 40, 3000, 0, 10000),
                T(3, "CH", 400, 60, 3000, 0, 10000),
            }, 300, 20, 1000);
            Assert.Empty(d);
        }

        [Fact]
        public void Doan_di_chung_ngan_hon_muc_toi_thieu_bo()
            => Assert.Empty(NhomOng.ChiaDoan(new[] { T(1, "CH", 0, 60, 3000, 0, 10000), T(2, "CH", 200, 60, 3000, 9500, 12000) }, 300, 20, 1000));

        [Fact]
        public void Doan_tach_boi_ong_khong_lien_quan_van_gop_lien()
        {
            // ống 9 (khác hệ, xa) kết thúc giữa chừng tạo mốc 4000 — đoạn chung của 1 + 2 vẫn là MỘT đoạn 0–10000
            var d = NhomOng.ChiaDoan(new[]
            {
                T(1, "CH", 0, 60, 3000, 0, 10000),
                T(2, "CH", 200, 60, 3000, 0, 10000),
                T(9, "PCCC", 3000, 40, 3500, 0, 4000),
            }, 300, 20, 1000);
            var n = Assert.Single(d);
            Assert.Equal(0, n.Tu, 6);
            Assert.Equal(10000, n.Den, 6);
        }

        [Fact]
        public void Thanh_chung_phu_mep_ngoai_ca_nhom()
        {
            var t = NhomOng.Thanh(new[] { T(1, "CH", 0, 50, 0, 0, 1), T(2, "CH", 200, 50, 0, 0, 1) }, 25, 40);
            Assert.Equal(100, t.TamMm, 6);
            Assert.Equal(300 + 50 + 80, t.DaiMm, 6);
        }

        [Theory]
        // MEPSystemClassification mới (Revit 2024): nước ngưng / nước mưa → thoát; hồi nước nóng → cấp nước
        [InlineData("CondensateDrain", LoaiGiaDo.OngThoatNuoc)]
        [InlineData("Storm", LoaiGiaDo.OngThoatNuoc)]
        [InlineData("Recirculation", LoaiGiaDo.OngCapNuoc)]
        public void Phan_loai_moi_cua_Revit(string phanLoai, LoaiGiaDo mong)
        {
            Assert.Equal(mong, NhomHe.TheoPhanLoai(phanLoai));
            Assert.Equal(mong, NhomHe.NhanDien(phanLoai, "XYZ 1", "Khác"));
        }

        [Theory]
        // thoát nước dốc 1–2,5 % (TTXN: 1 %×802, 2 %×677, 2,5 %×453) trong bảng ống nước 5 % → ngang, không Cần kiểm vì dốc
        [InlineData(0.0, 6000, 5, KieuDoc.Ngang)]
        [InlineData(0.025, 6000, 5, KieuDoc.Ngang)]
        [InlineData(-0.05, 6000, 5, KieuDoc.Ngang)]
        // nhánh 45° (|sin| 0,707) ngắn: ống xuống đầu phun / đoạn lượn → ống bên đỡ; dài → bước sau
        [InlineData(0.707, 300, 5, KieuDoc.NganDungXien)]
        [InlineData(0.707, 1000, 5, KieuDoc.NganDungXien)]
        [InlineData(0.707, 1001, 5, KieuDoc.DungXien)]
        [InlineData(1.0, 3500, 5, KieuDoc.DungXien)]
        // máng cáp bảng 2 %: dốc 3 % là xiên
        [InlineData(0.03, 5000, 2, KieuDoc.DungXien)]
        public void Xet_doc(double sinDoc, double dai, double docToiDa, KieuDoc mong) => Assert.Equal(mong, LuatGiaDoHe.XetDoc(sinDoc, dai, docToiDa));

        [Fact]
        public void Phang_chi_toi_0_2_phan_tram()
        {
            Assert.True(LuatGiaDoHe.Phang(0));
            Assert.True(LuatGiaDoHe.Phang(-0.002));
            Assert.False(LuatGiaDoHe.Phang(0.01));   // thoát nước 1 % không gom giá chung
        }

        [Theory]
        [InlineData("Union", true, false, KieuQua.DiXuyen)]
        [InlineData("PipeFlange", true, false, KieuQua.DiXuyen)]
        [InlineData("PipeMechanicalCoupling", true, false, KieuQua.DiXuyen)]
        [InlineData("LadderCableTrayUnion", true, false, KieuQua.DiXuyen)]
        [InlineData("Tee", true, false, KieuQua.TeThang)]
        [InlineData("Cross", true, false, KieuQua.TeThang)]
        [InlineData("ChannelCableTrayTee", true, false, KieuQua.TeThang)]
        [InlineData("Elbow", true, false, KieuQua.Dung)]
        [InlineData("Transition", true, false, KieuQua.Dung)]
        [InlineData("Cap", true, false, KieuQua.Dung)]
        [InlineData(null, true, false, KieuQua.Dung)]
        [InlineData("Union", false, false, KieuQua.Dung)]      // thiết bị / đầu phun khai Union: không phải phụ kiện ống → dừng
        [InlineData("Union", true, true, KieuQua.Dung)]        // van (Pipe Accessories) luôn tách tuyến
        [InlineData("ValveNormal", false, true, KieuQua.Dung)]
        public void Phu_kien_tren_tuyen(string partType, bool laPhuKien, bool laVan, KieuQua mong)
            => Assert.Equal(mong, LuatGiaDoHe.KieuQuaPhuKien(partType, laPhuKien, laVan));

        [Fact]
        public void Dong_chung_khoang_nho_nhat_ty_lon_nhat()
        {
            var b = BangGiaDoHe.MacDinhOngNuoc();
            // cặp CHW DN100 (dòng đơn 3600, M12) + DN25 (2100, M10): cỡ nhóm = DN LỚN NHẤT 100 → "Nhiều ống" V50x5 → khoảng 2100, ty M12
            var d = LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 100, new[] { b.DongCho(LoaiGiaDo.OngChiller, 100), b.DongCho(LoaiGiaDo.OngChiller, 25) });
            Assert.Equal("HT2_GD_Trapeze_Ong_Nuoc : V50x5", d.Gia);
            Assert.Equal(2100, d.KhoangMaxMm);
            Assert.Equal(12, d.DkTyMm);
            // bảng giữ nguyên (trả bản sao)
            Assert.Equal(4800, b.DongCho(LoaiGiaDo.OngNuocChung, 100).KhoangMaxMm);
            Assert.Equal(10, b.DongCho(LoaiGiaDo.OngNuocChung, 100).DkTyMm);
            // thanh theo DN lớn nhất (tieu_chuan 7.4): ≤ DN80 V40x4 · DN80–150 V50x5 · > DN150 V63x6
            Assert.Equal("HT2_GD_Trapeze_Ong_Nuoc : V40x4", LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 80, null).Gia);
            Assert.Equal("HT2_GD_Trapeze_Ong_Nuoc : V50x5", LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 150, null).Gia);
            Assert.Equal("HT2_GD_Trapeze_Ong_Nuoc : V63x6", LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 200, null).Gia);
            // 2 × DN200 thép: V63x6, khoảng 4200, ty M16 (cỡ lớn nhất anh dùng)
            var d200 = LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 200, new[] { b.DongCho(LoaiGiaDo.OngChiller, 200), b.DongCho(LoaiGiaDo.OngChiller, 200) });
            Assert.Equal(4200, d200.KhoangMaxMm);
            Assert.Equal(16, d200.DkTyMm);
            // nhóm ống nhựa nhỏ (PPR DN25 M8 ×2): ty = max(dòng nhóm M10, M8) = M10
            Assert.Equal(10, LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 25, new[] { b.DongCho(LoaiGiaDo.OngCapNuoc, 25, PPR), b.DongCho(LoaiGiaDo.OngCapNuoc, 25, PPR) }).DkTyMm);
            // dòng thành viên thiếu (bảng anh xoá) bỏ qua, bảng không có dòng nhóm → null
            Assert.Equal(4800, LuatGiaDoHe.DongChung(b, LoaiGiaDo.OngNuocChung, 100, new DongGiaDo[] { null }).KhoangMaxMm);
            Assert.Null(LuatGiaDoHe.DongChung(BangGiaDoHe.MacDinhMangCap(), LoaiGiaDo.OngNuocChung, 500, null));
            // máng: 2 máng 300 sát nhau → rộng 650 → V50x5, khoảng 1500
            var m = BangGiaDoHe.MacDinhMangCap();
            var dm = LuatGiaDoHe.DongChung(m, LoaiGiaDo.MangCap, 650, new[] { m.DongCho(LoaiGiaDo.MangCap, 300), m.DongCho(LoaiGiaDo.MangCap, 300) });
            Assert.Equal("HT2_GD_Trapeze_Mang_Cap : V50x5", dm.Gia);
            Assert.Equal(1500, dm.KhoangMaxMm);
        }

        [Fact]
        public void Khoa_nhom_va_he_chung()
        {
            Assert.Equal(LuatGiaDoHe.KhoaNhom(LoaiGiaDo.OngChiller), LuatGiaDoHe.KhoaNhom(LoaiGiaDo.OngChiller));
            Assert.NotEqual(LuatGiaDoHe.KhoaNhom(LoaiGiaDo.OngChiller), LuatGiaDoHe.KhoaNhom(LoaiGiaDo.OngPCCC));
            Assert.Equal(LuatGiaDoHe.KhoaMang(null), LuatGiaDoHe.KhoaMang(" "));
            Assert.NotEqual(LuatGiaDoHe.KhoaMang("Điện động lực"), LuatGiaDoHe.KhoaMang("ELV"));
            Assert.Equal("Hydronic Supply / Hydronic Return", LuatGiaDoHe.HeChung(new[] { "Hydronic Supply", "Hydronic Return", "Hydronic Supply", "", null }));
        }

        [Fact]
        public void Vung_cam_tap_va_than_phu_kien()
        {
            var t = LuatGiaDoHe.VungTap(1000, 50, 150);
            Assert.Equal(825, t.TuMm, 6);
            Assert.Equal(1175, t.DenMm, 6);
            var t0 = LuatGiaDoHe.VungTap(1000, 0, 150);   // cỡ nhánh không đọc được → 300
            Assert.Equal(700, t0.TuMm, 6);
            var th = LuatGiaDoHe.VungThan(2200, 2000, 150);
            Assert.Equal(1850, th.TuMm, 6);
            Assert.Equal(2350, th.DenMm, 6);
        }

        [Fact]
        public void Can_dem_qua_5mm()
        {
            Assert.False(LuatGiaDoHe.CanDem(5));
            Assert.True(LuatGiaDoHe.CanDem(5.1));
        }

        [Fact]
        public void Phan_ngoai_doan_giu_phan_ngoai_khoang_bo()
        {
            var ra = NhomOng.PhanNgoai(0, 10000, new[] { new VungCam(6000, 8000), new VungCam(2000, 3000) }, 300);
            Assert.Equal(3, ra.Count);
            Assert.Equal(0, ra[0].TuMm, 6);
            Assert.Equal(1700, ra[0].DenMm, 6);
            Assert.Equal(3300, ra[1].TuMm, 6);
            Assert.Equal(5700, ra[1].DenMm, 6);
            Assert.Equal(8300, ra[2].TuMm, 6);
            Assert.Equal(10000, ra[2].DenMm, 6);
            Assert.Empty(NhomOng.PhanNgoai(0, 5000, new[] { new VungCam(-100, 5200) }, 0));
            Assert.Single(NhomOng.PhanNgoai(0, 5000, null, 300));
        }
    }
}
