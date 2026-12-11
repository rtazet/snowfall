#!/bin/bash
# Build Snowfall: ./build.sh  ->  ~/Applications/Snowfall.app
# (built outside the project folder: code signing / rm do not work on cloud (FUSE) mounts)
set -e
cd "$(dirname "$0")"
OUT="${SNOWFALL_OUT:-$HOME/Applications}"
mkdir -p "$OUT"
APP="$OUT/Snowfall.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

# app icon: render 1024px PNG, make .icns (temp files live outside the project mount)
TMP="$(mktemp -d)"
swiftc -O tools/make_icon.swift -o "$TMP/make_icon"
"$TMP/make_icon" "$TMP/icon.png"
mkdir "$TMP/AppIcon.iconset"
for s in 16 32 128 256 512; do
  sips -z $s $s "$TMP/icon.png" --out "$TMP/AppIcon.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) "$TMP/icon.png" --out "$TMP/AppIcon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$TMP/AppIcon.iconset" -o "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$TMP"
swiftc -O -swift-version 5 Sources/*.swift -o "$APP/Contents/MacOS/Snowfall"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleExecutable</key><string>Snowfall</string>
  <key>CFBundleIdentifier</key><string>local.snowfall</string>
  <key>CFBundleName</key><string>Snowfall</string>
  <key>CFBundleDisplayName</key><string>Snowfall</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
codesign --force --sign - "$APP"
echo "Done: $APP"
