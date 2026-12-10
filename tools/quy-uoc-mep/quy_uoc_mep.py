"""Quy ước MEP: bản chung (trong repo) + phần riêng của từng dự án (ngoài repo).

    python quy_uoc_mep.py tao --ma AVIO-TB --dich D:\\DuAn\\AVIO-TB [--che-do ke-thua|sao-chep]
    python quy_uoc_mep.py gop --du-an D:\\DuAn\\AVIO-TB\\du-an.json     # in quy tắc nhận diện sau khi gộp
    python quy_uoc_mep.py kiem [--du-an D:\\DuAn\\AVIO-TB\\du-an.json]  # kiểm tên hệ, tên layer, khóa lạ

Không cần AutoCAD; chỉ dùng thư viện chuẩn (Python >= 3.9). Giải thích ở README.md cùng thư mục.
"""
import argparse
import copy
import datetime
import hashlib
import json
import os
import re
import shutil
import sys

GOC = os.path.dirname(os.path.abspath(__file__))
CHUNG = os.path.join(GOC, "chung")
QUY_TAC_CHUNG = os.path.join(os.path.dirname(GOC), "kho-block-mep", "quy-tac.json")
MAU = os.path.join(GOC, "mau")
THU_VIEN = os.path.join(CHUNG, "thu-vien-hvac.json")
FILE_CHUNG = ("QUY-UOC.md", "he-thong.json", "loai-phu-kien.json")
KHOA_DU_AN = {"_ghi_chu", "ma_du_an", "ten", "ke_thua", "he_thong_dung", "cao_do_tang",
              "quy_uoc_rieng", "ghi_de"}
KHOA_GHI_DE = {"quy_tac", "he_thong", "loai"}


def doc_json(path):
    with open(path, encoding="utf8") as f:
        return json.load(f)


