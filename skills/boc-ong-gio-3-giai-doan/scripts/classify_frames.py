#!/usr/bin/env python
"""Phân loại thực thể của một khung theo hệ.
  classify_frames.py --dump dump.json --config cfg.json --out cls.json
cfg.json:
 {"rigid": {"<layer>": "<hệ>", ...},          # layer chứa ống cứng/phụ kiện đã rõ hệ (ví dụ M-HVAC-DUCT-1: SEAD)
  "soft_layers": ["VHT_AC.FAD.LINE", ...],    # layer dùng chung nhiều hệ (ống mềm, miệng gió): gán theo ống cứng gần nhất
  "groups": {"SAD": "FCU", "RAD": "FCU"},     # gộp hệ khi tách khung
  "tag_keywords": [["SEAG","SEAD"], ...],     # nhãn text bắt đầu bằng từ khoá -> hệ (tuỳ chọn)
  "far": 2500, "frame_bbox": [x0,y0,x1,y1], "note_layer": "0 GHI CHU KL", "title_layer": "0 GHI CHU KL",
  "skip_prefix": ["XREF","BD1.6"], "dim_far": 1500}
Nguyên tắc: ống cứng theo layer; ống mềm, miệng gió, ký hiệu thiết bị, DIM, nhãn, giá đỡ theo ống cứng GẦN NHẤT (không theo layer).
Kết quả in thống kê; PHẢI xem ảnh từng khung sau khi chép (sheet.py)."""
import argparse, json, re, collections
from common import bbox_dist

ap = argparse.ArgumentParser(); ap.add_argument("--dump", required=True); ap.add_argument("--config", required=True); ap.add_argument("--out", required=True)
a = ap.parse_args(); D = json.load(open(a.dump)); C = json.load(open(a.config))
rigid = C["rigid"]; soft = set(C.get("soft_layers", [])); groups = C.get("groups", {}); far = C.get("far", 2500)
skip = tuple(C.get("skip_prefix", ["XREF", "BD1.6"])); fb = C["frame_bbox"]
RT = ("Line", "Polyline", "BlockReference", "Arc", "Hatch", "Spline")
def grp(s): return groups.get(s, s)
sysgeo = collections.defaultdict(list); cls = {}
for h, d in D.items():
    if d["l"] in rigid and d["l"] not in soft and d["t"] in RT:
        s = grp(rigid[d["l"]]); cls[h] = s; sysgeo[s].append(d["b"])
def nearest(b):
    best = None
    for s, L in sysgeo.items():
        for x in L:
            dd = bbox_dist(b, x)
            if best is None or dd < best[0]: best = (dd, s)
    return best or (1e18, "BG")
frame = [h for h, d in D.items() if d["t"] == "Polyline" and all(abs(d["b"][i] - fb[i]) < 80 for i in range(4))]
notes = [h for h, d in D.items() if d["l"] == C.get("note_layer", "0 GHI CHU KL") and d["t"] == "MText" and "GHI CHÚ" in (d.get("text") or "").upper()]
title = [h for h, d in D.items() if d["l"] == C.get("title_layer", "0 GHI CHU KL") and h not in notes and d["b"][1] > fb[3] - 100]
tk = [(re.compile(r"\s*\{?\s*" + k + r"\b", re.I), grp(s)) for k, s in C.get("tag_keywords", [])]
bg = []; stat = collections.Counter(); far_list = []
for h, d in D.items():
    if h in cls or h in frame or h in notes or h in title: continue
    if d["l"].startswith(skip) or d["l"].endswith("A-ANNO-LEVEL"): bg.append(h); continue
    if "p1" in d and "Dimension" in d["t"]:
        da = nearest(d["p1"] + d["p1"]); db = nearest(d["p2"] + d["p2"])
        s = da[1] if da[0] <= db[0] else db[1]
        cls[h] = s if min(da[0], db[0]) <= C.get("dim_far", 1500) else nearest(d["b"])[1] if nearest(d["b"])[0] <= 3000 else "BG"; continue
    if d["t"] in ("MText", "DBText") and tk and d.get("text"):
        t = re.sub(r"\\[a-zA-Z][^;]*;", "", d["text"])
        hit = next((s for rx, s in tk if rx.match(t)), None)
        if hit: cls[h] = hit; continue
    dd, s = nearest(d["b"])
    if dd <= far: cls[h] = s
    else:
        cls[h] = "BG"; far_list.append((h, d["t"], d["l"], round(dd)))
# Đề xuất 9: nhãn dòng 2 (BOD/BOG/FFL...) tách rời đi theo nhãn tag GẦN NHẤT (trong 800 mm), không theo ống gần nhất
tagged = [h for h, d in D.items() if d["t"] in ("MText", "DBText") and tk and d.get("text") and h in cls and cls[h] != "BG"
          and any(rx.match(re.sub(r"\\[a-zA-Z][^;]*;", "", d["text"])) for rx, _ in tk)]
moved = 0
for h, d in D.items():
    if d["t"] in ("MText", "DBText") and d.get("text") and h in cls and h not in tagged:
        t = re.sub(r"\\[a-zA-Z][^;]*;", "", d["text"]).strip().upper()
        if re.match(r"\{?\s*(BOD|BOG|FFL)", t) and tagged:
            dd, th = min((bbox_dist(d["b"], D[x]["b"]), x) for x in tagged)
            if dd <= 800 and cls[th] != cls[h]: cls[h] = cls[th]; moved += 1
print("nhãn BOD/BOG chuyển theo nhãn tag gần nhất:", moved)
G = collections.defaultdict(list)
for h, s in cls.items(): G[s].append(h)
bgall = bg + G.pop("BG", [])
print("thống kê:", {k: len(v) for k, v in G.items()}, "nền:", len(bgall), "khung:", frame, "ghi chú:", notes, "tiêu đề:", title)
print("xa mọi ống (đưa vào nền):", collections.Counter((t, l) for _, t, l, _ in far_list).most_common(8))
json.dump(dict(groups=G, bg=bgall, frame=frame, notes=notes, title=title, cls=cls), open(a.out, "w"))
