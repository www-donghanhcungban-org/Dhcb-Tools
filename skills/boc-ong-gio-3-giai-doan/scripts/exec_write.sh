#!/usr/bin/env bash
# Ghi vào bản vẽ qua Bridge: dry-run -> lấy token -> ghi thật.
#   exec_write.sh EntityEdit ops.json | BlockInsert bi.json | DrawingSave
# Xem dòng "Xem trước" trước; chỉ chạy khi người dùng đã đồng ý (DrawingSave chỉ khi người dùng bảo lưu).
# Không dùng glob kiểu bi_*.json quét cả file cũ: từng chèn trùng. Liệt kê đúng file.
cd "$(dirname "$0")/../../.." || exit 1
tool=$1; f=$2
A=""; [ -n "$f" ] && A="--config-file $f"
out=$(python scripts/dhcb_agent.py autocad exec "$tool" $A --dry-run 2>&1)
echo "$out" | head -4 | cut -c1-160
tok=$(echo "$out" | grep -o 'previewToken: [0-9a-f]*' | awk '{print $2}')
doc=$(echo "$out" | grep -o 'documentId: [0-9a-f]*' | awk '{print $2}')
[ -z "$tok" ] && { echo "KHÔNG có previewToken (dry-run lỗi) -> dừng"; exit 2; }
python scripts/dhcb_agent.py autocad exec "$tool" $A --no-dry-run --document-id "$doc" --preview-token "$tok" 2>&1 | head -3 | cut -c1-200
