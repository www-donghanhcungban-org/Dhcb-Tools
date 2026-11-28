namespace DhcbTools.Shared.Logic.Results;

/// <summary>Một hàng trong sheet đã chia: tiêu đề mục (<see cref="Row"/> = null) hoặc một dòng dữ liệu.</summary>
public sealed class SheetRow<TSection, TRow> where TRow : class
{
    public SheetRow(TSection section, string title, TRow? row) { Section = section; Title = title; Row = row; }
    public TSection Section { get; }
    public string Title { get; }
    public TRow? Row { get; }
    public bool IsHeader => Row is null;
}

/// <summary>
/// Chia bản xuất ra nhiều sheet khi một sheet có quá nhiều NHÓM GỘP (vd bảng gộp của file KL tổng chỉ cộng tới hàng 400
/// = 396 nhóm; quá thì ô kiểm báo lỗi dù số đúng). Khoá nhóm do người gọi cung cấp; nhóm trùng đếm một lần.
/// Giữ nguyên thứ tự mục; mục tự nó quá giới hạn thì cắt giữa mục, phần sau có tiêu đề "… (tiếp)".
/// Ý tưởng + thuật toán từ Tools_MEP (MIT, vohuutai01ak-cpu) — ChiaSheetKL.
/// </summary>
public static class SheetSplitter
{
    public const int DefaultMaxGroups = 396;

    public static List<List<SheetRow<TSection, TRow>>> Split<TSection, TRow>(
        IEnumerable<TSection> sections,
        Func<TSection, string> titleOf,
        Func<TSection, IReadOnlyList<TRow>> rowsOf,
        Func<TRow, string> groupKey,
        int maxGroups = DefaultMaxGroups,
        string continuedSuffix = " (tiếp)") where TRow : class
    {
        if (maxGroups < 1) throw new ArgumentOutOfRangeException(nameof(maxGroups));
        var result = new List<List<SheetRow<TSection, TRow>>>();
        var sheet = new List<SheetRow<TSection, TRow>>();
        var groups = new HashSet<string>(StringComparer.Ordinal);

        foreach (var s in sections ?? Enumerable.Empty<TSection>())
        {
            var title = titleOf(s);
            var rows = rowsOf(s);
            var sectionKeys = new HashSet<string>(rows.Select(groupKey), StringComparer.Ordinal);
            if (groups.Count + sectionKeys.Count(k => !groups.Contains(k)) <= maxGroups)
            {
                sheet.Add(new SheetRow<TSection, TRow>(s, title, null));
                foreach (var r in rows) sheet.Add(new SheetRow<TSection, TRow>(s, title, r));
                groups.UnionWith(sectionKeys);
                continue;
            }
            if (sheet.Count > 0) { result.Add(sheet); sheet = new(); groups.Clear(); }
            sheet.Add(new SheetRow<TSection, TRow>(s, title, null));
            foreach (var r in rows)
            {
                var k = groupKey(r);
                if (!groups.Contains(k) && groups.Count >= maxGroups)
                {
                    result.Add(sheet);
                    sheet = new();
                    groups.Clear();
                    sheet.Add(new SheetRow<TSection, TRow>(s, title + continuedSuffix, null));
                }
                groups.Add(k);
                sheet.Add(new SheetRow<TSection, TRow>(s, title, r));
            }
        }
        if (sheet.Count > 0) result.Add(sheet);
        return result;
    }
}
