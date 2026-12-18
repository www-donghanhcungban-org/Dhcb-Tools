#!/usr/bin/env python
"""Lấy hình học các thực thể trong một khung mặt bằng.
  geo_dump.py --frame x0,y0,x1,y1 --out dump.json [--cache geo_all.json] [--skip-prefix XREF,BD1.6]
Kết quả: {handle: {t:type, l:layer, b:[x0,y0,x1,y1], + (nếu có) name,pos,rot,text,meas,p1,p2}}.
Chi tiết (khối, DIM, text) chỉ lấy cho thực thể thuộc khung. --cache: file handle->[type,layer,x0,y0,x1,y1] đã có (nhanh)."""
import argparse, json
from common import *
ap = argparse.ArgumentParser(); ap.add_argument("--frame", required=True); ap.add_argument("--out", required=True)
ap.add_argument("--cache"); ap.add_argument("--pad-top", type=float, default=3000); ap.add_argument("--skip-prefix", default="XREF,BD1.6"); a = ap.parse_args()
f = [float(v) for v in a.frame.split(",")]
cache = json.load(open(a.cache)) if a.cache else {}
snap = snapshot_handles()
need = [h for h in snap if h not in cache]
print("handle:", len(snap), "cần lấy hình học:", len(need))
g = geometry(need) if need else {}
for h, e in g.items():
    lo, hi = e.get("extentsMin"), e.get("extentsMax")
    if lo and hi: cache[h] = [e["type"], e["layer"], lo["x"], lo["y"], hi["x"], hi["y"]]
if a.cache: json.dump(cache, open(a.cache, "w"))
skip = tuple(a.skip_prefix.split(",")) if a.skip_prefix else ()
inside = {h: c for h, c in cache.items() if h in snap and f[0] <= (c[2] + c[4]) / 2 <= f[2] and f[1] <= (c[3] + c[5]) / 2 <= f[3] + a.pad_top}
want = [h for h, c in inside.items() if not c[1].startswith(skip) and (c[0] in ("BlockReference", "MText", "DBText", "MLeader", "Leader", "Line", "Polyline") or "Dimension" in c[0])]
det = geometry(want)
out = {}
for h, c in inside.items():
    d = {"t": c[0], "l": c[1], "b": c[2:]}
    e = det.get(h)
    if e:
        if e.get("blockName"): d["name"] = e["blockName"]; d["pos"] = [e["position"]["x"], e["position"]["y"]]; d["rot"] = e.get("rotationDeg", 0)
        if e.get("text") is not None: d["text"] = e["text"]
        if e.get("measurement") is not None: d["meas"] = e["measurement"]
        if e.get("xLine1Point"): d["p1"] = [e["xLine1Point"]["x"], e["xLine1Point"]["y"]]; d["p2"] = [e["xLine2Point"]["x"], e["xLine2Point"]["y"]]
        if e.get("start"): d["s"] = [e["start"]["x"], e["start"]["y"]]; d["e"] = [e["end"]["x"], e["end"]["y"]]; d["len"] = e.get("length")
    out[h] = d
json.dump(out, open(a.out, "w"), ensure_ascii=False); print("trong khung:", len(out), "->", a.out)
