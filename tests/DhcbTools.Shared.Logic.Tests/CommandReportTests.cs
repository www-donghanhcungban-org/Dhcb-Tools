using DhcbTools.Shared.Logic.Results;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests;

public class CommandReportTests
{
    [Fact]
    public void Can_kiem_va_khong_lam_bat_buoc_co_ly_do()
    {
        var r = new CommandReport("Thử");
        Assert.Throws<ArgumentException>(() => r.NeedsReview("Ống 1", ""));
        Assert.Throws<ArgumentException>(() => r.Failed("Ống 1", "   "));
        Assert.Throws<ArgumentException>(() => r.NothingToDo(null!));
        Assert.Throws<ArgumentException>(() => new CommandReport(" "));
    }

    [Fact]
    public void Phan_tu_bi_sot_va_bao_cao_rong_thanh_loi_tool()
    {
        var r = new CommandReport("Thử");
        r.RegisterInputs(new long[] { 1, 2, 3 });
        r.Done("Ống 1", new long[] { 1 });
        r.Close();
        Assert.Single(r.ToolErrors);
        Assert.Equal(CommandReport.MissedInputError, r.Lines[^1].Reason);
        Assert.Equal(new long[] { 2, 3 }, r.Lines[^1].Ids.ToArray());
        Assert.Equal(3, r.CountOf(ReportLevel.Done) + r.CountOf(ReportLevel.Failed));

        var rong = new CommandReport("Trống");
        rong.Close();
        Assert.Equal(CommandReport.EmptyReportError, rong.Lines[0].Reason);

        var coLyDo = new CommandReport("Trống");
        coLyDo.NothingToDo("Không có ống gió trong vùng chọn");
        coLyDo.Close();
        Assert.Empty(coLyDo.Lines);
        Assert.StartsWith("Không có gì để làm: Không có ống gió", coLyDo.Summary());
    }

    [Fact]
    public void Moi_phan_tu_dung_mot_muc_nang_nhat_va_tong_bang_so_nhan_vao()
    {
        var r = new CommandReport("Thử");
        r.RegisterInputs(new long[] { 1, 2, 3 });
        r.Done("a", new long[] { 1, 2 });
        r.NeedsReview("b", "tap", new long[] { 2 });
        r.Failed("c", "rời", new long[] { 3 });
        r.Close();
        Assert.Equal(1, r.CountOf(ReportLevel.Done));
        Assert.Equal(1, r.CountOf(ReportLevel.NeedsReview));
        Assert.Equal(1, r.CountOf(ReportLevel.Failed));
        Assert.StartsWith("Xong 1 · Cần kiểm 1 · Không làm được 1", r.Summary());
    }

    [Fact]
    public void Sua_tach_dong_va_bo_qua_giam_so_viec_con_lai()
    {
        var r = new CommandReport("Thử");
        r.RegisterInputs(new long[] { 1, 2, 3, 4, 5, 6 });
        r.Done("Ống 1", new long[] { 1 });
        var tap = r.NeedsReview("Giữ nguyên 3 cổ", "Tap gắn mặt ống", new long[] { 2, 3, 4 });
        r.SetFixCode(tap, "DoiTap");
        var roi = r.Failed("2 phần tử", "Đổi type làm rời kết nối", new long[] { 5, 6 });
        r.Close();
        Assert.Equal("DoiTap", tap.FixCode);
        Assert.Equal(5, r.RemainingCount());

        var created = r.ApplyFixResult(tap, new long[] { 2, 4, 99 }, "Đã sửa 2 cổ", new Dictionary<long, string> { [3] = "tap rời ống" });
        Assert.Equal(2, created.Count);
        Assert.Equal(ReportLevel.Done, created[0].Level);
        Assert.Equal(new long[] { 2, 4 }, created[0].Ids.ToArray());
        Assert.Equal("Sửa không được: tap rời ống", created[1].Reason);
        Assert.Null(created[1].FixCode);
        Assert.Same(created[0], r.Lines[1]);
        Assert.DoesNotContain(tap, r.Lines);
        Assert.Equal(3, r.RemainingCount());

        r.Dismiss(roi, true);
        r.Dismiss(created[0], true);   // dòng Done không bỏ qua được
        Assert.False(created[0].Dismissed);
        Assert.Equal(1, r.RemainingCount());
        Assert.Equal(1, r.DismissedCount);
        r.Dismiss(roi, false);
        Assert.Equal(3, r.RemainingCount());

        Assert.Empty(r.ApplyFixResult(tap, new long[] { 3 }, "x", null));
    }

    [Fact]
    public void Hoan_tac_giu_dong_can_kiem_va_phu_moi_dau_vao()
    {
        var r = new CommandReport("Thử");
        r.RegisterInputs(new long[] { 1, 2 });
        r.Done("a", new long[] { 1 });
        r.NeedsReview("b", "x", new long[] { 2 }, onlyIfKept: true);
        r.RollbackAll("Người dùng huỷ");
        r.Close();
        Assert.Single(r.Lines);
        Assert.Equal(CommandReport.RolledBackText, r.Lines[0].Text);
        Assert.Equal(2, r.Lines[0].Ids.Count);
        Assert.Contains("đã hoàn tác", r.Summary());
        Assert.Throws<InvalidOperationException>(() => r.Done("sau khi đóng"));
    }

    [Fact]
    public void Gop_dong_cung_muc_ly_do_thanh_mot()
    {
        var r = new CommandReport("Thử");
        r.RegisterInputs(new long[] { 1, 2, 3 });
        r.NeedsReview("cút 1", "tap", new long[] { 1 });
        r.NeedsReview("cút 2", "tap", new long[] { 2 });
        r.NeedsReview("côn", "khác", new long[] { 3 });
        r.MergeLines(_ => true, ids => ids.Count + " phần tử");
        r.Close();
        Assert.Equal(2, r.Lines.Count);
        Assert.Equal("2 phần tử", r.Lines[0].Text);
        Assert.Equal(new long[] { 1, 2 }, r.Lines[0].Ids.ToArray());
    }

    [Fact]
    public void Ten_lenh_thong_tin_va_dang_chuoi()
    {
        var r = new CommandReport("Thử");
        r.Rename("Đổi tên");
        r.AddInfo("Bảng kiểu ống: dự án A");
        r.RegisterInputs(new long[] { 7, 8 });
        var a = r.Done("Ống 1", new long[] { 7 });
        var b = r.Failed("Ống 2", "rời", new long[] { 8 });
        Assert.Equal("Đổi tên", r.CommandName);
        Assert.Equal(new[] { "Bảng kiểu ống: dự án A" }, r.Info);
        Assert.Equal(2, r.InputCount);
        Assert.Equal("Ống 1", a.ToString());
        Assert.Equal("Ống 2 — rời", b.ToString());
        r.Close();
        Assert.Throws<InvalidOperationException>(() => r.Rename("x"));
        Assert.Throws<InvalidOperationException>(() => r.AddInfo("x"));
    }
}
