using System;
using System.Linq;
using DhcbTools.Shared.Logic.Mep;
using DhcbTools.Shared.Logic.Mep.Duct;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests
{
    public class ParallelRunGrouperTests
    {
        private static RunMember M(int id, double center, double half = 50, double bottom = 0, double from = 0, double to = 1000, string key = "K")
            => new RunMember { Id = id, Key = key, Center = center, HalfWidth = half, Bottom = bottom, From = from, To = to };

        [Fact]
        public void Group_NullOrSingle_Empty()
        {
            Assert.Empty(ParallelRunGrouper.Group(null, 200, 10, 0));
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0) }, 200, 10, 0));
        }

        [Fact]
        public void Group_TwoAdjacent_OneSpan()
        {
            var r = ParallelRunGrouper.Group(new[] { M(2, 200), M(1, 0) }, 200, 10, 0);
            var s = Assert.Single(r);
            Assert.Equal(new[] { 1, 2 }, s.Ids);
            Assert.Equal(0, s.FromMm);
            Assert.Equal(1000, s.ToMm);
        }

        [Fact]
        public void Group_ReversedEndpoints_StillWorks()
        {
            var r = ParallelRunGrouper.Group(new[] { M(1, 0, from: 1000, to: 0), M(2, 200) }, 200, 10, 0);
            Assert.Single(r);
        }

        [Fact]
        public void Group_DifferentKey_NotGrouped()
        {
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200, key: "X") }, 200, 10, 0));
        }

        [Fact]
        public void Group_GapTooLarge_NotGrouped()
        {
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 1000) }, 200, 10, 0));
        }

        [Fact]
        public void Group_OverlapTooDeep_NotGrouped()
        {
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 50) }, 200, 10, 0));
        }

        [Fact]
        public void Group_BottomDiffTooLarge_NotGrouped()
        {
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200, bottom: 50) }, 200, 10, 0));
        }

        [Fact]
        public void Group_BottomDiffVsPrevious_NotGrouped()
        {
            // 3 lệch 8 so với 1 nhưng 12 so với 2... dùng 1:0, 2:6, 3:12 → 3 lệch 12 so với đầu chuỗi
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200, bottom: 6), M(3, 400, bottom: 12) }, 200, 10, 0);
            var s = Assert.Single(r);
            Assert.Equal(new[] { 1, 2 }, s.Ids);
        }

        [Fact]
        public void Group_BlockerInBetween_BreaksChain()
        {
            // ống 9 khác khoá chen giữa → 1 và 2 không nối được
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(9, 200, key: "X"), M(2, 400) }, 200, 10, 0);
            Assert.Empty(r);
        }

        [Fact]
        public void Group_ChainBreaksThenNewChain()
        {
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200), M(3, 5000), M(4, 5200) }, 200, 10, 0);
            Assert.Equal(2, r.Count);
            Assert.Equal(new[] { 3, 4 }, r[1].Ids);
        }

        [Fact]
        public void Group_PartialOverlap_SplitsAndMerges()
        {
            // 1: 0..1000, 2: 0..1000, 3: 500..1000 → [0,500] {1,2}; [500,1000] {1,2,3}
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200), M(3, 400, from: 500) }, 200, 10, 0);
            Assert.Equal(2, r.Count);
            Assert.Equal(new[] { 1, 2 }, r[0].Ids);
            Assert.Equal(new[] { 1, 2, 3 }, r[1].Ids);
        }

        [Fact]
        public void Group_SameSetAcrossCuts_Merged()
        {
            // ống 3 ở xa, chỉ tạo mốc cắt 500; {1,2} phải gộp thành một đoạn 0..1000
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200), M(3, 9000, from: 500, to: 700) }, 200, 10, 0);
            var s = Assert.Single(r);
            Assert.Equal(0, s.FromMm);
            Assert.Equal(1000, s.ToMm);
        }

        [Fact]
        public void Group_ZeroLengthCut_Skipped()
        {
            var r = ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200), M(3, 9000, from: 500, to: 500) }, 200, 10, 0);
            Assert.Single(r);
        }

        [Fact]
        public void Group_ShortSpan_Dropped()
        {
            Assert.Empty(ParallelRunGrouper.Group(new[] { M(1, 0), M(2, 200) }, 200, 10, 1500));
        }

        [Fact]
        public void Bar_CoversOuterEdgesPlusMargins()
        {
            var bar = ParallelRunGrouper.Bar(new[] { M(1, 0), M(2, 300) }, 40, 20);
            Assert.Equal(150, bar.CenterMm);
            Assert.Equal(400 + 80 + 40, bar.LengthMm);
        }

        [Fact]
        public void Bar_EmptyOrNull_Throws()
        {
            Assert.Throws<ArgumentException>(() => ParallelRunGrouper.Bar(new RunMember[0], 1, 1));
            Assert.Throws<ArgumentNullException>(() => ParallelRunGrouper.Bar(null!, 1, 1));
        }

        [Fact]
        public void OwnRanges_ExcludesSharedSpanWithClearance()
        {
            var m = M(1, 0);
            var spans = new[] { new SharedRunSpan { FromMm = 400, ToMm = 600, Ids = { 1, 2 } }, new SharedRunSpan { FromMm = 0, ToMm = 50, Ids = { 7 } } };
            var r = ParallelRunGrouper.OwnRanges(m, spans, 100);
            Assert.Equal(2, r.Count);
            Assert.Equal(0, r[0].FromMm);
            Assert.Equal(300, r[0].ToMm);
            Assert.Equal(700, r[1].FromMm);
            Assert.Equal(1000, r[1].ToMm);
        }

        [Fact]
        public void OwnRanges_NullArgs()
        {
            Assert.Throws<ArgumentNullException>(() => ParallelRunGrouper.OwnRanges(null!, null!, 0));
            var r = ParallelRunGrouper.OwnRanges(M(1, 0), null!, 0);
            Assert.Single(r);
        }

        [Fact]
        public void Outside_FullyCovered_Empty()
        {
            var r = ParallelRunGrouper.Outside(0, 100, new[] { new ForbiddenZone(-10, 200) }, 0);
            Assert.Empty(r);
        }

        [Fact]
        public void Outside_NullBlocked_WholeRange_AndReversedBounds()
        {
            var r = ParallelRunGrouper.Outside(100, 0, null, 0);
            var z = Assert.Single(r);
            Assert.Equal(0, z.FromMm);
            Assert.Equal(100, z.ToMm);
        }

        [Fact]
        public void Outside_UnsortedOverlapping()
        {
            var blocked = new[] { new ForbiddenZone(600, 700), new ForbiddenZone(300, 650), new ForbiddenZone(100, 200) };
            var r = ParallelRunGrouper.Outside(0, 1000, blocked, 0);
            Assert.Equal(new[] { 0.0, 200, 700 }, r.Select(z => z.FromMm).ToArray());
            Assert.Equal(new[] { 100.0, 300, 1000 }, r.Select(z => z.ToMm).ToArray());
        }

        [Fact]
        public void Outside_ZoneBeyondEnd_ClampsAtEnd()
        {
            var r = ParallelRunGrouper.Outside(0, 100, new[] { new ForbiddenZone(50, 500) }, 0);
            var z = Assert.Single(r);
            Assert.Equal(50, z.ToMm);
        }
    }

    public class WallBracketGeometryTests
    {
        [Theory]
        [InlineData(100, 0)]
        [InlineData(254, 0)]
        [InlineData(300, 200)]
        [InlineData(500, 200)]   // nửa = 250: 200 (50) gần hơn 350 (100)... 350+45=395 ≤ 490 cũng vừa
        [InlineData(800, 350)]   // nửa 400: 350 (50) gần hơn 500 (100)
        [InlineData(1000, 500)]  // nửa 500
        public void PickReach_ByHalfArm(double arm, double expected)
            => Assert.Equal(expected, WallBracketGeometry.PickReach(arm));

        [Fact]
        public void PickReach_Tie_PrefersLarger()
        {
            // nửa tay 275 → 200 (75) và 350 (75) bằng nhau → lấy 350 (tay 550: 350+45=395 ≤ 540)
            Assert.Equal(350, WallBracketGeometry.PickReach(550));
        }

        [Fact]
        public void PickReach_Capped()
        {
            Assert.Equal(200, WallBracketGeometry.PickReach(1000, 250));
            Assert.Equal(0, WallBracketGeometry.PickReach(1000, 100));
        }

        [Fact]
        public void Drop_Column_Foot_Bolt()
        {
            Assert.Equal(0, WallBracketGeometry.DiagonalDropMm(0));
            Assert.Equal(250, WallBracketGeometry.DiagonalDropMm(500));
            Assert.Equal(320, WallBracketGeometry.ColumnHeightMm(500));
            Assert.Equal(150, WallBracketGeometry.ColumnHeightMm(0));
            Assert.Equal(325, WallBracketGeometry.ColumnFootMm(500, 5));
            Assert.Equal(285, WallBracketGeometry.LowerBoltMm(500));
            Assert.Equal(110, WallBracketGeometry.LowerBoltMm(0));
        }
    }
}
