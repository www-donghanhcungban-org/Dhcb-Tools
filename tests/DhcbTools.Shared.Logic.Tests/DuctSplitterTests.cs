using System;
using System.Collections.Generic;
using System.Linq;
using DhcbTools.Shared.Logic.Mep.Duct;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests;

/// <summary>Chia đốt ống gió — ca kiểm tự viết, ý tưởng theo Tools_MEP (MIT).</summary>
public class DuctSplitterTests
{
    private static DuctSplitRule Tdc(double thickness = 0) => new DuctSplitRule { MaxLengthMm = 1110, JointThicknessMm = thickness };

    private static void AssertSum(DuctSplitResult r, double length, double thickness = 0)
        => Assert.Equal(length, r.SegmentsMm.Sum() + thickness * r.JointCount, 6);

    [Fact]
    public void ForbiddenZone_NormalizesOrderAndTouches()
    {
        var z = new ForbiddenZone(200, 100);
        Assert.Equal(100, z.FromMm);
        Assert.Equal(200, z.ToMm);
        Assert.True(z.Touches(150, 0));
        Assert.False(z.Touches(100, 0));   // chạm mép không tính
        Assert.False(z.Touches(200, 0));
        Assert.True(z.Touches(205, 20));   // bề dày mặt bích lấn vào vùng
        Assert.False(z.Touches(300, 20));
    }

    [Fact]
    public void NullRule_Throws() => Assert.Throws<ArgumentNullException>(() => DuctSplitter.Split(3000, null!));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void InvalidLength_NoSplit(double length)
    {
        var r = DuctSplitter.Split(length, Tdc());
        Assert.Equal(SplitMethod.None, r.Method);
        Assert.Equal(1, r.SegmentsMm.Count);
        Assert.Equal(0, r.SegmentsMm[0]);
    }

    [Fact]
    public void InvalidMaxLength_NoSplit()
    {
        var r = DuctSplitter.Split(5000, new DuctSplitRule { MaxLengthMm = 0 });
        Assert.Equal(SplitMethod.None, r.Method);
        Assert.Equal(5000, r.SegmentsMm[0]);
    }

    [Fact]
    public void WithinTolerance_NoSplit()
    {
        var r = DuctSplitter.Split(1120, Tdc());
        Assert.Equal(SplitMethod.None, r.Method);
        Assert.Equal(0, r.JointCount);
        Assert.Null(r.Warning);
        Assert.Equal("1120", r.ToString());
    }

    [Fact]
    public void Standard_RemainderAtEnd()
    {
        var r = DuctSplitter.Split(2600, Tdc());
        Assert.Equal(SplitMethod.Standard, r.Method);
        Assert.Equal(new[] { 1110.0, 1110.0, 380.0 }, r.SegmentsMm);
        Assert.Equal(new[] { 1110.0, 2220.0 }, r.JointCentersMm);
        Assert.Equal("1110 + 1110 + 380", r.ToString());
    }

    [Fact]
    public void Standard_ExactMultiple()
    {
        var r = DuctSplitter.Split(2220, Tdc());
        Assert.Equal(SplitMethod.Standard, r.Method);
        Assert.Equal(new[] { 1110.0, 1110.0 }, r.SegmentsMm);
    }

    [Fact]
    public void TinyRemainder_AbsorbedIntoLastSegment()
    {
        var r = DuctSplitter.Split(2225, Tdc());
        Assert.Equal(SplitMethod.AbsorbRemainder, r.Method);
        Assert.Equal(new[] { 1110.0, 1115.0 }, r.SegmentsMm);
    }

    [Fact]
    public void SmallRemainder_Halved()
    {
        var r = DuctSplitter.Split(2500, Tdc());
        Assert.Equal(SplitMethod.Halve, r.Method);
        Assert.Equal(new[] { 1110.0, 695.0, 695.0 }, r.SegmentsMm);
        AssertSum(r, 2500);
    }

