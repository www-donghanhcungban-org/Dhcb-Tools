#!/usr/bin/env python
"""Dựng tuyến ống từ bản vẽ đã phân loại.
  runs.py --mode lines  --dump dump.json --cls cls.json --out runs.json [--min-run 600]     # ống vẽ bằng cặp đường song song (kiểu Revit xuất DWG)
  runs.py --mode blocks --dump dump.json --cls cls.json --out runs.json --blocks "Ong gio nep C,Ong gio nep TDC"   # ống vẽ bằng block đốt
Tuyến = các đoạn thẳng cùng hệ, cùng tim, cùng bề rộng, nối tiếp (hở <=250 mm). Mỗi tuyến có: s (hệ), w (bề rộng), ang (độ, 0..180), p0,p1 (tim hai đầu), L,
và e0/e1 = danh sách (khoảng cách, tên block, hệ) của block trong 350 mm quanh hai đầu (để nhận đầu cuối: miệng gió, bịt đầu, ống mềm).
Bề rộng lấy từ khoảng cách hai đường (mode lines) hoặc cạnh ngắn của bbox block (mode blocks, gồm cả tai mặt bích: sai lệch tới ~+20 mm), chỉ để chọn cỡ giá."""
import argparse, json, math, collections, re
from common import bbox_dist

ap = argparse.ArgumentParser(); ap.add_argument("--mode", choices=["lines", "blocks"], required=True)
ap.add_argument("--dump", required=True); ap.add_argument("--cls", required=True); ap.add_argument("--out", required=True)
ap.add_argument("--min-run", type=float, default=600); ap.add_argument("--blocks", default="Ong gio nep C,Ong gio nep TDC")
ap.add_argument("--rigid-systems", default=""); ap.add_argument("--line-layers", default=r"^M-HVAC-DUCT-\d$|^0 (SEAD|FAD|TEAD|SAD|RAD|PAD)$"); a = ap.parse_args()
D = json.load(open(a.dump)); X = json.load(open(a.cls)); cls = X["cls"]
okS = set(a.rigid_systems.split(",")) if a.rigid_systems else None

def merge(items, gap=250, tol_off=14, tol_ang=0.8, tol_w=8):
    items.sort(key=lambda p: (p["s"], round(p["ang"]), p["w"])); used = [False] * len(items); runs = []
    for i, p in enumerate(items):
        if used[i]: continue
        u = (math.cos(math.radians(p["ang"])), math.sin(math.radians(p["ang"]))); n = (-u[1], u[0]); o = p["c0"]
        t = lambda q: (lambda c: (c[0] - o[0]) * u[0] + (c[1] - o[1]) * u[1])
        seg = [tuple(sorted([0, (p["c1"][0] - o[0]) * u[0] + (p["c1"][1] - o[1]) * u[1]]))]; used[i] = True; ch = True
        while ch:
            ch = False
            for j, q in enumerate(items):
                if used[j] or q["s"] != p["s"] or abs(q["w"] - p["w"]) > tol_w: continue
                da = abs(q["ang"] - p["ang"]); da = min(da, 180 - da)
                if da > tol_ang: continue
                if abs((q["c0"][0] - o[0]) * n[0] + (q["c0"][1] - o[1]) * n[1]) > tol_off: continue
                t0 = (q["c0"][0] - o[0]) * u[0] + (q["c0"][1] - o[1]) * u[1]; t1 = (q["c1"][0] - o[0]) * u[0] + (q["c1"][1] - o[1]) * u[1]
                lo_, hi_ = sorted([t0, t1]); lo = min(s[0] for s in seg); hi = max(s[1] for s in seg)
                if lo_ <= hi + gap and hi_ >= lo - gap: seg.append((lo_, hi_)); used[j] = True; ch = True
        lo = min(s[0] for s in seg); hi = max(s[1] for s in seg)
        runs.append(dict(s=p["s"], w=p["w"], ang=p["ang"], p0=(o[0] + u[0] * lo, o[1] + u[1] * lo), p1=(o[0] + u[0] * hi, o[1] + u[1] * hi), L=round(hi - lo)))
    return runs

