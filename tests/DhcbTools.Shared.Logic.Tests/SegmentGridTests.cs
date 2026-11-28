using System;
using System.Collections.Generic;
using DhcbTools.Shared.Logic.Geometry;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests
{
    public class SegmentGridTests
    {
        [Fact]
        public void Finds_nearest_wall_face_minus_half_thickness()
        {
            var grid = new SegmentGrid<string>(2000);
            grid.Add(new Segment2D(0, 0, 10000, 0), "T1", 100);
            grid.Add(new Segment2D(0, 1500, 10000, 1500), "T2", 50);
            var hit = grid.FindNearest(5000, 600, 0, 3000);
            Assert.NotNull(hit);
            Assert.Equal("T1", hit!.Value);
            Assert.Equal(500, hit.FaceDistance, 9);
            Assert.Equal(0, hit.DirX, 9);
            Assert.Equal(-1, hit.DirY, 9);
            Assert.Equal(5000, hit.PointX, 9);
            Assert.Equal(0, hit.PointY, 9);
            Assert.Equal(10000, hit.Segment.Length, 9);
            Assert.Equal(2, grid.Count);
        }

        [Fact]
        public void Respects_min_max_and_filter()
        {
            var grid = new SegmentGrid<int>(1000);
            grid.Add(new Segment2D(0, 0, 0, 5000), 1, 100);
            grid.Add(new Segment2D(2000, 0, 2000, 5000), 2, 100);
            Assert.Equal(1, grid.FindNearest(400, 2500, 0, 3000)!.Value);
            Assert.Equal(2, grid.FindNearest(400, 2500, 300, 3000)!.Value);
            Assert.Null(grid.FindNearest(400, 2500, 0, 299));
            Assert.Equal(2, grid.FindNearest(400, 2500, 0, 3000, v => v != 1)!.Value);
            Assert.Null(grid.FindNearest(400, 2500, 0, 3000, v => v > 5));
        }

        [Fact]
        public void Diagonal_long_segment_and_candidates_are_unique()
        {
            var grid = new SegmentGrid<int>(500);
            grid.Add(new Segment2D(0, 0, 20000, 20000), 7);
            var hit = grid.FindNearest(10000, 9000, 0, 1000);
            Assert.Equal(1000 / Math.Sqrt(2), hit!.FaceDistance, 6);
            Assert.Single(grid.Candidates(10000, 10000, 3000));
            Assert.Equal(7, grid.Candidates(10000, 10000, 3000)[0].Value);
            Assert.Empty(grid.Candidates(-90000, -90000, 10));
        }

        [Fact]
        public void Skewed_wall_cutting_a_cell_corner_is_not_missed()
        {
            var grid = new SegmentGrid<string>(2000);
            grid.Add(new Segment2D(-221.21, 1278.79, 6849.15, 8349.15), "T", 100);
            var hit = grid.FindNearest(2450, 3550, 0, 300);
            Assert.Equal("T", hit!.Value);
            Assert.Equal(400 / Math.Sqrt(2) - 100, hit.FaceDistance, 6);
            Assert.Equal(2250, hit.PointX, 6);
            Assert.Equal(3750, hit.PointY, 6);
        }

        [Fact]
        public void Short_segment_cutting_cell_corner()
        {
            var grid = new SegmentGrid<int>(2000);
            grid.Add(new Segment2D(-500, 1200, 300, 2000), 1);
            Assert.Equal(50 / Math.Sqrt(2), grid.FindNearest(150, 1800, 0, 40)!.FaceDistance, 6);
        }

        [Fact]
        public void Matches_brute_force_for_random_segments()
        {
            var rd = new Random(2111);
            foreach (var cell in new[] { 500.0, 2000.0 })
            {
                var grid = new SegmentGrid<int>(cell);
                var all = new List<(Segment2D S, double H)>();
                for (var i = 0; i < 300; i++)
                {
                    var x = rd.NextDouble() * 40000 - 20000;
                    var y = rd.NextDouble() * 40000 - 20000;
                    var a = rd.NextDouble() * 2 * Math.PI;
                    var len = rd.NextDouble() < 0.3 ? rd.NextDouble() * 300 : rd.NextDouble() * 12000;
                    var h = rd.NextDouble() < 0.2 ? 0 : rd.NextDouble() * 200;
                    var s = new Segment2D(x, y, x + Math.Cos(a) * len, y + Math.Sin(a) * len);
                    grid.Add(s, i, h);
                    all.Add((s, h));
                }

                for (var q = 0; q < 400; q++)
                {
                    var px = rd.NextDouble() * 40000 - 20000;
                    var py = rd.NextDouble() * 40000 - 20000;
                    var r = 5 + rd.NextDouble() * 600;
                    var best = double.MaxValue;
                    foreach (var (s, h) in all)
                    {
                        var vx = s.X2 - s.X1;
                        var vy = s.Y2 - s.Y1;
                        var l2 = vx * vx + vy * vy;
                        var t = l2 > 0 ? Math.Max(0, Math.Min(1, ((px - s.X1) * vx + (py - s.Y1) * vy) / l2)) : 0;
                        var d = Math.Sqrt(Math.Pow(s.X1 + vx * t - px, 2) + Math.Pow(s.Y1 + vy * t - py, 2)) - h;
                        if (d > 0 && d <= r && d < best)
                        {
                            best = d;
                        }
                    }

                    var hit = grid.FindNearest(px, py, 0, r);
                    if (best == double.MaxValue)
                    {
                        Assert.Null(hit);
                    }
                    else
                    {
                        Assert.Equal(best, hit!.FaceDistance, 6);
                    }
                }
            }
        }

        [Fact]
        public void Point_on_centerline_uses_wall_normal()
        {
            var grid = new SegmentGrid<int>(1000);
            grid.Add(new Segment2D(0, 0, 1000, 0), 1);
            var hit = grid.FindNearest(500, 0, -1, 100);
            Assert.Equal(0, hit!.FaceDistance, 9);
            Assert.Equal(0, hit.DirX, 9);
            Assert.Equal(1, Math.Abs(hit.DirY), 9);
        }

        [Fact]
        public void Zero_length_segment_is_a_point()
        {
            var grid = new SegmentGrid<int>(1000);
            grid.Add(new Segment2D(300, 300, 300, 300), 1, 10);
            var far = grid.FindNearest(300, 400, 0, 500);
            Assert.Equal(90, far!.FaceDistance, 9);
            var on = grid.FindNearest(300, 300, -20, 500);
            Assert.Equal(-10, on!.FaceDistance, 9);
            Assert.Equal(1, on.DirX, 9);
            Assert.Equal(0, on.DirY, 9);
        }

        [Fact]
        public void Invalid_arguments_are_rejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentGrid<int>(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentGrid<int>(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentGrid<int>(double.PositiveInfinity));
            var grid = new SegmentGrid<int>(100);
            Assert.Throws<ArgumentNullException>(() => grid.Add(null!, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.Add(new Segment2D(0, 0, 1, 1), 1, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.Add(new Segment2D(0, 0, 1, 1), 1, double.NaN));
            Assert.Throws<ArgumentException>(() => grid.Add(new Segment2D(0, 0, double.NaN, 1), 1));
            Assert.Throws<ArgumentException>(() => grid.Add(new Segment2D(0, 0, double.PositiveInfinity, 1), 1));
        }

        [Fact]
        public void Speed_5000_walls_20000_queries_under_a_few_seconds()
        {
            var grid = new SegmentGrid<int>(2000);
            var n = 0;
            for (var i = 0; i <= 50; i++)
            {
                for (var j = 0; j < 50; j++)
                {
                    grid.Add(new Segment2D(i * 4000, j * 4000, i * 4000, (j + 1) * 4000), n++, 100);
                    grid.Add(new Segment2D(j * 4000, i * 4000, (j + 1) * 4000, i * 4000), n++, 100);
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var found = 0;
            for (var k = 0; k < 20000; k++)
            {
                if (grid.FindNearest(k % 200 * 1000 + 500, k / 200 * 1900 + 700, 0, 3000) != null)
                {
                    found++;
                }
            }

            Assert.True(found > 0);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), "Lưới quá chậm: " + sw.Elapsed);
        }
    }
}
