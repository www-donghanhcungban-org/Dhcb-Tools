"""Plot ảnh offline từ FILE DWG ĐÃ LƯU (live `snapshot` hay quá thời gian trên bản vẽ lớn).

    python offbatch.py <duong-dan.dwg> <jobs.json>

jobs.json = [{"win": [x0, y0, x1, y1], "out": "a.png", "w": 1400}, ...]  (win theo toạ độ bản vẽ, mm)
Phải DrawingSave trước thì ảnh mới phản ánh chỉnh sửa. Plot đơn sắc: vòng đánh dấu nhận ra bằng vị trí tâm.
Tâm ảnh = tâm cửa sổ; tỉ lệ ≈ chiều rộng cửa sổ / (0,85 × w) mm/px — hiệu chuẩn bằng một kích thước đã biết trong ảnh.
"""
import base64
import json
import sys
import time
from pathlib import Path

REPO_SCRIPTS = Path(__file__).resolve().parents[3] / "scripts"


def main(dwg: str, jobs_file: str) -> None:
    sys.argv = ["dhcb_mcp_server.py", "autocad"]
    sys.path.insert(0, str(REPO_SCRIPTS))
    import dhcb_mcp_server as m  # noqa: E402

    jobs = json.load(open(jobs_file, encoding="utf-8"))
    reqs = [("snapshot", {"window": j["win"], "imageWidth": j.get("w", 1400), "source": "plot"}) for j in jobs]
    t = time.time()
    res = m._offline_batch(dwg, reqs)
    for j, r in zip(jobs, res):
        ok = False
        for k, v in r.items():
            if k == "base64" and isinstance(v, str) and len(v) > 5000:
                Path(j["out"]).write_bytes(base64.b64decode(v))
                ok = True
        print(j["out"], ok)
    print("done", round(time.time() - t))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
