#!/usr/bin/env python
"""Kiểm sau khi tách khung theo hệ (cổng chốt giai đoạn 2): mọi đối tượng của khung gốc phải nằm đúng khung hệ của TUYẾN chứa nó.
  audit_frames.py --dump dump_all.json --cfg audit.json [--out audit.json.out] [--plan fix_ops.json]
dump_all.json: geo_dump.py --frame <vùng phủ khung gốc và mọi khung hệ> (xem SKILL.md).
audit.json (ví dụ):
  {"frame_bbox": [x0, y0, x1, y1],                      # khung gốc (đối tượng khung KHUNG KL)
   "offsets": {"SEAD": 180000, "PAD": 360000, "FAD": 540000, "TEAD": 720000},
   "layers":  {"0 SEAD": "SEAD", "0 PAD": "PAD", "0 FAD": "FAD", "0 TEAD": "TEAD"},   # layer hệ -> khung chứa ống của hệ đó
   "tag_layer": "M-HVAC-DUCT-IDEN", "tag_words": {"SEAD": "SEAD", "PAD": "PAD", "FAD": "FAD", "TEAD": "TEAD"},  # chữ trong tag -> khung
   "number_layer": "0 TEST KL", "dim_layer": "0 DIM",
   "skip_layers": ["A-WALL", "..."], "big": 2500, "touch": 40}
Năm phép kiểm (khớp với các lỗi đã gặp):
  1. layer hệ: đối tượng trên layer hệ phải nằm đúng khung của hệ đó.
  2. phụ kiện layer trung tính (gót nối chân, co, tê Revit...) chạm (khe <= touch) khối ống/polyline layer hệ cỡ <= big: khung chứa phải là khung hệ của ống. Khối lớn hơn `big` bị bỏ vì làm nhiễu.
  3. số thứ tự đốt nằm trong khối ống: phải cùng khung với hệ của khối (ống chồng nhiều hệ thì bỏ qua, người duyệt).
  4. nhóm nhãn (đường dẫn, mũi tên, khối tag, MText nối nhau, tối đa 9 phần): cả nhóm phải nằm đúng khung ghi trong chữ.
  5. chuỗi kích thước nối đầu: cả chuỗi phải cùng khung.
--plan: ghi EntityEdit (copy sang khung đúng + xoá bản sai) cho các lỗi loại 2, 3, 4; chạy sau backup, dry-run, rồi tự kiểm lại bằng ảnh."""
import argparse, json, re, math, collections

ap = argparse.ArgumentParser(); ap.add_argument("--dump", required=True); ap.add_argument("--cfg", required=True)
ap.add_argument("--out"); ap.add_argument("--plan"); a = ap.parse_args()
C = json.load(open(a.cfg)); D = json.load(open(a.dump))
fb = C["frame_bbox"]; OFF = {"orig": 0, **C["offsets"]}; LAY = C["layers"]; BIG = C.get("big", 2500); TOUCH = C.get("touch", 40)
SKIP = set(C.get("skip_layers", [])); TAGL = C.get("tag_layer", "M-HVAC-DUCT-IDEN"); TAGW = C.get("tag_words", {})
NUML = C.get("number_layer", "0 TEST KL"); DIML = C.get("dim_layer", "0 DIM")
ARCH = ("A-", "BD1.", "0 KHUNG", "XREF", "S-", "8")
def clean(t):
    t = re.sub(r"\\p[^;]*;|\\[fHWQTCA][^;]*;", "", t or ""); return re.sub(r"\s+", " ", t).strip()
def key(d, dx): b = d["b"]; return (d["t"], d["l"], round((b[0] - dx) / 2), round(b[1] / 2), round((b[2] - dx) / 2), round(b[3] / 2))
# --- khung chứa mỗi đối tượng của khung gốc
idx = {n: collections.Counter() for n in OFF}
for h, d in D.items():
    cx = (d["b"][0] + d["b"][2]) / 2; cy = (d["b"][1] + d["b"][3]) / 2
    if not fb[1] <= cy <= fb[3]: continue
    for n, dx in OFF.items():
        if fb[0] + dx <= cx <= fb[2] + dx: idx[n][key(d, dx)] += 1
def frames_of(d):
    k = key(d, 0); r = []
    for n in OFF:
        if n == "orig": continue
        if any((k[0], k[1], k[2] + p, k[3] + q, k[4] + s, k[5] + t) in idx[n] for p in (-1, 0, 1) for q in (-1, 0, 1) for s in (-1, 0, 1) for t in (-1, 0, 1)): r.append(n)
    return r
def in_frame(d):
    cx = (d["b"][0] + d["b"][2]) / 2; cy = (d["b"][1] + d["b"][3]) / 2
    return fb[0] <= cx <= fb[2] and fb[1] <= cy <= fb[3] and ("Dimension" in d["t"] or max(d["b"][2] - d["b"][0], d["b"][3] - d["b"][1]) < 9000) and d["t"] != "Hatch"
