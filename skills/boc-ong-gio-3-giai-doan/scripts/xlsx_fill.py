#!/usr/bin/env python
"""Tô xanh/vàng các ô trong Excel TẠI CHỖ (sửa trực tiếp OOXML, giữ định dạng, không đụng giá trị).
  xlsx_fill.py --xlsx F.xlsx --sheet "ỐNG GIÓ <TẦNG>" --status status.json --cols C,N [--only G|Y] [--apply]
status.json: {"res": {"<dòng>": "G"|"Y"}}. Không có --apply chỉ báo số ô sẽ tô. Với --apply: kiểm không có ~$ lock, tạo bản xuất tạm, so giá trị bằng openpyxl
(phải 0 khác biệt), rồi mới ghi đè file gốc. CHẠY backup.sh TRƯỚC."""
import argparse, json, os, re, shutil, zipfile, tempfile, openpyxl

ap = argparse.ArgumentParser(); ap.add_argument("--xlsx", required=True); ap.add_argument("--sheet", required=True); ap.add_argument("--status", required=True)
ap.add_argument("--cols", required=True); ap.add_argument("--only"); ap.add_argument("--apply", action="store_true"); a = ap.parse_args()
res = json.load(open(a.status))["res"]; cols = a.cols.split(",")
want = {f"{c}{r}": s for r, s in res.items() for c in cols if not a.only or s == a.only}
print("ô sẽ tô:", len(want), "(xanh", sum(v == "G" for v in want.values()), ", vàng", sum(v == "Y" for v in want.values()), ")")
if not a.apply: raise SystemExit("(chưa ghi: thêm --apply)")
d, f = os.path.split(os.path.abspath(a.xlsx))
if os.path.exists(os.path.join(d, "~$" + f)): raise SystemExit("File đang mở trong Excel (có ~$ lock): báo người dùng, không ghi.")
z = zipfile.ZipFile(a.xlsx)
wbx = z.read("xl/workbook.xml").decode("utf8"); rels = z.read("xl/_rels/workbook.xml.rels").decode("utf8")
rid = re.search(r'<sheet [^>]*name="%s"[^>]*r:id="(rId\d+)"' % re.escape(a.sheet), wbx).group(1)
t = re.search(r'<Relationship [^>]*Id="%s"[^>]*Target="([^"]+)"' % rid, rels) or re.search(r'<Relationship [^>]*Target="([^"]+)"[^>]*Id="%s"' % rid, rels)
path = "xl/" + t.group(1).lstrip("/").replace("xl/", "")
sheet = z.read(path).decode("utf8"); styles = z.read("xl/styles.xml").decode("utf8")
fm = re.search(r"<fills count=\"(\d+)\">(.*?)</fills>", styles, re.S); fills = re.findall(r"<fill>.*?</fill>", fm.group(2), re.S)
def fid(rgb, xml):
    global styles, fills
    for i, f in enumerate(fills):
        if rgb in f and "solid" in f: return i
    fills.append(xml); return len(fills) - 1
G = fid("FF92D050", '<fill><patternFill patternType="solid"><fgColor rgb="FF92D050"/><bgColor indexed="64"/></patternFill></fill>')
Y = fid("FFFFFF00", '<fill><patternFill patternType="solid"><fgColor rgb="FFFFFF00"/><bgColor indexed="64"/></patternFill></fill>')
styles = styles.replace(fm.group(0), f'<fills count="{len(fills)}">' + "".join(fills) + "</fills>", 1)
fillid = {"G": G, "Y": Y}
cx = re.search(r'<cellXfs count="(\d+)">(.*?)</cellXfs>', styles, re.S); xfs = re.findall(r"<xf\b[^>]*?/>|<xf\b[^>]*?>.*?</xf>", cx.group(2), re.S); assert len(xfs) == int(cx.group(1))
new, mp = [], {}
def clone(sid, col):
    k = (sid, col)
    if k in mp: return mp[k]
    x = xfs[sid]; head = re.match(r"<xf\b[^>]*?(/?)>", x).group(0)
    h = re.sub(r'\sfillId="\d+"', "", head); h = re.sub(r'\sapplyFill="\d+"', "", h); h = h.replace("<xf ", f'<xf fillId="{fillid[col]}" applyFill="1" ', 1)
    new.append(h + x[len(head):]); mp[k] = len(xfs) + len(new) - 1; return mp[k]
miss = []
for ref, col in want.items():
    m = re.search(r'<c r="%s"([^>]*?)(/?)>' % ref, sheet)
    if not m: miss.append(ref); continue
    at = m.group(1); sm = re.search(r'\ss="(\d+)"', at); sid = int(sm.group(1)) if sm else 0
    sheet = sheet[:m.start()] + f'<c r="{ref}"' + re.sub(r'\ss="\d+"', "", at) + f' s="{clone(sid, col)}"' + m.group(2) + ">" + sheet[m.end():]
print("ô không có trong sheet (ô trống chưa tồn tại):", len(miss), miss[:5])
styles = styles.replace(cx.group(0), f'<cellXfs count="{len(xfs) + len(new)}">' + cx.group(2) + "".join(new) + "</cellXfs>", 1)
tmp = os.path.join(tempfile.gettempdir(), "fill_" + f); zo = zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED)
for it in z.infolist():
    b = z.read(it.filename)
    if it.filename == path: b = sheet.encode("utf8")
    elif it.filename == "xl/styles.xml": b = styles.encode("utf8")
    zo.writestr(it, b)
zo.close(); z.close()
A = openpyxl.load_workbook(a.xlsx); B = openpyxl.load_workbook(tmp)
diff = sum(1 for ws in A.worksheets for row in ws.iter_rows() for c in row if c.value != B[ws.title][c.coordinate].value)
print("khác biệt giá trị:", diff)
if diff: raise SystemExit("Giá trị đổi - HUỶ, không ghi.")
shutil.copy2(tmp, a.xlsx); print("đã ghi", a.xlsx)
