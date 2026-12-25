#!/usr/bin/env bash
# Tạo gói tự chứa: thư mục cho Windows và .app cho macOS. Dùng: ./publish.sh [thư mục đích]
# Không dùng một tệp duy nhất, vì kiểu đó phải giải nén thư viện ra đĩa mỗi lần chạy (NFR-01).
set -euo pipefail
cd "$(dirname "$0")"
out="${1:-publish}"
project=src/DeviceRecovery.App/DeviceRecovery.App.csproj

dotnet publish "$project" -c Release -r win-x64 --self-contained -p:DebugType=none -o "$out/win-x64"

for rid in osx-arm64 osx-x64; do
  app="$out/$rid/Device Recovery Manager.app/Contents"
  dotnet publish "$project" -c Release -r "$rid" --self-contained -p:DebugType=none -o "$app/MacOS"
  chmod +x "$app/MacOS/DeviceRecoveryManager"
  cat > "$app/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Device Recovery Manager</string>
  <key>CFBundleIdentifier</key><string>local.device-recovery-manager</string>
  <key>CFBundleExecutable</key><string>DeviceRecoveryManager</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>CFBundleDevelopmentRegion</key><string>vi</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
done

# Tệp gỡ lỗi của thư viện gốc, không cần khi chạy.
find "$out" -name "*.pdb" -delete
