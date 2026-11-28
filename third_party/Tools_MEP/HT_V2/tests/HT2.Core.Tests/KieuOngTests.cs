using System.Linq;
using HT2.Core.KetQua;
using HT2.Core.Luat;
using Xunit;

namespace HT2.Core.Tests
{
    public class KieuOngTests
    {
        static readonly string[] TypeCoSan = { "T_C", "T_TDC", "T_V" };

        static BangKieuOng BangDu()
        {
            var b = BangKieuOng.MacDinh();
            b.Dong[0].DuctType = "T_C"; b.Dong[1].DuctType = "T_TDC"; b.Dong[2].DuctType = "T_V";
            return b;
        }

        static QuyetDinhKieu QD(double w, double h, string typeHienTai = "Khác", BangKieuOng b = null, HinhOng hinh = HinhOng.ChuNhat)
            => DoiKieuOngLuat.QuyetDinh(hinh, w, h, typeHienTai, b ?? BangDu(), t => TypeCoSan.Contains(t));

        [Theory]
        [InlineData(500, 300, "C")]
        [InlineData(599, 300, "C")]
        [InlineData(300, 599.995, "TDC")]   // 600 mm sau đổi đơn vị (sai số) → TDC, như v1 cộng dung sai 0,01
        [InlineData(600, 300, "TDC")]       // anh Vĩnh: < 600 là C, từ 600 là TDC
        [InlineData(1200, 400, "TDC")]
        [InlineData(400, 2499, "TDC")]
        [InlineData(2500, 500, "V")]
        [InlineData(3000, 800, "V")]
        public void Bang_mac_dinh_theo_canh_lon(double w, double h, string kieu)
        {
            var q = QD(w, h);
            Assert.Equal(KetLuanKieu.Doi, q.KetLuan);
            Assert.Equal(kieu, q.Dong.Kieu);
            Assert.Equal("T_" + kieu, q.TypeDich);
        }

        [Fact]
        public void Dai_dot_mac_dinh_C_V_1180_TDC_1110()
        {
            // anh xác nhận 13/10/2026: TDC dài nhất 1110, C và V dài nhất 1180 (v1 CmdDuctKind để V 1110 là sai)
            var b = BangKieuOng.MacDinh();
            Assert.Equal(1180, b.DongCho(400).DaiDot);
            Assert.Equal(1110, b.DongCho(600).DaiDot);
            Assert.Equal(1180, b.DongCho(2600).DaiDot);
            Assert.Equal(1180, BangKieuOng.DaiDotBanDau("V"));
            Assert.Equal(1180, BangKieuOng.DaiDotBanDau("C"));
            Assert.Equal(1110, BangKieuOng.DaiDotBanDau("TDC"));
            Assert.Empty(b.KiemTra());
        }

        [Fact]
        public void Ly_do_khong_co_dong_noi_ro_truong_hop()
        {
            Assert.Contains("chưa có dòng nào", QD(400, 300, b: new BangKieuOng()).LyDo);
            var b = new BangKieuOng();
            b.Dong.Add(new DongKieuOng { Tu = 200, Den = 1000, Kieu = "C", DuctType = "T_C", DaiDot = 1180 });
            Assert.Contains("nhỏ hơn mốc đầu", QD(150, 100, b: b).LyDo);
            Assert.Contains("vượt dòng cuối", QD(1200, 300, b: b).LyDo);
        }

        [Fact]
        public void Kiem_bang_bao_dai_dot_bat_thuong()
        {
            var b = BangKieuOng.MacDinh();
            b.Dong[0].DaiDot = 1.18;    // gõ "1.180" kiểu Việt
            Assert.Contains(b.KiemTra(), s => s.Contains("bất thường"));
            b.Dong[0].DaiDot = 7000;
            Assert.Contains(b.KiemTra(), s => s.Contains("bất thường"));
        }

        [Fact]
        public void Da_dung_type_thi_giu_nguyen_co_ly_do()
        {
            var q = QD(500, 300, "T_C");
            Assert.Equal(KetLuanKieu.DaDung, q.KetLuan);
            Assert.Contains("Đã đúng kiểu C", q.LyDo);
        }

