"""Kiểm tra tools/quy-uoc-mep/quy_uoc_mep.py: gộp quy tắc chung + riêng, kiểm tên, tạo dự án."""
import contextlib
import datetime
import io
import json
import os
import sys
import tempfile
import unittest

GOC = os.path.join(os.path.dirname(__file__), "..", "..", "tools", "quy-uoc-mep")
sys.path.insert(0, os.path.abspath(GOC))
import quy_uoc_mep as q  # noqa: E402


class GopTests(unittest.TestCase):
    def test_tron_sau_va_khong_sua_goc(self):
        goc = {"a": {"x": 1, "y": 2}, "l": [1, 2]}
        kq = q.gop(goc, {"a": {"y": 3}, "_bo": 1})
        self.assertEqual(kq, {"a": {"x": 1, "y": 3}, "l": [1, 2]})
        self.assertEqual(goc["a"]["y"], 2)

    def test_them_va_bo(self):
        goc = {"l": [1, 2], "d": {"a": 1, "b": 2}}
        kq = q.gop(goc, {"+l": [2, 3], "-d": ["a"]})
        self.assertEqual(kq, {"l": [1, 2, 3], "d": {"b": 2}})
        kq = q.gop(goc, {"-l": [1], "+moi": ["x"]})
        self.assertEqual(kq["l"], [2])
        self.assertEqual(kq["moi"], ["x"])

    def test_bo_khoa_khong_ton_tai_khong_loi(self):
        self.assertEqual(q.gop({"a": 1}, {"-khong_co": ["x"]}), {"a": 1})


class TenLayerTests(unittest.TestCase):
    HE = {"OG", "NN", "OD"}

    def test_hop_le(self):
        for ten in ("OG-PK-CO90-W400", "NN-PK-CO45-D21", "OG-ONG-W800", "OD-ONG-D15.9",
                    "OG-PK-GIATREO", "OG-PK-MIENGGIO-SAG1200x150", "OG-PK-GIAM-W200-W150"):
            self.assertTrue(q.ten_layer_hop_le(ten, self.HE), ten)

    def test_khong_hop_le(self):
        for ten in ("XX-PK-CO90-W400", "OG-PK", "OG-ONG", "OG-ONG-W800-W200", "og-pk-co90", "OG-PK-CO90-D?"):
            self.assertFalse(q.ten_layer_hop_le(ten, self.HE), ten)


class KiemTests(unittest.TestCase):
    def test_ban_chung_sach(self):
        self.assertEqual(q.kiem(), [])

    def test_du_an_loi(self):
        with tempfile.TemporaryDirectory() as t:
            f = os.path.join(t, "du-an.json")
            with open(f, "w", encoding="utf8") as h:
                json.dump({"ma_du_an": "X", "ke_thua": {"chung": os.path.join(t, "khong-co")},
                           "he_thong_dung": ["ZZ"], "la": 1,
                           "ghi_de": {"quy_tac": {"theo_ten": {"BLOCK": "SAI-TEN"}}, "xxx": {}}}, h)
            loi = "\n".join(q.kiem(f))
        for mau in ("khóa lạ 'la'", "hệ 'ZZ'", "SAI-TEN", "ghi_de: khóa lạ 'xxx'", "ke_thua.chung"):
            self.assertIn(mau, loi)

    def test_thieu_khoa_bat_buoc(self):
        with tempfile.TemporaryDirectory() as t:
            f = os.path.join(t, "du-an.json")
            with open(f, "w", encoding="utf8") as h:
                json.dump({}, h)
            loi = "\n".join(q.kiem(f))
        self.assertIn("thiếu 'ma_du_an'", loi)
        self.assertIn("thiếu 'ke_thua'", loi)


