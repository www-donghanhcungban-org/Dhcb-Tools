using System;
using System.Collections.Generic;
using System.Linq;
using DhcbTools.Shared.Logic.Mep.Duct;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests;

/// <summary>Bảng kiểu ống + quyết định đổi kiểu — ca kiểm tự viết, ý tưởng theo Tools_MEP (MIT).</summary>
public class DuctKindTests
{
    private static DuctKindRow Row(double from, double to, string kind, string type = "", double len = 1180)
        => new DuctKindRow { FromMm = from, ToMm = to, Kind = kind, DuctType = type, SegmentLengthMm = len };

    private static DuctKindTable Table(params DuctKindRow[] rows)
    {
        var t = new DuctKindTable();
        t.Rows.AddRange(rows);
        return t;
    }

    private static DuctKindTable DefaultWithTypes()
    {
        var t = DuctKindTable.CreateDefault();
        t.Rows[0].DuctType = "C Flanged";
        t.Rows[1].DuctType = "TDC Flanged";
        t.Rows[2].DuctType = "V Flanged";
        return t;
    }

    // ---------- DuctKindRow / bảng mặc định ----------

    [Fact]
    public void Row_MatchesAndDescribes()
    {
        var r = Row(600, 2500, "TDC");
        Assert.True(r.Matches(600));
        Assert.False(r.Matches(2500));
        Assert.Equal("600–2500 mm", r.DescribeRange());
        var open = Row(2500, 0, "V");
        Assert.True(open.Matches(99999));
        Assert.Equal(">= 2500 mm", open.DescribeRange());
    }

    [Fact]
    public void DefaultSegmentLength_ByKind()
    {
        Assert.Equal(1110, DuctKindTable.DefaultSegmentLength("TDC"));
        Assert.Equal(1180, DuctKindTable.DefaultSegmentLength("C"));
        Assert.Equal(1180, DuctKindTable.DefaultSegmentLength("V"));
        Assert.Equal(1180, DuctKindTable.DefaultSegmentLength(null));
    }

    [Fact]
    public void Default_IsValid_AndFindsRows()
    {
        var t = DuctKindTable.CreateDefault();
        Assert.Empty(t.Validate());
        Assert.Empty(t.BlockingIssues());
        Assert.Equal("C", t.FindRow(599.98)!.Kind);       // dung sai 0,01 mm
        Assert.Equal("TDC", t.FindRow(600)!.Kind);
        Assert.Equal("V", t.FindRow(5000)!.Kind);
        Assert.Null(t.FindRow(0));
        Assert.Null(t.FindRow(double.NaN));
    }

    [Fact]
    public void Normalize_FixesFieldsAndSortsStably()
    {
        var t = new DuctKindTable { RoundSegmentLengthMm = 0 };
        t.Rows.Add(new DuctKindRow { FromMm = 600, ToMm = 0, Kind = " tdc ", DuctType = null!, FlangeFamily = null!, SegmentLengthMm = 0 });
        t.Rows.Add(new DuctKindRow { FromMm = 0, ToMm = 600, Kind = null!, SegmentLengthMm = 1000 });
        t.Normalize();
        Assert.Equal(0, t.Rows[0].FromMm);
        Assert.Equal("", t.Rows[0].Kind);
        Assert.Equal("TDC", t.Rows[1].Kind);
        Assert.Equal(1110, t.Rows[1].SegmentLengthMm);
        Assert.Equal("", t.Rows[1].DuctType);
        Assert.Equal("", t.Rows[1].FlangeFamily);
        Assert.Equal(3000, t.RoundSegmentLengthMm);
    }

    [Fact]
    public void Normalize_NullRows_BecomesEmpty()
    {
        var t = new DuctKindTable { Rows = null! };
        t.Normalize();
        Assert.Empty(t.Rows);
    }

    // ---------- Validate ----------

    [Fact]
    public void Validate_EmptyTable_Blocks()
    {
        var issues = new DuctKindTable().Validate();
        Assert.Single(issues);
        Assert.True(issues[0].Blocking);
        Assert.Equal(issues[0].Message, issues[0].ToString());
        Assert.True(new DuctKindTable { Rows = null! }.Validate()[0].Blocking);
    }

