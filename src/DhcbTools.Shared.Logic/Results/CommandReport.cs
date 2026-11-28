using System.Globalization;

namespace DhcbTools.Shared.Logic.Results;

/// <summary>Mức của một dòng kết quả lệnh; số lớn hơn = nặng hơn.</summary>
public enum ReportLevel
{
    Done = 0,
    NeedsReview = 1,
    Failed = 2,
}

/// <summary>Một dòng kết quả: việc gì, mức nào, vì sao, nói tới những phần tử nào.</summary>
public sealed class ReportLine
{
    internal ReportLine(ReportLevel level, string text, string? reason, IEnumerable<long>? ids, IEnumerable<long>? related, bool onlyIfKept)
    {
        Level = level;
        Text = text;
        Reason = reason;
        Ids = (ids ?? Array.Empty<long>()).Distinct().ToArray();
        RelatedIds = (related ?? Array.Empty<long>()).Distinct().ToArray();
        OnlyIfKept = onlyIfKept;
    }

    public ReportLevel Level { get; }
    public string Text { get; }
    /// <summary>Bắt buộc với NeedsReview/Failed, null với Done.</summary>
    public string? Reason { get; }
    /// <summary>Phần tử đầu vào dòng này nói tới (để đối chiếu vào = ra).</summary>
    public IReadOnlyList<long> Ids { get; }
    /// <summary>Phần tử liên quan (mới tạo / cần xem cùng) — để chọn, zoom tới.</summary>
    public IReadOnlyList<long> RelatedIds { get; }
    /// <summary>Chỉ đúng khi thay đổi được giữ lại; bị bỏ khi hoàn tác.</summary>
    public bool OnlyIfKept { get; }
    /// <summary>Mã cách sửa tự động (null = không có cách sửa an toàn, chỉ bỏ qua được).</summary>
    public string? FixCode { get; internal set; }
    public bool Dismissed { get; internal set; }

    public override string ToString() => Reason is null ? Text : $"{Text} — {Reason}";
}

/// <summary>
/// Báo cáo của MỘT lần chạy lệnh, chống lỗi "Xong 0" im lặng:
/// 1) NeedsReview/Failed bắt buộc có lý do (thiếu → ArgumentException);
/// 2) mỗi phần tử đăng ký qua <see cref="RegisterInputs"/> phải có ít nhất một dòng nói tới — <see cref="Close"/> thêm dòng "lỗi tool" cho phần tử bị sót;
/// 3) lệnh không ra dòng nào phải gọi <see cref="NothingToDo"/> kèm lý do;
/// 4) số đếm theo PHẦN TỬ ĐẦU VÀO, mỗi phần tử đúng một mức (nặng nhất): Done + NeedsReview + Failed = số nhận vào.
/// Thiết kế theo ý tưởng của Tools_MEP (MIT); mã viết riêng cho DHCB.
/// </summary>
public sealed class CommandReport
{
    public const string MissedInputError = "Lỗi tool: phần tử đã nhận vào nhưng lệnh không ghi kết quả cho nó.";
    public const string EmptyReportError = "Lỗi tool: lệnh kết thúc không có kết quả và không nêu lý do.";
    public const string RolledBackText = "Mô hình giữ nguyên (đã hoàn tác toàn bộ)";

    readonly List<ReportLine> _lines = new();
    readonly HashSet<long> _inputs = new();
    readonly List<string> _toolErrors = new();
    readonly List<string> _info = new();

    public CommandReport(string commandName)
    {
        CommandName = Need(commandName, nameof(commandName));
    }

    public string CommandName { get; private set; }
    public IReadOnlyList<ReportLine> Lines => _lines;
    public IReadOnlyList<string> ToolErrors => _toolErrors;
    public IReadOnlyList<string> Info => _info;
    public int InputCount => _inputs.Count;
    public bool IsClosed { get; private set; }
    public bool IsRolledBack { get; private set; }
    public string? RollbackReason { get; private set; }
    public string? NothingToDoReason { get; private set; }
    public TimeSpan Elapsed { get; set; }

    public void Rename(string name) { EnsureOpen(); CommandName = Need(name, nameof(name)); }

    public void RegisterInputs(IEnumerable<long>? ids)
    {
        EnsureOpen();
        if (ids is null) return;
        foreach (var id in ids) _inputs.Add(id);
    }

    public void AddInfo(string info) { EnsureOpen(); _info.Add(Need(info, nameof(info))); }

    public ReportLine Done(string text, IEnumerable<long>? ids = null, IEnumerable<long>? related = null)
        => Append(ReportLevel.Done, text, null, ids, related, false);

    public ReportLine NeedsReview(string text, string reason, IEnumerable<long>? ids = null, IEnumerable<long>? related = null, bool onlyIfKept = false)
        => Append(ReportLevel.NeedsReview, text, Need(reason, nameof(reason)), ids, related, onlyIfKept);