items = []
if a.mode == "lines":
    L = [(h, cls[h], d) for h, d in D.items() if d["t"] == "Line" and re.search(a.line_layers, d["l"]) and h in cls and cls[h] != "BG" and d.get("len", 0) >= 350 and (not okS or cls[h] in okS)]
    L = [(h, s, d["s"], d["e"], math.degrees(math.atan2(d["e"][1] - d["s"][1], d["e"][0] - d["s"][0])) % 180, d["len"]) for h, s, d in L]
    for i in range(len(L)):
        h1, s1, a1, b1, g1, l1 = L[i]; u = ((b1[0] - a1[0]) / l1, (b1[1] - a1[1]) / l1); n = (-u[1], u[0])
        for j in range(i + 1, len(L)):
            h2, s2, a2, b2, g2, l2 = L[j]
            if s1 != s2: continue
            dg = abs(g1 - g2); dg = min(dg, 180 - dg)
            if dg > 0.6: continue
            d1 = (a2[0] - a1[0]) * n[0] + (a2[1] - a1[1]) * n[1]; d2 = (b2[0] - a1[0]) * n[0] + (b2[1] - a1[1]) * n[1]
            if abs(d1 - d2) > 8 or not (140 <= abs((d1 + d2) / 2) <= 1450): continue
            t2 = sorted([(a2[0] - a1[0]) * u[0] + (a2[1] - a1[1]) * u[1], (b2[0] - a1[0]) * u[0] + (b2[1] - a1[1]) * u[1]])
            lo = max(0, t2[0]); hi = min(l1, t2[1])
            if hi - lo < max(300, 0.6 * min(l1, l2)): continue
            off = (d1 + d2) / 4
            items.append(dict(s=s1, w=round(abs((d1 + d2) / 2)), ang=g1, c0=(a1[0] + u[0] * lo + n[0] * off, a1[1] + u[1] * lo + n[1] * off), c1=(a1[0] + u[0] * hi + n[0] * off, a1[1] + u[1] * hi + n[1] * off)))
    items = [p for p in items if math.hypot(p["c1"][0] - p["c0"][0], p["c1"][1] - p["c0"][1]) >= 250]
else:
    names = set(a.blocks.split(","))
    for h, d in D.items():
        if d["t"] == "BlockReference" and d.get("name") in names and h in cls and cls[h] != "BG":
            b = d["b"]; dx, dy = b[2] - b[0], b[3] - b[1]
            if max(dx, dy) < 300 or max(dx, dy) < 1.0 * min(dx, dy): continue
            if dx >= dy: items.append(dict(s=cls[h], w=round(dy), ang=0.0, c0=(b[0], (b[1] + b[3]) / 2), c1=(b[2], (b[1] + b[3]) / 2)))
            else: items.append(dict(s=cls[h], w=round(dx), ang=90.0, c0=((b[0] + b[2]) / 2, b[1]), c1=((b[0] + b[2]) / 2, b[3])))
runs = [r for r in merge(items) if r["L"] >= a.min_run]
blks = [(d.get("name", "")[:40], cls.get(h, "?"), d["b"]) for h, d in D.items() if d["t"] == "BlockReference" and d.get("name") not in (a.blocks.split(",") if a.mode == "blocks" else [])]
def near(pt, R=350):
    out = []
    for nm, s, b in blks:
        dd = bbox_dist((pt[0], pt[1], pt[0], pt[1]), b)
        if dd <= R: out.append((round(dd), nm, s))
    return sorted(out)[:4]
for k, r in enumerate(runs): r["id"] = k; r["e0"] = near(r["p0"]); r["e1"] = near(r["p1"])
json.dump(runs, open(a.out, "w")); print("tuyến:", len(runs), dict(collections.Counter(r["s"] for r in runs)), "->", a.out)
