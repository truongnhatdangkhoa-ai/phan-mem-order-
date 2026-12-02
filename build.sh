#!/usr/bin/env bash
# Đóng gói QuanLyQuan.exe cho Windows 64-bit (1 file, không cần cài .NET)
set -euo pipefail
cd "$(dirname "$0")"
OUT=dist/QuanLyQuan
rm -rf dist && mkdir -p "$OUT"
dotnet publish src/QuanLyQuan/QuanLyQuan.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None -p:DebugSymbols=false -o dist/publish
cp dist/publish/QuanLyQuan.exe "$OUT/"
cp HUONG_DAN.txt "$OUT/"
(cd dist && rm -f QuanLyQuan-win-x64.zip && python3 -c "import shutil; shutil.make_archive('QuanLyQuan-win-x64', 'zip', '.', 'QuanLyQuan')")
ls -la dist/QuanLyQuan dist/QuanLyQuan-win-x64.zip