    [Fact]
    public void JointThickness_ShiftsCentersAndKeepsTotal()
    {
        var r = DuctSplitter.Split(2600, Tdc(20));
        Assert.Equal(SplitMethod.Standard, r.Method);
        Assert.Equal(new[] { 1110.0, 1110.0, 340.0 }, r.SegmentsMm);
        Assert.Equal(new[] { 1120.0, 2250.0 }, r.JointCentersMm);
        AssertSum(r, 2600, 20);
    }

    [Fact]
    public void RemainderAtStart_MirrorsResult()
    {
        var r = DuctSplitter.Split(2600, Tdc(), null, remainderAtStart: true);
        Assert.Equal(new[] { 380.0, 1110.0, 1110.0 }, r.SegmentsMm);
    }

    [Fact]
    public void RemainderAtStart_MirrorsZones()
    {
        // Vùng [1400,1600] tính từ đầu chia, khi lật thành [1000,1200] trúng mối 1110 của cách chia chuẩn.
        var r = DuctSplitter.Split(2600, Tdc(), new[] { new ForbiddenZone(1400, 1600) }, remainderAtStart: true);
        Assert.Equal(SplitMethod.RemainderFirst, r.Method);
        Assert.Equal(new[] { 1110.0, 1110.0, 380.0 }, r.SegmentsMm);
        foreach (var c in r.JointCentersMm) Assert.False(new ForbiddenZone(1400, 1600).Touches(c, 0));
    }

    [Fact]
    public void ZoneNotHit_KeepsStandard()
    {
        var r = DuctSplitter.Split(2600, Tdc(), new[] { new ForbiddenZone(500, 600) });
        Assert.Equal(SplitMethod.Standard, r.Method);
    }

    [Fact]
    public void ZoneHit_RemainderMovedFirst()
    {
        var r = DuctSplitter.Split(2600, Tdc(), new[] { new ForbiddenZone(1000, 1200) });
        Assert.Equal(SplitMethod.RemainderFirst, r.Method);
        Assert.Equal(new[] { 380.0, 1110.0, 1110.0 }, r.SegmentsMm);
    }

    [Fact]
    public void ZoneHit_FallsBackToEvenSplit()
    {
        var r = DuctSplitter.Split(2600, Tdc(), new[] { new ForbiddenZone(1100, 1500) });
        Assert.Equal(SplitMethod.Even, r.Method);
        Assert.Equal(3, r.SegmentsMm.Count);
        Assert.All(r.SegmentsMm, s => Assert.Equal(2600.0 / 3, s, 6));
    }

    [Fact]
    public void EvenSplit_SkipsCountsOutOfRange()
    {
        // L = 2700, M = 1110, tol = 10, min = 500: k = 3 -> 900 hợp lệ nhưng trúng zone; k = 4 -> 675 hợp lệ nhưng trúng zone;
        // k = 5 -> 540... còn k = 2 bị loại vì 1350 > M + tol. Kiểm ca bị loại (continue) bằng min lớn.
        var rule = new DuctSplitRule { MaxLengthMm = 1110, MinRemainderMm = 800 };
        var r = DuctSplitter.Split(2700, rule, new[] { new ForbiddenZone(850, 1250), new ForbiddenZone(1650, 2000) });
        // Mọi cách chia đều hoặc dồn dư đều trúng, k = 4 (675) < 800 bị loại → rơi sang dời mối hoặc không chia.
        Assert.NotEqual(SplitMethod.Even, r.Method);
    }

    [Fact]
    public void HalvedRoute_ZoneHit_ShiftsJoints()
    {
        var zone = new ForbiddenZone(600, 1500);
        var r = DuctSplitter.Split(2500, Tdc(), new[] { zone });
        Assert.Equal(SplitMethod.ShiftedJoints, r.Method);
        Assert.Null(r.Warning);
        Assert.All(r.JointCentersMm, c => Assert.False(zone.Touches(c, 0)));
        Assert.All(r.SegmentsMm, s => Assert.InRange(s, 300, 1120));
        AssertSum(r, 2500);
    }

    [Fact]
    public void ShiftedJoints_WithThickness()
    {
        var zone = new ForbiddenZone(600, 1500);
        var r = DuctSplitter.Split(2500, Tdc(20), new[] { zone });
        Assert.Equal(SplitMethod.ShiftedJoints, r.Method);
        Assert.All(r.JointCentersMm, c => Assert.False(zone.Touches(c, 20)));
        AssertSum(r, 2500, 20);
    }

