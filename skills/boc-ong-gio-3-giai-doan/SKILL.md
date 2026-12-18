---
name: boc-ong-gio-3-giai-doan
description: Quy trình bóc khối lượng ống gió của một tầng/khu trên bản vẽ DWG tổng (AutoCAD qua Bridge) và file Excel khối lượng, theo 3 giai đoạn — chuẩn hoá layer/DIM/TEXT; tách khung theo hệ, vẽ lại phần chồng lấn còn thiếu, vẽ vật tư phụ (giá đỡ) và phụ kiện; bóc khối lượng, đối chiếu bằng hình ảnh, tô xanh nếu đúng, tô vàng nếu nghi ngờ hoặc lệch. Dùng khi người dùng nói "tách khung theo hệ", "vẽ giá đỡ", "rà soát khối lượng ống gió", "đối chiếu bản vẽ với Excel", "tô xanh tô vàng".
---

# Bóc ống gió theo 3 giai đoạn

Playbook này nằm **trên** quy trình cổng kiểm B0–B5 của [`tools/quy-uoc-mep/chung/QUY-TRINH-BOC-KL.md`](../../tools/quy-uoc-mep/chung/QUY-TRINH-BOC-KL.md)
và bổ sung phần làm việc trực tiếp trên bản vẽ (tách khung, vẽ giá đỡ, tô màu kiểm). Playbook
[`boc-khoi-luong-ong-gio`](../boc-khoi-luong-ong-gio/SKILL.md) là bước chạy script trích đốt ra Excel; dùng chung khi cần.

| Giai đoạn | Nội dung | Tương ứng B0–B5 |
|---|---|---|
| 1 | Chuẩn hoá layer, DIM, TEXT | B1 |
| 2 | Tách khung theo hệ, vẽ lại phần thiếu, vật tư phụ, phụ kiện, kiểm lại tất cả | B2–B3 |
| 3 | Bóc khối lượng, kiểm, đối chiếu, tô xanh/vàng | B4–B5 |

**Quy tắc dự án** (độ dày tole theo cạnh, chiều dài đốt nguyên khổ, trừ roong đệm, chống cháy) nằm ở thư mục quy
tắc của dự án **ngoài repo** (xem `tools/quy-uoc-mep/README.md`). Đọc trước khi làm; quy tắc dự án thắng mặc định.
Không đưa tên dự án, toạ độ, khối lượng thật vào repo.

## Nguyên tắc

1. **Kiểm bằng hình ảnh** (plot bản vẽ đã lưu), không bằng trí nhớ hay tên layer; layer chỉ gợi ý.
2. **Xanh = kiểm đúng, vàng = nghi ngờ hoặc lệch.** DWG: vòng bán kính 450 ở layer `KL-KIEM-XANH` (màu 3) / `KL-KIEM-VANG` (màu 2); Excel: tô ô. Vàng để người dùng xem; chỉ đổi sang xanh khi đã xem ảnh hoặc người dùng chốt.
3. Ghi vào DWG: dry-run rồi mới ghi. `DrawingSave` khi người dùng bảo lưu hoặc đã cho phép làm trọn quy trình; **luôn chạy `scripts/backup.sh` trước mỗi lần lưu DWG hoặc sửa Excel** (bản cũ vào `BACKUP/<ngày-giờ>_<nhãn>/`, phục hồi = chép ngược). Lưu xong mới plot kiểm.
4. Excel có sẵn: **sửa tại chỗ từng ô, giữ định dạng**, không tạo lại, không ghi đè ô công thức. Sửa trực tiếp OOXML (fill + nhân bản kiểu), kiểm giá trị không đổi bằng openpyxl, không có `~$` lock mới ghi.
5. Điều người dùng đã xác nhận (memory, quy tắc dự án) không đánh dấu là lỗi.

## Giai đoạn 1: Chuẩn hoá layer, DIM, TEXT

1. Lập bảng hiện trạng (`layers`, `stats`, loại × layer), plot vài vùng để biết đối tượng nào là gì.
2. Đề xuất bảng ánh xạ chuẩn và **hỏi người dùng chốt lần đầu**: ống/phụ kiện mỗi hệ một layer; **DIM theo loại** (chiều dài đốt, chi tiết/mặt cắt, tổng/cao độ); **TEXT theo loại** (số thứ tự đốt, tag miệng gió/van, cao độ, tiêu đề, ghi chú; tiếng Việt dùng MText Arial, không SHX); vật tư phụ và layer kiểm xanh/vàng.
3. Áp bằng `LayerTranslate` hoặc `EntityLayerAssign` (CSV `Handle,Layer,Color` khi một layer lẫn nhiều hệ); ghi CSV hoàn tác.
4. Kiểm: số thực thể trước/sau bằng nhau, layer cũ trống, ảnh trước/sau giống nhau.

## Giai đoạn 2: Tách, vẽ lại phần thiếu, vật tư phụ, phụ kiện