    public ReportLine Failed(string text, string reason, IEnumerable<long>? ids = null)
        => Append(ReportLevel.Failed, text, Need(reason, nameof(reason)), ids, null, false);

    public void NothingToDo(string reason) { EnsureOpen(); NothingToDoReason = Need(reason, nameof(reason)); }

    public void SetFixCode(ReportLine line, string? code)
    {
        if (_lines.Contains(line)) line.FixCode = string.IsNullOrWhiteSpace(code) ? null : code.Trim();
    }

    /// <summary>Đánh dấu/bỏ đánh dấu "đã xem, bỏ qua". Dòng Done không bỏ qua được.</summary>
    public void Dismiss(ReportLine line, bool dismissed)
    {
        if (_lines.Contains(line) && line.Level != ReportLevel.Done) line.Dismissed = dismissed;
    }

    public int DismissedCount => _lines.Count(l => l.Dismissed);

    /// <summary>Hoàn tác toàn bộ: bỏ dòng Done và dòng chỉ đúng khi giữ thay đổi, thêm một dòng giải thích phủ mọi đầu vào.</summary>
    public void RollbackAll(string reason)
    {
        EnsureOpen();
        IsRolledBack = true;
        RollbackReason = Need(reason, nameof(reason));
        _lines.RemoveAll(l => l.Level == ReportLevel.Done || l.OnlyIfKept);
        _lines.Add(new ReportLine(ReportLevel.NeedsReview, RolledBackText, RollbackReason, _inputs, null, false));
    }

    /// <summary>Đóng báo cáo; phần tử bị sót hoặc báo cáo rỗng không lý do → ghi "lỗi tool".</summary>
    public void Close()
    {
        if (IsClosed) return;
        var mentioned = new HashSet<long>(_lines.SelectMany(l => l.Ids));
        var missed = _inputs.Where(id => !mentioned.Contains(id)).ToList();
        if (missed.Count > 0)
        {
            _lines.Add(new ReportLine(ReportLevel.Failed, $"{missed.Count} phần tử chưa có kết quả", MissedInputError, missed, null, false));
            _toolErrors.Add($"{MissedInputError} ({missed.Count} phần tử)");
        }
        if (_lines.Count == 0 && NothingToDoReason is null)
        {
            _lines.Add(new ReportLine(ReportLevel.Failed, "Không có kết quả", EmptyReportError, null, null, false));
            _toolErrors.Add(EmptyReportError);
        }
        IsClosed = true;
    }

    /// <summary>Mức từng phần tử đầu vào = mức nặng nhất trong các dòng nói tới nó.</summary>
    public IReadOnlyDictionary<long, ReportLevel> LevelByInput() => WorstLevels(includeDismissed: true);

    /// <summary>Số theo mức: có đầu vào → số phần tử đầu vào ở mức đó; không đăng ký đầu vào → số dòng.</summary>
    public int CountOf(ReportLevel level)
        => _inputs.Count > 0 ? LevelByInput().Count(kv => kv.Value == level) : _lines.Count(l => l.Level == level);

    /// <summary>Số dòng không nói tới phần tử đầu vào nào (ghi chú chung) ở mức này.</summary>
    public int GeneralLineCount(ReportLevel level)
        => _lines.Count(l => l.Level == level && !l.Ids.Any(_inputs.Contains));

    /// <summary>Số phần tử liên quan (không phải đầu vào) được nhắc tới.</summary>
    public int RelatedCount
        => _lines.SelectMany(l => l.RelatedIds.Concat(l.Ids)).Where(id => !_inputs.Contains(id)).Distinct().Count();

    /// <summary>Số việc còn cần xem (không tính dòng đã bỏ qua).</summary>
    public int RemainingCount()
    {
        if (_inputs.Count == 0) return _lines.Count(l => !l.Dismissed && l.Level != ReportLevel.Done);
        return WorstLevels(includeDismissed: false).Count(kv => kv.Value != ReportLevel.Done);
    }

    /// <summary>Gộp các dòng có đầu vào thỏa <paramref name="filter"/> và cùng mức/lý do/mã sửa thành một dòng (ở vị trí dòng đầu).</summary>
    public void MergeLines(Func<ReportLine, bool> filter, Func<IReadOnlyList<long>, string>? title = null)
    {
        EnsureOpen();
        var groups = _lines.Where(l => l.Ids.Count > 0 && filter(l))
            .GroupBy(l => (l.Level, l.Reason, l.FixCode, l.OnlyIfKept, l.Dismissed)).ToList();
        foreach (var g in groups)
        {
            var members = g.ToList();
            var ids = members.SelectMany(l => l.Ids).Distinct().ToList();
            var merged = new ReportLine(members[0].Level, TitleOr(title, ids, members[0].Text), members[0].Reason, ids,
                members.SelectMany(l => l.RelatedIds), members[0].OnlyIfKept) { FixCode = members[0].FixCode, Dismissed = members[0].Dismissed };
            _lines[_lines.IndexOf(members[0])] = merged;
            foreach (var m in members.Skip(1)) _lines.Remove(m);
        }
    }

