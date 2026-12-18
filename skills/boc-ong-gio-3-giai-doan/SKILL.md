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

1. **Kiểm chứng bằng hình ảnh** (plot bản vẽ đã lưu), không bằng trí nhớ hay tên layer. Layer chỉ gợi ý ban đầu.
2. **Xanh = kiểm chứng đúng, vàng = nghi ngờ hoặc lệch.** Trên DWG: vòng tròn bán kính 450 ở layer `KL-KIEM-XANH`
   (màu 3) / `KL-KIEM-VANG` (màu 2). Trên Excel: tô ô. Vàng giữ cho người dùng tự xem; chỉ chuyển sang xanh sau khi xem
   lại bằng ảnh hoặc người dùng chốt.
3. Mỗi lần ghi vào DWG: xem trước (dry-run) rồi mới ghi. **`DrawingSave` mặc định chỉ khi người dùng bảo lưu**; nếu người dùng đã cho phép làm trọn quy trình không cần hỏi thì tự lưu được, nhưng **luôn chạy `scripts/backup.sh` trước mỗi lần lưu DWG hoặc sửa Excel** (bản cũ vào thư mục `BACKUP/<ngày-giờ>_<nhãn>/` cạnh file; phục hồi = chép ngược). Lưu xong mới plot kiểm.
4. Excel có sẵn thì **sửa tại chỗ từng ô, giữ định dạng**, không tạo lại. Không ghi đè ô công thức. Sửa trực tiếp OOXML
   (thêm fill, nhân bản kiểu, đặt `s` cho ô), làm trên bản sao, kiểm giá trị không đổi bằng openpyxl, mở thử bằng Excel,
   không có `~$` lock rồi mới thay file.
5. Điểm người dùng đã xác nhận (memory, file quy tắc) thì không đánh dấu là lỗi.

## Giai đoạn 1: Chuẩn hoá layer, DIM, TEXT

1. Lập bảng hiện trạng: `layers`, `stats`, đếm (loại thực thể × layer); plot vài vùng để biết đối tượng nào là gì.
2. Đề xuất bảng ánh xạ chuẩn và **hỏi người dùng chốt lần đầu**. Nhóm cần có:
   - ống/phụ kiện theo hệ (mỗi hệ một layer);
   - **DIM theo loại**: chiều dài đốt, kích thước chi tiết/mặt cắt, kích thước tổng/cao độ — mỗi loại một layer, kiểu dim thống nhất;
   - **TEXT theo loại**: số thứ tự đốt, tag miệng gió/van, cao độ, tiêu đề mặt bằng, ghi chú; tiếng Việt dùng MText Arial inline, không dùng SHX;
   - vật tư phụ (giá đỡ) và layer đánh dấu kiểm xanh/vàng.
3. Áp bằng `LayerTranslate` (map layer) hoặc `EntityLayerAssign` (CSV `Handle,Layer,Color`, khi một layer chứa lẫn nhiều hệ). Ghi CSV hoàn tác.
4. Kiểm: số thực thể trước/sau bằng nhau, layer cũ trống, ảnh trước/sau giống nhau.

## Giai đoạn 2: Tách, vẽ lại phần thiếu, vật tư phụ, phụ kiện

### 2a. Tách khung theo hệ
- Mỗi hệ một khung riêng (cùng y với khung gốc, cách nhau trục x theo bước cố định): nền + đối tượng của hệ + khung + tiêu
  đề `MẶT BẰNG ỐNG GIÓ <HỆ> TẦNG n – <KHU>` (MText Arial cao 700, layer ghi chú khối lượng) phía trên khung.
- Phân loại theo hình học và nhãn, **không chỉ theo layer**. Block lớn chứa nhiều ký hiệu (miệng gió, cửa gió, van) phải
  tách/vẽ lại từng ký hiệu rồi gán khung theo tag; không chép nguyên block vào mọi khung.
- Hatch dùng chung nhiều hệ mà chưa tách được: để ở cả hai khung và **ghi rõ trong báo cáo**.

### 2b. Vẽ lại phần thiếu do chồng lấn
So ảnh khung hệ với khung gốc: thiếu ống, miệng gió, van, dàn lạnh, hatch, DIM, nhãn thì vẽ/chép bổ sung đúng khung.

