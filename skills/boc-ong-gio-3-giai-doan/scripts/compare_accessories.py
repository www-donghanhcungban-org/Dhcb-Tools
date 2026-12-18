#!/usr/bin/env python
"""So phụ kiện (loại, hệ) giữa block trong bản vẽ và dòng Excel, theo map-phu-kien.json (cặp đã xác nhận).
  compare_accessories.py --dump dump.json --cls cls.json [--map map-phu-kien.json] --xlsx F.xlsx --sheet S --cfg cmp.json --out acc.json [--report r.md]
cmp.json dùng chung với compare_dim.py (name_col, type_col, qty_col, sections...). Thêm tuỳ chọn "square_systems": ["SEAD","PAD"] (hệ dùng co vuông).
Loại: got_giay_dai (tap dài >=800 x 150..260 = Gót giày rộng >=600 L150..260, đếm theo từng nhánh; kết quả khớp số theo kích thước block), dau_cat (block 'Dau Cat' = đầu cắt chờ, chỉ báo cáo, không so với Excel), box_mg (Box MG = các ký hiệu miệng gió SAG/RAG/EAG/lưới/louver, loại riêng, không cùng box hồi/cấp), co_vuong (chỉ SEAD/PAD), co_tron (các hệ còn lại), giam, bit_dau, chan_re, vuong_tron, box_hoi_cap, ong_mem. Union (mối nối đốt) và Box MG không tính.
Kết quả: bảng (hệ, loại): bản vẽ vs Excel; dòng Excel thuộc loại khớp số lượng -> 'G?' (chờ kiểm ảnh), lệch -> 'Y'."""
import argparse, json, re, collections, openpyxl
ap = argparse.ArgumentParser()
for k in ("dump", "cls", "xlsx", "sheet", "cfg", "out"): ap.add_argument("--" + k, required=True)
ap.add_argument("--map", help="map-phu-kien.json (tuỳ chọn, chỉ để đối chiếu): các quy tắc loại đã mã hoá trong block_cat/row_cat theo bảng đã xác nhận"); ap.add_argument("--report"); a = ap.parse_args()
D = json.load(open(a.dump)); cls = json.load(open(a.cls))["cls"]; C = json.load(open(a.cfg))
SQ = set(C.get("square_systems", ["SEAD", "PAD"]))
def low(s): return (s or "").lower()
# loại của block (khớp cụ thể trước)
def block_cat(name, sysname):
    n = low(name)
    if "union" in n: return None
    if any(x in n for x in ("tap_round", "transition_round", "vuong tron")): return "vuong_tron"
    if "elbow_square" in n: return "co_vuong" if sysname in SQ else "co_tron_sai_he"
    if any(x in n for x in ("elbow", "co 90", "co down 90", "co 45")): return "co_tron" if sysname not in SQ else "co_vuong_ve_tron"
    if any(x in n for x in ("transition", "con giam")) or n == "giam": return "giam"
    if "cap_end" in n: return "bit_dau"
    if "dau cat" in n: return "dau_cat"  # đầu cắt chờ tại MFD/cửa/tường (kiểm ảnh 2F), không phải ống bịt đầu
    if re.search(r"tap\b|tap -| tap|chan re", n): return "chan_re"
    if "box hồi" in n or "box cấp" in n or "box hoi" in n or "box cap" in n: return "box_hoi_cap"
    if re.search(r"(^|[^a-z])(sag|rag|eag|seag)([^a-z]|$)", n) or re.search(r"mieng ?gio|\$gv", n): return "box_mg"
    if any(x in n for x in ("flexible", "canvas", "ong mem")): return "ong_mem"
    return None
def row_cat(name, sysname):
    n = low(name).replace("\n", " ")
    if "box mg" in n: return "box_mg"
    if "vuông tròn" in n or "vuong tron" in n: return "vuong_tron"
    if n.startswith("co ") or n.startswith("lượn") or " co " in n[:12]: return "co_vuong" if "vuông" in n else "co_tron"
    if n.startswith(("giảm", "côn", "gót giày", "nối chân giảm")) and "gót" not in n and "nối chân" not in n: return "giam"
    if "bịt đầu" in n or "bít đầu" in n: return "bit_dau"
    if n.startswith(("gót giày", "nối chân", "chân rẽ")): return "chan_re"
    if "box hồi" in n or "box cấp" in n: return "box_hoi_cap"
    if "ống mềm" in n or "canvas" in n: return "ong_mem"
    return None
