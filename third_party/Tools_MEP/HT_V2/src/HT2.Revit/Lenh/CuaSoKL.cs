using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HT2.Core.KhoiLuong;
using HT2.Revit.Khung;
using RvDoc = Autodesk.Revit.DB.Document;
using RvId = Autodesk.Revit.DB.ElementId;

namespace HT2.Revit.Lenh
{
    /// <summary>Một dòng của bảng KL trong hộp thoại (tiêu đề mục khi <see cref="Dong"/> = null).</summary>
    internal sealed class HangKL : INotifyPropertyChanged
    {
        public MucKL Muc;
        public DongKL Dong;
        public Brush MauKhoi;
        bool _daKiem;

        public bool LaTieuDe => Dong == null;
        public bool CanKiem => Dong?.CanKiem != null;
        public bool DaKiem
        {
            get => _daKiem;
            set { if (_daKiem == value) return; _daKiem = value; Bao(nameof(DaKiem)); }
        }
        public string Stt => Dong == null ? "" : Dong.Stt.ToString(CultureInfo.InvariantCulture);
        public string Ma => Dong?.Ma ?? "";
        public string MoTa => Dong == null ? Muc.Ten : Dong.MoTa;
        public string D => MoTaKL.So(Dong?.D);
        public string E => MoTaKL.So(Dong?.E);
        public string F => MoTaKL.So(Dong?.F);
        public string G => MoTaKL.So(Dong?.G);
        public string H => MoTaKL.So(Dong?.H);
        public string I => MoTaKL.So(Dong?.I);
        public string J => MoTaKL.So(Dong?.J);
        public string K => MoTaKL.So(Dong?.K);
        public string L => MoTaKL.So(Dong?.L);
        public string N => Dong == null ? "" : MoTaKL.So(Dong.N);
        public string R => Dong?.R;
        public string T => Dong?.T;
        public string GhiChu => Dong == null ? "" : Dong.CanKiem != null ? "⚠ " + Dong.CanKiem + (string.IsNullOrEmpty(Dong.U) ? "" : " · " + Dong.U) : Dong.U;
        /// <summary>Khoá giữ dấu tick khi xếp lại / làm mới (cùng phần tử + cùng diễn giải).</summary>
        public string Khoa => Dong == null ? "M|" + Muc.Khoa : string.Join(",", Dong.Ids) + "|" + Dong.Ma + "|" + Dong.MoTa;