### 2a. Tách khung theo hệ
- Mỗi hệ một khung (cùng y khung gốc, cách nhau trục x theo bước cố định): nền + đối tượng của hệ + khung + tiêu đề `MẶT BẰNG ỐNG GIÓ <HỆ> TẦNG n – <KHU>` (MText Arial cao 700, layer ghi chú khối lượng) phía trên.
- Phân loại theo hình học và nhãn, **không chỉ theo layer**. Block lớn chứa nhiều ký hiệu (miệng gió, cửa gió, van) phải tách/vẽ lại từng ký hiệu rồi gán khung theo tag; không chép nguyên block vào mọi khung. Hatch dùng chung nhiều hệ chưa tách được: để ở cả hai khung, ghi trong báo cáo.
- **Gom nguyên tuyến rồi tách theo hệ** (người dùng chốt 18/12/2026): tuyến từ quạt tới miệng gió gồm ống, phụ kiện (kể cả gót nối chân, co, tê ở layer Revit trung tính), quạt, kích thước, số thứ tự, nhãn, giá đỡ, tất cả vào khung hệ của tuyến; đối tượng sai layer thì đổi cho trùng layer hệ (ghi CSV hoàn tác). Ngoại lệ duy nhất: tuyến FAF-FAD có ống nối vào IDU/FCU tách 2 tuyến: (quạt FAF + FAD) và (FCU, IDU: dàn lạnh và ống SAD/RAD của nó vào khung FCU).

### 2b. Vẽ lại phần thiếu do chồng lấn
So ảnh khung hệ với khung gốc: thiếu ống, miệng gió, van, dàn lạnh, hatch, DIM, nhãn thì chép bổ sung đúng khung.

### 2c. Giá đỡ (giá treo, ty ren) - mặc định của tổ bóc, dự án có thể khác
- **Bước 1700 mm tính từ đầu cuối lùi về; giá đầu nằm ngay đầu ống cuối**, rồi 1700, 3400…
- **Đầu cuối** = đầu xa nguồn: có miệng gió, đốt bịt đầu, hoặc ống mềm nối miệng gió. **Không suy từ thứ tự số nhãn đốt.**
- **Kích thước giá = bề rộng ống + 100 mm** (bề rộng lấy từ đường mặt bích, dài hơn 40 mm, hoặc từ giá có sẵn trên ống đó). Không có đúng cỡ: dùng cỡ gần nhất, tô vàng.
- **Tâm giá = tâm ống**, không đặt theo đường số đo (cách trục hàng trăm mm).
- Giá có sẵn lệch lưới: ở **khung hệ** xoá giá của ống đó rồi đặt lại đủ lưới; ở **khung gốc** giữ giá có sẵn, chỉ xoá giá mình thêm bị lệch và thêm chỗ thiếu.
- Chỉ làm ống có đầu cuối rõ; ống nhiều nhánh, đoạn rất ngắn, ống mềm ghi "chưa làm" và vòng vàng. Mỗi giá mới có vòng xanh ở cả khung gốc và khung hệ (chưa chắc: vàng).

### 2d. Phụ kiện
Co, lượn, giảm, gót nối chân, vuông tròn, hộp box, bịt đầu: kiểm đủ trong khung hệ, đúng kích thước đầu lớn.

### 2e. Kiểm lại tất cả (cổng chốt)
- Số thực thể gốc không đổi, layer table không đổi, thực thể mới đúng số dự kiến.
- Plot từng khung hệ so với khung gốc cùng vùng, nhất là quanh quạt và thiết bị.
- **`scripts/audit_frames.py` (bắt buộc):** dump toàn dải khung + file cấu hình (mẫu trong docstring). Kiểm: layer hệ đúng khung; phụ kiện layer trung tính chạm ống hệ khác khung; số thứ tự trong khối ống; nhóm nhãn lẫn khung; chuỗi kích thước lẫn khung. `--plan` sinh EntityEdit sửa (chép sang khung đúng, xoá bản sai) cho ba phép đầu: chạy sau backup và dry-run rồi xem ảnh. Chuỗi kích thước và nhóm nằm trọn một khung khác chỉ để người duyệt (ống chồng nhiều hệ cũng báo).
- Báo cáo: đã làm, chưa làm, vòng vàng còn lại.

## Giai đoạn 3: Bóc khối lượng, kiểm, đối chiếu, tô màu

1. **Bóc:** mỗi hệ, mỗi đốt = DIM chiều dài (±12 mm); cộng phụ kiện, miệng gió/van theo tag. Tole, đốt nguyên khổ, roong đệm, diện tích phụ kiện theo quy tắc dự án.
2. **Đối chiếu Excel:** gộp theo (hệ, L): số đốt Excel so với số DIM L của hệ đó.
3. **Tô màu:** xanh = khớp bản vẽ và đã xem ảnh; vàng = lệch, không có DIM đối chiếu (co, lượn, vuông tròn…) hoặc chưa kiểm được (dòng tổng phụ thuộc dòng vàng cũng vàng). Miệng gió/van: đếm theo tag và hình, khớp BOQ thì xanh, thừa thì liệt kê riêng.
4. **Báo cáo** lý do từng dòng (file `.md` cạnh Excel) và hạn chế (ví dụ chỉ so chiều dài).

