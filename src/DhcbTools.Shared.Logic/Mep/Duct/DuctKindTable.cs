using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DhcbTools.Shared.Logic.Mep.Duct
{
    // Bảng kiểu ống gió chữ nhật theo cạnh lớn. Ý tưởng theo Tools_MEP (MIT); bản DHCB tự viết lại.

    /// <summary>
    /// Một dòng bảng: áp cho ống có CẠNH LỚN max(W, H) thoả FromMm &lt;= cạnh &lt; ToMm (ToMm &lt;= 0 = không giới hạn).
    /// </summary>
    public sealed class DuctKindRow
    {
        /// <summary>Cạnh lớn từ (mm, tính cả mốc).</summary>
        public double FromMm { get; set; }

        /// <summary>Cạnh lớn đến (mm, không tính mốc); &lt;= 0 = không giới hạn.</summary>
        public double ToMm { get; set; }

        /// <summary>Kiểu mối ghép: C / TDC / V.</summary>
        public string Kind { get; set; } = "TDC";

        /// <summary>Tên Duct Type chữ nhật trong mô hình; rỗng = chưa chọn.</summary>
        public string DuctType { get; set; } = "";

        /// <summary>Family mặt bích "Family : Type" cho lệnh chia ống; rỗng = không chèn.</summary>
        public string FlangeFamily { get; set; } = "";

        /// <summary>Chiều dài thật mỗi đốt (mm).</summary>
        public double SegmentLengthMm { get; set; }

        public bool Matches(double longSideMm) => longSideMm >= FromMm && (ToMm <= 0 || longSideMm < ToMm);

        /// <summary>"600–2500 mm" hoặc "&gt;= 2500 mm".</summary>
        public string DescribeRange()
            => ToMm <= 0 ? ">= " + DuctKindTable.Num(FromMm) + " mm" : DuctKindTable.Num(FromMm) + "–" + DuctKindTable.Num(ToMm) + " mm";
    }

    /// <summary>Một vấn đề của bảng kiểu ống.</summary>
    public sealed class DuctKindIssue
    {
        public DuctKindIssue(bool blocking, string message, bool splitOnly = false)
        {
            Blocking = blocking;
            Message = message;
            SplitOnly = splitOnly;
        }

        /// <summary>true = lỗi chặn (bảng rỗng, chồng lấn, mốc sai, kiểu lạ): lệnh đổi kiểu phải dừng cả lệnh.</summary>
        public bool Blocking { get; }

        public string Message { get; }

        /// <summary>Chỉ ảnh hưởng việc chia ống (dài đốt), lệnh đổi kiểu bỏ qua.</summary>
        public bool SplitOnly { get; }

        public override string ToString() => Message;
    }

    /// <summary>
    /// Bảng kiểu ống (C / TDC / V) theo cạnh lớn. Mặc định: &lt; 600 kiểu C đốt 1180; 600–2500 TDC đốt 1110; &gt;= 2500 V đốt 1180.
    /// </summary>
    public sealed class DuctKindTable
    {
        public static readonly string[] Kinds = { "C", "TDC", "V" };

        /// <summary>Cộng thêm vào cạnh lớn khi so (hấp thụ sai số đổi feet / mm).</summary>
        public const double ToleranceMm = 0.01;

        /// <summary>Dài đốt hợp lý: ngoài khoảng này gần như chắc là gõ nhầm.</summary>
        public const double MinSegmentMm = 300, MaxSegmentMm = 6000;

        public List<DuctKindRow> Rows { get; set; } = new List<DuctKindRow>();

        /// <summary>Dài đốt ống gió tròn (mm).</summary>
        public double RoundSegmentLengthMm { get; set; } = 3000;

        /// <summary>Dài đốt ban đầu theo kiểu: TDC 1110; C và V 1180.</summary>
        public static double DefaultSegmentLength(string? kind) => kind == "TDC" ? 1110 : 1180;

        public static DuctKindTable CreateDefault()
        {
            var t = new DuctKindTable();
            t.Rows.Add(new DuctKindRow { FromMm = 0, ToMm = 600, Kind = "C", SegmentLengthMm = 1180 });
            t.Rows.Add(new DuctKindRow { FromMm = 600, ToMm = 2500, Kind = "TDC", SegmentLengthMm = 1110 });
            t.Rows.Add(new DuctKindRow { FromMm = 2500, ToMm = 0, Kind = "V", SegmentLengthMm = 1180 });
            return t;
        }

        /// <summary>Dòng ĐẦU TIÊN khớp cạnh lớn; null nếu không có. Bảng chồng lấn là lỗi chặn nên phải kiểm trước khi gọi.</summary>
        public DuctKindRow? FindRow(double longSideMm)
        {
            if (double.IsNaN(longSideMm) || longSideMm <= 0) return null;
            double b = longSideMm + ToleranceMm;
            return Rows.FirstOrDefault(r => r.Matches(b));
        }

        /// <summary>
        /// Chuẩn hoá: cắt/viết hoa kiểu, chuỗi null thành rỗng, dài đốt &lt;= 0 về mặc định theo kiểu,
        /// sắp dòng ổn định theo mốc FromMm.
        /// </summary>
        public void Normalize()
        {
            if (Rows == null) Rows = new List<DuctKindRow>();
            foreach (var r in Rows)
            {
                r.Kind = (r.Kind ?? "").Trim().ToUpperInvariant();
                r.DuctType = r.DuctType ?? "";
                r.FlangeFamily = r.FlangeFamily ?? "";
                if (r.SegmentLengthMm <= 0) r.SegmentLengthMm = DefaultSegmentLength(r.Kind);
            }
            var sorted = Rows.OrderBy(r => r.FromMm).ToList();
            Rows.Clear();
            Rows.AddRange(sorted);
            if (RoundSegmentLengthMm <= 0) RoundSegmentLengthMm = 3000;
        }

        /// <summary>Lỗi chặn: lệnh đổi kiểu phải dừng, không đoán dòng nào đúng.</summary>
        public List<DuctKindIssue> BlockingIssues() => Validate().Where(i => i.Blocking).ToList();

        /// <summary>
        /// Kiểm bảng (rỗng = ổn). CHẶN: bảng rỗng, mốc không phải số, kiểu lạ, đến &lt;= từ, chồng lấn.
        /// KHÔNG CHẶN: từ âm, khoảng hở, thiếu dòng đầu / dòng cuối, dài đốt bất thường.
        /// Câu báo nêu số dòng (từ 1, theo thứ tự trong bảng).
        /// </summary>
        public List<DuctKindIssue> Validate()
        {
            var issues = new List<DuctKindIssue>();
            if (Rows == null || Rows.Count == 0)
            {
                issues.Add(new DuctKindIssue(true, "Bảng kiểu nối rỗng — không ống nào đổi được."));
                return issues;
            }
            for (int i = 0; i < Rows.Count; i++)
            {
                var r = Rows[i];
                string name = RowName(i, true);
                if (!IsFiniteFrom(r)) issues.Add(new DuctKindIssue(true, name + ": mốc 'từ' / 'đến' không phải số hữu hạn — sửa lại."));
                if (Array.IndexOf(Kinds, r.Kind) < 0) issues.Add(new DuctKindIssue(true, name + ": kiểu \"" + r.Kind + "\" không thuộc C / TDC / V."));
                if (r.FromMm < 0) issues.Add(new DuctKindIssue(false, name + ": mốc 'từ' âm."));
                if (r.ToMm > 0 && r.ToMm <= r.FromMm) issues.Add(new DuctKindIssue(true, name + ": mốc 'đến' không lớn hơn mốc 'từ' — dòng không bao giờ khớp."));
                if (r.SegmentLengthMm <= 0)
                    issues.Add(new DuctKindIssue(false, name + ": dài đốt phải > 0.", true));
                else if (r.SegmentLengthMm < MinSegmentMm || r.SegmentLengthMm > MaxSegmentMm)
                    issues.Add(new DuctKindIssue(false, name + ": dài đốt " + Num(r.SegmentLengthMm) + " mm bất thường (ngoài " + Num(MinSegmentMm) + "–" + Num(MaxSegmentMm) + " mm).", true));
            }

            // Dò hở / chồng trên các dòng dùng được, sắp theo mốc 'từ' nhưng giữ số dòng gốc.
            var order = Enumerable.Range(0, Rows.Count).Where(i => Usable(Rows[i])).OrderBy(i => Rows[i].FromMm).ToList();
            if (order.Count == 0) return issues;
            var first = Rows[order[0]];
            if (first.FromMm > 0)
                issues.Add(new DuctKindIssue(false, "Cạnh lớn dưới " + Num(first.FromMm) + " mm không có dòng nào (trước " + ShortName(order[0]) + ") — ống cỡ này sẽ không đổi kiểu."));
            int cover = order[0];
            double reach = EffectiveTo(first);
            for (int k = 1; k < order.Count; k++)
            {
                int i = order[k];
                var r = Rows[i];
                double to = EffectiveTo(r);
                if (r.FromMm > reach)
                    issues.Add(new DuctKindIssue(false, "Khoảng cạnh lớn " + Num(reach) + "–" + Num(r.FromMm) + " mm không có dòng nào (giữa " + ShortName(cover) + " và " + ShortName(i) + ") — ống cỡ này sẽ không đổi kiểu."));
                else if (r.FromMm < reach)
                    issues.Add(new DuctKindIssue(true, RowName(i, true) + " chồng lên " + RowName(cover, false) + " — không biết ống cỡ này theo dòng nào; sửa mốc cho liền nhau."));
                if (to > reach)
                {
                    reach = to;
                    cover = i;
                }
            }
            if (!double.IsPositiveInfinity(reach))
                issues.Add(new DuctKindIssue(false, "Cạnh lớn từ " + Num(reach) + " mm trở lên không có dòng nào (sau " + ShortName(cover) + ") — ống cỡ này sẽ không đổi kiểu."));
            return issues;
        }

        private string RowName(int i, bool capital)
            => (capital ? "Dòng " : "dòng ") + (i + 1) + " (" + Rows[i].Kind + ", " + Rows[i].DescribeRange() + ")";

        private string ShortName(int i) => "dòng " + (i + 1) + " (" + Rows[i].Kind + ")";

        private static bool IsFiniteFrom(DuctKindRow r) => !double.IsNaN(r.FromMm) && !double.IsInfinity(r.FromMm) && !double.IsNaN(r.ToMm);

        private static bool Usable(DuctKindRow r) => IsFiniteFrom(r) && (r.ToMm <= 0 || r.ToMm > r.FromMm);

        private static double EffectiveTo(DuctKindRow r) => r.ToMm <= 0 ? double.PositiveInfinity : r.ToMm;

        internal static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
