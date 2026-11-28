using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Autodesk.AutoCAD.Runtime;
using HTTools.Core;

namespace HTTools.Modules
{
    /// <summary>Lệnh hệ thống của HTTools (cài đặt, layer chuẩn, hướng dẫn, menu). Nằm trong phần xổ xuống của panel HT_Home.</summary>
    public static class ChungCore
    {
        [CommandMethod("HT_CAIDAT", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 900, "HeThong", "Cài đặt (tỷ lệ, cỡ chữ, đơn vị)...",
            Help = "Đặt tỷ lệ bản vẽ (1/100...), chiều cao chữ trên giấy (mm) và đơn vị bản vẽ (mm/cm/m). Ký hiệu và chữ của mọi lệnh HTTools tự nhân theo tỷ lệ này.")]
        public static void CaiDat() => Cad.Run("HT_CAIDAT", () =>
        {
            while (true)
            {
                Cad.Msg("HTTools - tỷ lệ 1/" + Report.Fmt(Settings.Scale) + ", chữ " + Report.Fmt(Settings.TextPaperHeight) + " mm giấy (= "
                        + Report.Fmt(Settings.TextHeight) + " đơn vị bản vẽ), đơn vị bản vẽ: " + Settings.Unit);
                var k = Ask.Keyword("Đổi mục nào", "Xong", "TyLe", "CaoChu", "DonVi", "Xong");
                if (k == "Xong") break;
                if (k == "TyLe") Settings.Scale = Ask.Double("Tỷ lệ bản vẽ 1/", Settings.Scale);
                else if (k == "CaoChu") Settings.TextPaperHeight = Ask.Double("Chiều cao chữ trên giấy (mm)", Settings.TextPaperHeight);
                else if (k == "DonVi")
                {
                    var cur = Settings.Unit == "m" ? "Met" : Settings.Unit == "cm" ? "Centimet" : "Milimet";
                    var u = Ask.Keyword("Đơn vị bản vẽ", cur, "Milimet", "Centimet", "Met");
                    Settings.Unit = u == "Met" ? "m" : u == "Centimet" ? "cm" : "mm";
                }
            }
        });

        [CommandMethod("HT_TAOLAYER", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 910, "HeThong", "Tạo bộ layer chuẩn HT",
            Help = "Tạo sẵn toàn bộ layer chuẩn của HTTools cho 4 hệ (HT-DHKK-*, HT-CTN-*, HT-PCCC-*, HT-DIEN-*). Layer đã có thì giữ nguyên.")]
        public static void TaoLayer() => Cad.Run("HT_TAOLAYER", () =>
        {
            var all = LayerDef.All();
            int created = 0;
            Cad.Tx((tr, db, space) =>
            {
                var lt = (Autodesk.AutoCAD.DatabaseServices.LayerTable)tr.GetObject(db.LayerTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                foreach (var d in all)
                {
                    if (!lt.Has(d.Name)) created++;
                    d.Ensure(tr, db);
                }
            });
            Cad.Msg("Đã tạo " + created + " layer mới (bộ chuẩn có " + all.Count + " layer).");
        });

        [CommandMethod("HT_HUONGDAN", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 920, "HeThong", "Hướng dẫn sử dụng",
            Help = "Mở trang hướng dẫn liệt kê mọi lệnh HTTools theo từng menu.")]
        public static void HuongDan() => Cad.Run("HT_HUONGDAN", () =>
        {
            var path = Path.Combine(Env.DataDir, "HuongDan.html");
            File.WriteAllText(path, BuildHelpHtml(), new UTF8Encoding(false));
            Cad.Msg("Hướng dẫn: " + path);
            if (!Env.IsConsole)
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
            }
        });

        [CommandMethod("HT_THONGTIN", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 930, "HeThong", "Thông tin HTTools",
            Help = "Phiên bản, số lệnh, nơi lưu cài đặt và nhật ký lỗi.")]
        public static void ThongTin() => Cad.Run("HT_THONGTIN", () =>
        {
            var entries = MenuCatalog.Collect();
            Cad.Msg("HTTools " + Env.Version + " - " + Env.Runtime);
            foreach (var t in Menus.Top)
                Cad.Msg("  " + t[1] + ": " + entries.Count(e => e.Menu == t[0]) + " lệnh");
            Cad.Msg("  DLL: " + typeof(ChungCore).Assembly.Location);
            Cad.Msg("  Cài đặt + nhật ký: " + Env.DataDir);
        });

        [CommandMethod("HT_NAPMENU", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 940, "HeThong", "Nạp lại giao diện HTTools",
            Help = "Dựng lại tab ribbon HTTools (và menu trên menubar nếu đang bật) - dùng khi tab/menu bị mất, sau khi đổi workspace.")]
        public static void NapMenu() => Cad.Run("HT_NAPMENU", () =>
        {
            if (Env.IsConsole) { Cad.Msg("Lệnh này chỉ dùng trong AutoCAD có giao diện."); return; }
            bool ok = UiApply(true);
            Cad.Msg(ok ? "Đã nạp lại giao diện HTTools (" + UiModeName() + ")." : "Ribbon chưa sẵn sàng - thử lại sau vài giây.");
        });

        [CommandMethod("HT_GIAODIEN", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 950, "HeThong", "Chọn giao diện: Ribbon / Menubar",
            Help = "Ribbon = 2 tab HT_Home và HT_MEP trên ribbon (mặc định); Menu = 5 menu HT-... trên thanh menubar; CaHai = cả hai. Áp dụng ngay và nhớ cho lần sau.")]
        public static void GiaoDien() => Cad.Run("HT_GIAODIEN", () =>
        {
            if (Env.IsConsole) { Cad.Msg("Lệnh này chỉ dùng trong AutoCAD có giao diện."); return; }
            var k = Ask.Keyword("Giao diện HTTools", UiModeName(), "Ribbon", "Menu", "CaHai");
            UiSetMode(k);
            bool ok = UiApply(false);
            Cad.Msg("Giao diện HTTools: " + (k == "Ribbon" ? "tab ribbon" : k == "Menu" ? "menu trên thanh menubar" : "ribbon + menubar") + (ok ? "." : " (ribbon chưa sẵn sàng, sẽ tự thêm sau)."));
        });

