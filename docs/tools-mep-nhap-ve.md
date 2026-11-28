# Nhập về từ Tools_MEP (2026-11-28)

Đã khảo sát repo https://github.com/vohuutai01ak-cpu/Tools_MEP (MIT, commit `Add HTTools CAD and HT V2 source`, 2026-11-28): HT2.Core chạy 398/398 test. **Không chép mã nguồn về repo** — chỉ port ý tưởng bằng mã viết riêng (đã làm: `CommandReport`, `SheetSplitter`).

## Phần hay nhất, nên port vào `DhcbTools.Shared.Logic`
1. **`Luat/ChiaDot`** — chia đốt ống gió có *vùng cấm mối nối* (miệng tap ± đệm), dung sai 10 mm, mốc chuẩn TDC 1110 / C-V 1180 (trùng quy ước skill `boc-khoi-luong-ong-gio`). Đối chiếu với bộ chia đốt hiện có trước khi thay.
2. **`KhoiLuong/ChiaSheetKL`** — tự chia Excel nhiều sheet khi số nhóm gộp vượt giới hạn tổng 396 nhóm của file KL tổng (đã soát thực tế).
3. **`KetQua/BaoCao`** — mô hình kết quả lệnh 3 mức (Xong / Cần kiểm / Không làm được), lý do bắt buộc, kèm Id phần tử; hợp với nhật ký/cảnh báo bóc KL đang có.
4. **`Luat/GiaDo`, `GiaDoHe`** — luật giá đỡ theo nhóm hệ (chiller, cấp nước, thoát nước, PCCC, máng cáp) với bảng khoảng cách/ty riêng — đối chiếu với `MEPF/HangerConfig`.
5. **`HinhHoc/LuoiDoan`** — chỉ mục lưới 2D tìm tường/dầm gần nhất, thay bắn 16 tia (8,5 s → mili-giây).
6. **`GiaoDien/CoCuaSo`** — cỡ hộp thoại tự cân theo màn hình 100 %/150 %.
7. **`DoiKieuOngLuat` + `BangKieuOng`** — bảng kiểu ống theo cạnh lớn, đổi Duct Type tự động, import được bảng cũ.

## Phần tài nguyên
- Icon PNG (16/32/hd/tooltip) ~19 ống gió, 4 điện, 6 nước, 4 PCCC, 9 kiểu kết nối — dùng được cho ribbon (cần xem lại bản quyền hình, nguồn MIT).
- 11 family giá đỡ `.rfa` (Revit 2024).

## Không nên chép máy móc
Add-in Revit/AutoCAD phụ thuộc API Revit 2024 / AutoCAD cũ và quy ước riêng của tác giả ("anh chốt 23/10"); chưa kiểm được vì máy không còn Revit.