# Co vuông và chân rẽ (Tap) của Revit vẽ thành CẶP block gần nhau (mỗi phụ kiện 2 block): gộp các block cùng loại cách nhau <= 450 mm (tâm bbox) thành 1
CLUSTER = set(C.get("cluster_cats", ["co_vuong", "co_tron_sai_he", "chan_re"]))
bd = collections.defaultdict(collections.Counter); pts = collections.defaultdict(list)
for h, d in D.items():
    if d["t"] == "BlockReference" and h in cls and cls[h] != "BG":
        c = block_cat(d.get("name"), cls[h])
        if not c: continue
        if c == "chan_re":
            bw, bh = d["b"][2] - d["b"][0], d["b"][3] - d["b"][1]; lo, hi = min(bw, bh), max(bw, bh)
            if hi >= 800 and 150 <= lo <= 260: bd[cls[h]]["got_giay_dai"] += 1; continue  # gót giày rộng ~700, L~210 (nhánh vào MFD)
        if c in CLUSTER: pts[(cls[h], c)].append(((d["b"][0] + d["b"][2]) / 2, (d["b"][1] + d["b"][3]) / 2))
        else: bd[cls[h]][c] += 1
for (sy, c), L in pts.items():
    par = list(range(len(L)))
    def f(x):
        while par[x] != x: par[x] = par[par[x]]; x = par[x]
        return x
    for i in range(len(L)):
        for j in range(i + 1, len(L)):
            if abs(L[i][0] - L[j][0]) <= 450 and abs(L[i][1] - L[j][1]) <= 450: par[f(i)] = f(j)
    bd[sy][c] = len({f(i) for i in range(len(L))})
import openpyxl
ws = openpyxl.load_workbook(a.xlsx, data_only=True)[a.sheet]
nc, tc, qc = C["name_col"], C.get("type_col"), C["qty_col"]; secs = [(k.upper(), s) for k, s in C["sections"]]
sec = None; ex = collections.defaultdict(collections.Counter); rows = []
for r in range(C.get("first_row", 2), (C.get("last_row") or ws.max_row) + 1):
    name = str(ws.cell(r, nc).value or ""); q = ws.cell(r, qc).value
    if name and q in (None, ""): sec = next((s for k, s in secs if k in name.upper()), sec); continue
    if name and q not in (None, ""):
        try: n = int(float(q))
        except Exception: continue
        c = row_cat(name, sec)
        if c == "chan_re":
            try: W = float(ws.cell(r, C.get("w_col", 4)).value or 0); L = float(ws.cell(r, C["len_col"]).value or 0)
            except Exception: W = L = 0
            if W >= 600 and 150 <= L <= 260: c = "got_giay_dai"
        if c: ex[sec][c] += n; rows.append((r, sec, c, name, n))
table = []; ok = {}
for s in sorted(set(bd) | set(ex)):
    for c in sorted(set(bd[s]) | set(ex[s])):
        b, e = bd[s][c], ex[s][c]; eq = b == e; table.append((s, c, b, e, eq)); ok[(s, c)] = eq
res = {}
for r, s, c, name, n in rows:
    cat = c; sq = s in SQ
    if c == "co_vuong" and not sq: res[r] = ("Y", "tên 'co vuông' nhưng hệ không phải SEAD/PAD (quy ước: co tròn)"); continue
    if c == "co_tron" and sq: res[r] = ("Y", "hệ SEAD/PAD phải là co vuông"); continue
    key = (s, c if c not in ("co_vuong", "co_tron") else ("co_vuong" if sq else "co_tron"))
    if c in ("co_vuong", "co_tron"):  # so gộp mọi dòng co của hệ với block co của hệ
        b = bd[s]["co_vuong" if sq else "co_tron"]; e = ex[s]["co_vuong"] + ex[s]["co_tron"]
        res[r] = (("G?", f"co: bản vẽ {b} = Excel {e}") if b == e else ("Y", f"co: bản vẽ {b} ≠ Excel {e}")); continue
    b, e = bd[s][c], ex[s][c]
    res[r] = (("G?", f"{c}: bản vẽ {b} = Excel {e}") if b == e else ("Y", f"{c}: bản vẽ {b} ≠ Excel {e}"))
json.dump(dict(table=table, res={str(k): v for k, v in res.items()}), open(a.out, "w"), ensure_ascii=False)
print("hệ | loại | bản vẽ | Excel"); [print(f"{s} | {c} | {b} | {e} | {'KHỚP' if q else 'lệch'}") for s, c, b, e, q in table]
if a.report:
    L = ["| Hệ | Loại | Bản vẽ | Excel | Kết quả |", "|---|---|---|---|---|"] + [f"| {s} | {c} | {b} | {e} | {'khớp' if q else 'lệch'} |" for s, c, b, e, q in table]
    open(a.report, "w", encoding="utf-8").write("\n".join(L))
