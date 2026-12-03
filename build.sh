#!/usr/bin/env bash
# Đóng gói QuanLyQuan.exe cho Windows 64-bit (1 file, không cần cài .NET)
set -euo pipefail
cd "$(dirname "$0")"
rm -rf dist && mkdir -p dist
dotnet publish src/QuanLyQuan.App/QuanLyQuan.App.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None -p:DebugSymbols=false -o dist/publish
cp dist/publish/QuanLyQuan.exe dist/
ls -la dist/QuanLyQuan.exe
