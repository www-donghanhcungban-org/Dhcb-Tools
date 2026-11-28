using System;
using System.Collections.Generic;

namespace DhcbTools.Shared.Logic.Geometry
{
    /// <summary>Kết quả "mặt gần nhất" của <see cref="SegmentGrid{T}"/>.</summary>
    public sealed class NearestFaceHit<T>
    {
        public NearestFaceHit(Segment2D segment, T value, double pointX, double pointY,
            double faceDistance, double dirX, double dirY)
        {
            Segment = segment;
            Value = value;
            PointX = pointX;
            PointY = pointY;
            FaceDistance = faceDistance;
            DirX = dirX;
            DirY = dirY;
        }

        /// <summary>Đoạn (tim tường/dầm) trúng.</summary>
        public Segment2D Segment { get; }

        /// <summary>Dữ liệu người gọi gắn với đoạn.</summary>
        public T Value { get; }

        /// <summary>Điểm gần nhất trên đường tim (X).</summary>
        public double PointX { get; }

        /// <summary>Điểm gần nhất trên đường tim (Y).</summary>
        public double PointY { get; }

        /// <summary>Khoảng cách tới MẶT = khoảng cách tới tim − nửa bề dày.</summary>
        public double FaceDistance { get; }

        /// <summary>Hướng đơn vị từ điểm hỏi tới tim (X). Điểm nằm đúng trên tim: lấy pháp tuyến của đoạn.</summary>
        public double DirX { get; }

        /// <summary>Hướng đơn vị từ điểm hỏi tới tim (Y).</summary>
        public double DirY { get; }
    }

    /// <summary>
    /// Chỉ mục lưới 2D cho các đoạn có bề dày (tường, dầm theo mặt bằng): dựng một lần, hỏi nhiều lần
    /// "mặt gần nhất quanh điểm P" trong mili-giây thay vì bắn tia / duyệt hết N đoạn.
    /// Mỗi đoạn được ghi vào mọi ô mà dải dày của nó có thể chạm (lấy mẫu dọc tim, bước ≤ nửa ô, nới thêm
    /// nửa bước để đoạn xiên cắt góc ô vẫn được ghi). Không giữ trạng thái khi hỏi nên dùng đa luồng được
    /// sau khi dựng xong. Ý tưởng theo Tools_MEP (MIT), viết lại độc lập.
    /// </summary>
    public sealed class SegmentGrid<T>
    {
        private sealed class Entry
        {
            public Entry(Segment2D segment, T value, double halfThickness)
            {
                Segment = segment;
                Value = value;
                HalfThickness = halfThickness;
            }

            public Segment2D Segment { get; }

            public T Value { get; }

            public double HalfThickness { get; }
        }

        private readonly double _cell;
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        private readonly List<Entry> _entries = new List<Entry>();

        /// <param name="cellSize">Cạnh ô lưới (cùng đơn vị toạ độ); nên cỡ khoảng tìm thường dùng, vd 2000 mm.</param>
        public SegmentGrid(double cellSize)
        {
            if (double.IsNaN(cellSize) || double.IsInfinity(cellSize) || cellSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSize), "Cạnh ô lưới phải là số dương hữu hạn.");
            }

