#!/usr/bin/env python
"""So số đốt ống thẳng trong Excel với DIM chiều dài trên bản vẽ theo (hệ, L); xuất status.json và báo cáo .md.
  compare_dim.py --xlsx F.xlsx --sheet "ỐNG GIÓ <TẦNG>" --dump dump.json --cls cls.json --cfg cmp.json --out status.json --report "Ra soat X.md"
cmp.json: {"name_col": 3, "type_col": 2, "len_col": 10 | null, "qty_col": 14, "first_row": 2, "last_row": null,
           "sections": [["HÚT KHÓI","SEAD"],["(SAD)","FCU"],["(RAD)","FCU"],["(FAD)","FAD"],["(PAD)","FAD"]],   # từ khoá tiêu đề mục (chữ hoa) -> hệ, khớp đầu tiên thắng
           "straight_types": ["T","OT"], "tol": 12}
Dòng có tên nhưng không có SL = tiêu đề mục. Ống thẳng: cột loại thuộc straight_types, hoặc không có loại và tên bắt đầu "Ống " (trừ bít/bù/mềm). L lấy từ len_col, nếu không có thì từ "L<số>" cuối tên.
Xanh: số DIM (±tol) của hệ >= số đốt Excel cùng L. Vàng: lệch, thiếu DIM, hoặc không phải ống thẳng (phụ kiện chưa đối chiếu được). DIM của hệ BG không tính."""
import argparse, json, re, collections, openpyxl

ap = argparse.ArgumentParser()
for k in ("xlsx", "sheet", "dump", "cls", "cfg", "out"): ap.add_argument("--" + k, required=True)
ap.add_argument("--report"); a = ap.parse_args()
C = json.load(open(a.cfg)); D = json.load(open(a.dump)); X = json.load(open(a.cls)); cls = X["cls"]; tol = C.get("tol", 12)
dims = collections.defaultdict(list)
for h, d in D.items():
    if "meas" in d and cls.get(h) not in (None, "BG", "?"): dims[cls[h]].append(round(d["meas"]))
ws = openpyxl.load_workbook(a.xlsx, data_only=True)[a.sheet]
nc, tc, lc, qc = C["name_col"], C.get("type_col"), C.get("len_col"), C["qty_col"]
secs = [(k.upper(), s) for k, s in C["sections"]]; ST = set(C.get("straight_types", ["T"]))
sec = None; rows = []
def Lof(name):
    m = re.findall(r"L\s?(\d{2,5})", name or ""); return int(m[-1]) if m else None
for r in range(C.get("first_row", 2), (C.get("last_row") or ws.max_row) + 1):
    name = str(ws.cell(r, nc).value or ""); typ = ws.cell(r, tc).value if tc else None; q = ws.cell(r, qc).value
    if name and q in (None, ""):
        up = name.upper(); sec = next((s for k, s in secs if k in up), sec); continue
    if name and q not in (None, ""):
        L = ws.cell(r, lc).value if lc else None
        L = round(float(L)) if L not in (None, "") else Lof(name)
        low = name.lower().replace("\n", " ")
        straight = (typ in ST) or (not typ and name.startswith("Ống ") and not any(w in low for w in ("bít", "bịt", "bù", "mềm")))
        try: n = int(float(q))
        except Exception: continue
        rows.append((r, sec, typ, name, L, n, straight and L is not None))
need = collections.defaultdict(collections.Counter); Ls = collections.defaultdict(set)
for r, s, t, nm, L, n, st in rows:
    if st: need[s][L] += n; Ls[s].add(L)
avail = collections.defaultdict(collections.Counter)
for s, ds in dims.items():
    for d in ds:
        cand = [L for L in Ls.get(s, ()) if abs(L - d) <= tol]
        if cand: avail[s][min(cand, key=lambda L: abs(L - d))] += 1
res, why = {}, {}
for r, s, t, nm, L, n, st in rows:
    if st:
        av, nd = avail[s][L], need[s][L]
        res[r] = "G" if av >= nd else "Y"; why[r] = f"DIM L{L}: {av} {'≥' if av >= nd else '<'} Excel {nd}" if av else f"không có DIM L{L}"
    else: res[r] = "Y"; why[r] = "phụ kiện/bịt đầu/ống mềm/vuông tròn: chưa đối chiếu được bằng DIM"
json.dump(dict(res={str(k): v for k, v in res.items()}, why={str(k): v for k, v in why.items()}), open(a.out, "w"), ensure_ascii=False)
g = sum(v == "G" for v in res.values()); print(f"{a.sheet}: {g} xanh, {len(res) - g} vàng; DIM theo hệ: " + ", ".join(f"{k}={len(v)}" for k, v in dims.items()))
if a.report:
    L = [f"# Rà soát {a.sheet}", "", "So theo (hệ, chiều dài) với DIM ±%d mm. Xanh = số DIM ≥ số đốt Excel; vàng = lệch/thiếu DIM hoặc phụ kiện chưa đối chiếu được." % tol, "",
         "Hạn chế: chỉ so chiều dài; chưa so kích thước từng đốt; kiểm ảnh mới ở mức từng khung.", "", f"Kết quả: {g} xanh, {len(res) - g} vàng.", "", "| Dòng | Màu | Lý do |", "|---|---|---|"]
    L += [f"| {r} | {'xanh' if res[r] == 'G' else 'vàng'} | {why[r]} |" for r in sorted(res)]
    open(a.report, "w", encoding="utf-8").write("\n".join(L)); print("báo cáo:", a.report)
