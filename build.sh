#!/usr/bin/env bash
# Tạo bản chạy cho Windows ngay trong thư mục publish/ của từng ứng dụng.
# Dùng: ./build.sh              cả ba ứng dụng
#       ./build.sh manage wifi  chỉ ứng dụng được nêu
set -uo pipefail
cd "$(dirname "$0")"
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
command -v dotnet >/dev/null || { echo "Chưa thấy dotnet. Cần cài .NET 10 SDK."; exit 1; }

build() {
  case $1 in
    manage) manage-device/publish.sh ;;
    # publish.sh của password dựng cả bản macOS nên ở đây gọi thẳng bản Windows.
    password) dotnet publish password/src/DeviceRecovery.App/DeviceRecovery.App.csproj -c Release -r win-x64 --self-contained -p:DebugType=none -o password/publish/win-x64 \
      && find password/publish/win-x64 -name '*.pdb' -delete ;; # Tệp gỡ lỗi của thư viện gốc, không cần khi chạy.
    wifi) dotnet publish wifi/src/WifiManager.App -p:PublishProfile=win-x64 ;;
  esac
}
declare -A exe=([manage]=manage-device/publish/win-x64/DeviceManager.exe [password]=password/publish/win-x64/DeviceRecoveryManager.exe [wifi]=wifi/publish/WifiManager.exe)

[ $# -gt 0 ] || set -- manage password wifi
for app in "$@"; do
  [ -n "${exe[$app]:-}" ] || { echo "Không có ứng dụng '$app'. Chọn: manage, password, wifi."; exit 1; }
done

logs=$(mktemp -d); trap 'rm -rf "$logs"' EXIT
declare -A pid
echo "Đang build: $*"
for app in "$@"; do build "$app" >"$logs/$app" 2>&1 & pid[$app]=$!; done

failed=0
for app in "$@"; do
  if wait "${pid[$app]}"; then
    echo "Xong  $app: $(wslpath -w "${exe[$app]}" 2>/dev/null || echo "${exe[$app]}")"
  else
    failed=1; echo "LỖI   $app:"; grep 'error' "$logs/$app" | sort -u | head -5 | grep . || tail -5 "$logs/$app"
  fi
done
exit $failed
