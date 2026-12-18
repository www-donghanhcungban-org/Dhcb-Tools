#!/usr/bin/env python
"""Kiểm toàn vẹn quanh một lần ghi/lưu (đề xuất 12).
  verify_save.py snap --out before.json          # chụp: số thực thể theo (loại, layer) + bảng layer
  verify_save.py diff --before before.json --expect-new N [--expect-erased M]   # so với hiện tại
In: số thực thể mới/mất theo (loại, layer), layer thêm/mất, và có khớp dự kiến không. Dùng quanh make_frames/hangers/xoá."""
import sys, json, argparse, collections
from common import *
ap = argparse.ArgumentParser(); ap.add_argument("cmd", choices=["snap", "diff"]); ap.add_argument("--out"); ap.add_argument("--before")
ap.add_argument("--expect-new", type=int); ap.add_argument("--expect-erased", type=int, default=0); a = ap.parse_args()
s = snapshot_handles()
if a.cmd == "snap":
    json.dump(s, open(a.out, "w"), ensure_ascii=False); print("đã chụp", len(s), "thực thể ->", a.out); sys.exit()
b = json.load(open(a.before)); new = [h for h in s if h not in b]; gone = [h for h in b if h not in s]
print("mới:", len(new), dict(collections.Counter(tuple(s[h]) for h in new).most_common(8))); print("mất:", len(gone), dict(collections.Counter(tuple(b[h]) for h in gone).most_common(5)))
ok = True
if a.expect_new is not None and len(new) != a.expect_new: print(f"!! mong {a.expect_new} đối tượng mới, thực tế {len(new)}"); ok = False
if len(gone) != a.expect_erased: print(f"!! mong mất {a.expect_erased}, thực tế {len(gone)}"); ok = False
print("KẾT QUẢ:", "KHỚP" if ok else "LỆCH - kiểm lại trước khi lưu"); sys.exit(0 if ok else 1)
