using DhcbTools.Shared.Logic.Results;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests;

public class SheetSplitterTests
{
    sealed record Sec(string Name, string[] Rows);

    static List<List<SheetRow<Sec, string>>> Run(int max, params Sec[] s) =>
        SheetSplitter.Split(s, x => x.Name, x => x.Rows, r => r, max);

    static string Draw(List<List<SheetRow<Sec, string>>> sheets) =>
        string.Join(" || ", sheets.Select(x => string.Join(", ", x.Select(h => h.IsHeader ? "[" + h.Title + "]" : h.Row))));

    [Fact]
    public void Vua_mot_sheet_giu_thu_tu()
    {
        var s = Run(396, new Sec("A", new[] { "x", "x" }), new Sec("B", new[] { "y" }));
        Assert.Single(s);
        Assert.Equal("[A], x, x, [B], y", Draw(s));
        Assert.Equal("B", s[0][^1].Section.Name);
    }

    [Fact]
    public void Nhom_trung_dem_mot_lan_muc_khong_vua_sang_sheet_moi()
    {
        var s = Run(3, new Sec("A", new[] { "1", "2" }), new Sec("B", new[] { "2", "3" }), new Sec("C", new[] { "4", "5" }));
        Assert.Equal(2, s.Count);
        Assert.Equal(new[] { "A", "B" }, s[0].Where(h => h.IsHeader).Select(h => h.Title));
        Assert.Equal(new[] { "C" }, s[1].Where(h => h.IsHeader).Select(h => h.Title));
    }

    [Fact]
    public void Muc_qua_gioi_han_cat_giua_tieu_de_tiep_va_khong_mat_dong()
    {
        var rows = new[] { "1", "2", "3", "4", "5" };
        var s = Run(2, new Sec("SAD 1", rows));
        Assert.Equal("[SAD 1], 1, 2 || [SAD 1 (tiếp)], 3, 4 || [SAD 1 (tiếp)], 5", Draw(s));
        Assert.Equal(rows, s.SelectMany(x => x).Where(h => !h.IsHeader).Select(h => h.Row));
    }

    [Fact]
    public void Gioi_han_khong_hop_le_nem_loi() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(0, new Sec("A", new[] { "1" })));
}
