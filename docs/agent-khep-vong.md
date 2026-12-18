# Agent khép vòng cho Revit 2027

Giai đoạn 10 của [`roadmap.md`](roadmap.md) — hướng khác biệt lớn nhất của dự án.

## Vì sao

| | Revit 2027 MCP Server (Autodesk) | revit-mcp mã mở | DHCB |
|---|---|---|---|
| Phiên bản Revit | Chỉ 2027 | 2023–2027 | **2022–2027** (build/gói từng năm; mức nghiệm thu host xem [ma trận](tuong-thich-2022-2027.md)) |
| Ghi vào mô hình | Không (chỉ đọc) | Có, không có rào | Có, **`dryRun` mặc định + xác nhận** |
| Xác thực | Tài khoản Autodesk | Không | Token + khoá khi dò |
| Chạy đêm không người | Không | Không | Batch runner |
| AutoCAD song hành | Không | Không | Có |
| Tiếng Việt | Không | Không | Có |

Phần lớn văn phòng Việt Nam còn ở Revit 2022–2024 nhiều năm nữa, nên "chỉ 2027" là một khoảng trống thật.

Cái DHCB thiếu trước giai đoạn 10 không phải là *số lượng tool* mà là **khép vòng**: agent đọc được số đếm nhưng
không nhìn thấy gì, không chỉ được phần tử nào cho kỹ sư, và không tự kiểm được việc mình vừa làm.

## Vòng khép kín

```
parameters_of  →  dựng config đúng, không đoán tên tham số
      ↓
execute (dryRun) →  xem trước, đọc Summary + Messages
      ↓
execute (confirm) →  ChangedIds: đúng những phần tử vừa đổi
      ↓
element_geometry / show_elements  →  kiểm lại, hoặc chỉ cho kỹ sư nhìn
      ↓
snapshot  →  ảnh PNG để agent tự nhìn kết quả
```

## Truy vấn mới (10.1)

Gọi qua `POST /query` hoặc tool `query` của MCP. Mọi truy vấn liệt kê nhận `limit`; **không khai thì mặc
định 2000 dòng** (từ 2026-09-23 — trước đây 0 = không giới hạn, một agent gửi `elements` không lọc trên model
300.000 phần tử khoá luồng UI Revit vài phút rồi request hết hạn). Cần nhiều hơn thì ghi rõ số.

| Query | Params | Trả về |
|---|---|---|
| `parameters_of` | `categories`, `writableOnly` | Tên tham số, `storageType`, đơn vị, chỉ đọc, giá trị mẫu |
| `element_geometry` | `elementIds` hoặc `categories`, `limit` | Hộp bao, đường tâm, **connector kèm tình trạng nối**, host, level — toạ độ mm |
| `schedule_rows` | `scheduleName`, `limit` | Bảng thống kê dạng hàng; bỏ trống tên thì liệt kê schedule đang có |
| `snapshot` | `viewName`, `imageWidth` | PNG base64 của view, kèm đường dẫn file |
| `selection` | `elementIds` (tuỳ chọn) | Phần tử đang chọn; có `elementIds` thì **đặt** lựa chọn |
| `show_elements` | `elementIds` | Zoom tới phần tử và chọn — kỹ sư nhìn thấy ngay |
| `active_view` | — | Kỹ sư đang nhìn view nào, tỉ lệ, mức chi tiết, đang chọn mấy phần tử |

Ba query cuối cần `UIDocument` nên nằm ở vỏ Revit (`UiQueryHandler`); Core cố ý không tham chiếu RevitAPIUI.

**Toạ độ và chiều dài trả ra đều là mm.** Agent không phải biết Revit dùng feet bên trong.

## `ChangedIds` (10.2)

Mọi `CommandResult` nay mang theo `ChangedIds` — ElementId của phần tử vừa tạo/sửa. Chỉ có số đếm thì agent biết
*"đã đổi 37 phần tử"* mà không chỉ ra được phần tử nào.

Đã gắn cho: `SleeveAuto`, `HangerAuto`, `AutoNumbering`, `ElevationTag`, `SheetRename`.

