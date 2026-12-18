"""Tiện ích chung cho các script bóc khối lượng ống gió (bridge AutoCAD của Dhcb-Tools).
Gốc repo lấy từ biến môi trường DHCB_REPO, mặc định suy ra từ vị trí file này (skills/<tên>/scripts/)."""
import os, sys, re, json, math, subprocess, csv
from pathlib import Path

REPO = os.environ.get("DHCB_REPO", str(Path(__file__).resolve().parents[3]))
sys.path.insert(0, os.path.join(REPO, "scripts"))

def agent():
    import dhcb_agent
    return dhcb_agent

def query(name, params=None, timeout=300):
    return agent().request("autocad", "POST", "/query", {"query": name, "params": params or {}}, timeout=timeout)

def active_dwg():
    r = query("drawing_info"); return r.get("filename") or r.get("originalFileName")

def need_dwg(expect_substr):
    f = active_dwg() or ""
    if expect_substr.lower() not in f.lower():
        sys.exit(f"Bản vẽ đang mở là '{f}', không chứa '{expect_substr}'. DỪNG, không ghi gì.")
    return f

def geometry(handles, chunk=400):
    out = {}
    for i in range(0, len(handles), chunk):
        r = query("entity_geometry", {"handles": handles[i:i + chunk]})
        for e in r["entities"]:
            out[e["handle"]] = e
    return out

def snapshot_handles():
    """handle -> [type, layer] của toàn bản vẽ (phân trang)."""
    out, off = {}, 0
    while True:
        r = query("entities", {"limit": 5000, "offset": off})
        for e in r["entities"]:
            out[e["handle"]] = [e["type"], e["layer"]]
        if not r.get("hasMore"): break
        off = r["nextOffset"]
    return out

def cli(tool, *args, config=None, config_file=None, apply=False, quiet=False):
    """Chạy một tool ghi: luôn dry-run; chỉ ghi thật khi apply=True. Trả (ok, text)."""
    base = [sys.executable, os.path.join(REPO, "scripts", "dhcb_agent.py"), "autocad", "exec", tool]
    if config_file: base += ["--config-file", config_file]
    if config is not None: base += ["--config", json.dumps(config, ensure_ascii=False)]
    base += list(args)
    p = subprocess.run(base + ["--dry-run"], capture_output=True, text=True, encoding="utf-8")
    txt = p.stdout + p.stderr
    tok = re.search(r"previewToken: ([0-9a-f]+)", txt); doc = re.search(r"documentId: ([0-9a-f]+)", txt)
    if not quiet: print(txt.strip().splitlines()[0][:150] if txt.strip() else "(không có đầu ra)")
    if not tok or "✗" in txt: return False, txt
    if not apply: return True, txt
    p2 = subprocess.run(base + ["--no-dry-run", "--document-id", doc.group(1), "--preview-token", tok.group(1)],
                        capture_output=True, text=True, encoding="utf-8")
    t2 = p2.stdout + p2.stderr
    if not quiet: print(t2.strip().splitlines()[0][:150])
    return ("✓" in t2 and "✗" not in t2), t2

def layer_export(path):
    ok, t = cli("LayerExport", config={"outputPath": path}, apply=True, quiet=True)
    return ok

def layer_unlock_restore(export_csv, unlock_csv, restore_csv):
    rows = list(csv.reader(open(export_csv, encoding="utf-8-sig"))); hdr = rows[0]
    iF, iL, iO = hdr.index("IsFrozen"), hdr.index("IsLocked"), hdr.index("IsOff")
    ch = [r for r in rows[1:] if "true" in (r[iF], r[iL], r[iO])]
    csv.writer(open(unlock_csv, "w", newline="", encoding="utf-8-sig")).writerows([hdr] + [r[:iF] + ["false"] * 3 for r in ch])
    csv.writer(open(restore_csv, "w", newline="", encoding="utf-8-sig")).writerows([hdr] + ch)
    return len(ch)

def layers_equal(a, b):
    ra = {r[0]: r for r in list(csv.reader(open(a, encoding="utf-8-sig")))[1:]}
    rb = {r[0]: r for r in list(csv.reader(open(b, encoding="utf-8-sig")))[1:]}
    return [k for k in set(ra) | set(rb) if ra.get(k) != rb.get(k)]

def bbox_dist(a, b):
    dx = max(a[0] - b[2], b[0] - a[2], 0); dy = max(a[1] - b[3], b[1] - a[3], 0); return math.hypot(dx, dy)
