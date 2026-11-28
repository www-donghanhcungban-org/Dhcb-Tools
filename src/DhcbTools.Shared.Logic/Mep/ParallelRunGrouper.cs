using System;
using System.Collections.Generic;
using System.Linq;
using DhcbTools.Shared.Logic.Mep.Duct;

namespace DhcbTools.Shared.Logic.Mep
{
    /// <summary>Một ống / máng trong khung trục chung (mm): mã, khoá nhóm, tâm ngang, nửa bề rộng, đáy ngoài, đoạn dọc trục.</summary>
    public sealed class RunMember
    {
        /// <summary>Mã do người gọi đặt (thường là ElementId rút gọn).</summary>
        public int Id { get; set; }

        /// <summary>Khoá gom nhóm; chỉ các ống cùng khoá mới chung giá.</summary>
        public string Key { get; set; } = "";

        /// <summary>Toạ độ ngang của tâm ống.</summary>
        public double Center { get; set; }

        /// <summary>Nửa bề rộng ngoài (gồm bảo ôn).</summary>
        public double HalfWidth { get; set; }

        /// <summary>Cao độ đáy ngoài.</summary>
        public double Bottom { get; set; }

        /// <summary>Đầu đoạn dọc trục.</summary>
        public double From { get; set; }

        /// <summary>Cuối đoạn dọc trục.</summary>
        public double To { get; set; }
    }

    /// <summary>Đoạn trục chung [FromMm, ToMm] có từ 2 ống trở lên chung giá.</summary>
    public sealed class SharedRunSpan
    {
        public double FromMm { get; set; }
        public double ToMm { get; set; }

        /// <summary>Mã các ống trong đoạn, tăng dần.</summary>
        public List<int> Ids { get; set; } = new List<int>();
    }

    /// <summary>Thanh ngang chung: tâm và chiều dài.</summary>
    public sealed class SharedBar
    {
        public SharedBar(double centerMm, double lengthMm)
        {
            CenterMm = centerMm;
            LengthMm = lengthMm;
        }

        public double CenterMm { get; }
        public double LengthMm { get; }
    }

    /// <summary>
    /// Gom nhiều ống / máng chạy song song lên một giá chung. Thuần logic.
    /// Ý tưởng theo Tools_MEP (MIT); mã viết lại cho Dhcb-Tools.
    /// Cách làm: cắt trục chung ở mọi đầu mút thành các đoạn sơ cấp, trong từng đoạn xếp ống theo phương ngang
    /// rồi nối chuỗi các ống kề nhau cùng khoá, đáy lệch và khe hở trong giới hạn. Ống chen giữa không thoả thì
    /// đứt chuỗi (thanh giá sẽ cắt qua nó nên không gom). Đoạn liền nhau cùng tập ống thì gộp, đoạn quá ngắn bỏ.
    /// </summary>
    public static class ParallelRunGrouper
    {
        /// <summary>Hai ống chồng nhau trên mặt bằng sâu hơn mức này coi là vẽ đè, không phải nằm cạnh nhau.</summary>
        public const double OverlapToleranceMm = 5;

        /// <summary>Chia các ống thành các đoạn chung giá.</summary>
        /// <param name="members">Các ống trong cùng khung trục.</param>
        /// <param name="maxGapMm">Khe hở mặt ngoài tối đa giữa hai ống kề nhau.</param>
        /// <param name="maxBottomDiffMm">Lệch đáy tối đa so với ống đầu chuỗi và ống liền trước.</param>
        /// <param name="minSpanMm">Đoạn ngắn hơn mức này bị bỏ (mỗi ống giá riêng).</param>
        public static List<SharedRunSpan> Group(IList<RunMember>? members, double maxGapMm, double maxBottomDiffMm, double minSpanMm)
        {
            var result = new List<SharedRunSpan>();
            if (members == null || members.Count < 2)
            {
                return result;
            }

            var cuts = members.SelectMany(m => new[] { Math.Min(m.From, m.To), Math.Max(m.From, m.To) })
                .Distinct().OrderBy(x => x).ToList();
            for (var i = 0; i + 1 < cuts.Count; i++)
            {
                double a = cuts[i], b = cuts[i + 1];
                if (b - a < 1e-6)
                {
                    continue;
                }

                var mid = (a + b) / 2;
                var present = members.Where(m => Math.Min(m.From, m.To) <= mid && Math.Max(m.From, m.To) >= mid)
                    .OrderBy(m => m.Center).ToList();
                foreach (var chain in BuildChains(present, maxGapMm, maxBottomDiffMm))
                {
                    var ids = chain.Select(m => m.Id).OrderBy(x => x).ToList();
                    var open = result.LastOrDefault(s => Math.Abs(s.ToMm - a) < 1e-6 && s.Ids.SequenceEqual(ids));
                    if (open != null)
                    {
                        open.ToMm = b;
                    }
                    else
                    {
                        result.Add(new SharedRunSpan { FromMm = a, ToMm = b, Ids = ids });
                    }
                }
            }

            return result.Where(s => s.ToMm - s.FromMm >= minSpanMm - 1e-6).ToList();
        }

