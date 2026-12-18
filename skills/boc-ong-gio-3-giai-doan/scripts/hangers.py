#!/usr/bin/env python
"""Lập (và tuỳ chọn ghi) giá đỡ theo lưới 1700 mm từ đầu cuối.
  hangers.py --runs runs.json --cfg hg.json --work DIR --expect "..." [--apply] [--green-runs 68,79]
hg.json: {"offsets": {"SEAD":180000,"FAD":360000,"FCU":540000},      # dx của khung hệ (khung gốc dx=0)
          "block_template": "3F_T_Hanger_REC_V-Steel - Standard-%s-HỆ THỐNG ... HÀNH LANG",
          "block_by_width": {"250":"V115","300":"12172944",...},    # cỡ giá (bề rộng giá) -> mã block
          "width_add": 100, "pitch": 1700, "min_len": 1100,
          "terminal_names": ["Cap_End","$GV","SAG","Flexible","Mieng gio","louver","CANVAS"],
          "support_names": ["2F_DSupport","2F_SP"], "support_layers": ["0 SUPPORT"], "y_band": [y0,y1],   # giá Revit sẵn có (lấy từ bản vẽ)
          "systems": ["SEAD","FCU"], "skip_run_ids": [], "anchor_end": {"69": 0}, "terminal_ends": [[32, 0]], "layer": "M-EQPM", "link_dist": 650}
Quy tắc: giá đầu tiên đúng đầu cuối, rồi mỗi 1700 mm; tâm = tim ống; xoay = góc tuyến + 90; cỡ giá = bề rộng ống + width_add (chọn cỡ gần nhất).
Đầu cuối RÕ (KHÔNG dùng "Dau Cat": đó là đầu cắt chờ tại MFD/cửa = đầu nguồn) = đầu có block thuộc terminal_names trong 60 mm; tuyến khác neo ở đầu gần đầu cuối nhất theo đồ thị nối đầu-đầu (<=650 mm) và LUÔN tô vàng.
Khung gốc: giữ giá Revit, chỉ thêm chỗ chưa có giá (<=250 mm theo trục). Khung hệ: xoá giá Revit trên tuyến rồi đặt đủ lưới.
Vòng đánh dấu bán kính 450: xanh chỉ cho tuyến trong --green-runs (đã xem ảnh phóng) và đầu cuối rõ; còn lại vàng."""
import argparse, json, math, os, collections, heapq
from common import *

ap = argparse.ArgumentParser(); ap.add_argument("--runs", required=True); ap.add_argument("--cfg", required=True); ap.add_argument("--work", required=True)
ap.add_argument("--expect", required=True); ap.add_argument("--apply", action="store_true"); ap.add_argument("--green-runs", default=""); a = ap.parse_args()
os.makedirs(a.work, exist_ok=True); W = lambda n: os.path.join(a.work, n)
R = json.load(open(a.runs)); C = json.load(open(a.cfg)); need_dwg(a.expect)
pitch = C.get("pitch", 1700); green = {int(x) for x in a.green_runs.split(",") if x}
BW = {int(k): v for k, v in C["block_by_width"].items()}; TN = C.get("terminal_names", []); OFF = C["offsets"]
def isterm(e): return any(any(t in nm for t in TN) and d <= 60 for d, nm, s in e)
# giá Revit có sẵn: mọi khung
band = C.get("y_band", [-1e18, 1e18]); sn = C.get("support_names", []) + ["Hanger"]   # giá do script đã đặt cũng tính là giá có sẵn (chạy lại không đặt trùng)
SN = snapshot_handles()
bl = [h for h, v in SN.items() if v[0] == "BlockReference" and (not C.get("support_layers") or v[1] in C["support_layers"] or v[1] == C.get("layer", "M-EQPM"))]
circ_old = []
for h, e in geometry([h for h, v in SN.items() if v[0] == "Circle" and v[1].startswith("KL-KIEM")]).items():
    lo, hi = e["extentsMin"], e["extentsMax"]; circ_old.append(((lo["x"] + hi["x"]) / 2, (lo["y"] + hi["y"]) / 2))
sup = []
for h, e in geometry(bl).items():
    if any(n in (e.get("blockName") or "") for n in sn) and band[0] <= e["position"]["y"] <= band[1]: sup.append((h, e["position"]["x"], e["position"]["y"]))
print("giá Revit sẵn có:", len(sup))
# đồ thị nối đầu-đầu để tìm đường tới đầu cuối rõ
LINK = C.get("link_dist", 650)  # khoảng nối đầu-đầu tối đa; co/giảm/tê rộng cần ~1100
nodes = [(r["id"], k, r["p0"] if k == 0 else r["p1"]) for r in R for k in (0, 1)]; adj = collections.defaultdict(list)
for a1, k1, p1 in nodes:
    for b1, k2, p2 in nodes:
        if a1 != b1 and math.hypot(p1[0] - p2[0], p1[1] - p2[1]) <= LINK: adj[(a1, k1)].append(((b1, k2), math.hypot(p1[0] - p2[0], p1[1] - p2[1])))
for r in R: adj[(r["id"], 0)].append(((r["id"], 1), r["L"])); adj[(r["id"], 1)].append(((r["id"], 0), r["L"]))
dist = {}; pq = []
for r in R:
    for k in (0, 1):
        if isterm(r["e0"] if k == 0 else r["e1"]): dist[(r["id"], k)] = 0; heapq.heappush(pq, (0, (r["id"], k)))
