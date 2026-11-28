using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DhcbTools.Shared.Logic.Mep.Duct
{
    // Chia đốt ống gió chữ nhật — logic thuần, không Revit/AutoCAD.
    // Ý tưởng theo Tools_MEP (MIT); bản DHCB tự viết lại, đặt tên tiếng Anh.

    /// <summary>Vùng KHÔNG được đặt mối nối, tính từ đầu chia (mm) — ví dụ miệng tap cộng đệm hai bên.</summary>
    public sealed class ForbiddenZone
    {
        public ForbiddenZone(double aMm, double bMm)
        {
            FromMm = Math.Min(aMm, bMm);
            ToMm = Math.Max(aMm, bMm);
        }

        public double FromMm { get; }

        public double ToMm { get; }

        /// <summary>Mối nối có tâm <paramref name="centerMm"/>, dày <paramref name="thicknessMm"/> có chạm vùng này không (chạm mép không tính).</summary>
        public bool Touches(double centerMm, double thicknessMm)
            => centerMm + thicknessMm / 2 > FromMm && centerMm - thicknessMm / 2 < ToMm;
    }

    /// <summary>Tham số chia đốt của một tuyến (lấy từ bảng kiểu nối + luật của công ty).</summary>
    public sealed class DuctSplitRule
    {
        /// <summary>Dài đốt tối đa theo kiểu nối (TDC 1110, C/V 1180) — chiều dài ống thật, không tính mặt bích.</summary>
        public double MaxLengthMm { get; set; }

        /// <summary>Dài hơn đốt tối đa không quá số này thì khỏi chia.</summary>
        public double ToleranceMm { get; set; } = 10;

        /// <summary>Phần dư nhỏ hơn số này thì cộng với đốt bên cạnh rồi chia đôi.</summary>
        public double MinRemainderMm { get; set; } = 300;

        /// <summary>Bề dày mặt bích dọc ống; mối nối nằm giữa hai đốt.</summary>
        public double JointThicknessMm { get; set; }
    }

    /// <summary>Cách chia đã dùng.</summary>
    public enum SplitMethod
    {
        /// <summary>Không chia (đủ ngắn, hoặc không có cách nào né được vùng cấm).</summary>
        None,

        /// <summary>Các đốt tối đa, đốt dư (&gt;= tối thiểu) ở cuối.</summary>
        Standard,

        /// <summary>Phần dư rất nhỏ (&lt;= dung sai) dồn vào đốt cuối, không thêm mối.</summary>
        AbsorbRemainder,

        /// <summary>Phần dư nhỏ hơn tối thiểu: cộng đốt kề rồi chia đôi.</summary>
        Halve,

        /// <summary>Né vùng cấm bằng cách đưa nhóm dư lên trước.</summary>
        RemainderFirst,

        /// <summary>Né vùng cấm bằng cách chia đều.</summary>
        Even,

        /// <summary>Né vùng cấm bằng cách dời mối nối ra khỏi vùng cấm.</summary>
        ShiftedJoints,
    }

    /// <summary>Kết quả chia một tuyến.</summary>
    public sealed class DuctSplitResult
    {
        internal DuctSplitResult(List<double> segments, double thicknessMm, SplitMethod method, string? warning)
        {
            SegmentsMm = segments;
            Method = method;
            Warning = warning;
            var joints = new List<double>();
            double x = 0;
            for (int i = 0; i < segments.Count - 1; i++)
            {
                x += segments[i];
                joints.Add(x + thicknessMm / 2);
                x += thicknessMm;
            }
            JointCentersMm = joints;
        }

        /// <summary>Chiều dài thật từng đốt (không tính mặt bích), từ đầu chia trở đi.</summary>
        public IReadOnlyList<double> SegmentsMm { get; }

        /// <summary>Tâm từng mối nối, tính từ đầu chia (mm).</summary>
        public IReadOnlyList<double> JointCentersMm { get; }

        public SplitMethod Method { get; }

        /// <summary>null = ổn; có = câu ngắn cho dòng "cần kiểm".</summary>
        public string? Warning { get; }

        public int JointCount => JointCentersMm.Count;

        public override string ToString()
            => string.Join(" + ", SegmentsMm.Select(s => Math.Round(s, 1).ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Chia đốt một tuyến ống thẳng:
    ///  - dài &lt;= đốt tối đa + dung sai: khỏi chia;
    ///  - n đốt tối đa, phần dư r: r &lt;= dung sai dồn vào đốt cuối; r &gt;= tối thiểu thành đốt riêng;
    ///    còn lại cộng đốt kề rồi chia đôi;
    ///  - mối nối không được chạm vùng cấm: thử đưa phần dư lên trước, chia đều, rồi dời mối;
    ///    hết cách thì không chia và cảnh báo.
    /// </summary>
    public static class DuctSplitter
    {
        /// <summary>Đốt ngắn nhất chấp nhận khi chỉ còn cách ép đốt ngắn để né vùng cấm.</summary>
        public const double AbsoluteMinSegmentMm = 100;

        public const string WarnShortSegment = "Đốt ngắn hơn mức tối thiểu (né tap)";

        public const string WarnJointInZone = "Mối nối trúng tap — chia tay";

        /// <param name="lengthMm">Chiều dài tuyến giữa hai đầu ngoài cùng.</param>
        /// <param name="rule">Tham số chia đốt.</param>
        /// <param name="zones">Vùng cấm đặt mối nối, tính từ đầu chia.</param>
        /// <param name="remainderAtStart">Phần dư nằm ở đầu chia (nối tiếp đợt trước) thay vì ở cuối.</param>
        public static DuctSplitResult Split(double lengthMm, DuctSplitRule rule,
            IReadOnlyList<ForbiddenZone>? zones = null, bool remainderAtStart = false)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            double t = Math.Max(0, rule.JointThicknessMm);
            if (!(lengthMm > 0) || !(rule.MaxLengthMm > 0) || lengthMm <= rule.MaxLengthMm + Math.Max(0, rule.ToleranceMm))
                return new DuctSplitResult(new List<double> { lengthMm > 0 ? lengthMm : 0 }, t, SplitMethod.None, null);

            // Dư ở đầu = chia gương: lật vùng cấm, chia xuôi rồi lật kết quả.
            var list = zones ?? new ForbiddenZone[0];
            var mapped = remainderAtStart
                ? list.Select(z => new ForbiddenZone(lengthMm - z.ToMm, lengthMm - z.FromMm)).ToList()
                : list.ToList();
            var forward = SplitForward(lengthMm, rule, t, mapped);
            if (!remainderAtStart) return forward;
            return new DuctSplitResult(forward.SegmentsMm.Reverse().ToList(), t, forward.Method, forward.Warning);
        }

        private static DuctSplitResult SplitForward(double length, DuctSplitRule rule, double t, List<ForbiddenZone> zones)
        {
            double max = rule.MaxLengthMm;
            double tol = Math.Max(0, rule.ToleranceMm);
            double minRem = Math.Max(0, rule.MinRemainderMm);

            int n = (int)Math.Floor((length + t) / (max + t) + 1e-9);
            double r = length - n * max - (n - 1) * t;
            var full = Enumerable.Repeat(max, n).ToList();
            var extra = new List<double>();
            SplitMethod method;
            if (r <= tol)
            {
                full[n - 1] += Math.Max(0, r);
                method = r > 1e-6 ? SplitMethod.AbsorbRemainder : SplitMethod.Standard;
            }
            else if (r - t >= minRem)
            {
                extra.Add(r - t);
                method = SplitMethod.Standard;
            }
            else
            {
                double half = (max + r - t) / 2;
                full.RemoveAt(n - 1);
                extra.Add(half);
                extra.Add(half);
                method = SplitMethod.Halve;
            }

            var standard = new DuctSplitResult(full.Concat(extra).ToList(), t, method, null);
            if (zones.Count == 0 || !HitsZone(standard, t, zones)) return standard;

            // Thử 1: đưa nhóm dư lên trước, lùi dần từ vị trí sát cuối về đầu.
            if (extra.Count > 0)
            {
                for (int p = full.Count - 1; p >= 0; p--)
                {
                    var trial = new DuctSplitResult(full.Take(p).Concat(extra).Concat(full.Skip(p)).ToList(), t, SplitMethod.RemainderFirst, null);
                    if (!HitsZone(trial, t, zones)) return trial;
                }
            }

            // Thử 2: chia đều (không áp khi đã chia đôi — luật chia đôi ưu tiên).
            if (method != SplitMethod.Halve)
            {
                int k0 = (int)Math.Ceiling((length + t) / (max + tol + t) - 1e-9);
                for (int k = Math.Max(2, k0); k <= k0 + 2; k++)
                {
                    double e = (length - (k - 1) * t) / k;
                    if (e > max + tol || e < minRem) continue;
                    var even = new DuctSplitResult(Enumerable.Repeat(e, k).ToList(), t, SplitMethod.Even, null);
                    if (!HitsZone(even, t, zones)) return even;
                }
            }

            // Thử 3: dời mối ra ngoài vùng cấm, mọi đốt vẫn nằm trong [tối thiểu, tối đa + dung sai].
            var shifted = ShiftJoints(length, max, tol, minRem, t, zones, standard.JointCentersMm);
            if (shifted != null) return new DuctSplitResult(shifted, t, SplitMethod.ShiftedJoints, null);

            // Thử 4: cho phép đốt ngắn tới mức tuyệt đối tối thiểu rồi cảnh báo.
            if (minRem > AbsoluteMinSegmentMm)
            {
                shifted = ShiftJoints(length, max, tol, AbsoluteMinSegmentMm, t, zones, standard.JointCentersMm);
                if (shifted != null) return new DuctSplitResult(shifted, t, SplitMethod.ShiftedJoints, WarnShortSegment);
            }

            // Hết cách: không chia, báo người dùng chia tay.
            return new DuctSplitResult(new List<double> { length }, t, SplitMethod.None, WarnJointInZone);
        }

        private static bool HitsZone(DuctSplitResult r, double t, List<ForbiddenZone> zones)
            => r.JointCentersMm.Any(c => zones.Any(z => z.Touches(c, t)));

        /// <summary>
        /// Quy hoạch động trên các tâm mối ứng viên (bước 5 mm, ngoài vùng cấm). Ưu tiên: ít mối nhất,
        /// rồi ít đốt ngắn hơn đốt tối đa, rồi tổng độ lệch so với mối chuẩn nhỏ nhất. null = không có cách.
        /// </summary>
        private static List<double>? ShiftJoints(double length, double max, double tol, double minSeg, double t,
            List<ForbiddenZone> zones, IReadOnlyList<double> standardJoints)
        {
            const double step = 5;
            double hi = max + tol;
            double lo = Math.Max(1, minSeg);
            var cand = new List<double>();
            for (double c = step; c < length; c += step)
                if (!zones.Any(z => z.Touches(c, t))) cand.Add(c);
            int n = cand.Count;
            if (n == 0) return null;

            var joints = new int[n];
            var shorts = new int[n];
            var dev = new double[n];
            var prev = new int[n];
            var reach = new bool[n];
            double Dev(int index, double c) => index < standardJoints.Count ? Math.Abs(c - standardJoints[index]) : max;
            bool Better(int j1, int s1, double d1, int j2, int s2, double d2)
                => j1 != j2 ? j1 < j2 : s1 != s2 ? s1 < s2 : d1 < d2 - 1e-9;

            int start = 0;
            for (int i = 0; i < n; i++)
            {
                double c = cand[i];
                double first = c - t / 2;
                if (first >= lo - 1e-9 && first <= hi + 1e-9)
                {
                    reach[i] = true;
                    joints[i] = 1;
                    shorts[i] = first < max - 0.5 ? 1 : 0;
                    dev[i] = Dev(0, c);
                    prev[i] = -1;
                }
                while (start < i && c - cand[start] - t > hi + 1e-9) start++;
                for (int j = start; j < i; j++)
                {
                    double d = c - cand[j] - t;
                    if (d < lo - 1e-9) break;
                    if (!reach[j]) continue;
                    int j2 = joints[j] + 1;
                    int s2 = shorts[j] + (d < max - 0.5 ? 1 : 0);
                    double d2 = dev[j] + Dev(joints[j], c);
                    if (!reach[i] || Better(j2, s2, d2, joints[i], shorts[i], dev[i]))
                    {
                        reach[i] = true;
                        joints[i] = j2;
                        shorts[i] = s2;
                        dev[i] = d2;
                        prev[i] = j;
                    }
                }
            }

            int best = -1, bj = 0, bs = 0;
            double bd = 0;
            for (int i = 0; i < n; i++)
            {
                if (!reach[i]) continue;
                double last = length - cand[i] - t / 2;
                if (last < lo - 1e-9 || last > hi + 1e-9) continue;
                int s2 = shorts[i] + (last < max - 0.5 ? 1 : 0);
                if (best < 0 || Better(joints[i], s2, dev[i], bj, bs, bd))
                {
                    best = i; bj = joints[i]; bs = s2; bd = dev[i];
                }
            }
            if (best < 0) return null;

            var centers = new List<double>();
            for (int i = best; i >= 0; i = prev[i]) centers.Add(cand[i]);
            centers.Reverse();
            var segs = new List<double> { centers[0] - t / 2 };
            for (int i = 1; i < centers.Count; i++) segs.Add(centers[i] - centers[i - 1] - t);
            segs.Add(length - centers[centers.Count - 1] - t / 2);
            return segs;
        }

        /// <summary>
        /// Mối nối CÓ SẴN giữ được không: mỗi đốt &lt;= tối đa + dung sai, đốt nhỏ nhất &gt;= tối thiểu khi có nhiều đốt,
        /// mối không chạm vùng cấm. <paramref name="reason"/> = câu ngắn vì sao không giữ (null khi giữ được).
        /// </summary>
        public static bool IsExistingValid(IReadOnlyList<double>? segmentsMm, IReadOnlyList<double>? jointCentersMm,
            DuctSplitRule rule, IReadOnlyList<ForbiddenZone>? zones, out string? reason)
        {
            reason = null;
            if (segmentsMm == null || segmentsMm.Count == 0) { reason = "Không có đốt"; return false; }
            double big = segmentsMm.Max(), small = segmentsMm.Min();
            if (big > rule.MaxLengthMm + Math.Max(0, rule.ToleranceMm) + 0.5)
            {
                reason = "Đốt " + Math.Round(big) + " > " + Math.Round(rule.MaxLengthMm);
                return false;
            }
            if (segmentsMm.Count > 1 && small < rule.MinRemainderMm - 0.5)
            {
                reason = "Đốt " + Math.Round(small) + " < " + Math.Round(rule.MinRemainderMm);
                return false;
            }
            double t = Math.Max(0, rule.JointThicknessMm);
            if (zones != null && jointCentersMm != null && jointCentersMm.Any(c => zones.Any(z => z.Touches(c, t))))
            {
                reason = "Mối nối trúng tap";
                return false;
            }
            return true;
        }
    }
}