        private static List<List<RunMember>> BuildChains(List<RunMember> sorted, double maxGap, double maxBottomDiff)
        {
            var chains = new List<List<RunMember>>();
            List<RunMember>? current = null;
            foreach (var m in sorted)
            {
                if (current != null)
                {
                    var prev = current[current.Count - 1];
                    var gap = (m.Center - m.HalfWidth) - (prev.Center + prev.HalfWidth);
                    var joins = m.Key == prev.Key
                        && Math.Abs(m.Bottom - current[0].Bottom) <= maxBottomDiff + 1e-6
                        && Math.Abs(m.Bottom - prev.Bottom) <= maxBottomDiff + 1e-6
                        && gap <= maxGap + 1e-6
                        && gap >= -OverlapToleranceMm;
                    if (joins)
                    {
                        current.Add(m);
                        continue;
                    }

                    if (current.Count >= 2)
                    {
                        chains.Add(current);
                    }
                }

                current = new List<RunMember> { m };
            }

            if (current != null && current.Count >= 2)
            {
                chains.Add(current);
            }

            return chains;
        }

        /// <summary>
        /// Thanh chung cho cả nhóm: phủ từ mép ngoài trái nhất đến phải nhất, cộng 2 lần khoảng ty cách mép
        /// và 2 lần khoảng ty cách đầu thanh.
        /// </summary>
        public static SharedBar Bar(IEnumerable<RunMember> group, double rodFromEdgeMm, double rodFromEndMm)
        {
            var list = (group ?? throw new ArgumentNullException(nameof(group))).ToList();
            if (list.Count == 0)
            {
                throw new ArgumentException("Nhóm rỗng", nameof(group));
            }

            var left = list.Min(m => m.Center - m.HalfWidth);
            var right = list.Max(m => m.Center + m.HalfWidth);
            return new SharedBar((left + right) / 2, (right - left) + 2 * rodFromEdgeMm + 2 * rodFromEndMm);
        }

        /// <summary>
        /// Phần trục riêng của một ống: nằm ngoài mọi đoạn chung của nó, nới mỗi đầu <paramref name="clearanceMm"/>
        /// để giá riêng không sát giá chung.
        /// </summary>
        public static List<ForbiddenZone> OwnRanges(RunMember member, IEnumerable<SharedRunSpan> spans, double clearanceMm)
        {
            if (member == null)
            {
                throw new ArgumentNullException(nameof(member));
            }

            var taken = (spans ?? Enumerable.Empty<SharedRunSpan>()).Where(s => s.Ids.Contains(member.Id))
                .Select(s => new ForbiddenZone(s.FromMm, s.ToMm));
            return Outside(member.From, member.To, taken, clearanceMm);
        }

        /// <summary>
        /// Phần của [from, to] nằm ngoài các khoảng <paramref name="blocked"/> nới ± <paramref name="clearanceMm"/>
        /// (các khoảng có thể chồng nhau hoặc lộn thứ tự).
        /// </summary>
        public static List<ForbiddenZone> Outside(double from, double to, IEnumerable<ForbiddenZone>? blocked, double clearanceMm)
        {
            double lo = Math.Min(from, to), hi = Math.Max(from, to);
            var zones = (blocked ?? Enumerable.Empty<ForbiddenZone>())
                .Select(z => new ForbiddenZone(z.FromMm - clearanceMm, z.ToMm + clearanceMm))
                .OrderBy(z => z.FromMm).ToList();
            var result = new List<ForbiddenZone>();
            var pos = lo;
            foreach (var z in zones)
            {
                if (z.FromMm > pos + 1e-6)
                {
                    result.Add(new ForbiddenZone(pos, Math.Min(z.FromMm, hi)));
                }

                pos = Math.Max(pos, z.ToMm);
                if (pos >= hi)
                {
                    break;
                }
            }

            if (hi > pos + 1e-6)
            {
                result.Add(new ForbiddenZone(pos, hi));
            }

            return result.Where(z => z.ToMm - z.FromMm > 1e-6).ToList();
        }
    }
}
