using System;
using System.Globalization;
using System.Linq;

namespace DhcbTools.Shared.Logic.Mep.Duct
{
    // Quyết định đổi kiểu ống gió theo bảng. Ý tưởng theo Tools_MEP (MIT); bản DHCB tự viết lại.

    public enum DuctShape { Rectangular, Round, Oval }

    /// <summary>Kết luận cho một ống gió.</summary>
    public enum DuctKindOutcome
    {
        /// <summary>Đổi sang Duct Type đích.</summary>
        Change,

        /// <summary>Đã đúng Duct Type của bảng, giữ nguyên.</summary>
        Keep,

        /// <summary>Ống tròn / oval không theo bảng này.</summary>
        NotRectangular,

        /// <summary>Kích thước đọc được không hợp lệ.</summary>
        InvalidSize,

        /// <summary>Cạnh lớn rơi vào khoảng bảng không có dòng nào.</summary>
        NoRow,

        /// <summary>Dòng bảng chưa chọn Duct Type.</summary>
        TypeNotChosen,

        /// <summary>Bảng ghi tên Duct Type mà dự án không có.</summary>
        TypeMissingInProject,
    }

    public sealed class DuctKindDecision
    {
        public DuctKindOutcome Outcome { get; set; }

        public DuctKindRow? Row { get; set; }

        public double LongSideMm { get; set; }

        /// <summary>Tên Duct Type đích (khi có dòng và đã chọn type).</summary>
        public string? TargetType { get; set; }

        /// <summary>Lý do cho người dùng (luôn có).</summary>
        public string Reason { get; set; } = "";
    }

    /// <summary>Luật "đổi kiểu ống gió": mọi trường hợp giữ nguyên đều có lý do riêng.</summary>
    public static class DuctKindDecider
    {
        /// <param name="shape">Hình dạng ống.</param>
        /// <param name="widthMm">Bề rộng (mm).</param>
        /// <param name="heightMm">Chiều cao (mm).</param>
        /// <param name="currentType">Duct Type hiện tại.</param>
        /// <param name="table">Bảng kiểu ống.</param>
        /// <param name="typeExists">Dự án có Duct Type chữ nhật tên này không.</param>
        public static DuctKindDecision Decide(DuctShape shape, double widthMm, double heightMm, string? currentType,
            DuctKindTable table, Func<string, bool> typeExists)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (typeExists == null) throw new ArgumentNullException(nameof(typeExists));
            var d = new DuctKindDecision();
            if (shape != DuctShape.Rectangular)
            {
                d.Outcome = DuctKindOutcome.NotRectangular;
                d.Reason = "Ống " + (shape == DuctShape.Round ? "tròn" : "oval") + " — chỉ đổi ống chữ nhật";
                return d;
            }
            if (!(widthMm > 0) || !(heightMm > 0) || double.IsInfinity(widthMm) || double.IsInfinity(heightMm))
            {
                d.Outcome = DuctKindOutcome.InvalidSize;
                d.Reason = "Không đọc được kích thước ống (W = " + Num(widthMm) + ", H = " + Num(heightMm) + ").";
                return d;
            }
            d.LongSideMm = Math.Max(widthMm, heightMm);
            var row = table.FindRow(d.LongSideMm);
            d.Row = row;
            if (row == null)
            {
                d.Outcome = DuctKindOutcome.NoRow;
                d.Reason = ExplainNoRow(table, d.LongSideMm);
                return d;
            }
            if (string.IsNullOrWhiteSpace(row.DuctType))
            {
                d.Outcome = DuctKindOutcome.TypeNotChosen;
                d.Reason = "Kiểu " + row.Kind + " (" + row.DescribeRange() + ") chưa chọn Duct Type";
                return d;
            }
            d.TargetType = row.DuctType;
            if (!typeExists(row.DuctType))
            {
                d.Outcome = DuctKindOutcome.TypeMissingInProject;
                d.Reason = "Dự án không có Duct Type \"" + row.DuctType + "\" (kiểu " + row.Kind + ")";
                return d;
            }
            if (string.Equals(currentType, row.DuctType, StringComparison.Ordinal))
            {
                d.Outcome = DuctKindOutcome.Keep;
                d.Reason = "Đã đúng kiểu " + row.Kind + " (" + row.DuctType + ").";
                return d;
            }
            d.Outcome = DuctKindOutcome.Change;
            d.Reason = "Đổi sang kiểu " + row.Kind + " (" + row.DuctType + ").";
            return d;
        }

        /// <summary>Vì sao không dòng nào khớp: bảng rỗng / nhỏ hơn mốc đầu / vượt dòng cuối / rơi vào khoảng hở.</summary>
        private static string ExplainNoRow(DuctKindTable table, double longSide)
        {
            string head = "Cạnh lớn " + Num(longSide) + " mm";
            var usable = table.Rows.Where(r => r.ToMm <= 0 || r.ToMm > r.FromMm).ToList();
            if (usable.Count == 0) return head + ": bảng chưa có dòng nào";
            double b = longSide + DuctKindTable.ToleranceMm;
            double minFrom = usable.Min(r => r.FromMm);
            if (b < minFrom) return head + " nhỏ hơn mốc đầu (" + Num(minFrom) + " mm) — không có dòng nào";
            if (usable.All(r => r.ToMm > 0))
            {
                double maxTo = usable.Max(r => r.ToMm);
                if (b >= maxTo) return head + " vượt dòng cuối (" + Num(maxTo) + " mm) — không có dòng nào";
            }
            return head + " rơi vào khoảng hở của bảng — không có dòng nào";
        }

        private static string Num(double v) => double.IsNaN(v) ? "?" : v.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
