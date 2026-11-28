using System;
using System.Linq;

namespace DhcbTools.Shared.Logic.Mep
{
    /// <summary>
    /// Hình học ê ke tường V2 cho ống đứng: mỗi bên là một tam giác gồm cột thép áp tường (2 bu lông),
    /// tay đỡ ống và thanh xiên từ cột lên tay. Thuần logic, một nguồn cho dựng family và lệnh dò tường / sàn.
    /// Ý tưởng theo Tools_MEP (MIT); số liệu và công thức viết lại cho Dhcb-Tools.
    /// </summary>
    public static class WallBracketGeometry
    {
        /// <summary>Các tầm với của thanh xiên (mm, tính từ mặt cột). 0 = tay ngắn, chỉ có cột, không xiên.</summary>
        public static readonly double[] Reaches = { 0, 200, 350, 500, 700 };

        /// <summary>Thanh xiên với tới tính từ mặt tường = tầm với + hằng này (bề cột trừ dày thép).</summary>
        public const double DiagonalOverColumnMm = 45;

        /// <summary>Thanh xiên phải cách đầu tay tối thiểu.</summary>
        public const double DiagonalFromTipMm = 10;

        /// <summary>Độ dốc thanh xiên: phần cột thòng chia tầm với (đường xiên thoải khoảng 1:2).</summary>
        public const double DiagonalDropRatio = 0.5;

        /// <summary>Cột khi không có xiên.</summary>
        public const double PlainColumnMm = 150;

        /// <summary>Phần cột thòng quá điểm gặp xiên.</summary>
        public const double ColumnPastDiagonalMm = 70;

        /// <summary>Bu lông trên cách mặt tay.</summary>
        public const double UpperBoltMm = 40;

        /// <summary>Bu lông dưới thấp hơn điểm xiên gặp cột.</summary>
        public const double LowerBoltBelowDiagonalMm = 35;

        /// <summary>Chọn tầm với cho tay dài <paramref name="armMm"/>: gần nửa tay nhất, bằng nhau lấy bộ lớn; không bộ nào vừa → 0.</summary>
        public static double PickReach(double armMm) => PickReach(armMm, double.PositiveInfinity);

        /// <summary>Như <see cref="PickReach(double)"/> nhưng không vượt <paramref name="maxMm"/> (tường thấp, cột sắp chạm sàn).</summary>
        public static double PickReach(double armMm, double maxMm)
        {
            var half = armMm / 2;
            return Reaches
                .Where(r => r > 0 && r + DiagonalOverColumnMm <= armMm - DiagonalFromTipMm && r <= maxMm + 1e-6)
                .OrderBy(r => Math.Abs(r - half)).ThenByDescending(r => r)
                .DefaultIfEmpty(0).First();
        }

        /// <summary>Khoảng từ mặt tay đến chỗ tim thanh xiên gặp cột; tròn 5 mm; 0 = không xiên.</summary>
        public static double DiagonalDropMm(double reachMm)
            => reachMm <= 0 ? 0 : Math.Round(reachMm * DiagonalDropRatio / 5) * 5;

        /// <summary>Chiều cao cột (mặt tay → chân cột, chưa gồm dày thép).</summary>
        public static double ColumnHeightMm(double reachMm)
            => reachMm <= 0 ? PlainColumnMm : DiagonalDropMm(reachMm) + ColumnPastDiagonalMm;

        /// <summary>Chân cột cách mặt tay, tính cả dày thép.</summary>
        public static double ColumnFootMm(double reachMm, double steelThicknessMm)
            => ColumnHeightMm(reachMm) + steelThicknessMm;

        /// <summary>Bu lông dưới cách mặt tay.</summary>
        public static double LowerBoltMm(double reachMm)
            => reachMm <= 0 ? PlainColumnMm - UpperBoltMm : DiagonalDropMm(reachMm) + LowerBoltBelowDiagonalMm;
    }
}
