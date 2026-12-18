"""Chụp {handle: [type, layer]} của toàn bản vẽ đang mở để diff trước/sau khi ghi.

    python snap_handles.py out.json
"""
import importlib.util
import json
import sys
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[3] / "scripts"
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location("kbv", SCRIPTS / "kiem-ban-ve.py")
kbv = importlib.util.module_from_spec(spec)
spec.loader.exec_module(kbv)
import dhcb_agent as agent  # noqa: E402

run = kbv.live_runner(agent)
ents = kbv.paged(run, "entities", "entities", {}, False)
json.dump({e["handle"]: [e["type"], e["layer"]] for e in ents}, open(sys.argv[1], "w", encoding="utf-8"), ensure_ascii=False)
print(len(ents))