O = {h: d for h, d in D.items() if in_frame(d)}
M = {h: frames_of(d) for h, d in O.items()}
def gap(b, c): return math.hypot(max(c[0] - b[2], b[0] - c[2], 0), max(c[1] - b[3], b[1] - c[3], 0))
anch = {h for h, d in O.items() if d["l"] in LAY and d["t"] in ("BlockReference", "Polyline") and max(d["b"][2] - d["b"][0], d["b"][3] - d["b"][1]) <= BIG}
G = collections.defaultdict(list)
for h in O:
    b = O[h]["b"]
    for gx in range(int((b[0] - 60) // 500), int((b[2] + 60) // 500) + 1):
        for gy in range(int((b[1] - 60) // 500), int((b[3] + 60) // 500) + 1): G[(gx, gy)].append(h)
def near(h, r):
    b = O[h]["b"]; s = set()
    for gx in range(int((b[0] - r) // 500), int((b[2] + r) // 500) + 1):
        for gy in range(int((b[1] - r) // 500), int((b[3] + r) // 500) + 1): s.update(G.get((gx, gy), []))
    return [k for k in s if k != h and gap(b, O[k]["b"]) <= r]
rep = collections.OrderedDict(); todo = {}      # todo[h] = khung đúng
# 1
bad = [(h, d["t"], d["l"], M[h]) for h, d in O.items() if d["l"] in LAY and d["t"] != "Hatch" and set(M[h]) != {LAY[d["l"]]}]
rep["1 layer hệ nằm sai khung"] = bad
# 2
bad = []
for h, d in O.items():
    if d["l"] in LAY or d["l"] in SKIP or d["l"] == TAGL or d["l"].startswith(ARCH) or d["t"] not in ("BlockReference", "Polyline", "Line"): continue
    s = {LAY[O[k]["l"]] for k in near(h, TOUCH) if k in anch}
    if len(s) == 1 and set(M[h]) != s: bad.append((h, d["t"], d["l"], d.get("name"), M[h], list(s)[0])); todo[h] = list(s)[0]
rep["2 phụ kiện layer trung tính chạm ống hệ khác khung"] = bad
# 3
blk = [h for h in O if O[h]["l"] in LAY and O[h]["t"] == "BlockReference" and max(O[h]["b"][2] - O[h]["b"][0], O[h]["b"][3] - O[h]["b"][1]) < 3000]
bad = []
for h, d in O.items():
    if d["l"] != NUML or d["t"] != "DBText": continue
    cx = (d["b"][0] + d["b"][2]) / 2; cy = (d["b"][1] + d["b"][3]) / 2
    s = {LAY[O[k]["l"]] for k in blk if O[k]["b"][0] - 30 <= cx <= O[k]["b"][2] + 30 and O[k]["b"][1] - 30 <= cy <= O[k]["b"][3] + 30}
    if len(s) == 1 and set(M[h]) != s: bad.append((h, d.get("text"), M[h], list(s)[0])); todo[h] = list(s)[0]
rep["3 số thứ tự trong khối ống khác khung với khối"] = bad
# 4
T = [h for h, d in O.items() if d["l"] == TAGL and max(d["b"][2] - d["b"][0], d["b"][3] - d["b"][1]) < 9000]
par = {h: h for h in T}
def f(x):
    while par[x] != x: par[x] = par[par[x]]; x = par[x]
    return x
for h in T:
    for k in near(h, 30):
        if k in par and k > h and not (O[h]["t"] == "MText" and O[k]["t"] == "MText"): par[f(h)] = f(k)
R = collections.defaultdict(list)
for h in T: R[f(h)].append(h)
bad = []
for g, mem in R.items():
    if len(mem) > 9: continue
    tx = " ".join(clean(O[k].get("text")) for k in mem if O[k]["t"] == "MText"); m = re.findall(r"\b(" + "|".join(map(re.escape, TAGW)) + r")\b", tx) if TAGW else []
    e = {TAGW[x] for x in m}
    if len(e) != 1: continue
    e = list(e)[0]; fr = {x for k in mem for x in M[k]}
    if fr == {e}: continue
    if len(fr) == 1 and not any(x in C.get("tag_force", []) for x in m): continue   # cả nhóm nằm trọn một khung khác: theo ống cạnh nó, người duyệt
    for k in mem:
        if set(M[k]) != {e}: todo[k] = e
    bad.append((tx[:40], e, len(mem), sorted(fr)))
rep["4 nhóm nhãn ống nằm lẫn khung"] = bad
# 5
dims = [h for h, d in O.items() if "Dimension" in d["t"] and d["l"] == DIML and d.get("meas")]
par = {h: h for h in dims}
for h in dims:
    b = O[h]["b"]
    for k in near(h, 10):
        if k in par and k > h and ((abs(O[k]["b"][1] - b[1]) < 80 and abs(O[k]["b"][3] - b[3]) < 80) or (abs(O[k]["b"][0] - b[0]) < 80 and abs(O[k]["b"][2] - b[2]) < 80)): par[f(h)] = f(k)
R = collections.defaultdict(list)
for h in dims: R[f(h)].append(h)
rep["5 chuỗi kích thước lẫn khung (kiểm bằng mắt: ống chồng nhiều hệ cũng báo)"] = [[(h, round(O[h]["meas"]), M[h]) for h in mem] for mem in R.values() if len(mem) > 1 and len({tuple(M[h]) for h in mem}) > 1]
for k, v in rep.items(): print(f"{k}: {len(v)}"); [print("   ", x) for x in v[:25]]
if a.out: json.dump(rep, open(a.out, "w"), ensure_ascii=False, default=str)
if a.plan:
    cp = collections.defaultdict(set); er = set()
    for h, e in todo.items():
        d = O[h]
        if e not in M[h]: cp[OFF[e]].add(h)
        for n in M[h]:
            if n == e: continue
            dx = OFF[n]; er.update(k for k, c in D.items() if k != h and c["t"] == d["t"] and c["l"] == d["l"] and c.get("name") == d.get("name") and all(abs(c["b"][i] - (d["b"][i] + (dx if i in (0, 2) else 0))) <= 2 for i in range(4)))
    ops = [{"op": "copy", "handles": sorted(v), "delta": [dx, 0]} for dx, v in cp.items()]; ops.append({"op": "erase", "handles": sorted(er)}) if er else None
    json.dump({"operations": ops}, open(a.plan, "w")); print("kế hoạch sửa:", {dx: len(v) for dx, v in cp.items()}, "xoá", len(er), "->", a.plan)
