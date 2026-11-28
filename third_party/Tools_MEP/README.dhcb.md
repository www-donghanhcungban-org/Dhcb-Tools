# Tools_MEP (bản chép tham chiếu)

Nguồn: https://github.com/vohuutai01ak-cpu/Tools_MEP — giấy phép **MIT** (xem `LICENSE`, giữ nguyên chủ sở hữu bản quyền gốc).
Chép nguyên trạng ngày 2026-11-28 (commit `Add HTTools CAD and HT V2 source`). **Không nằm trong `Dhcb-Tools.sln`**, không build cùng CI.

| Thư mục | Nội dung | Kiểm chứng |
|---|---|---|
| `HT_V2/src/HT2.Core` | Luật nghiệp vụ thuần C# (netstandard2.0): chia đốt ống gió, bảng kiểu nối, đổi kiểu ống, giá đỡ theo nhóm hệ, bốc KL, chia sheet Excel, báo cáo kết quả, hình học lưới đoạn, cỡ hộp thoại theo DPI | `dotnet test third_party/Tools_MEP/HT_V2/tests/HT2.Core.Tests -c Release` → 398/398 đạt |
| `HT_V2/tests` | 398 unit test xUnit chạy ngoài Revit | như trên |
| `HT_V2/src/HT2.Revit`, `HT2.Revit.Thu` | Add-in Revit (Khung, Lệnh, giao diện, icon 4 nhóm HVAC/Điện/Nước/PCCC + kết nối) — Revit 2024, cần Revit để build | chưa build (máy không có Revit) |
| `HT_V2/thu_vien/2024` | 11 family `.rfa` giá đỡ (trapeze, đai treo, eke tường, khung đứng) cho ống gió/ống nước/máng cáp | Revit 2024, cần nâng cấp khi mở bằng 2027 |
| `HTTools_CAD` | Add-in AutoCAD: module Dhkk, Pccc, Dien, Ctn, Home* (KL, STT, Sửa, Tìm, Xuất), Ribbon/Menu, xuất xlsx | chưa build |

Ý tưởng đáng port tiếp: xem `docs/tools-mep-nhap-ve.md`.
