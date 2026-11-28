using System;
using System.Linq;

namespace HT2.Core.GiaoDien
{
    /// <summary>
    /// CỠ HỘP THOẠI CÂN ĐỐI THEO MÀN HÌNH (anh 23/11: "tự nhận diện màn hình tỷ lệ 150 % hoặc 100 % để hộp thoại xuất hiện cân đối tránh quá to hoặc
    /// quá nhỏ"; chiều 23/11: "tỷ lệ hộp thoại mặc định hoặc tự động để tương lai tool phát triển cho cộng đồng"). Vùng làm việc tính bằng DIP của WPF
    /// (laptop 2560×1600 ở 150 % ≈ 1707×1019; màn 2560×1440 ở 100 % = 2560×1392).
    /// - TỰ ĐỘNG (mặc định, <c>phanTram = 0</c>): hộp thoại cao ≈ <see cref="PhanCao"/> vùng, rộng ≤ <see cref="PhanRong"/> vùng, tỉ lệ trong
    ///   [<see cref="TiLeMin"/>, <see cref="TiLeMax"/>] (laptop 150 %: ≈ 0,8; màn 2K 100 %: ≈ 1,1). Cửa sổ LỚN (danh sách bốc KL, bảng kết quả) chiếm tới
    ///   <see cref="PhanCaoLon"/> × <see cref="PhanRongLon"/> vùng và KHÔNG phóng nội dung quá cỡ thiết kế.
    /// - NGƯỜI DÙNG CHỌN (<c>phanTram</c> &gt; 0, mọi máy / mọi màn): đúng tỉ lệ chọn, chỉ co lại cho LỌT màn (≤ <see cref="PhanLotMan"/> vùng).
    /// </summary>
    public static class CoCuaSo
    {
        public const double PhanCao = 0.72, PhanRong = 0.62, TiLeMin = 0.72, TiLeMax = 1.15;

        /// <summary>Cửa sổ lớn: phần vùng tối đa + không phóng quá cỡ thiết kế ở chế độ tự động.</summary>
        public const double PhanCaoLon = 0.92, PhanRongLon = 0.94, TiLeMaxLon = 1.0;

        /// <summary>Tỉ lệ người dùng chọn: giới hạn phần trăm + phần vùng tối đa để cửa sổ vẫn lọt màn.</summary>
        public const int PhanTramMin = 60, PhanTramMax = 200;
        public const double PhanLotMan = 0.96;

        /// <summary>Các mức trong menu tỷ lệ (phần trăm); 0 = Tự động.</summary>
        public static readonly int[] MucChon = { 0, 80, 90, 100, 110, 125, 150, 175 };

        /// <summary>Tỉ lệ TỰ ĐỘNG cho hộp thoại thiết kế <paramref name="rongChuan"/> × <paramref name="caoChuan"/> (DIP) trên vùng làm việc (DIP).</summary>
        public static double TiLe(double vungRong, double vungCao, double rongChuan, double caoChuan) => TiLe(vungRong, vungCao, rongChuan, caoChuan, 0, false);

        /// <param name="phanTram">0 = tự động; &gt; 0 = người dùng chọn (co lại cho lọt màn).</param>
        /// <param name="lon">Cửa sổ lớn (chiếm gần hết vùng, tự động không phóng quá cỡ thiết kế).</param>
        public static double TiLe(double vungRong, double vungCao, double rongChuan, double caoChuan, int phanTram, bool lon)
        {
            bool coVung = vungRong > 0 && vungCao > 0 && rongChuan > 0 && caoChuan > 0;
            if (phanTram > 0)
            {
                double p = Math.Max(PhanTramMin, Math.Min(PhanTramMax, phanTram)) / 100.0;
                if (!coVung) return p;
                double lot = Math.Min(PhanLotMan * vungCao / caoChuan, PhanLotMan * vungRong / rongChuan);
                return Math.Round(Math.Max(PhanTramMin / 100.0, Math.Min(p, lot)), 3);
            }
            if (!coVung) return 1;
            double s = lon
                ? Math.Min(PhanCaoLon * vungCao / caoChuan, PhanRongLon * vungRong / rongChuan)
                : Math.Min(PhanCao * vungCao / caoChuan, PhanRong * vungRong / rongChuan);
            return Math.Round(Math.Max(TiLeMin, Math.Min(lon ? TiLeMaxLon : TiLeMax, s)), 3);
        }

        /// <summary>
        /// Bước đổi tỷ lệ (Ctrl + lăn chuột / Ctrl + / Ctrl −): từ tỉ lệ ĐANG DÙNG sang mức kế tiếp lớn hơn (<paramref name="huong"/> &gt; 0) hoặc nhỏ hơn
        /// trong <see cref="MucChon"/> (bỏ "Tự động"); hết mức thì giữ mức đầu / cuối. Trả phần trăm.
        /// </summary>
        public static int Buoc(double tiLeDangDung, int huong)
        {
            var muc = MucChon.Where(x => x > 0).ToArray();
            double hien = tiLeDangDung * 100;
            if (huong > 0)
            {
                foreach (var m in muc) if (m > hien + 0.5) return m;
                return muc[muc.Length - 1];
            }
            for (int i = muc.Length - 1; i >= 0; i--) if (muc[i] < hien - 0.5) return muc[i];
            return muc[0];
        }

        /// <summary>
        /// Bước Ctrl có tính MỨC NGƯỜI DÙNG ĐÃ CHỌN <paramref name="phanTramDat"/> (0 = Tự động → như <see cref="Buoc(double, int)"/>): hộp đang bị
        /// kẹp cho lọt màn (chọn 100 % mà màn nhỏ chỉ được 81 %) thì lăn LÊN không bao giờ HẠ mức đã chọn (trước đây 100 → 90 làm mọi hộp thoại khác
        /// nhỏ lại — soát 23/11 #22); lăn XUỐNG vẫn tính từ tỉ lệ đang dùng nên đổi thấy ngay, và không NÂNG mức ngoài menu (60 %) lên 80.
        /// </summary>
        public static int Buoc(double tiLeDangDung, int huong, int phanTramDat)
        {
            int b = Buoc(tiLeDangDung, huong);
            if (phanTramDat <= 0) return b;
            return huong > 0 ? Math.Max(phanTramDat, b) : Math.Min(phanTramDat, b);
        }

        /// <summary>Nhãn của một mức: 0 → "Tự động", khác → "110 %".</summary>
        public static string Nhan(int phanTram) => phanTram <= 0 ? "Tự động" : phanTram + " %";

        /// <summary>Toạ độ đầu để đoạn dài <paramref name="co"/> nằm GIỮA đoạn [<paramref name="dau"/>, dau + <paramref name="dai"/>]; dài hơn đoạn thì sát đầu.</summary>
        public static double Giua(double dau, double dai, double co) => dau + Math.Max(0, (dai - co) / 2);
    }
}
