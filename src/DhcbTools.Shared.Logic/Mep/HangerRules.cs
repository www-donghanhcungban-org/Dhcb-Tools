using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DhcbTools.Shared.Logic.Mep
{
    /// <summary>
    /// Luật giá đỡ theo NHÓM HỆ (ống gió, ống nước chiller/cấp/thoát/PCCC, máng cáp). Thuần logic, không Revit.
    /// Ý tưởng theo Tools_MEP (MIT); mã viết lại cho Dhcb-Tools, bổ sung cạnh <see cref="HangerPlanner"/>.
    /// </summary>
    public enum HangerKind
    {
        /// <summary>Ống gió chữ nhật: thanh V + 2 ty.</summary>
        RectDuct,
        /// <summary>Ống gió tròn: đai ôm.</summary>
        RoundDuct,
        /// <summary>Hai ống gió chồng nhau dùng chung ty.</summary>
        StackedDuct,
        /// <summary>Ống nước lạnh / giải nhiệt.</summary>
        PipeChilled,
        /// <summary>Cấp nước (lạnh / nóng).</summary>
        PipeDomestic,
        /// <summary>Thoát nước, thông hơi, nước ngưng, nước mưa (có dốc).</summary>
        PipeDrainage,
        /// <summary>PCCC.</summary>
        PipeFire,
        /// <summary>Ống nước hệ khác.</summary>
        PipeOther,
        /// <summary>Nhiều ống chung một giá.</summary>
        PipeBundle,
        /// <summary>Máng cáp.</summary>
        CableTray,
        /// <summary>Khung đặt trên sàn cho ống đứng.</summary>
        FloorFrame,
        /// <summary>Ê ke gắn tường cho ống đứng.</summary>
        WallBracket,
    }

    /// <summary>Kết quả phân loại một đoạn theo độ dốc.</summary>
    public enum HangerSlopeClass
    {
        /// <summary>Ngang hoặc dốc trong giới hạn: đặt giá bình thường.</summary>
        Horizontal,
        /// <summary>Đứng/xiên ngắn: ống bên cạnh đỡ.</summary>
        ShortInclined,
        /// <summary>Đứng/xiên dài: để bước sau.</summary>
        LongInclined,
    }

    /// <summary>Cách tuyến đi qua một phụ kiện.</summary>
    public enum HangerPassMode
    {
        /// <summary>Dừng tuyến, giá rơi hai bên.</summary>
        Stop,
        /// <summary>Mối nối thẳng: đi xuyên nhưng tâm mối là vùng cấm.</summary>
        PassThrough,
        /// <summary>Tê/chữ thập: đi thẳng phía chính, thân là vùng cấm.</summary>
        PassMainRun,
    }

    /// <summary>Một dòng bảng: khoảng cỡ [FromMm, ToMm) → khoảng cách tối đa + đường kính ty.</summary>
    public sealed class HangerSpacingRow
    {
        public HangerSpacingRow(HangerKind kind, double fromMm, double toMm, double maxSpacingMm, double rodDiameterMm)
        {
            Kind = kind;
            FromMm = fromMm;
            ToMm = toMm;
            MaxSpacingMm = maxSpacingMm;
            RodDiameterMm = rodDiameterMm;
        }

        public HangerKind Kind { get; }
        public double FromMm { get; }
        public double ToMm { get; }
        public double MaxSpacingMm { get; }
        public double RodDiameterMm { get; }

        /// <summary>Cỡ nằm trong (FromMm, ToMm] — cỡ đúng mốc rơi vào dòng nhỏ hơn.</summary>
        public bool Contains(double sizeMm) => sizeMm > FromMm && sizeMm <= ToMm;
    }

    /// <summary>Bảng khoảng cách tối đa / ty theo nhóm hệ và cỡ (DN, hoặc bề rộng với máng).</summary>
    public sealed class HangerSpacingTable
    {
        private const double Unbounded = 99999;
        private readonly List<HangerSpacingRow> _rows;

        public HangerSpacingTable(IEnumerable<HangerSpacingRow> rows)
        {
            if (rows == null)
            {
                throw new ArgumentNullException(nameof(rows));
            }

            _rows = rows.ToList();
        }

        public IReadOnlyList<HangerSpacingRow> Rows => _rows;

        /// <summary>Dòng khớp cỡ; null khi nhóm không có dòng nào phủ cỡ này. Cỡ ≤ 0 coi như cỡ nhỏ nhất (dòng đầu).</summary>
        public HangerSpacingRow? Find(HangerKind kind, double sizeMm)
        {
            var size = Math.Max(sizeMm, 1e-6);
            return _rows.FirstOrDefault(r => r.Kind == kind && r.Contains(size));
        }

        /// <summary>
        /// Dòng cho nhiều ống chung giá: cỡ nhóm = DN lớn nhất; khoảng = nhỏ nhất của các ống; ty = lớn nhất.
        /// Trả null khi bảng không có dòng cho nhóm chung hoặc cho ống nào đó.
        /// </summary>
        public HangerSpacingRow? FindBundle(IEnumerable<KeyValuePair<HangerKind, double>> members)
        {
            var list = (members ?? Enumerable.Empty<KeyValuePair<HangerKind, double>>()).ToList();
            if (list.Count == 0)
            {
                return null;
            }

            var rows = list.Select(m => Find(m.Key, m.Value)).ToList();
            if (rows.Any(r => r == null))
            {
                return null;
            }

            var shared = Find(HangerKind.PipeBundle, list.Max(m => m.Value));
            if (shared == null)
            {
                return null;
            }

            var spacing = Math.Min(shared.MaxSpacingMm, rows.Min(r => r!.MaxSpacingMm));
            var rod = Math.Max(shared.RodDiameterMm, rows.Max(r => r!.RodDiameterMm));
            return new HangerSpacingRow(HangerKind.PipeBundle, shared.FromMm, shared.ToMm, spacing, rod);
        }

        /// <summary>Bảng mặc định cho ống nước, máng cáp và ống gió (số làm tròn xuống, thiên về an toàn).</summary>
        public static HangerSpacingTable CreateDefault()
        {
            var rows = new List<HangerSpacingRow>();
            AddSteel(rows, HangerKind.PipeChilled);
            AddSteel(rows, HangerKind.PipeOther);
            Add(rows, HangerKind.PipeDomestic, new[] { 20.0, 25, 32, 40, 50, 63, 75, 90, Unbounded },
                new[] { 600.0, 750, 900, 1000, 1200, 1400, 1500, 1600, 1800 }, new[] { 8.0, 8, 8, 8, 8, 8, 10, 10, 10 });
            Add(rows, HangerKind.PipeDrainage, new[] { 42.0, 63, 76, 90, 114, Unbounded },
                new[] { 500.0, 600, 700, 800, 1000, 1200 }, new[] { 8.0, 8, 10, 10, 10, 10 });
            Add(rows, HangerKind.PipeFire, new[] { 32.0, 50, 100, 200, Unbounded },
                new[] { 3700.0, 4000, 4600, 4600, 4600 }, new[] { 10.0, 10, 10, 12, 16 });
            Add(rows, HangerKind.PipeBundle, new[] { 80.0, 150, Unbounded },
                new[] { 4800.0, 4800, 4800 }, new[] { 10.0, 10, 10 });
            Add(rows, HangerKind.CableTray, new[] { 400.0, 800, Unbounded },
                new[] { 1500.0, 1500, 1500 }, new[] { 10.0, 10, 12 });
            Add(rows, HangerKind.RectDuct, new[] { 600.0, 1200, Unbounded },
                new[] { 2400.0, 2400, 2400 }, new[] { 8.0, 10, 12 });
            Add(rows, HangerKind.RoundDuct, new[] { 400.0, 800, Unbounded },
                new[] { 3000.0, 3000, 2400 }, new[] { 8.0, 8, 10 });
            Add(rows, HangerKind.StackedDuct, new[] { 1200.0, Unbounded }, new[] { 2400.0, 2400 }, new[] { 10.0, 12 });
            Add(rows, HangerKind.WallBracket, new[] { 80.0, Unbounded }, new[] { 4000.0, 4500 }, new[] { 10.0, 10 });
            return new HangerSpacingTable(rows);
        }

        private static void AddSteel(List<HangerSpacingRow> rows, HangerKind kind)
            => Add(rows, kind, new[] { 32.0, 40, 50, 65, 100, 200, Unbounded },
                new[] { 2100.0, 2400, 3000, 3300, 3600, 4200, 4800 }, new[] { 10.0, 10, 10, 12, 12, 16, 16 });

        // upper[i] là cận trên của dòng i, cận dưới là upper[i-1] (dòng đầu từ 0).
        private static void Add(List<HangerSpacingRow> rows, HangerKind kind, double[] upper, double[] spacing, double[] rod)
        {
            for (var i = 0; i < upper.Length; i++)
            {
                rows.Add(new HangerSpacingRow(kind, i == 0 ? 0 : upper[i - 1], upper[i], spacing[i], rod[i]));
            }
        }
    }

    /// <summary>Phân nhóm hệ và các luật nhỏ (dốc, phụ kiện, riser, vùng cấm).</summary>
    public static class HangerRules
    {
        /// <summary>Đứng/xiên tới mức này (mm) vẫn coi là ống bên đỡ.</summary>
        public const double ShortInclinedMaxMm = 1000;

        /// <summary>|sin dốc| tới mức này (0,2 %) coi là phẳng — được gom giá chung.</summary>
        public const double FlatMaxSin = 0.002;

        /// <summary>Ống cao hơn mặt thanh chung quá mức này (mm) thì cần đệm.</summary>
        public const double ShimThresholdMm = 5;

        private static readonly string[] WeakClassifications =
            { "", "OtherPipe", "UndefinedSystemType", "FireProtectOther", "Global", "Fitting" };

        private static readonly string[] ChilledTokens =
            { "CHWS", "CHWR", "CHS", "CHR", "CHW", "CWS", "CWR", "CDWS", "CDWR", "CDW", "SHWS", "SHWR", "HWS", "HWR" };
        private static readonly string[] FireTokens = { "FSP", "FP", "SPK", "FH", "FW", "PCCC" };
        private static readonly string[] DrainTokens = { "SP", "WP", "DP", "KP", "VP", "RWP", "RW", "CDP", "SD" };
        private static readonly string[] DomesticTokens = { "CW", "HW", "DCW", "DHW", "HWC", "WS" };

        private static readonly string[] ChilledWords = { "CHILLER", "CHILEER", "CONDENSER", "GIAI NHIET", "NUOC LANH", "HYDRONIC" };
        private static readonly string[] FireWords = { "SPRINKLER", "FIRE", "CHUA CHAY", "PCCC" };
        private static readonly string[] DrainWords = { "DRAIN", "THOAT", "VENT", "THONG HOI", "NUOC THAI", "SANITARY", "NGUNG" };
        private static readonly string[] DomesticWords = { "COLD WATER", "HOT WATER", "CAP NUOC", "NUOC NONG", "SINH HOAT", "DOMESTIC" };

        /// <summary>Các loại giá ống nước theo nhóm hệ.</summary>
        public static readonly IReadOnlyList<HangerKind> PipeKinds = new[]
        {
            HangerKind.PipeChilled, HangerKind.PipeDomestic, HangerKind.PipeDrainage, HangerKind.PipeFire, HangerKind.PipeOther,
        };

        public static bool IsPipeKind(HangerKind kind) => PipeKinds.Contains(kind);

        /// <summary>Phân loại hệ Revit (tên enum) → nhóm giá. Không biết/Other → PipeOther.</summary>
        public static HangerKind FromClassification(string? classification)
        {
            switch ((classification ?? string.Empty).Trim())
            {
                case "SupplyHydronic":
                case "ReturnHydronic":
                    return HangerKind.PipeChilled;
                case "DomesticColdWater":
                case "DomesticHotWater":
                case "Recirculation":
                    return HangerKind.PipeDomestic;
                case "Sanitary":
                case "Vent":
                case "CondensateDrain":
                case "Storm":
                    return HangerKind.PipeDrainage;
                case "FireProtectWet":
                case "FireProtectDry":
                case "FireProtectPreaction":
                case "FireProtectOther":
                    return HangerKind.PipeFire;
                default:
                    return HangerKind.PipeOther;
            }
        }

        /// <summary>
        /// Nhận nhóm hệ: phân loại "mạnh" dùng thẳng; phân loại "yếu" thì dò tên (token đầu rồi cụm chữ).
        /// Không nhận ra → null để người gọi đánh dấu cần kiểm.
        /// </summary>
        public static HangerKind? Identify(string? classification, params string?[] names)
        {
            var cls = (classification ?? string.Empty).Trim();
            if (Array.IndexOf(WeakClassifications, cls) < 0)
            {
                var strong = FromClassification(cls);
                if (strong != HangerKind.PipeOther)
                {
                    return strong;
                }
            }

            var upper = (names ?? new string?[0]).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => StripAccents(n!)).ToList();
            foreach (var name in upper)
            {
                var tokens = name.Split(new[] { ' ', '-', '_', '.', '/', '(', ')', ',', ':' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var token in tokens)
                {
                    var letters = new string(token.TakeWhile(char.IsLetter).ToArray());
                    if (letters.Length == 0)
                    {
                        continue;
                    }

                    if (Array.IndexOf(ChilledTokens, letters) >= 0) return HangerKind.PipeChilled;
                    if (Array.IndexOf(FireTokens, letters) >= 0) return HangerKind.PipeFire;
                    if (Array.IndexOf(DrainTokens, letters) >= 0) return HangerKind.PipeDrainage;
                    if (Array.IndexOf(DomesticTokens, letters) >= 0) return HangerKind.PipeDomestic;
                }
            }

            foreach (var name in upper)
            {
                if (ChilledWords.Any(name.Contains)) return HangerKind.PipeChilled;
                if (FireWords.Any(name.Contains)) return HangerKind.PipeFire;
                if (DrainWords.Any(name.Contains)) return HangerKind.PipeDrainage;
                if (DomesticWords.Any(name.Contains)) return HangerKind.PipeDomestic;
            }

            return null;
        }

        /// <summary>Tên hiển thị tiếng Việt cho bảng/báo cáo.</summary>
        public static string DisplayName(HangerKind kind)
        {
            switch (kind)
            {
                case HangerKind.RectDuct: return "Ống chữ nhật";
                case HangerKind.RoundDuct: return "Ống tròn";
                case HangerKind.StackedDuct: return "2 lớp";
                case HangerKind.PipeChilled: return "Nước lạnh / GN";
                case HangerKind.PipeDomestic: return "Cấp nước";
                case HangerKind.PipeDrainage: return "Thoát nước";
                case HangerKind.PipeFire: return "PCCC";
                case HangerKind.PipeOther: return "Ống khác";
                case HangerKind.PipeBundle: return "Nhiều ống";
                case HangerKind.CableTray: return "Máng cáp";
                case HangerKind.FloorFrame: return "Khung trên sàn";
                case HangerKind.WallBracket: return "Ê ke tường";
                default: return kind.ToString();
            }
        }

        /// <summary>Phân loại theo dốc: <paramref name="sinSlope"/> là thành phần Z của hướng trục.</summary>
        public static HangerSlopeClass ClassifySlope(double sinSlope, double lengthMm, double maxSlopePercent)
        {
            if (Math.Abs(sinSlope) <= Math.Max(0, maxSlopePercent) / 100 + 1e-9)
            {
                return HangerSlopeClass.Horizontal;
            }

            return lengthMm <= ShortInclinedMaxMm + 1e-6 ? HangerSlopeClass.ShortInclined : HangerSlopeClass.LongInclined;
        }

        /// <summary>Đủ phẳng để gom giá chung.</summary>
        public static bool IsFlat(double sinSlope) => Math.Abs(sinSlope) <= FlatMaxSin + 1e-12;

        /// <summary>Cách tuyến đi qua phụ kiện theo PartType Revit; van/phụ kiện ống luôn dừng.</summary>
        public static HangerPassMode PassModeOf(string? partType, bool isFitting, bool isValve)
        {
            if (isValve || !isFitting)
            {
                return HangerPassMode.Stop;
            }

            switch ((partType ?? string.Empty).Trim())
            {
                case "Union":
                case "PipeFlange":
                case "PipeMechanicalCoupling":
                case "ChannelCableTrayUnion":
                case "LadderCableTrayUnion":
                    return HangerPassMode.PassThrough;
                case "Tee":
                case "Cross":
                case "Wye":
                case "LateralTee":
                case "LateralCross":
                case "ChannelCableTrayTee":
                case "ChannelCableTrayCross":
                case "LadderCableTrayTee":
                case "LadderCableTrayCross":
                    return HangerPassMode.PassMainRun;
                default:
                    return HangerPassMode.Stop;
            }
        }

        /// <summary>Khoá gom giá chung của ống nước: cùng nhóm hệ.</summary>
        public static string PipeGroupKey(HangerKind kind) => "ONG|" + kind;

        /// <summary>Khoá gom giá chung của máng cáp: cùng Service Type (rỗng = chung).</summary>
        public static string TrayGroupKey(string? serviceType) => "MANG|" + (serviceType ?? string.Empty).Trim();

        /// <summary>Tên hệ của giá chung: các tên khác nhau (bỏ rỗng) nối bằng " / ".</summary>
        public static string JoinSystemNames(IEnumerable<string?>? names)
            => string.Join(" / ", (names ?? Enumerable.Empty<string?>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct());

        /// <summary>Vùng cấm quanh đầu nối nhánh: tâm ± (cỡ nhánh/2 + né). Cỡ ≤ 0 coi là 300.</summary>
        public static KeyValuePair<double, double> TapExclusion(double centerMm, double branchSizeMm, double clearanceMm)
        {
            var half = (branchSizeMm > 0 ? branchSizeMm : 300) / 2 + Math.Max(0, clearanceMm);
            return new KeyValuePair<double, double>(centerMm - half, centerMm + half);
        }

        /// <summary>Vùng cấm thân phụ kiện [from, to] nới thêm né hai phía.</summary>
        public static KeyValuePair<double, double> BodyExclusion(double fromMm, double toMm, double clearanceMm)
        {
            var c = Math.Max(0, clearanceMm);
            return new KeyValuePair<double, double>(Math.Min(fromMm, toMm) - c, Math.Max(fromMm, toMm) + c);
        }

        /// <summary>Giá chung có ống cao hơn mặt thanh quá ngưỡng thì cần đệm.</summary>
        public static bool NeedsShim(double bottomDifferenceMm) => bottomDifferenceMm > ShimThresholdMm + 1e-9;

        /// <summary>
        /// Cao độ ê ke trên ống đứng [bottom, top]: mốc đỡ (sàn, giá có sẵn) chia ống thành các khoảng, khoảng dài hơn
        /// <paramref name="maxSpacingMm"/> chia đều. Ống không có mốc nào và dài hơn <paramref name="shortLimitMm"/> có tối thiểu 1 ê ke.
        /// </summary>
        public static List<double> RiserBracketElevations(double bottom, double top, IEnumerable<double>? supports, double maxSpacingMm, double shortLimitMm)
        {
            var result = new List<double>();
            if (maxSpacingMm <= 0 || top - bottom <= 1e-6)
            {
                return result;
            }

            var inside = (supports ?? Enumerable.Empty<double>()).Where(z => z > bottom + 1e-6 && z < top - 1e-6).OrderBy(z => z).ToList();
            var points = new List<double> { bottom };
            points.AddRange(inside);
            points.Add(top);
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var length = points[i + 1] - a;
                var count = (int)Math.Ceiling(length / maxSpacingMm - 1e-9) - 1;
                if (inside.Count == 0 && length > shortLimitMm + 1e-6)
                {
                    count = Math.Max(1, count);
                }

                for (var k = 1; k <= count; k++)
                {
                    result.Add(a + length * k / (count + 1));
                }
            }

            return result;
        }

        private static string StripAccents(string text)
        {
            var sb = new StringBuilder();
            foreach (var c in text.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }

            return sb.ToString().Replace('đ', 'd').Replace('Đ', 'D').ToUpperInvariant();
        }
    }
}
