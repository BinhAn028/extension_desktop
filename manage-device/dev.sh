#!/usr/bin/env bash
# Sửa mã là exe tự build và mở lại trên Windows. Chạy từ WSL, bấm Ctrl+C để dừng theo dõi.
# Dùng: ./dev.sh         build, mở, rồi theo dõi thay đổi
#       ./dev.sh --once  build và mở một lần
# Bản chạy là một bản sao trên ổ C, vì Windows hỏi cảnh báo bảo mật khi mở exe từ \\wsl.localhost.
set -uo pipefail
cd "$(dirname "$0")"
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1

local_data=$(cd /mnt/c && powershell.exe -NoProfile -Command '$env:LOCALAPPDATA' | tr -d '\r')
[ -n "$local_data" ] || { echo "Không gọi được PowerShell của Windows."; exit 1; }
dir_win="$local_data\\DeviceManager-dev"
dir=$(wslpath -u "$dir_win")

# wifi và theme được biên dịch thẳng vào Device Manager nên cũng phải theo dõi.
state() { find src Directory.Build.props ../theme ../wifi/src/WifiManager.Core \( -name bin -o -name obj \) -prune -o -type f -printf '%p %T@\n' | sort | cksum; }

# Chỉ đóng đúng bản sao này, và đóng như bấm nút X. Không ép dừng.
close_app() {
  (cd /mnt/c && powershell.exe -NoProfile -Command "
    \$p = @(Get-Process DeviceManager -ErrorAction SilentlyContinue | Where-Object Path -eq '$dir_win\\DeviceManager.exe')
    foreach (\$x in \$p) { [void]\$x.CloseMainWindow(); if (-not \$x.WaitForExit(8000)) { exit 1 } }")
}

update() {
  local log start=$SECONDS
  echo "$(date +%T) Đang build…"
  if ! log=$(./publish.sh 2>&1); then
    echo "LỖI, bản đang mở vẫn giữ nguyên:"; grep -E 'error' <<<"$log" | sort -u | head -5 | grep . || tail -5 <<<"$log"
    return 1
  fi
  close_app || { echo "Device Manager chưa đóng được. Hãy tự đóng cửa sổ rồi lưu lại tệp."; return 1; }
  mkdir -p "$dir" && cp -ru publish/win-x64/. "$dir/" || { echo "Không chép được sang $dir_win"; return 1; }
  (cd /mnt/c && powershell.exe -NoProfile -Command "Start-Process '$dir_win\\DeviceManager.exe' -WorkingDirectory '$dir_win'") || return 1
  echo "$(date +%T) Đã mở bản mới ($((SECONDS - start)) giây)."
}

seen=$(state)
update; result=$?
[ "${1:-}" = "--once" ] && exit $result
echo "Đang theo dõi thay đổi. Ctrl+C để dừng."
while sleep 1; do
  now=$(state)
  [ "$now" = "$seen" ] && continue
  # Đợi lưu xong hết các tệp rồi mới build. Tệp đổi trong lúc build sẽ được bắt ở vòng sau.
  while sleep 1; next=$(state); [ "$next" != "$now" ]; do now=$next; done
  seen=$now
  update
done