Giới hạn 500 id một lượt để lệnh sửa cả vạn phần tử không làm phình response; `AffectedCount` vẫn là con số đầy đủ.

## Ví dụ một vòng hoàn chỉnh

Đánh số cửa tầng 3, rồi tự kiểm:

```powershell
# 1. Tham số nào ghi được trên Doors?
python scripts/dhcb_agent.py revit query parameters_of `
  --params '{"categories":["Doors"],"writableOnly":true}'

# 2. Xem trước
python scripts/dhcb_agent.py revit exec AutoNumbering `
  --config '{"category":"Doors","parameterName":"Mark","prefix":"D3-","padWidth":3}'

# 3. Chạy thật (agent phải truyền confirm qua MCP) — kết quả có changedIds

# 4. Kiểm lại đúng những phần tử vừa đổi
python scripts/dhcb_agent.py revit query element_geometry `
  --params '{"elementIds":[123456,123457]}'

# 5. Chỉ cho kỹ sư xem
python scripts/dhcb_agent.py revit query show_elements `
  --params '{"elementIds":[123456,123457]}'

# 6. Nhìn kết quả
python scripts/dhcb_agent.py revit query snapshot --params '{"imageWidth":1600}'
```

## Vòng khép bên AutoCAD: vẽ → nhìn

Học từ các MCP AutoCAD "cầm bút" (puran-water/autocad-mcp): agent cần vẽ/sửa được hình học thô và **tự nhìn**
kết quả. Bộ công cụ nay có đủ ba mảnh, vẫn đi qua Bridge/`dryRun` như mọi lệnh khác:

| Mảnh | Dùng |
|---|---|
| `EntityEdit` | Lô thao tác JSON: tạo `line`, `polyline`, `rectangle`, `circle`, `arc`, `ellipse`, `text`, `mtext`, `hatch`, `dimension` (kích thước thẳng hàng `from`→`to`, đường kích thước qua trung điểm hoặc `position`/`distance`, `height` cỡ chữ, `style` dim style), `point`; sửa theo handle `move`, `copy` (kèm `count`), `array`, `rotate`, `scale`, `mirror`, `offset`, `erase`, `explode` (phá block một cấp, attribute thành chữ như BURST, `layerMap`/`layer` cho mảnh), `set` (`layer`, `color` 0 = ByBlock/256 = ByLayer, `width` bề rộng đều polyline), `trim` (giữ đoạn LWPOLYLINE/LINE từ điểm chiếu `from` tới `to`), `replacePoints` (thay đỉnh một LWPOLYLINE, giữ handle). Đặt `"id"` cho op tạo/sao chép rồi op sau trỏ lại bằng `"@id"`. Cả lô một giao dịch — op nào hỏng thì huỷ hết. Kết quả có `changedIds` (giá trị handle) và dòng `@id → handle` |
| `XrefAttach` | Gắn DWG làm xref — `overlay` mặc định, `x`/`y`/`z`, `scale`, `rotation`, `layer`; tên mặc định là tên file. Layer của xref thành `tên\|layer` — đóng băng/tắt chúng bằng `LayerImport` |
| `LayoutViewport` | Tạo khung bản vẽ (layout giấy) từ layout mẫu bằng `LayoutManager.CopyLayout` (giữ thiết lập in, khung tên, viewport tổng): mỗi phần tử `sheets` có `name`, `template`, `viewCenter` [x,y] Model Space, `scale` N (1:N), `viewportHandle` (viewport của layout MẪU, bỏ trống = viewport nổi lớn nhất), `title` + `titleMatch` (thay chữ MText tiêu đề, giữ mã định dạng), `scaleText` (dòng tỉ lệ dưới tiêu đề), `lock` (mặc định true); `replaceExisting` xoá rồi tạo lại layout trùng tên. Kiểm lại bằng `query layouts` — nay trả cả `viewports` (handle, `viewTarget`, `viewCenter`, `customScale`, `locked`) |
| `BlockInsert` | Đặt block theo danh sách vị trí + attribute; định nghĩa lấy trong bản vẽ hoặc nạp từ DWG thư viện / thư mục mỗi ký hiệu một file `<tên>.dwg` (cách tổ chức của thư viện P&ID, thiết bị MEP) |
| `query snapshot` | Ảnh PNG. `params.window` `[x1,y1,x2,y2]` hoặc `params.handles` (ôm các đối tượng, lề `margin` 0.15) để khoanh vùng; `source`: `live` (render khung nhìn, cần GUI), `plot` (plot bằng `PublishToWeb PNG.pc3` — trạng thái hiện tại, **chạy ngầm được**), `thumbnail`. Qua MCP, ảnh đi thành khối `image` nên mô hình nhìn thấy ảnh thật thay vì chuỗi base64 |

