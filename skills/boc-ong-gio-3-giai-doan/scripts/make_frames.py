#!/usr/bin/env python
"""Dựng khung theo hệ từ cls.json (classify_frames.py): chép nền + đối tượng của hệ + khung + tiêu đề.
  make_frames.py --cls cls.json --dump dump.json --config mf.json --work DIR --expect "TEN-FILE-DWG"        # chỉ lập ops, in kế hoạch
  make_frames.py ... --apply                                                                                  # ghi thật (mở khoá layer, chép, khôi phục, so layer trước/sau)
  make_frames.py --revert DIR/new_handles.json --work DIR --expect "..." --apply                              # hoàn tác (xoá đúng handle mới)
mf.json: {"offsets": {"SEAD":180000,"FAD":360000}, "names": {"FCU":"FCU (SAD+RAD)"}, "floor": 2,
          "title_text": "MẶT BẰNG ỐNG GIÓ {name} TẦNG {floor} – <KHU>", "title_layer": "0 GHI CHU KL", "title_width": 90000, "height": 700}
Không lưu DWG (DrawingSave do người gọi làm sau khi chạy backup.sh). Gặp E-PREVIEW-CHANGED thì tự thử lại 3 lần."""
import argparse, json, os, sys
from common import *

ap = argparse.ArgumentParser(); ap.add_argument("--cls"); ap.add_argument("--dump"); ap.add_argument("--config"); ap.add_argument("--work", required=True)
ap.add_argument("--expect", required=True); ap.add_argument("--apply", action="store_true"); ap.add_argument("--revert"); a = ap.parse_args()
os.makedirs(a.work, exist_ok=True); W = lambda n: os.path.join(a.work, n)
need_dwg(a.expect)

def run(tool, **kw):
    for _ in range(3):
        ok, t = cli(tool, apply=a.apply, **kw)
        if ok or "E-PREVIEW-CHANGED" not in t: return ok, t
    return ok, t

def with_unlock(fn):
    layer_export(W("layers_before.csv")); n = layer_unlock_restore(W("layers_before.csv"), W("unlock.csv"), W("restore.csv"))
    print("layer cần mở tạm:", n)
    if a.apply: cli("LayerImport", config={"inputPath": W("unlock.csv"), "createMissing": False}, apply=True)
    try: return fn()
    finally:
        if a.apply:
            cli("LayerImport", config={"inputPath": W("restore.csv"), "createMissing": False}, apply=True)
            layer_export(W("layers_after.csv")); diff = layers_equal(W("layers_before.csv"), W("layers_after.csv"))
            print("layer sau khôi phục:", "GIỐNG HỆT" if not diff else f"KHÁC {diff[:5]}")

if a.revert:
    hs = json.load(open(a.revert))
    with_unlock(lambda: run("EntityEdit", config={"operations": [{"op": "erase", "handles": hs}]}))
    sys.exit()

C = json.load(open(a.config)); X = json.load(open(a.cls)); D = json.load(open(a.dump))
tb = D[X["title"][0]]["b"]; tpos = [tb[0], tb[3]]
before = snapshot_handles() if a.apply else {}
def go():
    for s, dx in C["offsets"].items():
        hs = X["bg"] + X["groups"].get(s, []) + X["frame"]
        name = C.get("names", {}).get(s, s)
        txt = "{\\fArial|b0|i0|c0|p34;\\H%d;%s}" % (C.get("height", 700), C["title_text"].format(name=name, floor=C["floor"]))
        ops = [{"op": "copy", "handles": hs, "delta": [dx, 0]},
               {"op": "mtext", "position": [tpos[0] + dx, tpos[1]], "text": txt, "width": C.get("title_width", 90000), "layer": C.get("title_layer", "0 GHI CHU KL")}]
        json.dump({"operations": ops}, open(W(f"ops_{s}.json"), "w"), ensure_ascii=False)
        print(f"khung {s}: dx={dx}, {len(hs)} đối tượng chép")
        if a.apply:
            ok, t = run("EntityEdit", config_file=W(f"ops_{s}.json"))
            if not ok: print("LỖI khung", s, t[:200]); return
with_unlock(go) if a.apply else go()
if a.apply:
    after = snapshot_handles(); new = [h for h in after if h not in before]
    json.dump(new, open(W("new_handles.json"), "w")); print("đối tượng mới:", len(new), "->", W("new_handles.json"), "(dùng --revert để hoàn tác)")
else:
    print("(chưa ghi: thêm --apply)")