def ghi_json(path, data):
    with open(path, "w", encoding="utf8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def gop(goc, ghi_de):
    """Trộn `ghi_de` lên bản sao của `goc`.

    - dict: trộn sâu.
    - khóa "+x" với danh sách: nối thêm vào `x` (bỏ trùng).
    - khóa "-x" với danh sách: bỏ các phần tử/khóa đó khỏi `x` (x là danh sách hoặc dict).
    - còn lại: giá trị mới thay giá trị cũ.
    """
    kq = copy.deepcopy(goc)
    for k, v in ghi_de.items():
        if k.startswith("_"):
            continue
        if k.startswith("+") and isinstance(v, list):
            cu = kq.setdefault(k[1:], [])
            kq[k[1:]] = cu + [x for x in v if x not in cu]
        elif k.startswith("-") and isinstance(v, list):
            cu = kq.get(k[1:])
            if isinstance(cu, list):
                kq[k[1:]] = [x for x in cu if x not in v]
            elif isinstance(cu, dict):
                kq[k[1:]] = {a: b for a, b in cu.items() if a not in v}
        elif isinstance(v, dict) and isinstance(kq.get(k), dict):
            kq[k] = gop(kq[k], v)
        else:
            kq[k] = copy.deepcopy(v)
    return kq


def phien_ban(thu_muc, quy_tac):
    """Mã ngắn của nội dung bản chung, để biết dự án đang theo phiên bản nào."""
    h = hashlib.sha256()
    for ten in FILE_CHUNG:
        with open(os.path.join(thu_muc, ten), "rb") as f:
            h.update(f.read().replace(b"\r\n", b"\n"))
    with open(quy_tac, "rb") as f:
        h.update(f.read().replace(b"\r\n", b"\n"))
    return h.hexdigest()[:12]


def bo_chung(du_an=None, du_an_path=None):
    """Đường dẫn các file chung mà dự án đang dùng. Mặc định là bản trong repo."""
    thu_muc, quy_tac = CHUNG, QUY_TAC_CHUNG
    if du_an:
        p = (du_an.get("ke_thua") or {}).get("chung")
        if p and du_an_path and not os.path.isabs(p):
            p = os.path.join(os.path.dirname(os.path.abspath(du_an_path)), p)
        if p and os.path.isdir(p):
            thu_muc = p
            snap = os.path.join(p, "quy-tac.json")
            quy_tac = snap if os.path.isfile(snap) else QUY_TAC_CHUNG
    return {"thu_muc": thu_muc, "quy_tac": quy_tac,
            "he_thong": os.path.join(thu_muc, "he-thong.json"),
            "loai": os.path.join(thu_muc, "loai-phu-kien.json")}


def tai_du_an(path):
    du_an = doc_json(path)
    return du_an, bo_chung(du_an, path)


def gop_quy_tac(du_an_path=None):
    """Quy tắc nhận diện đã gộp: bản chung + ghi đè của dự án (nếu có)."""
    if not du_an_path:
        return doc_json(QUY_TAC_CHUNG)
    du_an, chung = tai_du_an(du_an_path)
    return gop(doc_json(chung["quy_tac"]), (du_an.get("ghi_de") or {}).get("quy_tac") or {})


def ten_layer_hop_le(ten, ma_he):
    """Tên layer/block theo quy ước: Hệ-PK-Loại[-Cỡ] hoặc Hệ-ONG-Cỡ."""
    he = "|".join(sorted(ma_he))
    m = re.match(r"^(%s)-(PK|ONG)((?:-[A-Za-z0-9.]+)+)$" % he, ten)
    if not m:
        return False
    return not (m.group(2) == "ONG" and m.group(3).count("-") != 1)


def goi_y_ten(ten, thu_vien=None):
    """Gợi ý loại cho một tên block lạ, theo thư viện từ vựng (thu-vien-hvac.json).

    Trả về dòng từ vựng đầu tiên khớp (dict có he, loai, nhom, mo_ta, ghi_chu) hoặc None.
    Đây chỉ là gợi ý theo tên; cỡ và góc vẫn phải đọc từ hình học.
    """
    tv = thu_vien if thu_vien is not None else doc_json(THU_VIEN)
    for r in tv["ten_block"]:
        if re.search(r["mau"], ten, re.IGNORECASE):
            return r
    return None


def kiem(du_an_path=None):
    """Danh sách lỗi/cảnh báo (rỗng là sạch)."""
    loi = []
    du_an, chung = (tai_du_an(du_an_path) if du_an_path else ({}, bo_chung()))
    he = doc_json(chung["he_thong"])["he_thong"]
    loai = doc_json(chung["loai"])["loai"]
    for ma, v in he.items():
        if not re.match(r"^[A-Z]{2}$", ma):
            loi.append("hệ '%s' phải là 2 chữ HOA" % ma)
        if v.get("trang_thai") not in ("dang-dung", "du-phong"):
            loi.append("hệ %s: trang_thai phải là dang-dung hoặc du-phong" % ma)
    for ma, v in loai.items():
        if not re.match(r"^[A-Z0-9]+(-[A-Z0-9]+)*$", ma):
            loi.append("loại '%s' sai mẫu tên" % ma)
        if not v.get("ten") or not v.get("dvt"):
            loi.append("loại %s thiếu ten hoặc dvt" % ma)
    if os.path.isfile(THU_VIEN):
        for i, r in enumerate(doc_json(THU_VIEN)["ten_block"]):
            try:
                re.compile(r["mau"])
            except re.error:
                loi.append("thu-vien-hvac: dòng %d có regex hỏng: %s" % (i + 1, r["mau"]))
            if r.get("loai") and r["loai"] not in loai:
                loi.append("thu-vien-hvac: loại '%s' không có trong loai-phu-kien.json" % r["loai"])
            if r.get("he") and r["he"] not in he:
                loi.append("thu-vien-hvac: hệ '%s' không có trong he-thong.json" % r["he"])
    # Mọi layer trong danh mục kho phải theo quy ước và dùng hệ có thật.
    dm = os.path.join(os.path.dirname(GOC), "kho-block-mep", "danh-muc.json")
    if os.path.isfile(dm):
        for r in doc_json(dm)["danh_muc"]:
            if not ten_layer_hop_le(r["ma"], he):
                loi.append("danh mục: '%s' không theo quy ước tên" % r["ma"])
    if du_an_path:
        for k in du_an:
            if k not in KHOA_DU_AN:
                loi.append("du-an.json: khóa lạ '%s'" % k)
        for k in ("ma_du_an", "ke_thua"):
            if not du_an.get(k):
                loi.append("du-an.json: thiếu '%s'" % k)
        for ma in du_an.get("he_thong_dung") or []:
            if ma not in he:
                loi.append("du-an.json: hệ '%s' không có trong he-thong.json" % ma)
        gd = du_an.get("ghi_de") or {}
        for k in gd:
            if k not in KHOA_GHI_DE and not k.startswith("_"):
                loi.append("ghi_de: khóa lạ '%s'" % k)
        qt = (gd.get("quy_tac") or {})
        for ten in (qt.get("theo_ten") or {}).values():
            if not ten_layer_hop_le(ten, he):
                loi.append("ghi_de.quy_tac.theo_ten: '%s' không theo quy ước tên" % ten)
        p = (du_an.get("ke_thua") or {}).get("chung")
        if p and not os.path.isdir(p if os.path.isabs(p) else os.path.join(
                os.path.dirname(os.path.abspath(du_an_path)), p)):
            loi.append("ke_thua.chung: không thấy thư mục '%s' (đang dùng bản trong repo)" % p)
    return loi


def trong_repo(duong_dan):
    """Thư mục có nằm trong một kho git không (dữ liệu dự án thật không được để ở đó)."""
    p = os.path.abspath(duong_dan)
    while True:
        if os.path.exists(os.path.join(p, ".git")):
            return True
        cha = os.path.dirname(p)
        if cha == p:
            return False
        p = cha


def tao_du_an(ma, dich, che_do="ke-thua", cho_phep_trong_repo=False, ten=None, hom_nay=None):
    """Tạo thư mục quy ước riêng cho dự án. Trả về danh sách file đã ghi."""
    if che_do not in ("ke-thua", "sao-chep"):
        raise ValueError("che_do phải là ke-thua hoặc sao-chep")
    if not re.match(r"^[A-Za-z0-9][A-Za-z0-9_-]*$", ma):
        raise ValueError("mã dự án chỉ gồm chữ, số, '-' và '_'")
    if trong_repo(dich) and not cho_phep_trong_repo:
        raise ValueError("'%s' nằm trong một kho git; dữ liệu dự án thật phải để ngoài repo "
                         "(thêm --cho-phep-trong-repo nếu đây chỉ là dự án mẫu)" % dich)
    dich = os.path.abspath(dich)
    f_du_an = os.path.join(dich, "du-an.json")
    if os.path.exists(f_du_an):
        raise ValueError("đã có %s, không ghi đè" % f_du_an)
    os.makedirs(dich, exist_ok=True)
    da = doc_json(os.path.join(MAU, "du-an.sample.json"))
    da["ma_du_an"] = ma
    da["ten"] = ten or ma
    ngay = (hom_nay or datetime.date.today()).isoformat()
    da["ke_thua"] = {"che_do": che_do, "chung": CHUNG, "phien_ban": phien_ban(CHUNG, QUY_TAC_CHUNG), "ngay": ngay}
    da.pop("_ghi_chu", None)
    ghi = []
    if che_do == "sao-chep":
        snap = os.path.join(dich, "quy-uoc-chung-%s" % da["ke_thua"]["phien_ban"])
        os.makedirs(snap, exist_ok=True)
        for ten_f in FILE_CHUNG:
            shutil.copyfile(os.path.join(CHUNG, ten_f), os.path.join(snap, ten_f))
        shutil.copyfile(QUY_TAC_CHUNG, os.path.join(snap, "quy-tac.json"))
        da["ke_thua"]["chung"] = os.path.basename(snap)
        ghi.append(snap)
    ghi_json(f_du_an, da)
    ghi.append(f_du_an)
    with open(os.path.join(MAU, "DU-AN.sample.md"), encoding="utf8") as f:
        md = f.read().replace("{{MA}}", ma).replace("{{TEN}}", ten or ma).replace("{{NGAY}}", ngay)
    f_md = os.path.join(dich, "%s.md" % ma)
    with open(f_md, "w", encoding="utf8") as f:
        f.write(md)
    ghi.append(f_md)
    return ghi


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = ap.add_subparsers(dest="lenh", required=True)
    t = sub.add_parser("tao", help="tạo quy ước riêng cho dự án mới")
    t.add_argument("--ma", required=True)
    t.add_argument("--dich", required=True, help="thư mục dự án (ngoài repo)")
    t.add_argument("--ten")
    t.add_argument("--che-do", default="ke-thua", choices=("ke-thua", "sao-chep"))
    t.add_argument("--cho-phep-trong-repo", action="store_true")
    g = sub.add_parser("gop", help="in quy tắc nhận diện sau khi gộp chung + riêng")
    g.add_argument("--du-an")
    k = sub.add_parser("kiem", help="kiểm tên hệ, tên layer và du-an.json")
    k.add_argument("--du-an")
    a = ap.parse_args(argv)
    if a.lenh == "tao":
        try:
            for p in tao_du_an(a.ma, a.dich, a.che_do, a.cho_phep_trong_repo, a.ten):
                print("đã tạo:", p)
        except ValueError as e:
            print("Lỗi:", e, file=sys.stderr)
            return 2
        return 0
    if a.lenh == "gop":
        print(json.dumps(gop_quy_tac(a.du_an), ensure_ascii=False, indent=2))
        return 0
    loi = kiem(a.du_an)
    for x in loi:
        print("-", x)
    print("Sạch." if not loi else "%d vấn đề." % len(loi))
    return 1 if loi else 0


if __name__ == "__main__":
    sys.exit(main())