```json
{"operations": [
  {"op": "rectangle", "from": [0, 0], "to": [6000, 4000], "layer": "M-PHONG", "id": "p"},
  {"op": "text", "position": [200, 200], "text": "PHÒNG BƠM", "height": 250, "layer": "M-TEXT"},
  {"op": "offset", "handles": ["@p"], "distance": -200, "id": "tuong"}
]}
```

rồi `query snapshot` với `{"handles": ["<handle vừa tạo>"], "imageWidth": 1600}`. Đọc ngầm bản sao DWG thì gửi
kèm `dwgPath` — accoreconsole plot đúng trạng thái file, không cần mở AutoCAD.

Không học: `execute_lisp` (chạy LISP tuỳ ý — phá rào `dryRun`/token), gửi phím vào cửa sổ AutoCAD (vỡ khi AutoCAD
đang chờ lệnh khác), bộ ký hiệu CTO (thư viện trả phí, đường dẫn cứng `C:/PIDv4-CTO`).

## An toàn giữ nguyên

Không có gì trong giai đoạn 10 nới lỏng các rào đã có:

- `POST /execute` vẫn ép `dryRun:true` trừ khi có `confirm:true`.
- Lệnh chạy lâu (`SleeveAuto`, `HangerAuto`, `AutoRoute`): gửi kèm `"async": true`, nhận `202 {id}`, rồi
  hỏi `GET /progress/<id>` tới khi `status: "done"`. `result` có đúng hình dạng của `/execute` đồng bộ
  (kèm `changedIds`), nên vòng khép của agent — xem trước → chạy → kiểm lại đúng id → `snapshot` — không
  phải viết hai đường đọc. Đứt kết nối giữa chừng thì hỏi lại bằng id, kết quả vẫn còn (30 phút).
- Bridge vẫn bind 127.0.0.1, vẫn cần token, vẫn khoá 5 phút sau 5 lần sai.
- `snapshot` chỉ đọc và ghi ảnh vào thư mục tạm; không đụng mô hình.
- `selection`/`show_elements` chỉ đổi lựa chọn trên màn hình, không sửa mô hình, không mở transaction.

## Playbook nghiệp vụ

Thứ 138 tool rời rạc không có: **trình tự làm việc**. Trong [`skills/`](../skills/):

| Playbook | Dùng khi |
|---|---|
| `kiem-model-truoc-sync` | "kiểm model", "trước khi sync", "model có sạch không" |
| `danh-so-hang-loat` | "đánh số cửa", "đánh lại Mark", "numbering" |
| `xu-ly-nhom-canh-bao` | "nhiều warning quá", "dọn warning" |
| `boc-ong-gio-3-giai-doan` | "tách khung theo hệ", "vẽ giá đỡ", "rà soát khối lượng ống gió", "tô xanh tô vàng" |

Mỗi playbook có mục **Không được làm** — phần quan trọng không kém phần hướng dẫn, vì nó chặn những việc
trông có vẻ hữu ích mà thực ra làm hỏng mô hình (xoá phần tử cho hết cảnh báo, chạy thật khi chưa xem trước).

## Cài vào Claude Desktop

```powershell
.\scripts\pack-mcpb.ps1
```

Ra `dist/dhcb-revit-<phiên bản>.mcpb`; mở bằng Claude Desktop là xong, không phải sửa file cấu hình.
Cài add-in trước ([installer](../installer/dhcb-tools.iss)) để có Bridge mà nối. Chi tiết:
[`tools/mcpb/README.md`](../tools/mcpb/README.md).

