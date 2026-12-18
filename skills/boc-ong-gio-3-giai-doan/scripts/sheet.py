#!/usr/bin/env python
"""Contact sheet để kiểm ảnh các khung cùng một cửa sổ (đọc từ DWG ĐÃ LƯU; lưu trước khi chạy).
  sheet.py --dwg file.dwg --window x0,y0,x1,y1 --frames gốc=0,SEAD=180000,FAD=360000 --out sheet.png [--w 1000] [--cols 2]
Mỗi ô là cùng cửa sổ dịch theo dx của khung. Ảnh đơn sắc; vòng đánh dấu nhận ra bằng tâm cửa sổ."""
import argparse, base64, sys, os, io
from common import REPO
sys.argv_backup = sys.argv
ap = argparse.ArgumentParser(); ap.add_argument("--dwg", required=True); ap.add_argument("--window", required=True)
ap.add_argument("--frames", required=True); ap.add_argument("--out", required=True); ap.add_argument("--w", type=int, default=1000); ap.add_argument("--cols", type=int, default=2)
a = ap.parse_args(); sys.argv = ["dhcb_mcp_server.py", "autocad"]
import dhcb_mcp_server as m
from PIL import Image, ImageDraw
win = [float(v) for v in a.window.split(",")]
fr = [(p.split("=")[0], float(p.split("=")[1])) for p in a.frames.split(",")]
reqs = [("snapshot", {"window": [win[0] + dx, win[1], win[2] + dx, win[3]], "imageWidth": a.w, "source": "plot"}) for _, dx in fr]
res = m._offline_batch(a.dwg, reqs); ims = []
for (name, dx), r in zip(fr, res):
    b64 = next((v for k, v in r.items() if k == "base64" and isinstance(v, str)), None)
    if not b64: print("lỗi ô", name, r.get("summary", "")[:120]); continue
    im = Image.open(io.BytesIO(base64.b64decode(b64))).convert("RGB"); ImageDraw.Draw(im).text((6, 6), name, fill="red"); ims.append(im)
w, h = ims[0].size; rows = (len(ims) + a.cols - 1) // a.cols
S = Image.new("RGB", (w * a.cols, h * rows), "white")
for i, im in enumerate(ims): S.paste(im, ((i % a.cols) * w, (i // a.cols) * h))
S.save(a.out); print("đã lưu", a.out, S.size)
