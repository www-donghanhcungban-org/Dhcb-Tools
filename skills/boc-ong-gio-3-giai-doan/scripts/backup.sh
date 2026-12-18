#!/bin/bash
# usage: backup.sh <thư mục dự án> "<nhãn>"   -> chép DWG/xlsx/bak hiện tại vào <thư mục>/BACKUP/<yyyymmdd-HHMMSS>_<nhãn>/
dir="$1"; label="${2:-truoc-khi-luu}"
dest="$dir/BACKUP/$(date +%Y%m%d-%H%M%S)_$label"; mkdir -p "$dest"
for f in "$dir"/*.dwg "$dir"/*.xlsx "$dir"/*.bak "$dir"/*.md; do [ -f "$f" ] && cp -p "$f" "$dest/"; done
echo "$dest"; ls -1 "$dest" | wc -l