class TaoDuAnTests(unittest.TestCase):
    NGAY = datetime.date(2026, 12, 10)

    def _tao(self, che_do):
        t = tempfile.TemporaryDirectory()
        self.addCleanup(t.cleanup)
        dich = os.path.join(t.name, "duan")
        q.tao_du_an("DA-1", dich, che_do, cho_phep_trong_repo=True, ten="Dự án 1", hom_nay=self.NGAY)
        return dich

    def test_ke_thua(self):
        dich = self._tao("ke-thua")
        da = q.doc_json(os.path.join(dich, "du-an.json"))
        self.assertEqual(da["ma_du_an"], "DA-1")
        self.assertEqual(da["ke_thua"]["che_do"], "ke-thua")
        self.assertEqual(da["ke_thua"]["ngay"], "2026-12-10")
        self.assertEqual(da["ke_thua"]["phien_ban"], q.phien_ban(q.CHUNG, q.QUY_TAC_CHUNG))
        with open(os.path.join(dich, "DA-1.md"), encoding="utf8") as f:
            md = f.read()
        self.assertIn("Dự án 1 (DA-1)", md)
        self.assertNotIn("{{", md)
        self.assertEqual(q.kiem(os.path.join(dich, "du-an.json")), [])

    def test_sao_chep_dung_ban_chup(self):
        dich = self._tao("sao-chep")
        f = os.path.join(dich, "du-an.json")
        da = q.doc_json(f)
        snap = os.path.join(dich, da["ke_thua"]["chung"])
        for ten in list(q.FILE_CHUNG) + ["quy-tac.json"]:
            self.assertTrue(os.path.isfile(os.path.join(snap, ten)), ten)
        # Sửa bản chụp: dự án phải đọc bản chụp, không đọc bản trong repo.
        qt = q.doc_json(os.path.join(snap, "quy-tac.json"))
        qt["bo_qua"] = ["CHI-CO-TRONG-BAN-CHUP"]
        q.ghi_json(os.path.join(snap, "quy-tac.json"), qt)
        self.assertEqual(q.gop_quy_tac(f)["bo_qua"], ["CHI-CO-TRONG-BAN-CHUP"])
        self.assertEqual(q.kiem(f), [])

    def test_ghi_de_ap_vao_quy_tac(self):
        dich = self._tao("ke-thua")
        f = os.path.join(dich, "du-an.json")
        da = q.doc_json(f)
        da["ghi_de"] = {"quy_tac": {"+bo_qua": ["MOI"], "-theo_ten": ["GIAM"],
                                    "lop_ong": {"LAYER-RIENG": "OD"}}}
        q.ghi_json(f, da)
        kq = q.gop_quy_tac(f)
        chung = q.gop_quy_tac()
        self.assertIn("MOI", kq["bo_qua"])
        self.assertNotIn("GIAM", kq["theo_ten"])
        self.assertIn("GIAM", chung["theo_ten"])
        self.assertEqual(kq["lop_ong"]["LAYER-RIENG"], "OD")
        self.assertEqual(kq["lop_ong"]["P-PIPE-1"], "OD")

    def test_tu_choi(self):
        with tempfile.TemporaryDirectory() as t:
            with self.assertRaises(ValueError):
                q.tao_du_an("DA", t, "khac", cho_phep_trong_repo=True)
            with self.assertRaises(ValueError):
                q.tao_du_an("DA 1", t, cho_phep_trong_repo=True)
            q.tao_du_an("DA", t, cho_phep_trong_repo=True)
            with self.assertRaises(ValueError):  # không ghi đè
                q.tao_du_an("DA", t, cho_phep_trong_repo=True)

    def test_khong_cho_tao_trong_repo(self):
        trong = os.path.join(os.path.abspath(GOC), "du-an-thu")
        if not q.trong_repo(trong):
            self.skipTest("không chạy trong một kho git")
        with self.assertRaises(ValueError):
            q.tao_du_an("DA", trong)
        self.assertFalse(os.path.exists(trong))

    def test_trong_repo_tren_thu_muc_ngoai(self):
        with tempfile.TemporaryDirectory() as t:
            self.assertFalse(q.trong_repo(t))


class GoiYTenTests(unittest.TestCase):
    def test_goi_y_theo_ten(self):
        mong_doi = {
            "UPVC_2-2_Y": ("NN", "TE-CHECH"), "UPVC_3-3_E90": ("NN", "CO90"),
            "UPVC_4_COUPLING": ("NN", "NOI"), "UPVC_4-2_reducer": ("NN", "GIAM"),
            "BELAL VD": ("OG", "VAN-DIEUCHINH"), "BELAL FSD": ("OG", "VAN-CHANKHOI"),
            "RAG-100": ("OG", "MIENGGIO-GRILLE"), "supply round diffuser 01": ("OG", "MIENGGIO-KHUECHTAN"),
            "BELAL LINEAR SLOT": ("OG", "MIENGGIO-KHE"), "flexible duct 01": ("OG", "NOIMEM"),
            "ACCESS DOOR": ("OG", "CUATHAM"), "0-M-H-ELBOW-45": ("OG", "CO45"), "ELBOW 90": ("OG", "CO90"), "pipe riser support": ("OG", "GIATREO"),
        }
        for ten, (he, loai) in mong_doi.items():
            r = q.goi_y_ten(ten)
            self.assertIsNotNone(r, ten)
            self.assertEqual((r["he"], r["loai"]), (he, loai), ten)

    def test_thiet_bi_khong_thanh_phu_kien(self):
        for ten in ("FCU 20000", "ahu-1", "vav box 01", "thermostat 01", "split 01", "EFAN"):
            r = q.goi_y_ten(ten)
            self.assertIsNotNone(r, ten)
            self.assertEqual(r["nhom"], "thiet-bi", ten)

    def test_khong_khop(self):
        self.assertIsNone(q.goi_y_ten("sdfgs"))
        self.assertIsNone(q.goi_y_ten("ereee"))

    def test_thu_vien_tuy_chinh(self):
        tv = {"ten_block": [{"mau": "^abc$", "he": "OG", "loai": "CO90", "nhom": "phu-kien", "mo_ta": "x"}]}
        self.assertEqual(q.goi_y_ten("ABC", tv)["loai"], "CO90")
        self.assertIsNone(q.goi_y_ten("abcd", tv))


class CliTests(unittest.TestCase):
    def test_tao_gop_kiem(self):
        with tempfile.TemporaryDirectory() as t, contextlib.redirect_stdout(io.StringIO()),                 contextlib.redirect_stderr(io.StringIO()):
            dich = os.path.join(t, "da")
            self.assertEqual(q.main(["tao", "--ma", "DA", "--dich", dich, "--cho-phep-trong-repo"]), 0)
            f = os.path.join(dich, "du-an.json")
            self.assertEqual(q.main(["kiem", "--du-an", f]), 0)
            self.assertEqual(q.main(["gop", "--du-an", f]), 0)
            self.assertEqual(q.main(["tao", "--ma", "DA", "--dich", dich]), 2)  # trong repo hoặc đã có


if __name__ == "__main__":
    unittest.main()
