# HT2 Phát hành bản vẽ QA929 R7.9 · Revit 2024

Thư mục này lưu riêng bản R7.9. Không cần biên dịch dự án DHCB để dùng bộ tệp ở đây. Không có mô hình, nhật ký vận hành hoặc thiết lập cá nhân của Revit.

## Bộ build

- HT2.Issue.R79.2024.dll chạy trên Revit 2024 cho Windows x64.
- HT2Layout.dll dùng với AutoCAD 2026 Core Console để xử lý DWG và logo. Giữ hai DLL cùng thư mục.
- QA929R79_2024.addin.template là mẫu đăng ký. Khi cần triển khai, tạo bản sao có đuôi .addin và đặt Assembly thành đường dẫn tuyệt đối của DLL Revit tại máy đích. Tránh đăng ký trùng nút Phát hành.
- SHA256.csv dùng để kiểm tra hai DLL. MVID của DLL Revit là 0dbbba93-0d8f-4388-9a84-9ce696fe7b49.

## Biên dịch và đối chiếu

Dùng PowerShell trên Windows. Build.ps1 dùng Revit 2024, AutoCAD 2026, .NET Framework 4.8, .NET SDK 10.0.403, bộ tham chiếu .NET 10.0.14 và Windows Desktop Runtime 10. Kiểm tra đường dẫn SDK ở đầu script theo máy build. Chạy trong một bản sao thư mục nguồn.

~~~powershell
.\Build.ps1 all
Import-Csv .\SHA256.csv | ForEach-Object {
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $_.Name).Hash -ne $_.Hash) { throw $_.Name }
}
~~~

Build.ps1 tạo manifest theo đường dẫn thư mục biên dịch. Script không tự cài vào Revit. Thay đổi phiên bản trình biên dịch hoặc nội dung tệp nguồn có thể làm thay đổi mã băm.

## Phạm vi

Bản này hỗ trợ PDF gộp, DWG theo Sheet và chế độ gộp Layout. Kiểm tra mẫu in, layer, khung tên và lịch sử Rev trên bản sao trước khi ghi vào dự án. Wec.cs chứa quy ước riêng của khung WEC. Tối ưu thay trang PDF dùng đường dẫn runtime trong PdfRuntime.txt, pypdf và pypdfium2. Khi runtime không có sẵn, công cụ có thể xuất lại toàn bộ PDF. Tệp trung gian nằm trong Desktop\GPT\HT2_Phat_Hanh_QA929\0_CHO_XOA\R7P.

Đã biên dịch lại và đối chiếu cả hai DLL với gói R7.9 đã lưu. Việc kiểm tra này không thay thế nghiệm thu trên từng dự án.