    /// <summary>
    /// Áp kết quả "Sửa" (sau khi đã đóng): phần tử sửa được → một dòng Done; phần còn lại giữ mức cũ, gộp theo lý do mới
    /// (<paramref name="prefix"/> + lý do), không còn mã sửa. Các dòng mới thế chỗ dòng gốc; trả danh sách dòng mới.
    /// </summary>
    public List<ReportLine> ApplyFixResult(ReportLine original, IEnumerable<long> fixedIds, string fixedText,
        IDictionary<long, string>? unfixedReasons, string prefix = "Sửa không được: ", Func<IReadOnlyList<long>, string>? title = null)
    {
        var created = new List<ReportLine>();
        int at = _lines.IndexOf(original);
        if (at < 0) return created;
        var fixedSet = new HashSet<long>(fixedIds ?? Array.Empty<long>());
        var okIds = original.Ids.Where(fixedSet.Contains).ToList();
        if (okIds.Count > 0) created.Add(new ReportLine(ReportLevel.Done, Need(fixedText, nameof(fixedText)), null, okIds, original.RelatedIds, false));
        var rest = original.Ids.Where(id => !fixedSet.Contains(id)).ToList();
        foreach (var g in rest.GroupBy(id => unfixedReasons != null && unfixedReasons.TryGetValue(id, out var r) && !string.IsNullOrWhiteSpace(r)
                     ? prefix + r.Trim() : original.Reason))
        {
            var ids = g.ToList();
            created.Add(new ReportLine(original.Level, ids.Count == original.Ids.Count ? original.Text : TitleOr(title, ids, $"{ids.Count} phần tử"),
                g.Key, ids, okIds.Count > 0 ? null : original.RelatedIds, original.OnlyIfKept));
        }
        if (created.Count == 0) return created;
        _lines.RemoveAt(at);
        _lines.InsertRange(at, created);
        return created;
    }

    /// <summary>Một dòng tóm tắt, vd "Xong 12 · Cần kiểm 3 · Không làm được 1 · 0,42 s".</summary>
    public string Summary()
    {
        string s;
        if (_lines.Count == 0 && NothingToDoReason is not null) s = "Không có gì để làm: " + NothingToDoReason;
        else
        {
            s = $"Xong {CountOf(ReportLevel.Done)} · Cần kiểm {CountOf(ReportLevel.NeedsReview)} · Không làm được {CountOf(ReportLevel.Failed)}";
            if (_inputs.Count > 0)
            {
                int general = GeneralLineCount(ReportLevel.NeedsReview) + GeneralLineCount(ReportLevel.Failed);
                if (general > 0) s += $" · {general} ghi chú chung cần xem";
                if (RelatedCount > 0) s += $" · {RelatedCount} phần tử liên quan";
            }
        }
        if (IsRolledBack) s += " · đã hoàn tác";
        return s + " · " + Seconds(Elapsed);
    }

    public static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') + " s";

    Dictionary<long, ReportLevel> WorstLevels(bool includeDismissed)
    {
        var map = new Dictionary<long, ReportLevel>();
        foreach (var l in _lines)
        {
            if (!includeDismissed && l.Dismissed) continue;
            foreach (var id in l.Ids)
            {
                if (!_inputs.Contains(id)) continue;
                if (!map.TryGetValue(id, out var cur) || l.Level > cur) map[id] = l.Level;
            }
        }
        return map;
    }

    ReportLine Append(ReportLevel level, string text, string? reason, IEnumerable<long>? ids, IEnumerable<long>? related, bool onlyIfKept)
    {
        EnsureOpen();
        var line = new ReportLine(level, Need(text, nameof(text)), reason, ids, related, onlyIfKept);
        _lines.Add(line);
        return line;
    }

    void EnsureOpen()
    {
        if (IsClosed) throw new InvalidOperationException("Báo cáo đã đóng, không ghi thêm được.");
    }

    static string TitleOr(Func<IReadOnlyList<long>, string>? title, IReadOnlyList<long> ids, string fallback)
    {
        var t = title?.Invoke(ids);
        return string.IsNullOrWhiteSpace(t) ? fallback : t.Trim();
    }

    static string Need(string? s, string name)
    {
        if (string.IsNullOrWhiteSpace(s)) throw new ArgumentException("Bắt buộc có nội dung / lý do.", name);
        return s.Trim();
    }
}