        public event PropertyChangedEventHandler PropertyChanged;
        public void Bao(string ten) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(ten));
    }

    /// <summary>
    /// HỘP THOẠI BỐC KL (anh 23/11): danh sách KL đúng thứ tự sheet (mục → trục chính → khối nhánh), bấm dòng → chọn + zoom phần tử trong view đang mở,
    /// tick đã kiểm, lọc dòng cần kiểm, đổi thứ tự nhánh (lớn trước / dọc trục), làm mới theo mô hình, XUẤT EXCEL. Cửa sổ không chặn (anh vừa xem
    /// vừa xoay mô hình), giao diện cực quang của HT2.
    /// </summary>
    internal sealed class CuaSoKL : Window
    {
        static CuaSoKL _mo;

        /// <summary>Bộ thử: cửa sổ đang mở (chụp ảnh giao diện).</summary>
        internal static CuaSoKL DangMo => _mo;

        readonly BangMau _m;
        RvDoc _doc;
        KetQuaKL _kq;
        List<NutKL> _nut;
        TuyChonKL _tc;
        readonly TuyChonBocKL _tuyChon;
        string _phamVi;
        RvId _viewId;
        List<long> _chon;
        readonly ObservableCollection<HangKL> _hang = new ObservableCollection<HangKL>();
        readonly Dictionary<string, bool> _tick = new Dictionary<string, bool>();
        ICollectionView _xem;
        DataGrid _luoi;
        StackPanel _cay;
        TextBlock _oPhu, _oCamXuc, _oTrangThai;
        TextBox _oSheet;
        Button _nutXuat, _nutLamMoi;
        ToggleButton _locTatCa, _locKiem, _locChuaTick, _nhLon, _nhDoc;
        int _loc;   // 0 tất cả, 1 cần kiểm, 2 chưa tick
        bool _dangXuat;

        public static void Hien(Autodesk.Revit.UI.UIApplication app, RvDoc doc, KetQuaKL kq, List<NutKL> nut, TuyChonKL tc, TuyChonBocKL tuyChon, string phamVi,
            RvId viewId, List<long> chon)
        {
            if (_mo != null)
            {
                try { _mo.Close(); }
                catch (InvalidOperationException ex) { NhatKy.Loi("Bốc KL: đóng cửa sổ cũ", ex); }
                _mo = null;
            }
            var w = new CuaSoKL(BangMau.TheoRevit(), tuyChon);
            w.Nap(doc, kq, nut, tc, phamVi, viewId, chon);
            new WindowInteropHelper(w).Owner = app.MainWindowHandle;
            // anh 23/11: "bản quá to bấm tích thì bị che hết" → mặc định DẢI DƯỚI màn có Revit (rộng hết, cao 46 %), anh kéo / đổi cỡ thì lần sau
            // mở đúng chỗ đó (kể cả màn thứ hai); nội dung co / giãn theo tỷ lệ chung; bấm dòng zoom phần tử vào phần màn KHÔNG bị cửa sổ che
            ViTriCuaSo.CanGiuaLon(w, (FrameworkElement)w.Content, app.MainWindowHandle, RongThietKe, CaoThietKe, vung => ViTriMo(w, vung));
            w.Closing += (s, e) => LuuViTri(w);
            _mo = w;
            w.Closed += (s, e) => { if (_mo == w) _mo = null; };
            w.Show();
        }

        /// <summary>Cỡ thiết kế (DIP) trước khi co / giãn theo màn hình.</summary>
        internal const double RongThietKe = 1460, CaoThietKe = 940;

        /// <summary>Chỗ + cỡ cửa sổ anh đặt lần trước (cấp người dùng, mọi dự án).</summary>
        internal const string KhoaViTri = "BocKLOngGio.CuaSo";

        /// <summary>Phần cao vùng làm việc của dải dưới mặc định.</summary>
        internal const double PhanCaoDaiDuoi = 0.46;

        /// <summary>Chỗ mở: chỗ anh đặt lần trước nếu còn trên một màn đang cắm; không thì dải dưới màn có Revit.</summary>
        static Rect ViTriMo(Window w, Rect vung)
        {
            var nho = CaiDat.DocCap<ViTriCuaSoKL>(KhoaViTri, null, false, out _, out _);
            if (nho != null && nho.Rong >= 400 && nho.Cao >= 240)
            {
                var r = new Rect(nho.Trai, nho.Tren, nho.Rong, nho.Cao);
                // thanh tiêu đề (dải 40 DIP trên cùng) phải nằm trên một màn đang cắm — màn đã rút thì về mặc định
                if (ViTriCuaSo.TrenManHinh(w, new Rect(r.Left + 40, r.Top, Math.Max(10, r.Width - 80), 40))) return r;
            }
            return DaiDuoi(vung);
        }

        internal static Rect DaiDuoi(Rect vung)
        {
            double cao = Math.Min(vung.Height, Math.Max(380, Math.Round(vung.Height * PhanCaoDaiDuoi)));
            return new Rect(vung.Left, vung.Bottom - cao, vung.Width, cao);
        }

        static void LuuViTri(Window w)
        {
            if (w.WindowState != WindowState.Normal || w.ActualWidth < 400 || w.ActualHeight < 240) return;
            try { CaiDat.Luu(KhoaViTri, new ViTriCuaSoKL { Trai = w.Left, Tren = w.Top, Rong = w.ActualWidth, Cao = w.ActualHeight }, null, false); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) { NhatKy.Loi("Bốc KL: nhớ chỗ cửa sổ", ex); }
        }

        /// <summary>Bộ thử: vùng che hiện tại.</summary>
        internal int[] VungCheThu => VungChe();

        /// <summary>Vùng màn hình (điểm ảnh) cửa sổ đang che — để zoom đặt phần tử ra chỗ không bị che.</summary>
        int[] VungChe()
        {
            if (!IsVisible || WindowState == WindowState.Minimized) return null;
            var src = PresentationSource.FromVisual(this);
            if (src?.CompositionTarget == null) return null;
            var m = src.CompositionTarget.TransformToDevice;
            var a = m.Transform(new Point(Left, Top));
            var b = m.Transform(new Point(Left + ActualWidth, Top + ActualHeight));
            return new[] { (int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y) };
        }

        CuaSoKL(BangMau m, TuyChonBocKL tuyChon)
        {
            _m = m;
            _tuyChon = tuyChon ?? new TuyChonBocKL();
            Title = "HT2 · " + BocKLOngGio.TenLenh;
            ShowInTaskbar = true;
            ResizeMode = ResizeMode.CanResize;
            GiaoDien.ApDung(this, m);
            var goc = new Grid { Background = m.NenThan };
            goc.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            goc.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            goc.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            goc.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            GiaoDien.KhungMem(this, goc);
            Content = goc;

            // đầu cực quang
            var dau = GiaoDien.DauCucQuang(this, m, BieuTuong.AnhLenh(BocKLOngGio.TenLenh), GiaoDien.KhBang, BocKLOngGio.TenLenh, true, out _, out _oPhu, out _oCamXuc, out _);
            goc.Children.Add(dau);

            // thanh lọc + thứ tự nhánh
            var thanh = new DockPanel { Margin = new Thickness(18, 12, 18, 8), LastChildFill = false };
            Grid.SetRow(thanh, 1);
            _locTatCa = Chip("Tất cả", 0);
            _locKiem = Chip("Cần kiểm", 1);
            _locChuaTick = Chip("Chưa tick", 2);
            var loc = new StackPanel { Orientation = Orientation.Horizontal };
            loc.Children.Add(_locTatCa); loc.Children.Add(_locKiem); loc.Children.Add(_locChuaTick);
            DockPanel.SetDock(loc, Dock.Left);
            thanh.Children.Add(loc);
            var nh = new StackPanel { Orientation = Orientation.Horizontal };
            nh.Children.Add(GiaoDien.Chu("Nhánh cấp 2:", 12.5, m.ChuPhu, xuongDong: false));
            ((TextBlock)nh.Children[0]).Margin = new Thickness(0, 0, 8, 0);
            ((TextBlock)nh.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            _nhLon = Doan("Lớn trước", true);
            _nhDoc = Doan("Dọc trục", false);
            _nhLon.IsChecked = _tuyChon.NhanhLonTruoc;
            _nhDoc.IsChecked = !_tuyChon.NhanhLonTruoc;
            nh.Children.Add(_nhLon); nh.Children.Add(_nhDoc);
            DockPanel.SetDock(nh, Dock.Right);
            thanh.Children.Add(nh);
            goc.Children.Add(thanh);

            // thân: cây mục bên trái + lưới KL
            var than = new Grid { Margin = new Thickness(18, 0, 18, 0) };
            than.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            than.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            than.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(than, 2);
            _cay = new StackPanel();
            var cuon = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _cay, Padding = new Thickness(10) };
            than.Children.Add(GiaoDien.The(m, cuon));
            _luoi = TaoLuoi();
            var theLuoi = GiaoDien.The(m, _luoi, new Thickness(2));
            Grid.SetColumn(theLuoi, 2);
            than.Children.Add(theLuoi);
            goc.Children.Add(than);

            // chân: trạng thái + tên sheet + nút
            var chan = new DockPanel { Margin = new Thickness(18, 10, 18, 14), LastChildFill = true };
            Grid.SetRow(chan, 3);
            var nut = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(nut, Dock.Right);
            nut.Children.Add(GiaoDien.Chu("Tên sheet", 12.5, m.ChuPhu, xuongDong: false));
            ((TextBlock)nut.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            ((TextBlock)nut.Children[0]).Margin = new Thickness(0, 0, 8, 0);
            _oSheet = new TextBox { Width = 170, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            nut.Children.Add(_oSheet);
            _nutLamMoi = GiaoDien.Nut(this, "Làm mới", GiaoDien.KhLamMoi, "NutPhu");
            _nutLamMoi.Margin = new Thickness(0, 0, 8, 0);
            _nutLamMoi.Click += (s, e) => LamMoi();
            nut.Children.Add(_nutLamMoi);
            _nutXuat = GiaoDien.Nut(this, "Xuất Excel", GiaoDien.KhLuu, "NutRuc");
            _nutXuat.Margin = new Thickness(0, 0, 8, 0);
            _nutXuat.Click += (s, e) => Xuat();
            nut.Children.Add(_nutXuat);
            var dong = GiaoDien.Nut(this, "Đóng", null, "NutPhu");
            dong.Click += (s, e) => Close();
            nut.Children.Add(dong);
            chan.Children.Add(nut);
            _oTrangThai = GiaoDien.Chu("", 12.5, m.ChuPhu);
            _oTrangThai.VerticalAlignment = VerticalAlignment.Center;
            chan.Children.Add(_oTrangThai);
            goc.Children.Add(chan);

            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && !_dangXuat) Close(); };
        }

        // ---------------- dữ liệu ----------------

        void Nap(RvDoc doc, KetQuaKL kq, List<NutKL> nut, TuyChonKL tc, string phamVi, RvId viewId, List<long> chon)
        {
            foreach (var h in _hang) _tick[h.Khoa] = h.DaKiem;
            _doc = doc;
            _kq = kq;
            _nut = nut;
            _tc = tc;
            _phamVi = phamVi;
            _viewId = viewId;
            _chon = chon ?? new List<long>();
            _hang.Clear();
            var mauKhoi = new[] { 0xF5A15B, 0xF06FA0, 0xA27BF0, 0x4CC3A5, 0x5AA9F0, 0xE6B23C, 0xD97AD9, 0x7CB86B };
            foreach (var muc in kq.Muc)
            {
                _hang.Add(new HangKL { Muc = muc });
                foreach (var d in muc.Dong)
                {
                    var h = new HangKL
                    {
                        Muc = muc, Dong = d,
                        MauKhoi = d.Gom ? _m.ChuMo : d.Khoi == 0 ? BangMau.Co(_m.CNhanMau) : BangMau.Co(BangMau.Mau(mauKhoi[(d.Khoi - 1) % mauKhoi.Length])),
                    };
                    if (_tick.TryGetValue(h.Khoa, out bool t)) h.DaKiem = t;
                    h.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(HangKL.DaKiem)) CapNhatDem(); };
                    _hang.Add(h);
                }
            }
            if (_xem == null)
            {
                _xem = CollectionViewSource.GetDefaultView(_hang);
                _xem.Filter = o => Loc((HangKL)o);
                _luoi.ItemsSource = _xem;
            }
            else LamTuoi();
            if (string.IsNullOrWhiteSpace(_oSheet.Text)) _oSheet.Text = XuatExcelKL.TenSheet(TenSheetMacDinh(phamVi));
            _oPhu.Text = phamVi;
            DungCay();
            CapNhatDem();
        }

        static string TenSheetMacDinh(string phamVi)
        {
            var s = phamVi ?? "KL";
            int a = s.IndexOf('"'), b = s.LastIndexOf('"');
            return "KL_" + (a >= 0 && b > a ? s.Substring(a + 1, b - a - 1) : "ong gio");
        }

        bool Loc(HangKL h)
        {
            if (_loc == 0 || h.LaTieuDe) return true;
            if (_loc == 1) return h.CanKiem;
            return !h.DaKiem;
        }

        void CapNhatDem()
        {
            int soDong = _hang.Count(h => !h.LaTieuDe), soKiem = _hang.Count(h => h.CanKiem), soTick = _hang.Count(h => !h.LaTieuDe && h.DaKiem);
            _oCamXuc.Text = _kq.Muc.Count + " mục · " + soDong + " dòng" + (soKiem > 0 ? " · " + soKiem + " dòng cần kiểm" : " · không dòng nào cần kiểm") + " · đã tick " + soTick + "/" + soDong;
            _locKiem.Content = "Cần kiểm (" + soKiem + ")";
            _locChuaTick.Content = "Chưa tick (" + (soDong - soTick) + ")";
            // lọc "Chưa tick": lọc lại SAU khi ô tick cập nhật xong (không Refresh giữa lúc binding đang ghi)
            if (_loc == 2) Dispatcher.BeginInvoke(new Action(LamTuoi), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Lọc lại danh sách AN TOÀN: kết thúc ô đang sửa trước — Refresh giữa lúc DataGrid đang EditItem ném InvalidOperationException trên
        /// luồng chính Revit (soát 23/11: bấm lệch ô tick rồi bấm chip lọc → có thể văng Revit).
        /// </summary>
        void LamTuoi()
        {
            if (_xem == null) return;
            try
            {
                _luoi?.CommitEdit(DataGridEditingUnit.Row, true);
                _xem.Refresh();
            }
            catch (InvalidOperationException ex) { NhatKy.Loi("Bốc KL: lọc lại danh sách", ex); }
        }

        // ---------------- cây mục ----------------

        void DungCay()
        {
            _cay.Children.Clear();
            foreach (var muc in _kq.Muc)
            {
                var oTen = new TextBox { Text = muc.Ten, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 4), ToolTip = null };
                oTen.TextChanged += (s, e) =>
                {
                    muc.Ten = oTen.Text;
                    foreach (var h in _hang.Where(x => x.LaTieuDe && x.Muc == muc)) h.Bao(nameof(HangKL.MoTa));
                };
                _cay.Children.Add(oTen);
                foreach (var k in muc.Khoi)
                {
                    int dem = Math.Max(0, k.DongCuoi - k.DongDau + 1);
                    var b = GiaoDien.Nut(this, (k.Cap == 1 ? "Trục chính" : k.Ten) + "  ·  " + dem + " dòng", null, "NutNho");
                    b.HorizontalAlignment = HorizontalAlignment.Stretch;
                    b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    b.Margin = new Thickness(k.Cap == 1 ? 0 : 12, 2, 0, 2);
                    var khoi = k;
                    b.Click += (s, e) => AnToan("tới khối", () => TroiToiKhoi(muc, khoi));
                    _cay.Children.Add(b);
                }
                int gom = muc.Dong.Count(d => d.Gom);
                if (gom > 0) _cay.Children.Add(new TextBlock { Text = "Gom cuối mục: " + gom + " dòng (G3 / nối ống mềm)", Foreground = _m.ChuMo, FontSize = 11.5, Margin = new Thickness(12, 2, 0, 4), TextWrapping = TextWrapping.Wrap });
            }
        }

        void TroiToiKhoi(MucKL muc, KhoiKL k)
        {
            if (k.DongDau < 0 || k.DongDau >= muc.Dong.Count) return;
            var dau = _hang.FirstOrDefault(h => h.Dong == muc.Dong[k.DongDau]);
            if (dau == null) return;
            if (_loc != 0) { _loc = 0; DatChip(); LamTuoi(); }
            _luoi.ScrollIntoView(dau);
            _luoi.SelectedItem = dau;
            var ids = muc.Dong.Skip(k.DongDau).Take(k.DongCuoi - k.DongDau + 1).SelectMany(d => d.Ids).Distinct().ToList();
            Chon(ids);
        }

        // ---------------- lưới ----------------

        DataGrid TaoLuoi()
        {
            var g = new DataGrid
            {
                AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserReorderColumns = false, CanUserSortColumns = false,
                HeadersVisibility = DataGridHeadersVisibility.Column, SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = _m.VienMem, Background = _m.MatThe, BorderThickness = new Thickness(0),
                // CHỈ ĐỌC: ô tick là CheckBox trong CellTemplate (bấm được) — lưới không bao giờ vào chế độ sửa (EditItem chặn Refresh khi lọc)
                EnableRowVirtualization = true, EnableColumnVirtualization = true, RowHeaderWidth = 0, IsReadOnly = true, FontSize = 12.5,
            };
            VirtualizingPanel.SetVirtualizationMode(g, VirtualizationMode.Recycling);
            if (TryFindResource("TieuDeCot") is Style tdc) g.ColumnHeaderStyle = tdc;
            if (TryFindResource("OLuoi") is Style ol) g.CellStyle = ol;
            var kieuHang = new Style(typeof(DataGridRow), TryFindResource("HangLuoi") as Style);
            var tdNen = _m.Toi ? BangMau.Co(BangMau.Mau(0x4A4420)) : BangMau.Co(BangMau.Mau(0xFFF6B8));
            var tdChu = _m.Toi ? BangMau.Co(BangMau.Mau(0xFF9C8F)) : BangMau.Co(BangMau.Mau(0xC00000));
            var kiemNen = _m.Toi ? BangMau.Co(BangMau.Mau(0x55283A)) : BangMau.Co(BangMau.Mau(0xFFC7CE));
            var t1 = new DataTrigger { Binding = new Binding(nameof(HangKL.LaTieuDe)), Value = true };
            t1.Setters.Add(new Setter(BackgroundProperty, tdNen));
            t1.Setters.Add(new Setter(ForegroundProperty, tdChu));
            t1.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold));
            var t2 = new DataTrigger { Binding = new Binding(nameof(HangKL.CanKiem)), Value = true };
            t2.Setters.Add(new Setter(BackgroundProperty, kiemNen));
            kieuHang.Triggers.Add(t2);
            kieuHang.Triggers.Add(t1);
            g.RowStyle = kieuHang;

            // dải màu khối (trục cam, mỗi nhánh cấp 2 một màu)
            var dai = new FrameworkElementFactory(typeof(Border));
            dai.SetValue(WidthProperty, 5.0);
            dai.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            dai.SetValue(MarginProperty, new Thickness(2, 3, 2, 3));
            dai.SetBinding(Border.BackgroundProperty, new Binding(nameof(HangKL.MauKhoi)));
            g.Columns.Add(new DataGridTemplateColumn { Header = "", Width = 10, CellTemplate = new DataTemplate { VisualTree = dai }, IsReadOnly = true });
            // tick đã kiểm (bấm 1 lần)
            var tick = new FrameworkElementFactory(typeof(CheckBox));
            tick.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(HangKL.DaKiem)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            tick.SetBinding(VisibilityProperty, new Binding(nameof(HangKL.LaTieuDe)) { Converter = new KhiSaiThiHien() });
            tick.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tick.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            g.Columns.Add(new DataGridTemplateColumn { Header = "✓", Width = 34, CellTemplate = new DataTemplate { VisualTree = tick }, IsReadOnly = true });
            Cot(g, "STT", nameof(HangKL.Stt), 44);
            Cot(g, "Mã", nameof(HangKL.Ma), 42);
            Cot(g, "Diễn giải", nameof(HangKL.MoTa), 300, true);
            foreach (var c in new[] { ("W", "D"), ("H", "E"), ("W'", "F"), ("H'", "G"), ("W''", "H"), ("H''", "I"), ("L", "J"), ("R/Ø", "K"), ("E/góc", "L") }) Cot(g, c.Item1, c.Item2, 54);
            Cot(g, "SL", nameof(HangKL.N), 40);
            Cot(g, "Lớp bọc", nameof(HangKL.R), 110);
            Cot(g, "Kiểu lệch", nameof(HangKL.T), 150);
            Cot(g, "Ghi chú / Cần kiểm", nameof(HangKL.GhiChu), 360, true);
            g.SelectionChanged += (s, e) =>
            {
                if (g.SelectedItem is HangKL h)
                {
                    if (h.Dong != null) Chon(h.Dong.Ids);
                    else Chon(h.Muc.Dong.SelectMany(d => d.Ids).Distinct().ToList());
                }
            };
            return g;
        }

        static void Cot(DataGrid g, string tieuDe, string thuocTinh, double rong, bool xuongDong = false)
        {
            var c = new DataGridTextColumn { Header = tieuDe, Binding = new Binding(thuocTinh) { Mode = BindingMode.OneWay }, Width = rong, IsReadOnly = true };
            if (xuongDong)
            {
                var k = new Style(typeof(TextBlock));
                k.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                k.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
                c.ElementStyle = k;
            }
            else
            {
                var k = new Style(typeof(TextBlock));
                k.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
                k.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                c.ElementStyle = k;
            }
            g.Columns.Add(c);
        }

        sealed class KhiSaiThiHien : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
        }

        ToggleButton Chip(string chu, int loc)
        {
            var t = new RadioButton { GroupName = "locKL", Content = chu, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 4, 12, 4), IsChecked = loc == 0 };
            if (TryFindResource("Loc") is Style s) t.Style = s;
            t.Click += (o, e) =>
            {
                _loc = loc;
                DatChip();
                LamTuoi();
            };
            return t;
        }

        /// <summary>Handler giao diện chạy trên luồng chính Revit: lỗi ghi nhật ký + thanh trạng thái, không lọt ra Revit.</summary>
        void AnToan(string viec, Action lam)
        {
            try { lam(); }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                NhatKy.Loi("Bốc KL: " + viec, ex);
                _oTrangThai.Text = "Lỗi khi " + viec + ": " + ex.Message;
            }
        }

        void DatChip()
        {
            _locTatCa.IsChecked = _loc == 0;
            _locKiem.IsChecked = _loc == 1;
            _locChuaTick.IsChecked = _loc == 2;
        }

        ToggleButton Doan(string chu, bool lonTruoc)
        {
            var t = new RadioButton { GroupName = "thuTuKL", Content = chu, Padding = new Thickness(12, 4, 12, 4) };
            if (TryFindResource("Doan") is Style s) t.Style = s;
            t.Click += (o, e) => AnToan("đổi thứ tự nhánh", () => DoiThuTu(lonTruoc));
            return t;
        }

        /// <summary>Đổi thứ tự khối nhánh: chạy lại lõi xếp trên mạng đã đọc (không cần Revit), giữ tick, nhớ lựa chọn.</summary>
        void DoiThuTu(bool lonTruoc)
        {
            _nhLon.IsChecked = lonTruoc;
            _nhDoc.IsChecked = !lonTruoc;
            if (_tc.NhanhLonTruoc == lonTruoc) return;
            _tc.NhanhLonTruoc = lonTruoc;
            _tuyChon.NhanhLonTruoc = lonTruoc;
            LuuTuyChon();
            var ten = _kq.Muc.ToDictionary(x => x.Khoa ?? "", x => x.Ten);
            var kq = XepKL.Chay(_nut, _tc);
            foreach (var x in kq.Muc) if (x.Khoa != null && ten.TryGetValue(x.Khoa, out var t)) x.Ten = t;
            Nap(_doc, kq, _nut, _tc, _phamVi, _viewId, _chon);
            _oTrangThai.Text = lonTruoc ? "Đã xếp lại: nhánh lớn trước (bằng nhau → gần gốc trước)." : "Đã xếp lại: nhánh theo thứ tự dọc trục từ gốc.";
        }

        void LuuTuyChon()
        {
            try { CaiDat.Luu(BocKLOngGio.KhoaTuyChon, _tuyChon, _doc, false); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) { NhatKy.Loi("Bốc KL: lưu tuỳ chọn", ex); }
        }

        /// <summary>
        /// Phần chọn Revit do CỬA SỔ này đặt (bấm dòng / khối / mục) — lệnh chạy lại mà phần chọn vẫn y nguyên tập này thì coi như KHÔNG chọn
        /// (bốc lại cả view như lần trước), không thu hẹp lặng lẽ về một mạng (soát 23/11).
        /// </summary>
        internal static HashSet<long> ChonBoiCuaSo { get; private set; }

        void Chon(List<long> ids)
        {
            if (ids == null || ids.Count == 0) return;
            ChonBoiCuaSo = new HashSet<long>(ids);
            ChonPhanTu.Yeu(_doc, ids, bao => Dispatcher.BeginInvoke(new Action(() => _oTrangThai.Text = bao)), VungChe());
        }

        // ---------------- làm mới ----------------

        void LamMoi()
        {
            _nutLamMoi.IsEnabled = false;
            _oTrangThai.Text = "Đang đọc lại mô hình…";
            var ten = _kq.Muc.ToDictionary(x => x.Khoa ?? "", x => x.Ten);
            bool nhan = ViecRevitKL.Yeu(app =>
            {
                try
                {
                    var doc = app.ActiveUIDocument?.Document;
                    if (doc == null || !doc.Equals(_doc)) { _oTrangThai.Text = "Dự án đang mở không phải dự án của danh sách này — mở lại lệnh."; return; }
                    List<NutKL> nut;
                    if (_viewId != null)
                    {
                        var view = doc.GetElement(_viewId) as Autodesk.Revit.DB.View;
                        if (view == null) { _oTrangThai.Text = "View của danh sách không còn — mở lại lệnh."; return; }
                        var trong = new Autodesk.Revit.DB.FilteredElementCollector(doc, view.Id).WherePasses(new Autodesk.Revit.DB.ElementMulticategoryFilter(BocKLOngGio.LoaiMang))
                            .WhereElementIsNotElementType().ToList();
                        nut = DocMangKL.Doc(doc, trong, new HashSet<long>(trong.Select(e => Compat.Id(e.Id))));
                    }
                    else nut = DocMangKL.Doc(doc, _chon.Select(i => doc.GetElement(Compat.Id(i))).Where(e => e != null), null);
                    var tc = BocKLOngGio.TuyChon(doc, out _);
                    tc.NhanhLonTruoc = _tc.NhanhLonTruoc;
                    var kq = XepKL.Chay(nut, tc);
                    foreach (var x in kq.Muc) if (x.Khoa != null && ten.TryGetValue(x.Khoa, out var t)) x.Ten = t;
                    Nap(doc, kq, nut, tc, _phamVi, _viewId, _chon);
                    _oTrangThai.Text = "Đã đọc lại theo mô hình lúc " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " (giữ dấu tick các dòng không đổi).";
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    NhatKy.Loi("Bốc KL: làm mới", ex);
                    _oTrangThai.Text = "Không đọc lại được: " + ex.Message;
                }
                finally { _nutLamMoi.IsEnabled = true; }
            });
            if (!nhan) { _nutLamMoi.IsEnabled = true; _oTrangThai.Text = "Revit chưa nhận yêu cầu — bấm lại khi Revit rảnh."; }
        }

        // ---------------- xuất Excel ----------------

        void Xuat()
        {
            if (_dangXuat) return;
            try { XuatCore(); }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // handler Click chạy trên luồng chính Revit — không để ngoại lệ lọt ra (soát 23/11)
                NhatKy.Loi("Bốc KL: chuẩn bị xuất Excel", ex);
                _dangXuat = false;
                _nutXuat.IsEnabled = true;
                _oTrangThai.Text = "Không xuất được: " + ex.Message;
            }
        }

        void XuatCore()
        {
            var tepMau = _tuyChon.TepMau;
            if (string.IsNullOrWhiteSpace(tepMau) || !File.Exists(tepMau))
            {
                var macDinh = Path.Combine(Path.GetDirectoryName(typeof(CuaSoKL).Assembly.Location) ?? "", "MAU_KL_ONG_GIO.xlsm");
                tepMau = File.Exists(macDinh) ? macDinh : null;
            }
            if (tepMau == null || Keyboard.Modifiers == ModifierKeys.Shift)
            {
                var mo = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Chọn file KL tổng làm MẪU (tool chỉ chép, không ghi vào file này)", Filter = "Excel có macro (*.xlsm)|*.xlsm|Excel (*.xlsx)|*.xlsx",
                    CheckFileExists = true,
                };
                if (mo.ShowDialog(this) != true) return;
                tepMau = mo.FileName;
                _tuyChon.TepMau = tepMau;
                LuuTuyChon();
            }
            string thuMuc = _tuyChon.ThuMucXuat;
            if (string.IsNullOrWhiteSpace(thuMuc) || !Directory.Exists(thuMuc))
            {
                // dự án có thể đã đóng khi cửa sổ (không chặn) còn mở → PathName ném InvalidObjectException
                string duAn = _doc != null && _doc.IsValidObject ? _doc.PathName : null;
                thuMuc = !string.IsNullOrEmpty(duAn) ? Path.GetDirectoryName(duAn) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }
            string sheet = XuatExcelKL.TenSheet(_oSheet.Text);
            string tenTep = string.Concat(("KL ong gio - " + sheet).Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch)).Trim();
            var luu = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Lưu KL ống gió", Filter = "Excel có macro (*.xlsm)|*.xlsm", InitialDirectory = thuMuc, OverwritePrompt = true,
                FileName = tenTep + " - " + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + ".xlsm",
            };
            if (luu.ShowDialog(this) != true) return;
            var tepRa = luu.FileName;
            if (string.Equals(Path.GetFullPath(tepRa), Path.GetFullPath(tepMau), StringComparison.OrdinalIgnoreCase))
            {
                _oTrangThai.Text = "Không ghi đè lên chính file mẫu — chọn tên khác.";
                return;
            }
            // ghi đè: KHÔNG xoá trước — lệnh xuất ra tệp tạm, xong + đọc lại xong mới thay; tệp cũ vào Thùng rác (ổ không có Thùng rác — ổ mạng /
            // USB — thì giữ tệp cũ, bản mới lưu tên "(2)"). Tệp đang mở thì báo ngay.
            if (File.Exists(tepRa) && DangKhoa(tepRa))
            {
                _oTrangThai.Text = "Tệp \"" + Path.GetFileName(tepRa) + "\" đang mở / bị khoá — đóng tệp đó hoặc chọn tên khác.";
                return;
            }
            _tuyChon.ThuMucXuat = Path.GetDirectoryName(tepRa);
            LuuTuyChon();
            var muc = _kq.Muc;
            _dangXuat = true;
            _nutXuat.IsEnabled = false;
            _oTrangThai.Text = "Đang xuất…";
            var luong = new Thread(() =>
            {
                KetQuaXuatKL kq = null;
                string loi = null;
                try { kq = XuatExcelKL.Xuat(muc, tepMau, tepRa, sheet, s => Dispatcher.BeginInvoke(new Action(() => _oTrangThai.Text = s))); }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    NhatKy.Loi("Bốc KL: xuất Excel", ex);
                    loi = ex.InnerException?.Message ?? ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _dangXuat = false;
                    _nutXuat.IsEnabled = true;
                    if (loi != null) { _oTrangThai.Text = "Không xuất được: " + loi; return; }
                    _oTrangThai.Text = "Đã xuất " + kq.SoDong + " dòng → " + Path.GetFileName(kq.Tep) + " (sheet " + kq.Sheet + ")"
                        + (kq.Dat ? " · đọc lại khớp 100 %" : " · " + kq.Lech.Count + " chỗ lệch: " + string.Join(" | ", kq.Lech.Take(3)))
                        + (string.IsNullOrWhiteSpace(kq.KiemTong) ? "" : " · Tổng: " + kq.KiemTong)
                        + (kq.GhiChu.Count > 0 ? " · " + string.Join(" · ", kq.GhiChu) : "");
                    try { Process.Start(new ProcessStartInfo(kq.Tep) { UseShellExecute = true }); }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { NhatKy.Loi("Bốc KL: mở tệp xuất", ex); }
                }));
            });
            luong.SetApartmentState(ApartmentState.STA);
            luong.IsBackground = true;
            luong.Start();
        }

        static bool DangKhoa(string tep)
        {
            try
            {
                using (new FileStream(tep, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        /// <summary>Bộ thử: xuất thẳng (không hộp thoại chọn tệp), chờ xong.</summary>
        internal static KetQuaXuatKL XuatThu(KetQuaKL kq, string tepMau, string tepRa, string sheet)
        {
            KetQuaXuatKL ra = null;
            Exception loi = null;
            var t = new Thread(() =>
            {
                try { ra = XuatExcelKL.Xuat(kq.Muc, tepMau, tepRa, sheet, null); }
                catch (Exception ex) when (!(ex is OutOfMemoryException)) { loi = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (loi != null) throw new InvalidOperationException("Xuất Excel lỗi: " + loi.Message, loi);
            return ra;
        }
    }

    /// <summary>Việc cần ngữ cảnh API Revit từ cửa sổ không chặn (làm mới danh sách KL) — ExternalEvent tạo lúc khởi động.</summary>
    internal sealed class ViecRevitKL : Autodesk.Revit.UI.IExternalEventHandler
    {
        static readonly ViecRevitKL Mot = new ViecRevitKL();
        static Autodesk.Revit.UI.ExternalEvent _suKien;
        Action<Autodesk.Revit.UI.UIApplication> _viec;

        public static void TaoSuKien() => _suKien = Autodesk.Revit.UI.ExternalEvent.Create(Mot);

        public static bool Yeu(Action<Autodesk.Revit.UI.UIApplication> viec)
        {
            if (_suKien == null) return false;
            Mot._viec = viec;
            var kq = _suKien.Raise();
            return kq == Autodesk.Revit.UI.ExternalEventRequest.Accepted || kq == Autodesk.Revit.UI.ExternalEventRequest.Pending;
        }

        public void Execute(Autodesk.Revit.UI.UIApplication app)
        {
            var v = _viec;
            _viec = null;
            v?.Invoke(app);
        }

        public string GetName() => "HT2 – Bốc KL: làm mới";
    }
}
