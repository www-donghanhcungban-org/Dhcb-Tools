using System;
using Autodesk.Revit.UI;

namespace HT2.Revit.Khung
{
    /// <summary>
    /// Bước tiếp theo sau một lệnh, chạy khi anh bấm "Xong" trên bảng kết quả (anh 21/11: Đổi kiểu xong → đóng bảng kết quả thì trở lại
    /// hộp thoại để làm bước tiếp là Chia đốt). Lệnh gán vào <see cref="NguCanh.TiepTheo"/>; khung chỉ đưa ra bảng kết quả khi lệnh chạy xong.
    /// </summary>
    internal sealed class BuocTiep
    {
        /// <summary>Tên bước (gợi ý trên nút Xong), vd "Chia đốt".</summary>
        public string Ten;
        public Action<UIApplication> Chay;
    }

    /// <summary>Chạy bước tiếp theo từ cửa sổ không modal (bảng kết quả) qua ExternalEvent — lệnh Revit chỉ chạy trong ngữ cảnh API.</summary>
    internal sealed class ChayBuocTiep : IExternalEventHandler
    {
        static readonly ChayBuocTiep Mot = new ChayBuocTiep();
        static ExternalEvent _suKien;
        BuocTiep _buoc;

        /// <summary>Gọi trong App.OnStartup (ExternalEvent phải tạo trong ngữ cảnh API).</summary>
        internal static void TaoSuKien() => _suKien = ExternalEvent.Create(Mot);

        /// <summary>Bộ thử: tên bước được yêu cầu lần cuối.</summary>
        internal static string YeuCuoi { get; private set; }

        /// <summary>Yêu cầu chạy <paramref name="b"/> khi Revit rảnh. false = không gửi được (HT2 chưa khởi động đủ / Revit từ chối).</summary>
        internal static bool Yeu(BuocTiep b)
        {
            if (b?.Chay == null) return false;
            YeuCuoi = b.Ten;
            if (_suKien == null) return false;
            Mot._buoc = b;
            var kq = _suKien.Raise();
            return kq == ExternalEventRequest.Accepted || kq == ExternalEventRequest.Pending;
        }

        public void Execute(UIApplication app)
        {
            var b = _buoc;
            _buoc = null;
            if (b == null) return;
            try { b.Chay(app); }
            catch (Exception ex) { NhatKy.Loi("Bước tiếp: " + b.Ten, ex); }
        }

        public string GetName() => "HT2 – bước tiếp theo";
    }
}