for rid, k in C.get("terminal_ends", []):   # đầu hở chỉ định tay làm đầu cuối (không tính là RÕ -> vòng vàng)
    dist[(rid, k)] = 0; heapq.heappush(pq, (0, (rid, k)))
while pq:
    d, n = heapq.heappop(pq)
    if d > dist.get(n, 1e18): continue
    for m, w in adj[n]:
        if d + w < dist.get(m, 1e18): dist[m] = d + w; heapq.heappush(pq, (d + w, m))
ins = collections.defaultdict(list); erase = []; circ = []; rep = []
for r in R:
    if r["s"] not in C.get("systems", [r["s"]]) or r["L"] < C.get("min_len", 1100) or r["id"] in C.get("skip_run_ids", []): continue
    d0, d1 = dist.get((r["id"], 0), 1e18), dist.get((r["id"], 1), 1e18)
    forced = C.get("anchor_end", {}).get(str(r["id"]))   # chỉ định tay đầu neo (đầu hở không có hàng xóm) cho tuyến không nối được tới đầu cuối rõ
    if d0 >= 1e17 and d1 >= 1e17 and forced is None: rep.append((r["id"], "không nối được tới đầu cuối")); continue
    end = forced if forced is not None else (0 if d0 <= d1 else 1); clear = isterm(r["e0"] if end == 0 else r["e1"])
    ang = math.radians(r["ang"]); u = (math.cos(ang), math.sin(ang)); n = (-u[1], u[0])
    pe = r["p0"] if end == 0 else r["p1"]; po = r["p1"] if end == 0 else r["p0"]
    sg = 1 if (po[0] - pe[0]) * u[0] + (po[1] - pe[1]) * u[1] > 0 else -1
    wb = r["w"] + C.get("width_add", 100); key = min(BW, key=lambda k: abs(k - wb)); exact = abs(key - wb) <= 45
    grid = [pitch * k for k in range(int(r["L"] // pitch) + 1)]
    for dx in (0, OFF.get(r["s"], 0)):
        if dx == 0 and r["s"] in OFF and OFF[r["s"]] == 0: continue
        o = (pe[0] + dx, pe[1]); ex = []
        for h, x, y in sup:
            t = ((x - o[0]) * u[0] + (y - o[1]) * u[1]) * sg; off = (x - o[0]) * n[0] + (y - o[1]) * n[1]
            if -300 <= t <= r["L"] + 300 and abs(off) < r["w"] / 2 + 250: ex.append((t, h))
        for s in grid:
            if dx == 0 and any(abs(t - s) <= 250 for t, h in ex): continue
            pos = (o[0] + sg * s * u[0], o[1] + sg * s * u[1])
            ins[BW[key]].append({"position": [round(pos[0], 2), round(pos[1], 2)], "rotation": round((r["ang"] + 90) % 360, 3), "layer": C.get("layer", "M-EQPM")})
            if not any(abs(pos[0] - cx) < 100 and abs(pos[1] - cy) < 100 for cx, cy in circ_old): circ.append((pos, clear and exact and r["id"] in green))
        if dx: erase += [h for t, h in ex]
    rep.append((r["id"], r["s"], r["w"], r["L"], "đầu", end, "RÕ" if clear else "theo đường nối", len(grid), "cỡ chuẩn" if exact else "cỡ gần đúng"))
for x in rep: print(x)
keys = list(ins); print("giá mới:", {k: len(v) for k, v in ins.items()}, "xoá giá Revit ở khung hệ:", len(set(erase)), "vòng xanh:", sum(g for _, g in circ), "vàng:", sum(not g for _, g in circ))
for i, b in enumerate(keys): json.dump(dict(blockName=C["block_template"] % b, insertions=ins[b]), open(W(f"bi_{i}.json"), "w"), ensure_ascii=False)
ops = ([{"op": "erase", "handles": sorted(set(erase))}] if erase else []) + [{"op": "circle", "center": [round(p[0], 2), round(p[1], 2)], "radius": 450, "layer": "KL-KIEM-XANH" if g else "KL-KIEM-VANG", "color": 3 if g else 2} for p, g in circ]
json.dump({"operations": ops}, open(W("ops.json"), "w"))
if a.apply:
    layer_export(W("layers_before.csv")); layer_unlock_restore(W("layers_before.csv"), W("unlock.csv"), W("restore.csv"))
    cli("LayerImport", config={"inputPath": W("unlock.csv"), "createMissing": False}, apply=True)
    try:
        cli("EntityEdit", config_file=W("ops.json"), apply=True)
        for i in range(len(keys)): cli("BlockInsert", config_file=W(f"bi_{i}.json"), apply=True)
    finally:
        cli("LayerImport", config={"inputPath": W("restore.csv"), "createMissing": False}, apply=True)
        layer_export(W("layers_after.csv")); d = layers_equal(W("layers_before.csv"), W("layers_after.csv")); print("layer sau khôi phục:", "GIỐNG HỆT" if not d else d[:5])
else: print("(chưa ghi: thêm --apply; nhớ backup.sh trước khi DrawingSave)")