## Lệnh chạy lâu

Mặc định Bridge chờ 30 giây — đủ cho lệnh đọc, không đủ cho `SleeveAuto`/`AutoRoute`/`ClashDetection` trên
model thật. Gửi kèm `timeoutSeconds`:

```json
{ "command": "SleeveAuto", "config": { ... }, "timeoutSeconds": 300 }
```

Server chặn trên ở 10 phút: Revit chỉ có một luồng nên không thể để một request giữ hàng đợi vô hạn.

## Phía AutoCAD (giai đoạn 10.1)

Đối xứng với Revit, khác ở **định danh**: AutoCAD dùng **handle** (hex, bền trong file) chứ không phải
ElementId. `HandleText` nhận cả `1A3`, `0x1A3`, `(1A3)` — agent copy từ đâu cũng đọc được.

| Query | Ở đâu | Trả về |
|---|---|---|
| `entity_geometry` | Core (chỉ cần `Database`) | hộp bao, layer, linetype + chi tiết theo loại; block: tên **thật** của block động, vị trí, góc, tỉ lệ, thuộc tính |
| `block_contents` | Core | chữ, line, polyline bên trong block reference (đệ quy 8 cấp), toạ độ thật — đọc tên phòng/tường của nền kiến trúc bind |
| `attributes_of` | Core | tag, prompt, giá trị mặc định, **ghi được không** (thuộc tính hằng thì không), kèm giá trị mẫu từ 3 insert |
| `selection` | Vỏ (cần `Editor`) | entity đang chọn; kèm `handles` thì **đặt** lựa chọn |
| `show_entities` | Vỏ | zoom ôm trọn + chọn; không có entity hợp lệ thì **giữ nguyên khung nhìn** |
| `active_layout` | Vỏ | Model hay layout nào, khổ giấy, tâm/kích thước khung nhìn, layer hiện hành |
| `snapshot` | Vỏ **và** Core | PNG (base64 + `path`) để agent **nhìn thấy** bản vẽ, cùng hình dạng với `snapshot` bên Revit. Kết quả luôn ghi `source`: **`live`** = vỏ render model space bằng thiết bị off-screen của GraphicsSystem, đúng cỡ `imageWidth` (kẹp 200–4000), ôm trọn extents, **không đụng** khung nhìn kỹ sư đang xem; **`screen`** = chụp khung nhìn đang mở khi off-screen hỏng; **`thumbnail`** = ảnh xem trước lưu trong DWG lúc save (tầng Core, chạy được trong accoreconsole; gọi `source="thumbnail"` để ép). Rơi mức nào thì `reasons` nói vì sao |

Handle sai định dạng hoặc không có trong bản vẽ luôn được **nói ra** trong `notFound` — im lặng trả rỗng
nghĩa là agent tưởng lệnh không đụng tới gì.

Core cố ý **không** biết tới `Editor`: đó là điều kiện để mọi thứ ở Core còn chạy được trong
`accoreconsole` (batch đêm không có giao diện). `QueryCatalogTests` chốt ranh giới đó.

**`snapshot` phía AutoCAD — đã có (2026-09-05).** Nhận định cũ "không có API tương đương `Document.ExportImage`"
đúng một nửa: không có lệnh xuất ảnh headless, nhưng **GraphicsSystem** (`Manager.CreateAutoCADOffScreenDevice` +
`View.GetSnapshot`, cần một `GraphicsKernel` xin qua `KernelDescriptor("3D Drawing")`) render được model space vào
thiết bị off-screen mà không chiếm dòng lệnh, không đổi khung nhìn. Ảnh `live` là **model space** kể cả khi kỹ sư
đang ở tab layout — đó là chủ ý (agent kiểm mô hình, không kiểm khung in). Bằng chứng: `bang-chung-test.md` §25.

## Còn lại của giai đoạn 10

- ~~`snapshot` cho AutoCAD~~ — xong 2026-09-05, xem trên.