### 2c. Vật tư phụ: giá đỡ (giá treo, ty ren)
Mặc định của tổ bóc (dự án có thể khác, đọc quy tắc dự án):
- **Bước 1700 mm, tính từ điểm cuối ống lùi về; giá đầu tiên nằm ngay đầu ống cuối**, rồi 1700, 3400…
- **Đầu cuối** = đầu ống xa nguồn: đầu có miệng gió, đốt bịt đầu, hoặc ống mềm nối miệng gió. **Không suy ra từ thứ tự số nhãn đốt.**
- **Kích thước giá = bề rộng ống + 100 mm.** Bề rộng lấy từ đường mặt bích ngang ống (dài hơn bề rộng 40 mm) hoặc từ giá có
  sẵn trên chính ống đó. Không có block đúng cỡ: dùng cỡ gần nhất và tô vàng.
- **Tâm giá = tâm ống** (từ đường mặt bích hoặc giá có sẵn), không đặt theo đường số đo vì nó cách trục ống hàng trăm mm.
- Giá có sẵn lệch lưới đầu cuối: ở **khung hệ** xoá giá của ống đó (cả bản sao lẫn giá mình thêm) rồi đặt lại đủ lưới; ở
  **khung gốc** giữ giá có sẵn, chỉ xoá giá mình thêm bị lệch và thêm chỗ thiếu.
- Chỉ làm ống có đầu cuối rõ. Ống nhiều nhánh, đoạn rất ngắn, ống mềm: ghi vào danh sách "chưa làm" và vòng vàng.
- Mỗi giá mới có vòng xanh ở cả khung gốc và khung hệ; chỗ chưa chắc vòng vàng.

### 2d. Phụ kiện
Co, lượn, giảm, gót nối chân, vuông tròn, hộp box, ống bịt đầu: kiểm đủ trong khung hệ, đúng kích thước đầu lớn.

### 2e. Kiểm lại tất cả (cổng chốt)
- Số thực thể gốc không đổi, layer table không đổi, thực thể mới đúng số dự kiến theo layer/loại.
- Plot từng khung hệ so với khung gốc cùng vùng; xem từng chỗ nghi ngờ.
- Báo cáo: đã làm, chưa làm, vòng vàng còn lại.

## Giai đoạn 3: Bóc khối lượng, kiểm, đối chiếu, tô màu

1. **Bóc từ bản vẽ:** mỗi hệ, mỗi đốt = DIM chiều dài (dung sai ±12 mm); cộng phụ kiện; miệng gió/van theo tag. Độ dày tole,
   chiều dài đốt nguyên khổ, trừ roong đệm, diện tích phụ kiện: theo quy tắc dự án.
2. **Đối chiếu Excel:** gộp theo (hệ, chiều dài L): số đốt trong Excel so với số DIM chiều dài L của hệ đó trên bản vẽ.
3. **Tô màu từng dòng/ô:**
   - xanh: số lượng khớp bản vẽ và đã xem ảnh;
   - vàng: lệch, không có DIM để đối chiếu (co, lượn, vuông tròn…), hoặc chưa kiểm được; dòng tổng phụ thuộc dòng vàng cũng vàng;
   - miệng gió/van: đếm theo tag và hình, khớp BOQ thì xanh; hạng mục không có dòng BOQ thì liệt kê riêng.
4. **Báo cáo** lý do từng dòng (file `.md` cạnh file Excel) và nêu rõ hạn chế (ví dụ chỉ so theo chiều dài, chưa so kích thước từng đốt).

## Kỹ thuật (Bridge)

- `python scripts/dhcb_agent.py autocad exec <Lệnh> --config-file X --dry-run`, rồi `--no-dry-run --document-id <id> --preview-token <tok>`;
  `scripts/exec_write.sh` trong playbook này làm cả hai bước. Lệnh hay dùng: `EntityEdit`, `BlockInsert` (một `blockName` mỗi lần),
  `LayerTranslate`, `EntityLayerAssign`, `LayerImport`, `DrawingSave`.
- Truy vấn `entities` **không lọc theo layer/type** (trả theo trang): dùng `scripts/snap_handles.py` chụp handle trước/sau rồi
  diff; dùng `entity_geometry` để lấy toạ độ/extents.