    [Fact]
    public void ShiftedJoints_ShortSegmentAllowedWithWarning()
    {
        var zone = new ForbiddenZone(1000, 2100);
        var r = DuctSplitter.Split(2300, Tdc(), new[] { zone });
        Assert.Equal(SplitMethod.ShiftedJoints, r.Method);
        Assert.Equal(DuctSplitter.WarnShortSegment, r.Warning);
        Assert.True(r.SegmentsMm.Min() < 300);
        Assert.True(r.SegmentsMm.Min() >= DuctSplitter.AbsoluteMinSegmentMm);
        AssertSum(r, 2300);
    }

    [Fact]
    public void NoWayToAvoidZone_NoSplitWithWarning()
    {
        var r = DuctSplitter.Split(2300, Tdc(), new[] { new ForbiddenZone(10, 2290) });
        Assert.Equal(SplitMethod.None, r.Method);
        Assert.Equal(DuctSplitter.WarnJointInZone, r.Warning);
        Assert.Equal(new[] { 2300.0 }, r.SegmentsMm);
    }

    [Fact]
    public void ZoneCoversEverything_NoCandidates()
    {
        var r = DuctSplitter.Split(2300, Tdc(), new[] { new ForbiddenZone(0, 2300) });
        Assert.Equal(SplitMethod.None, r.Method);
        Assert.Equal(DuctSplitter.WarnJointInZone, r.Warning);
    }

    [Fact]
    public void SmallMinRemainder_NoShortFallbackStage()
    {
        // MinRemainderMm <= 100: bước ép đốt ngắn bị bỏ qua, hết cách thì không chia.
        var rule = new DuctSplitRule { MaxLengthMm = 1110, MinRemainderMm = 50 };
        var r = DuctSplitter.Split(2300, rule, new[] { new ForbiddenZone(10, 2290) });
        Assert.Equal(DuctSplitter.WarnJointInZone, r.Warning);
    }

    [Fact]
    public void ShiftedJoints_LongRoute_ZoneAvoided()
    {
        // Tuyến dài, vùng cấm rộng ở giữa: ít nhất phải có kết quả hợp lệ, mọi mối ngoài vùng.
        var zone = new ForbiddenZone(1000, 1200);
        var r = DuctSplitter.Split(5400, Tdc(), new[] { zone });
        Assert.NotEqual(SplitMethod.None, r.Method);
        Assert.All(r.JointCentersMm, c => Assert.False(zone.Touches(c, 0)));
        AssertSum(r, 5400);
    }

    [Fact]
    public void IsExistingValid_Cases()
    {
        var rule = Tdc();
        var zones = new[] { new ForbiddenZone(1000, 1200) };
        Assert.False(DuctSplitter.IsExistingValid(null, null, rule, null, out var reason));
        Assert.Equal("Không có đốt", reason);
        Assert.False(DuctSplitter.IsExistingValid(new double[0], null, rule, null, out reason));
        Assert.False(DuctSplitter.IsExistingValid(new[] { 1300.0, 500.0 }, new[] { 1300.0 }, rule, null, out reason));
        Assert.Equal("Đốt 1300 > 1110", reason);
        Assert.False(DuctSplitter.IsExistingValid(new[] { 1110.0, 200.0 }, new[] { 1110.0 }, rule, null, out reason));
        Assert.Equal("Đốt 200 < 300", reason);
        Assert.False(DuctSplitter.IsExistingValid(new[] { 1110.0, 1110.0 }, new[] { 1110.0 }, rule, zones, out reason));
        Assert.Equal("Mối nối trúng tap", reason);
        Assert.True(DuctSplitter.IsExistingValid(new[] { 1110.0, 1110.0 }, new[] { 1110.0 }, rule, null, out reason));
        Assert.Null(reason);
        Assert.True(DuctSplitter.IsExistingValid(new[] { 1110.0, 1110.0 }, null, rule, zones, out reason));
        Assert.True(DuctSplitter.IsExistingValid(new[] { 200.0 }, new double[0], rule, zones, out reason));
    }
}
