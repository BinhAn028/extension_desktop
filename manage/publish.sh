#!/usr/bin/env bash
# Tạo gói tự chứa cho Windows x64. Dùng: ./publish.sh [thư mục đích]
# Không dùng một tệp duy nhất, vì kiểu đó phải giải nén thư viện ra đĩa mỗi lần chạy.
set -euo pipefail
cd "$(dirname "$0")"
out="${1:-publish}/win-x64"
dotnet publish src/DeviceManager.App/DeviceManager.App.csproj -c Release -r win-x64 --self-contained -p:DebugType=none -o "$out"
# Tệp gỡ lỗi của thư viện gốc, không cần khi chạy.
find "$out" -name "*.pdb" -delete