        [CommandMethod("HT_TAB", CommandFlags.Modal)]
        [HtMenu(Menus.CHUNG, 935, "HeThong", "Mở tab HT_Home trên ribbon",
            Help = "Chuyển ribbon sang tab HT_Home (tạo lại tab HT_Home/HT_MEP nếu bị mất).")]
        public static void MoTab() => Cad.Run("HT_TAB", () =>
        {
            if (Env.IsConsole) { Cad.Msg("Lệnh này chỉ dùng trong AutoCAD có giao diện."); return; }
            var tabs = UiActivate();
            Log.Info("HT_TAB - các tab ribbon: " + tabs);
            Cad.Msg("Đã mở tab HT_Home. Các tab: " + tabs);
        });

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string UiActivate() => Ui.RibbonBuilder.Activate();

        [CommandMethod("HT_GOMENU", CommandFlags.Modal)]
        public static void GoMenu() => Cad.Run("HT_GOMENU", () =>
        {
            if (Env.IsConsole) { Cad.Msg("Lệnh này chỉ dùng trong AutoCAD có giao diện."); return; }
            Cad.Msg(UiGoMenu() ? "Đã gỡ tab/menu HTTools (lần mở AutoCAD sau sẽ tự nạp lại nếu còn cài HTTools)." : "Giao diện HTTools chưa được nạp.");
        });

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool UiApply(bool force) => Ui.UiMode.Apply(force);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string UiModeName() => Ui.UiMode.Mode;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void UiSetMode(string m) => Ui.UiMode.Mode = m;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool UiGoMenu()
        {
            bool a = Ui.RibbonBuilder.Remove();
            bool b = Ui.MenuBuilder.Remove();
            return a || b;
        }

        static string BuildHelpHtml()
        {
            var entries = MenuCatalog.Collect();
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\"><title>HTTools - Hướng dẫn</title>");
            sb.Append("<style>body{font-family:Segoe UI,Arial,sans-serif;margin:24px;max-width:1100px;color:#222}h1{color:#0b5394}h2{margin-top:28px;color:#0b5394;border-bottom:2px solid #0b5394}"
                    + "table{border-collapse:collapse;width:100%}td,th{border:1px solid #ccc;padding:6px 8px;vertical-align:top}th{background:#e8f0fb;text-align:left}code{background:#f3f3f3;padding:1px 4px}</style></head><body>");
            sb.Append("<h1>HTTools " + Env.Version + "</h1>");
            sb.Append("<p>Bộ công cụ MEP cho AutoCAD. Lệnh nằm trên 2 tab ribbon: <b>HT_Home</b> (Bốc khối lượng, STT tuyến, Truy tìm, Sửa nhanh, Chữ &amp; số, Xuất, Tiện ích) và <b>HT_MEP</b> (HVAC, CTN, PCCC, Điện); rê chuột vào nút để xem cách dùng. Muốn dùng menu trên thanh menubar: gõ <code>HT_GIAODIEN</code>. "
                    + "Có thể gõ tên lệnh trực tiếp. Bấm <code>Esc</code> để huỷ; <code>Ctrl+Z</code> để hoàn tác.</p>");
            sb.Append("<p><b>Quy ước:</b> bản vẽ vẽ tỷ lệ 1:1 (mặc định đơn vị mm). Ký hiệu và chữ vẽ theo mm trên giấy rồi nhân tỷ lệ đặt ở <code>HT_CAIDAT</code> "
                    + "(hiện tại 1/" + Report.Fmt(Settings.Scale) + ", chữ " + Report.Fmt(Settings.TextPaperHeight) + " mm, đơn vị " + Settings.Unit + "). "
                    + "Layer theo dạng <code>HT-&lt;HỆ&gt;-&lt;THÀNH PHẦN&gt;</code>, kiểu chữ <code>HT_TEXT</code> (Arial).</p>");
            foreach (var t in Menus.Top)
            {
                var items = entries.Where(e => e.Menu == t[0]).ToList();
                if (items.Count == 0) continue;
                sb.Append("<h2>" + WebUtility.HtmlEncode(t[1]) + "</h2><table><tr><th style=\"width:26%\">Mục menu</th><th style=\"width:16%\">Lệnh</th><th>Cách dùng</th></tr>");
                foreach (var e in items)
                    sb.Append("<tr><td>" + WebUtility.HtmlEncode(e.Label) + "</td><td><code>" + e.Command + "</code></td><td>" + WebUtility.HtmlEncode(e.Help) + "</td></tr>");
                sb.Append("</table>");
            }
            sb.Append("<h2>Cài đặt, gỡ bỏ</h2><p>Cài: chép thư mục <code>HTTools.bundle</code> vào <code>%APPDATA%\\Autodesk\\ApplicationPlugins</code> rồi mở lại AutoCAD - menu tự hiện. "
                    + "Gỡ: gõ <code>HT_GOMENU</code>, đóng AutoCAD, xoá thư mục <code>HTTools.bundle</code>.</p>");
            sb.Append("<p>Cài đặt + nhật ký lỗi: <code>" + WebUtility.HtmlEncode(Env.DataDir) + "</code></p></body></html>");
            return sb.ToString();
        }
    }
}
