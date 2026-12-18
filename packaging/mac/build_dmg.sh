#!/usr/bin/env bash
# Fabrique Timeline.app pour tous les Mac (puce Apple et Intel) puis le DMG.
# À lancer sur un Mac (GitHub le fait tout seul) : bash packaging/mac/build_dmg.sh
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Timeline/Timeline.csproj | head -1)"
EDITION="$(sed -n 's:.*const string Edition = "\(.*\)";.*:\1:p' src/Timeline/AppInfo.cs | head -1)"
NAME="Timeline ${EDITION}"
APP="dist/${NAME}.app"
echo "Fabrication de ${NAME} v${VERSION}"

rm -rf dist publish/mac-* installers/*.dmg
mkdir -p dist installers

# 1. Une version pour puce Apple, une pour Intel
for RID in osx-arm64 osx-x64; do
  dotnet publish src/Timeline/Timeline.csproj -c Release -r "$RID" --self-contained true \
    -p:UseAppHost=true -o "publish/mac-${RID}"
done

# 2. Le paquet .app : un lanceur choisit la bonne version selon le Mac
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
# Les deux versions vont dans Resources (Apple n'accepte que du code exécutable dans MacOS)
cp -R publish/mac-osx-arm64 "$APP/Contents/Resources/arm64"
cp -R publish/mac-osx-x64 "$APP/Contents/Resources/x64"

cat > "$APP/Contents/MacOS/Timeline" <<'LAUNCH'
#!/bin/bash
RES="$(cd "$(dirname "$0")/../Resources" && pwd)"
if [ "$(/usr/bin/arch)" = "arm64" ] || [ "$(/usr/sbin/sysctl -n hw.optional.arm64 2>/dev/null)" = "1" ]; then
  exec "$RES/arm64/Timeline" "$@"
else
  exec "$RES/x64/Timeline" "$@"
fi
LAUNCH
chmod +x "$APP/Contents/MacOS/Timeline" "$APP/Contents/Resources/arm64/Timeline" "$APP/Contents/Resources/x64/Timeline"

# 3. Icône
ICONSET="dist/timeline.iconset"
mkdir -p "$ICONSET"
for S in 16 32 128 256 512; do
  sips -z $S $S packaging/mac/icon_1024.png --out "$ICONSET/icon_${S}x${S}.png" >/dev/null
  D=$((S*2))
  sips -z $D $D packaging/mac/icon_1024.png --out "$ICONSET/icon_${S}x${S}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/timeline.icns"

# 4. Fiche de l'application
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>${NAME}</string>
  <key>CFBundleDisplayName</key><string>${NAME}</string>
  <key>CFBundleIdentifier</key><string>fr.fabricem.timeline</string>
  <key>CFBundleExecutable</key><string>Timeline</string>
  <key>CFBundleIconFile</key><string>timeline.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>${VERSION}</string>
  <key>CFBundleVersion</key><string>${VERSION}</string>
  <key>NSHumanReadableCopyright</key><string>© 2026 Fabrice M.</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSPrincipalClass</key><string>NSApplication</string>
</dict>
</plist>
PLIST

# 5. Signature locale (obligatoire sur puce Apple), binaire par binaire puis le paquet
find "$APP/Contents/Resources" -type f \( -name "*.dylib" -o -perm -u+x \) | while read -r F; do
  if file "$F" | grep -q "Mach-O"; then codesign --force --sign - "$F"; fi
done
codesign --force --sign - "$APP"

# 6. Le DMG : glisser Timeline dans Applications
STAGE="dist/dmg"
mkdir -p "$STAGE"
cp -R "$APP" "$STAGE/"
ln -s /Applications "$STAGE/Applications"
cp LISEZ-MOI.txt "$STAGE/LISEZ-MOI.txt" 2>/dev/null || true
hdiutil create -volname "${NAME}" -srcfolder "$STAGE" -ov -format UDZO \
  "installers/Timeline-${EDITION}-${VERSION}-Mac-tous-les-Mac.dmg"

echo "DMG prêt : installers/Timeline-${EDITION}-${VERSION}-Mac-tous-les-Mac.dmg"