    [Fact]
    public void Validate_PerRowBlockingErrors()
    {
        var t = Table(Row(double.NaN, 600, "C"), Row(0, 600, "X"), Row(600, 500, "TDC"), Row(double.NegativeInfinity, 0, "V"));
        var msgs = t.BlockingIssues().Select(i => i.Message).ToList();
        Assert.Contains(msgs, m => m.Contains("không phải số hữu hạn") && m.StartsWith("Dòng 1"));
        Assert.Contains(msgs, m => m.Contains("không thuộc C / TDC / V") && m.StartsWith("Dòng 2"));
        Assert.Contains(msgs, m => m.Contains("không lớn hơn mốc 'từ'") && m.StartsWith("Dòng 3"));
        Assert.Contains(msgs, m => m.StartsWith("Dòng 4") && m.Contains(">= -∞") == false && m.Contains("không phải số hữu hạn"));
    }

    [Fact]
    public void Validate_NonBlockingRowIssues()
    {
        var t = Table(Row(-10, 600, "C", len: 0), Row(600, 2500, "TDC", len: 100), Row(2500, 0, "V", len: 9000));
        var issues = t.Validate();
        Assert.All(issues, i => Assert.False(i.Blocking));
        Assert.Contains(issues, i => i.Message.Contains("'từ' âm"));
        Assert.Contains(issues, i => i.Message.Contains("dài đốt phải > 0") && i.SplitOnly);
        Assert.Contains(issues, i => i.Message.Contains("bất thường") && i.SplitOnly);
        Assert.Equal(4, issues.Count);
    }

    [Fact]
    public void Validate_GapAndMissingEnds_NonBlocking()
    {
        var t = Table(Row(100, 500, "C"), Row(601, 2500, "TDC"));
        var issues = t.Validate();
        Assert.All(issues, i => Assert.False(i.Blocking));
        Assert.Contains(issues, i => i.Message.StartsWith("Cạnh lớn dưới 100 mm"));
        Assert.Contains(issues, i => i.Message.StartsWith("Khoảng cạnh lớn 500–601 mm"));
        Assert.Contains(issues, i => i.Message.StartsWith("Cạnh lớn từ 2500 mm trở lên"));
        Assert.Equal(3, issues.Count);
    }

    [Fact]
    public void Validate_Overlap_Blocks()
    {
        var overlap = Table(Row(0, 700, "C"), Row(600, 0, "TDC"));
        var issues = overlap.BlockingIssues();
        Assert.Single(issues);
        Assert.Contains("Dòng 2", issues[0].Message);
        Assert.Contains("chồng lên dòng 1", issues[0].Message);

        // dòng nằm trọn trong dòng trước: reach giữ nguyên
        var nested = Table(Row(0, 1000, "C"), Row(200, 500, "TDC"));
        Assert.Single(nested.BlockingIssues());
    }

    [Fact]
    public void Validate_AllRowsUnusable_OnlyRowErrors()
    {
        var t = Table(Row(double.NaN, 0, "C"));
        var issues = t.Validate();
        Assert.Single(issues);
        Assert.True(issues[0].Blocking);
    }

    // ---------- DuctKindDecider ----------