- `snapshot` live quá thời gian trên bản vẽ lớn: dùng `scripts/offbatch.py <dwg> <jobs.json>` plot từ file đã lưu.
- **Active document có thể bị đổi**: trước khi ghi kiểm `drawing_info.filename` đúng file đang làm.
- Layer khoá/đóng băng: mở tạm bằng `LayerImport` CSV và khôi phục đúng như cũ.

## Script dùng chung (`scripts/`)

Chạy theo thứ tự cho một tầng/khu; không có `--apply` thì chỉ lập kế hoạch. `--expect` = chuỗi tên DWG để chắc bản vẽ đang mở đúng. Mọi script cần Bridge AutoCAD; `DHCB_REPO` đổi gốc repo.

1. `geo_dump.py --frame x0,y0,x1,y1 --out dump.json [--cache geo.json]`: hình học + chi tiết (khối, DIM, text, đường) của khung.
2. `classify_frames.py --dump dump.json --config cfg.json --out cls.json`: ống cứng theo layer; ống mềm, miệng gió, ký hiệu, DIM, nhãn theo ống cứng gần nhất; nhãn BOD/BOG đi theo nhãn tag gần nhất. Xem thống kê rồi xem ảnh.
3. `make_frames.py --cls ... --dump ... --config mf.json --work DIR --expect X [--apply]`: dựng khung hệ, mở/khôi phục layer, so layer trước/sau, ghi `new_handles.json` (`--revert` để hoàn tác). Sau đó `backup.sh` rồi `DrawingSave`.
4. `sheet.py --dwg ... --window ... --frames gốc=0,SEAD=180000,...`: ảnh so các khung (đọc DWG đã lưu).
5. `runs.py --mode lines|blocks`: dựng tuyến ống (cặp đường song song hoặc block đốt) kèm vật ở hai đầu.
6. `hangers.py --runs runs.json --cfg hg.json --work DIR --expect X [--apply] [--green-runs ids]`: lưới giá từ đầu cuối; chạy lại không đặt trùng; vòng xanh chỉ cho tuyến đã phóng ảnh và có đầu cuối rõ, còn lại vàng.
7. `compare_dim.py` (so Excel với DIM theo (hệ, L), xuất status + báo cáo) rồi `xlsx_fill.py --apply` (tô tại chỗ, kiểm giá trị không đổi).
8. `compare_accessories.py`: đếm phụ kiện theo (hệ, loại) trong bản vẽ so với dòng Excel (co vuông chỉ SEAD/PAD, còn lại co tròn; Box MG = ký hiệu miệng gió, loại riêng).
9. `verify_save.py snap|diff`: kiểm số đối tượng/layer quanh mỗi lần ghi hoặc lưu. `map-phu-kien.json`: cặp tên block phụ kiện - dòng Excel (mọi cặp đã được người dùng xác nhận).

Bài học tổng quát: ống ở layer dùng chung không đủ để phân hệ (ống mềm và miệng gió phải theo ống cứng gần nhất); kiểm ảnh từng khung ngay sau lần chép đầu; giá đỡ do mình thêm chỉ hiện là hai tab nhỏ ở mép ống nên phải phóng gần mới thấy; đoạn ống có co/tê ở cả hai đầu và không nối được tới đầu cuối rõ thì để lại cho người dùng chỉ tuyến.

## Không được làm

- Không lưu DWG hay sửa Excel khi chưa có quyền (hỏi, hoặc người dùng đã cho phép làm trọn quy trình) và khi chưa chạy `backup.sh`; không ghi đè Excel đang mở mà chưa báo; không tạo lại file Excel đã có.
- Không suy đầu cuối ống từ thứ tự số nhãn; không đặt giá theo đường số đo; không chép block lớn vào mọi khung hệ.
- Không đánh xanh khi chưa xem ảnh; không tự đổi vàng thành xanh khi người dùng chưa xem.
- Không glob `bi_*.json` quét cả file cũ khi chèn (đã từng chèn trùng giá đỡ).
- Không đưa dữ liệu thật của dự án (tên, toạ độ, khối lượng, đường dẫn) vào repo.