## Kỹ thuật (Bridge)

- `python scripts/dhcb_agent.py autocad exec <Lệnh> --config-file X --dry-run`, rồi `--no-dry-run --document-id <id> --preview-token <tok>` (`scripts/exec_write.sh` làm cả hai). Lệnh hay dùng: `EntityEdit`, `BlockInsert` (một `blockName` mỗi lần), `LayerTranslate`, `EntityLayerAssign`, `LayerImport`, `DrawingSave`.
- Truy vấn `entities` **không lọc layer/type**: dùng `snap_handles.py` chụp handle trước/sau rồi diff; `entity_geometry` lấy toạ độ.
- Snapshot live quá giờ trên bản vẽ lớn: `offbatch.py <dwg> <jobs.json>` plot từ file đã lưu.
- **Trước khi ghi kiểm `drawing_info.filename`** (active document có thể bị đổi).
- Layer khoá/đóng băng: mở tạm bằng `LayerImport` CSV, khôi phục đúng như cũ, so lại file xuất layer.

## Script dùng chung (`scripts/`)

Chạy theo thứ tự cho một tầng; không `--apply` thì chỉ lập kế hoạch; `--expect` = chuỗi tên DWG; cần Bridge AutoCAD; `DHCB_REPO` đổi gốc repo.

1. `geo_dump.py --frame x0,y0,x1,y1 --out dump.json [--cache geo.json]`: hình học và chi tiết của khung.
2. `classify_frames.py --dump --config --out`: ống cứng theo layer; ống mềm, miệng gió, ký hiệu, DIM, nhãn theo ống cứng gần nhất (nhãn BOD/BOG theo nhãn tag gần nhất). Xem thống kê rồi xem ảnh.
3. `make_frames.py --cls --dump --config mf.json --work DIR --expect X [--apply]`: dựng khung hệ, so layer trước/sau, ghi `new_handles.json` (`--revert`). Sau đó `backup.sh`, `DrawingSave`.
4. `sheet.py --dwg --window --frames gốc=0,SEAD=180000,...`: ảnh so các khung.
5. `audit_frames.py`: cổng kiểm tuyến (2e).
6. `runs.py --mode lines|blocks`: dựng tuyến ống kèm vật ở hai đầu; `hangers.py --runs --cfg hg.json --work DIR --expect X [--apply] [--green-runs ids]`: lưới giá từ đầu cuối, chạy lại không trùng, vòng xanh chỉ cho tuyến đã phóng ảnh và có đầu cuối rõ.
7. `compare_dim.py` (so Excel với DIM theo (hệ, L), xuất status + báo cáo) rồi `xlsx_fill.py --apply` (tô tại chỗ, kiểm giá trị không đổi; chạy lại sẽ ghi đè màu thủ công, dùng `--only`).
8. `compare_accessories.py`: đếm phụ kiện theo (hệ, loại) so dòng Excel (co vuông chỉ SEAD/PAD, còn lại co tròn; Box MG = ký hiệu miệng gió, loại riêng); `map-phu-kien.json`: cặp block - dòng Excel (đã được người dùng xác nhận).
9. `verify_save.py snap|diff`: kiểm số đối tượng/layer quanh mỗi lần ghi hoặc lưu.

Bài học: layer dùng chung không đủ phân hệ (ống mềm và miệng gió theo ống cứng gần nhất); gót nối chân, số thứ tự, kích thước ở layer trung tính hay sang nhầm khung (chạy `audit_frames.py`); kiểm ảnh từng khung ngay sau lần chép đầu; giá đỡ mình thêm chỉ là hai tab nhỏ ở mép ống nên phải phóng gần; ống có co/tê ở cả hai đầu mà không nối tới đầu cuối rõ thì để người dùng chỉ tuyến.

## Không được làm

- Không lưu DWG/sửa Excel khi chưa có quyền và chưa chạy `backup.sh`; không ghi đè Excel đang mở (có `~$` thì báo); không tạo lại file Excel đã có.
- Không suy đầu cuối từ thứ tự số nhãn; không đặt giá theo đường số đo; không chép block lớn vào mọi khung.
- Không đánh xanh khi chưa xem ảnh; không tự đổi vàng sang xanh khi người dùng chưa xem.
- Không glob `bi_*.json` khi chèn (từng chèn trùng giá đỡ).
- Không đưa dữ liệu thật của dự án (tên, toạ độ, khối lượng, đường dẫn) vào repo.
