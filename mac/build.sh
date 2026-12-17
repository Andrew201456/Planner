set -eu
version=$(cat mac/version)
app=stage/Planner.app
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" Planner.iconset
for size in 16 32 128 256 512; do
  sips -z $size $size dist/icon-512.png --out Planner.iconset/icon_${size}x${size}.png >/dev/null
  if [ "$size" -lt 512 ]; then
    sips -z $((2*size)) $((2*size)) dist/icon-512.png --out Planner.iconset/icon_${size}x${size}@2x.png >/dev/null
  fi
done
iconutil -c icns Planner.iconset -o "$app/Contents/Resources/Planner.icns"
cp mac/index.html mac/app.js dist/icon-512.png "$app/Contents/Resources/"
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Planner</string>
<key>CFBundleIdentifier</key><string>gr.andrewflame.planner</string>
<key>CFBundleIconFile</key><string>Planner</string>
<key>CFBundleExecutable</key><string>Planner</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleVersion</key><string>$version</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>LSMinimumSystemVersion</key><string>10.13</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
exe="$app/Contents/MacOS/Planner"
clang -arch x86_64 -mmacosx-version-min=10.13 -fobjc-arc -O2 -Werror=unguarded-availability-new mac/main.m -framework Cocoa -framework WebKit -framework Security -o "$exe"
otool -l "$exe" | grep -A4 LC_VERSION_MIN_MACOSX | grep 'version 10.13'
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
"$exe" --test-ui
ditto -c -k --keepParent "$app" Planner.zip
ln -s /Applications stage/Applications
hdiutil create -fs HFS+ -volname Planner -srcfolder stage -format UDZO Planner.dmg
hdiutil verify Planner.dmg