            _cell = cellSize;
        }

        /// <summary>Số đoạn đã thêm.</summary>
        public int Count => _entries.Count;

        /// <summary>Thêm một đoạn. <paramref name="halfThickness"/> = nửa bề dày hai bên tim (≥ 0).</summary>
        public void Add(Segment2D segment, T value, double halfThickness = 0)
        {
            if (segment == null)
            {
                throw new ArgumentNullException(nameof(segment));
            }

            if (halfThickness < 0 || double.IsNaN(halfThickness) || double.IsInfinity(halfThickness))
            {
                throw new ArgumentOutOfRangeException(nameof(halfThickness), "Nửa bề dày phải ≥ 0 và hữu hạn.");
            }

            var len = segment.Length;
            if (double.IsNaN(len) || double.IsInfinity(len))
            {
                throw new ArgumentException("Toạ độ đoạn phải hữu hạn.", nameof(segment));
            }

            var id = _entries.Count;
            _entries.Add(new Entry(segment, value, halfThickness));

            var steps = Math.Max(1, (int)Math.Ceiling(len / (_cell * 0.5)));
            var reach = halfThickness + len / steps * 0.5;
            var seen = new HashSet<long>();
            for (var k = 0; k <= steps; k++)
            {
                var t = (double)k / steps;
                var px = segment.X1 + (segment.X2 - segment.X1) * t;
                var py = segment.Y1 + (segment.Y2 - segment.Y1) * t;
                var x1 = Cell(px + reach);
                var y1 = Cell(py + reach);
                for (var ix = Cell(px - reach); ix <= x1; ix++)
                {
                    for (var iy = Cell(py - reach); iy <= y1; iy++)
                    {
                        var key = Key(ix, iy);
                        if (!seen.Add(key))
                        {
                            continue;
                        }

                        if (!_cells.TryGetValue(key, out var bucket))
                        {
                            bucket = new List<int>();
                            _cells[key] = bucket;
                        }

                        bucket.Add(id);
                    }
                }
            }
        }

        /// <summary>
        /// Các đoạn có thể nằm trong bán kính <paramref name="radius"/> quanh (x, y); mỗi đoạn một lần,
        /// theo thứ tự thêm. Chỉ là ứng viên thô — người gọi nên lọc lại bằng khoảng cách.
        /// </summary>
        public List<KeyValuePair<Segment2D, T>> Candidates(double x, double y, double radius)
        {
            var result = new List<KeyValuePair<Segment2D, T>>();
            foreach (var id in CandidateIds(x, y, radius))
            {
                result.Add(new KeyValuePair<Segment2D, T>(_entries[id].Segment, _entries[id].Value));
            }

            return result;
        }

        /// <summary>
        /// Mặt gần nhất có <paramref name="minDistance"/> &lt; khoảng cách tới mặt ≤ <paramref name="maxDistance"/>
        /// và thoả <paramref name="filter"/> (vd cùng khoảng cao độ). Không có → null.
        /// </summary>
        public NearestFaceHit<T>? FindNearest(double x, double y, double minDistance, double maxDistance,
            Func<T, bool>? filter = null)
        {
            NearestFaceHit<T>? best = null;
            var bestDist = double.MaxValue;
            foreach (var id in CandidateIds(x, y, maxDistance))
            {
                var e = _entries[id];
                if (filter != null && !filter(e.Value))
                {
                    continue;
                }

                ClosestPoint(e.Segment, x, y, out var qx, out var qy);
                var toCenter = Math.Sqrt((qx - x) * (qx - x) + (qy - y) * (qy - y));
                var face = toCenter - e.HalfThickness;
                if (face <= minDistance || face > maxDistance || face >= bestDist)
                {
                    continue;
                }

                bestDist = face;
                double dx, dy;
                if (toCenter > 1e-9)
                {
                    dx = (qx - x) / toCenter;
                    dy = (qy - y) / toCenter;
                }
                else
                {
                    // Điểm nằm đúng trên tim: hướng = pháp tuyến đơn vị của đoạn (đoạn suy biến → trục X).
                    var len = e.Segment.Length;
                    dx = len > 1e-12 ? -(e.Segment.Y2 - e.Segment.Y1) / len : 1;
                    dy = len > 1e-12 ? (e.Segment.X2 - e.Segment.X1) / len : 0;
                }

                best = new NearestFaceHit<T>(e.Segment, e.Value, qx, qy, face, dx, dy);
            }

            return best;
        }

        private static void ClosestPoint(Segment2D s, double x, double y, out double qx, out double qy)
        {
            var vx = s.X2 - s.X1;
            var vy = s.Y2 - s.Y1;
            var len2 = vx * vx + vy * vy;
            var t = len2 > 0 ? ((x - s.X1) * vx + (y - s.Y1) * vy) / len2 : 0;
            t = Math.Max(0, Math.Min(1, t));
            qx = s.X1 + vx * t;
            qy = s.Y1 + vy * t;
        }

        private List<int> CandidateIds(double x, double y, double radius)
        {
            var ids = new List<int>();
            var seen = new HashSet<int>();
            var x1 = Cell(x + radius);
            var y1 = Cell(y + radius);
            for (var ix = Cell(x - radius); ix <= x1; ix++)
            {
                for (var iy = Cell(y - radius); iy <= y1; iy++)
                {
                    if (!_cells.TryGetValue(Key(ix, iy), out var bucket))
                    {
                        continue;
                    }

                    foreach (var id in bucket)
                    {
                        if (seen.Add(id))
                        {
                            ids.Add(id);
                        }
                    }
                }
            }

            ids.Sort();
            return ids;
        }

        private int Cell(double v) => (int)Math.Floor(v / _cell);

        private static long Key(int ix, int iy) => ((long)ix << 32) ^ (uint)iy;
    }
}