        [Fact]
        public void Bang_co_khoang_ho_500_601_bao_ro()
        {
            // Bảng kiểu v1 anh đang dùng: C 0–500, TDC 601–2500 (tên type đổi thành tên trung tính)
            var b = new BangKieuOng();
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 500, Kieu = "C", DuctType = "T_C", DaiDot = 1180 });
            b.Dong.Add(new DongKieuOng { Tu = 601, Den = 2500, Kieu = "TDC", DuctType = "T_TDC", DaiDot = 1110 });

            var vd = b.KiemTra();
            Assert.Contains(vd, s => s.Contains("500–601 mm không có dòng nào"));
            Assert.Contains(vd, s => s.Contains("từ 2500 mm trở lên không có dòng nào"));

            Assert.Equal(KetLuanKieu.KhongCoDong, QD(500, 300, b: b).KetLuan);   // 500 + 0,01 ≥ 500 → không còn thuộc C
            Assert.Equal(KetLuanKieu.KhongCoDong, QD(600, 300, b: b).KetLuan);
            Assert.Equal(KetLuanKieu.Doi, QD(499, 300, b: b).KetLuan);
            Assert.Equal(KetLuanKieu.Doi, QD(601, 300, b: b).KetLuan);
            Assert.Equal(KetLuanKieu.KhongCoDong, QD(2600, 300, b: b).KetLuan);
            var lyDo = QD(600, 300, b: b).LyDo;
            Assert.Contains("Cạnh lớn 600 mm", lyDo);
            Assert.Contains("khoảng hở", lyDo);
            Assert.Contains("không có dòng nào", lyDo);
            Assert.Contains("vượt dòng cuối", QD(2600, 300, b: b).LyDo);
        }

        [Fact]
        public void Kiem_bang_chong_lan_kieu_la_khoang_nguoc_bang_rong()
        {
            var b = new BangKieuOng();
            Assert.Contains("rỗng", b.KiemTra().Single());
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 700, Kieu = "C", DaiDot = 1180 });
            b.Dong.Add(new DongKieuOng { Tu = 600, Den = 0, Kieu = "TDC", DaiDot = 1110 });
            b.Dong.Add(new DongKieuOng { Tu = 900, Den = 800, Kieu = "X", DaiDot = 0 });
            var vd = b.KiemTra();
            Assert.Contains(vd, s => s.Contains("chồng"));
            Assert.Contains(vd, s => s.Contains("không thuộc C / TDC / V"));
            Assert.Contains(vd, s => s.Contains("không bao giờ khớp"));
            Assert.Contains(vd, s => s.Contains("dài đốt phải > 0"));
        }

        [Fact]
        public void Chua_chon_type_va_du_an_khong_co_type()
        {
            var b = BangDu();
            b.Dong[0].DuctType = "";
            Assert.Equal(KetLuanKieu.ChuaChonType, QD(400, 300, b: b).KetLuan);
            b.Dong[1].DuctType = "Type dự án khác";
            var q = QD(800, 300, b: b);
            Assert.Equal(KetLuanKieu.DuAnKhongCoType, q.KetLuan);
            Assert.Contains("Type dự án khác", q.LyDo);
        }

        [Theory]
        [InlineData(HinhOng.Tron, 300, 300, KetLuanKieu.KhongPhaiChuNhat)]
        [InlineData(HinhOng.ChuNhat, 0, 300, KetLuanKieu.KichThuocLoi)]
        [InlineData(HinhOng.ChuNhat, double.NaN, 300, KetLuanKieu.KichThuocLoi)]
        public void Ong_khong_hop_le(HinhOng hinh, double w, double h, KetLuanKieu kl)
            => Assert.Equal(kl, QD(w, h, hinh: hinh).KetLuan);

        [Theory]
        [InlineData("01.REC_Union(C Flanged) : Standard", "C")]
        [InlineData("02.REC Union (TDC Flanged) : Standard", "TDC")]
        [InlineData("Radius Elbows / Taps_TDC", "TDC")]
        [InlineData("VHT_M_DF_Rec_TDC_Union : VHT_Type1", "TDC")]
        [InlineData("03.REC Union (V Flanged)", "V")]
        [InlineData("HT_V", "V")]
        [InlineData("Duct V Flanged", "V")]
        [InlineData("V_Flanged", "V")]
        [InlineData("GIÓ CẤP LẠNH", null)]
        [InlineData("ROD Union (C Flanged)", null)]
        [InlineData("", null)]
        // soát 23/11 #25: chữ Việt có dấu (dựng sẵn — viết bằng mã \u để tệp lưu kiểu nào cũng đúng) là CHỮ: "V" đầu từ "Vệ / Vào / Văn / VÙNG"
        // không phải kiểu V (trước đây [^A-Za-z] coi "ệ" là "không phải chữ" → đoán V, tự điền dòng V ≥ 2500)
        [InlineData("GIÓ HÚT VỆ SINH", null)]
        [InlineData("Ống gió hút Vệ sinh", null)]
        [InlineData("Gió Vào", null)]
        [InlineData("Văn phòng", null)]
        [InlineData("ỐNG GIÓ VÙNG 1", null)]
        public void Goi_y_kieu_theo_ten(string ten, string kieu) => Assert.Equal(kieu, DoiKieuOngLuat.GoiYKieuTheoTen(ten));

        [Fact]
        public void Type_ten_tieng_Viet_co_chu_V_dau_tu_khong_tu_dien_dong_V()
        {
            var types = new[] { "Duct C Flanged", "Radius Elbows / Taps_TDC", "GIÓ HÚT VỆ SINH" };
            var b = BangKieuOng.MacDinh();
            DoiKieuOngLuat.GoiYChoDongTrong(b, types);
            Assert.Equal("", b.Dong[2].DuctType);   // dòng V ≥ 2500 không bị điền type "hút vệ sinh"
            Assert.Empty(DoiKieuOngLuat.UngVienTheoKieu("V", types));
            Assert.Contains("không có type nào", DoiKieuOngLuat.CauGoiYType("V", types));
        }

        [Fact]
        public void Goi_y_dien_type_trong_hoac_khong_co()
        {
            var b = BangKieuOng.MacDinh();
            b.Dong[1].DuctType = "Không có";
            var ghi = DoiKieuOngLuat.GoiYChoDongTrong(b, new[] { "Ống thường", "Radius Elbows / Taps_TDC", "Duct C Flanged" });
            Assert.Equal("Duct C Flanged", b.Dong[0].DuctType);
            Assert.Equal("Radius Elbows / Taps_TDC", b.Dong[1].DuctType);
            Assert.Equal("", b.Dong[2].DuctType);      // không có type V → để trống, lệnh sẽ báo "chưa chọn Duct Type"
            Assert.Equal(2, ghi.Count);
        }

        [Fact]
        public void Chong_lan_la_loi_chan_cau_bao_neu_so_dong_va_kieu()
        {
            // đặc tả C23: C [0;600), TDC [500;2500) → chặn cả lệnh, không đoán dòng nào thắng (v1: dòng đầu thắng, ống 550 thành C, im lặng)
            var b = new BangKieuOng();
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DuctType = "T_C", DaiDot = 1180 });
            b.Dong.Add(new DongKieuOng { Tu = 500, Den = 2500, Kieu = "TDC", DuctType = "T_TDC", DaiDot = 1110 });
            var chan = Assert.Single(b.LoiChan());
            Assert.StartsWith("Dòng 2 (TDC, 500–2500 mm) chồng lên dòng 1 (C, 0–600 mm) ở khoảng 500–600 mm", chan);
            // thiếu dòng ≥ 2500 chỉ là vấn đề KHÔNG chặn (ống rơi vào đó tự có lý do riêng)
            Assert.Contains(b.VanDeKhongChan(), s => s.Contains("từ 2500 mm trở lên không có dòng nào (sau dòng 2 (TDC))"));
            Assert.Equal(b.KiemTra().Count, b.LoiChan().Count + b.VanDeKhongChan().Count);
        }

        [Fact]
        public void Bang_khong_sap_cau_bao_dung_so_dong_va_ChuanHoa_sap_theo_Tu()
        {
            // TDC [600;2500) đứng đầu, C [0;700) thêm ở cuối: câu báo gọi đúng số dòng anh thấy (trước đây gắn câu vào dòng có Từ lớn hơn, dễ hiểu ngược)
            var b = new BangKieuOng();
            b.Dong.Add(new DongKieuOng { Tu = 600, Den = 2500, Kieu = "TDC", DaiDot = 1110 });
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 700, Kieu = "C", DaiDot = 1180 });
            Assert.StartsWith("Dòng 1 (TDC, 600–2500 mm) chồng lên dòng 2 (C, 0–700 mm) ở khoảng 600–700 mm", Assert.Single(b.LoiChan()));
            b.ChuanHoa();   // đọc / lưu bảng → sắp theo Từ như v1
            Assert.Equal(new[] { "C", "TDC" }, b.Dong.Select(d => d.Kieu).ToArray());
            Assert.StartsWith("Dòng 2 (TDC, 600–2500 mm) chồng lên dòng 1 (C, 0–700 mm)", Assert.Single(b.LoiChan()));
        }

        [Fact]
        public void ChuanHoa_sap_on_dinh_giu_doi_tuong_danh_sach()
        {
            var b = new BangKieuOng();
            var ds = b.Dong;
            b.Dong.Add(new DongKieuOng { Tu = 2500, Den = 0, Kieu = "V", DaiDot = 1180 });
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DuctType = "A", DaiDot = 1180 });
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DuctType = "B", DaiDot = 1180 });
            b.ChuanHoa();
            Assert.Same(ds, b.Dong);
            Assert.Equal(new[] { "A", "B", "" }, b.Dong.Select(d => d.DuctType).ToArray());   // cùng mốc 'từ' giữ thứ tự cũ
        }

        [Fact]
        public void Sua_nham_Den_ve_0_thanh_chong_lan_chan()
        {
            // rà soát 21/11 ca 1: dòng C sửa nhầm Đến = 0 (không giới hạn) → trước đây MỌI ống (cả 1200x400, 2600x600) bị đổi sang C, báo Xong
            var b = BangDu();
            b.Dong[0].Den = 0;
            var chan = b.LoiChan();
            Assert.Equal(2, chan.Count);
            Assert.Contains(chan, s => s.StartsWith("Dòng 2 (TDC, 600–2500 mm) chồng lên dòng 1 (C, ≥ 0 mm) ở khoảng 600–2500 mm"));
            Assert.Contains(chan, s => s.StartsWith("Dòng 3 (V, ≥ 2500 mm) chồng lên dòng 1 (C, ≥ 0 mm) ở khoảng ≥ 2500 mm"));
            Assert.Empty(BangDu().KiemTraDayDu());   // bảng mặc định đủ type: không vấn đề nào
        }

        [Fact]
        public void Phan_loai_loi_chan_va_khong_chan()
        {
            var b = new BangKieuOng();
            Assert.True(Assert.Single(b.KiemTraDayDu()).Chan);                                    // bảng rỗng: chặn
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 500, Kieu = "C", DaiDot = 1.18 });          // dài đốt bất thường: không chặn
            b.Dong.Add(new DongKieuOng { Tu = 601, Den = 2500, Kieu = "TDC", DaiDot = 1110 });    // hở 500–601 + thiếu dòng cuối: không chặn
            Assert.Empty(b.LoiChan());
            var kc = b.VanDeKhongChan();
            Assert.Contains(kc, s => s.Contains("bất thường"));
            Assert.Contains(kc, s => s.Contains("500–601 mm không có dòng nào (giữa dòng 1 (C) và dòng 2 (TDC))"));
            Assert.Contains(kc, s => s.Contains("từ 2500 mm trở lên không có dòng nào (sau dòng 2 (TDC))"));

            b.Dong.Add(new DongKieuOng { Tu = 3000, Den = 2800, Kieu = "V", DaiDot = 1180 });       // Từ ≥ Đến: chặn
            b.Dong.Add(new DongKieuOng { Tu = 2500, Den = 0, Kieu = "X", DaiDot = 1180 });          // kiểu lạ: chặn
            b.Dong.Add(new DongKieuOng { Tu = double.NaN, Den = 0, Kieu = "V", DaiDot = 1180 });   // mốc không phải số: chặn
            var chan = b.LoiChan();
            Assert.Equal(3, chan.Count);
            Assert.Contains(chan, s => s.StartsWith("Dòng 3 (V, 3000–2800 mm)") && s.Contains("không bao giờ khớp"));
            Assert.Contains(chan, s => s.StartsWith("Dòng 4 (X, ≥ 2500 mm)") && s.Contains("không thuộc C / TDC / V"));
            Assert.Contains(chan, s => s.StartsWith("Dòng 5") && s.Contains("không phải số"));
            Assert.DoesNotContain(b.VanDeKhongChan(), s => s.Contains("trở lên"));   // dòng X ≥ 2500 vẫn phủ tới vô hạn
        }

        [Fact]
        public void Noi_lien_moc_khe_thuoc_dong_tren_cho_chong_dong_sau_thang()
        {
            // bảng thật của anh (21/11): 0–600 C, 601–2500 TDC → ống 600 rơi khe; nhập kiểu "0–600" nghĩa là 600 vẫn C
            var b = new BangKieuOng();
            b.Dong.Add(new DongKieuOng { Tu = 601, Den = 2500, Kieu = "TDC", DaiDot = 1110 });
            b.Dong.Add(new DongKieuOng { Tu = 0, Den = 600, Kieu = "C", DaiDot = 1180 });
            var ghi = b.NoiLienMoc();
            Assert.Equal("C", b.Dong[0].Kieu);                    // sắp theo Từ
            Assert.Equal(601, b.Dong[0].Den);                     // khe 600–601 về dòng trên
            Assert.Equal(601, b.Dong[1].Tu);
            Assert.Equal(2500, b.Dong[1].Den);                    // dòng cuối giữ Đến
            Assert.Contains(ghi, s => s.Contains("nối khe 600–601"));
            Assert.Equal("C", b.DongCho(600).Kieu);
            Assert.Equal("TDC", b.DongCho(601).Kieu);
            Assert.DoesNotContain(b.KiemTraDayDu(), v => v.MoTa.Contains("không có dòng nào (giữa"));

            // chồng lấn + dòng giữa không giới hạn + dòng đầu không từ 0
            var c = new BangKieuOng();
            c.Dong.Add(new DongKieuOng { Tu = 100, Den = 700, Kieu = "C", DaiDot = 1180 });
            c.Dong.Add(new DongKieuOng { Tu = 600, Den = 0, Kieu = "TDC", DaiDot = 1110 });
            c.Dong.Add(new DongKieuOng { Tu = 2500, Den = 0, Kieu = "V", DaiDot = 1180 });
            var g2 = c.NoiLienMoc();
            Assert.Equal(0, c.Dong[0].Tu);
            Assert.Equal(600, c.Dong[0].Den);                     // chồng 600–700: dòng sau thắng
            Assert.Equal(2500, c.Dong[1].Den);                    // TDC hết vô hạn → tới chỗ V bắt đầu
            Assert.Equal(0, c.Dong[2].Den);
            Assert.Equal(3, g2.Count);
            Assert.Empty(c.LoiChan());

            Assert.Empty(BangKieuOng.MacDinh().NoiLienMoc());    // bảng mặc định vốn liền mốc
        }

        [Fact]
        public void Van_de_dai_dot_chi_cho_chia_ong()
        {
            var b = BangKieuOng.MacDinh();
            b.Dong[0].DaiDot = 1.18;
            var vd = Assert.Single(b.KiemTraDayDu());
            Assert.True(vd.ChiChiaOng);
            Assert.False(vd.Chan);
            b.Dong[0].DaiDot = 1180;
            b.Dong[0].Den = 700;                                  // chồng: không phải vấn đề dài đốt
            Assert.All(b.KiemTraDayDu(), v => Assert.False(v.ChiChiaOng));
        }

        [Fact]
        public void Goi_y_nhieu_ung_vien_thi_khong_tu_dien_va_liet_ke()
        {
            // dự án TD có cả "Radius Elbows / Taps_TDC" (46 ống) và "Tap_TDC Flanged" (123 ống): v1 lấy type đứng đầu ABC → đổi sai hàng loạt
            var types = new[] { "Tap_TDC Flanged", "Radius Elbows / Taps_TDC", "Duct C Flanged", "Tap_TDC Flanged" };
            var b = BangKieuOng.MacDinh();
            var ghi = DoiKieuOngLuat.GoiYChoDongTrong(b, types);
            Assert.Equal("Duct C Flanged", b.Dong[0].DuctType);   // đúng 1 ứng viên C → điền
            Assert.Equal("", b.Dong[1].DuctType);                 // 2 ứng viên TDC → để trống cho anh chọn
            Assert.Equal("", b.Dong[2].DuctType);                 // không có type V
            var tdc = Assert.Single(ghi, s => s.StartsWith("Kiểu TDC"));
            Assert.Contains("KHÔNG tự điền", tdc);
            Assert.Contains("\"Radius Elbows / Taps_TDC\", \"Tap_TDC Flanged\"", tdc);

            // dòng đang ghi type dự án không có → giữ nguyên, không đè bằng type đứng đầu ABC
            b.Dong[1].DuctType = "Type dự án khác";
            DoiKieuOngLuat.GoiYChoDongTrong(b, types);
            Assert.Equal("Type dự án khác", b.Dong[1].DuctType);

            // phần gợi ý trong lý do của lệnh cũng liệt kê hết
            var cau = DoiKieuOngLuat.CauGoiYType("TDC", types);
            Assert.Contains("2 type", cau);
            Assert.Contains("\"Radius Elbows / Taps_TDC\", \"Tap_TDC Flanged\"", cau);
            Assert.Equal("Gợi ý: \"Duct C Flanged\".", DoiKieuOngLuat.CauGoiYType("C", types));
            Assert.Contains("không có type nào", DoiKieuOngLuat.CauGoiYType("V", types));
            Assert.Empty(DoiKieuOngLuat.UngVienTheoKieu("X", types));   // kiểu lạ: không có ứng viên
        }

        [Fact]
        public void Vung_chon_khong_co_ong_CN_bao_ly_do_khong_loi_tool()
        {
            // ca C27: chọn sẵn 4 ống tròn + 2 cút rồi bấm lệnh → khung trả RỖNG + ngoài phạm vi (không mở quét chọn);
            // lệnh đăng ký các phần tử đó, ghi dòng theo loại + 1 dòng Không làm được nêu lý do → mọi phần tử có kết cục, không "lỗi tool"
            var loai = new[] { "Ống gió tròn", "Duct Fittings", "Ống gió tròn", "Ống gió tròn", "Duct Fittings", "Ống gió tròn" };
            var lyDo = DoiKieuOngLuat.LyDoVungChonKhongCoOngChuNhat(loai);
            Assert.StartsWith("Vùng chọn có 6 phần tử nhưng không có ống gió chữ nhật (4 Ống gió tròn, 2 Duct Fittings)", lyDo);
            Assert.Contains("chọn ống gió chữ nhật rồi chạy lại", lyDo);

            var bc = new BaoCao("Đổi kiểu ống gió");
            long[] tron = { 1, 2, 3, 4 }, cut = { 5, 6 };
            bc.DauVao(new long[0]);                    // danh sách ống CN rỗng
            bc.DauVao(tron.Concat(cut));               // BaoNgoaiPhamVi
            bc.CanKiem("Ống gió tròn (4)", "Ống tròn không theo bảng kiểu ống chữ nhật. Giữ nguyên.", tron);
            bc.CanKiem("Duct Fittings (2)", "Không phải ống gió chữ nhật — lệnh này không đổi, giữ nguyên.", cut);
            bc.KhongLam("Không có ống gió chữ nhật trong vùng chọn", lyDo, tron.Concat(cut));
            bc.DongLai();
            Assert.Empty(bc.LoiTool);
            Assert.Equal(6, bc.SoLuong(Muc.KhongLam));
            Assert.Equal(0, bc.SoLuong(Muc.Xong));
        }

        [Fact]
        public void Nhap_bang_v1_dung_dinh_dang_va_chuan_hoa()
        {
            const string xml = @"<?xml version=""1.0""?>
<DuctKindTable xmlns:xsd=""http://www.w3.org/2001/XMLSchema"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
  <Rows>
    <DuctKindRow><From>0</From><To>500</To><Kind>C</Kind><DuctType>T_C</DuctType><Joint>J_C : Standard</Joint><DaiDot>1180</DaiDot></DuctKindRow>
    <DuctKindRow><From>601</From><To>2500</To><Kind>TDC</Kind><DuctType>T_TDC</DuctType><Joint>J_TDC : Standard</Joint></DuctKindRow>
  </Rows>
</DuctKindTable>";
            var b = DoiKieuOngLuat.NhapTuV1(xml);
            Assert.NotNull(b);
            Assert.Equal(2, b.Dong.Count);
            Assert.Equal(1110, b.Dong[1].DaiDot);        // thiếu cột dài đốt → giá trị ban đầu theo kiểu
            Assert.Equal(3000, b.DaiDotOngTron);         // thiếu → mặc định
            Assert.Equal("J_C : Standard", b.Dong[0].MoiNoi);
            Assert.Null(DoiKieuOngLuat.NhapTuV1("<Khac/>"));
            Assert.Null(DoiKieuOngLuat.NhapTuV1("không phải xml"));
        }
    }
}
