using System;

namespace DhcbTools.Shared.Logic.Ui
{
    /// <summary>
    /// Tính tỉ lệ hộp thoại cân đối theo vùng làm việc màn hình (đơn vị DIP, đã tính DPI).
    /// - Tự động (<c>userPercent = 0</c>): hộp cao ≈ 72 % vùng, rộng ≤ 62 %, tỉ lệ kẹp trong [0,72; 1,15].
    /// - Cửa sổ lớn (bảng kết quả, danh sách): chiếm tới 92 % × 94 % vùng, không phóng quá cỡ thiết kế.
    /// - Người dùng chọn (<c>userPercent</c> &gt; 0): đúng tỉ lệ chọn (kẹp 60–200 %), chỉ co lại cho lọt màn (≤ 96 % vùng).
    /// Ý tưởng theo Tools_MEP (MIT), viết lại độc lập; lớp thuần tính toán, không tham chiếu WPF/WinForms.
    /// </summary>
    public static class DialogSizing
    {
        public const double AutoHeightShare = 0.72;
        public const double AutoWidthShare = 0.62;
        public const double AutoScaleMin = 0.72;
        public const double AutoScaleMax = 1.15;

        public const double LargeHeightShare = 0.92;
        public const double LargeWidthShare = 0.94;
        public const double LargeScaleMax = 1.0;

        public const int UserPercentMin = 60;
        public const int UserPercentMax = 200;
        public const double FitShare = 0.96;

        private static readonly int[] MenuLevels = { 80, 90, 100, 110, 125, 150, 175 };

        /// <summary>Các mức trong menu tỉ lệ (phần trăm), không gồm "Tự động".</summary>
        public static int[] Levels => (int[])MenuLevels.Clone();

        /// <summary>Tỉ lệ cho hộp thiết kế <paramref name="designWidth"/> × <paramref name="designHeight"/> trên vùng làm việc.</summary>
        /// <param name="userPercent">0 = tự động; &gt; 0 = người dùng chọn (co lại cho lọt màn).</param>
        /// <param name="large">Cửa sổ lớn.</param>
        public static double Scale(double areaWidth, double areaHeight, double designWidth, double designHeight,
            int userPercent = 0, bool large = false)
        {
            var hasArea = areaWidth > 0 && areaHeight > 0 && designWidth > 0 && designHeight > 0;
            if (userPercent > 0)
            {
                var wanted = Math.Max(UserPercentMin, Math.Min(UserPercentMax, userPercent)) / 100.0;
                if (!hasArea)
                {
                    return wanted;
                }

                var fit = Math.Min(FitShare * areaHeight / designHeight, FitShare * areaWidth / designWidth);
                return Math.Round(Math.Max(UserPercentMin / 100.0, Math.Min(wanted, fit)), 3);
            }

            if (!hasArea)
            {
                return 1;
            }

            var s = large
                ? Math.Min(LargeHeightShare * areaHeight / designHeight, LargeWidthShare * areaWidth / designWidth)
                : Math.Min(AutoHeightShare * areaHeight / designHeight, AutoWidthShare * areaWidth / designWidth);
            return Math.Round(Math.Max(AutoScaleMin, Math.Min(large ? LargeScaleMax : AutoScaleMax, s)), 3);
        }

        /// <summary>
        /// Bước Ctrl + lăn chuột: từ tỉ lệ đang dùng sang mức menu kế tiếp (direction &gt; 0 lớn hơn, ngược lại nhỏ hơn);
        /// hết mức thì giữ mức đầu/cuối. <paramref name="chosenPercent"/> &gt; 0 là mức người dùng đã chọn: lăn LÊN không
        /// bao giờ hạ mức đã chọn (hộp bị kẹp cho lọt màn), lăn XUỐNG không nâng lên. Trả phần trăm.
        /// </summary>
        public static int Step(double currentScale, int direction, int chosenPercent = 0)
        {
            var current = currentScale * 100;
            var next = MenuLevels[0];
            if (direction > 0)
            {
                next = MenuLevels[MenuLevels.Length - 1];
                foreach (var level in MenuLevels)
                {
                    if (level > current + 0.5)
                    {
                        next = level;
                        break;
                    }
                }
            }
            else
            {
                for (var i = MenuLevels.Length - 1; i >= 0; i--)
                {
                    if (MenuLevels[i] < current - 0.5)
                    {
                        next = MenuLevels[i];
                        break;
                    }
                }
            }

            if (chosenPercent <= 0)
            {
                return next;
            }

            return direction > 0 ? Math.Max(chosenPercent, next) : Math.Min(chosenPercent, next);
        }

        /// <summary>Nhãn một mức: ≤ 0 → "Tự động", ngược lại "110 %".</summary>
        public static string Label(int percent) => percent <= 0 ? "Tự động" : percent + " %";

        /// <summary>Toạ độ đầu để đoạn dài <paramref name="size"/> nằm GIỮA [start, start + length]; dài hơn thì sát đầu.</summary>
        public static double Center(double start, double length, double size) =>
            start + Math.Max(0, (length - size) / 2);
    }
}