    [Fact]
    public void Decider_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => DuctKindDecider.Decide(DuctShape.Rectangular, 1, 1, "", null!, _ => true));
        Assert.Throws<ArgumentNullException>(() => DuctKindDecider.Decide(DuctShape.Rectangular, 1, 1, "", DuctKindTable.CreateDefault(), null!));
    }

    [Theory]
    [InlineData(DuctShape.Round, "tròn")]
    [InlineData(DuctShape.Oval, "oval")]
    public void Decider_NotRectangular(DuctShape shape, string word)
    {
        var d = DuctKindDecider.Decide(shape, 300, 300, "", DefaultWithTypes(), _ => true);
        Assert.Equal(DuctKindOutcome.NotRectangular, d.Outcome);
        Assert.Contains(word, d.Reason);
    }

    [Theory]
    [InlineData(0, 300)]
    [InlineData(300, -1)]
    [InlineData(double.NaN, 300)]
    [InlineData(300, double.PositiveInfinity)]
    public void Decider_InvalidSize(double w, double h)
    {
        var d = DuctKindDecider.Decide(DuctShape.Rectangular, w, h, "", DefaultWithTypes(), _ => true);
        Assert.Equal(DuctKindOutcome.InvalidSize, d.Outcome);
        Assert.Contains("kích thước", d.Reason);
    }

    [Fact]
    public void Decider_ChangeAndKeep()
    {
        var t = DefaultWithTypes();
        var change = DuctKindDecider.Decide(DuctShape.Rectangular, 400, 1000, "C Flanged", t, _ => true);
        Assert.Equal(DuctKindOutcome.Change, change.Outcome);
        Assert.Equal(1000, change.LongSideMm);          // cạnh lớn, không phải W
        Assert.Equal("TDC Flanged", change.TargetType);
        Assert.Equal("TDC", change.Row!.Kind);
        Assert.Contains("TDC", change.Reason);

        var keep = DuctKindDecider.Decide(DuctShape.Rectangular, 300, 200, "C Flanged", t, n => n == "C Flanged");
        Assert.Equal(DuctKindOutcome.Keep, keep.Outcome);
        Assert.Contains("Đã đúng", keep.Reason);

        var nullType = DuctKindDecider.Decide(DuctShape.Rectangular, 300, 200, null, t, _ => true);
        Assert.Equal(DuctKindOutcome.Change, nullType.Outcome);
    }

    [Fact]
    public void Decider_TypeNotChosen_AndMissingInProject()
    {
        var t = DuctKindTable.CreateDefault();
        var none = DuctKindDecider.Decide(DuctShape.Rectangular, 3000, 400, "", t, _ => true);
        Assert.Equal(DuctKindOutcome.TypeNotChosen, none.Outcome);
        Assert.Null(none.TargetType);
        Assert.Contains(">= 2500", none.Reason);

        var missing = DuctKindDecider.Decide(DuctShape.Rectangular, 300, 300, "", DefaultWithTypes(), _ => false);
        Assert.Equal(DuctKindOutcome.TypeMissingInProject, missing.Outcome);
        Assert.Equal("C Flanged", missing.TargetType);
        Assert.Contains("không có Duct Type", missing.Reason);
    }

    [Fact]
    public void Decider_NoRow_ReasonsDiffer()
    {
        Func<string, bool> any = _ => true;

        var empty = Table(Row(500, 400, "C"));
        Assert.Contains("chưa có dòng nào", DuctKindDecider.Decide(DuctShape.Rectangular, 300, 300, "", empty, any).Reason);

        var below = Table(Row(500, 1000, "C", "A"));
        var d = DuctKindDecider.Decide(DuctShape.Rectangular, 300, 300, "", below, any);
        Assert.Equal(DuctKindOutcome.NoRow, d.Outcome);
        Assert.Null(d.Row);
        Assert.Contains("nhỏ hơn mốc đầu (500 mm)", d.Reason);

        Assert.Contains("vượt dòng cuối (1000 mm)", DuctKindDecider.Decide(DuctShape.Rectangular, 1500, 300, "", below, any).Reason);

        var gap = Table(Row(0, 500, "C", "A"), Row(600, 1000, "TDC", "B"));
        Assert.Contains("khoảng hở", DuctKindDecider.Decide(DuctShape.Rectangular, 550, 300, "", gap, any).Reason);

        // dòng cuối không giới hạn nhưng có hở ở giữa
        var openEnded = Table(Row(0, 500, "C", "A"), Row(600, 0, "V", "B"));
        Assert.Contains("khoảng hở", DuctKindDecider.Decide(DuctShape.Rectangular, 550, 300, "", openEnded, any).Reason);

        Assert.Contains("?", DuctKindDecider.Decide(DuctShape.Rectangular, double.NaN, 300, "", below, any).Reason);
    }
}
