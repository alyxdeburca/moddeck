#!/usr/bin/env bash
# Package ModDeck Rust + GPUI into a single-file macOS .dmg disk image.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${1:-$(grep '^version =' "$ROOT/Cargo.toml" | head -n1 | cut -d'"' -f2)}"
ARCH="${2:-$(uname -m)}"
OUT_DIR="${3:-$ROOT/dist}"
TARGET_DIR="${CARGO_TARGET_DIR:-$ROOT/target}"

# Normalize Apple Silicon arch label to Rust's aarch64 convention.
if [[ "$ARCH" == "arm64" ]]; then
  ARCH="aarch64"
fi

BIN="$TARGET_DIR/release/moddeck"
CLI="$TARGET_DIR/release/moddeck-cli"

if [[ ! -x "$BIN" ]]; then
  echo "error: release binary not found at $BIN (run cargo build --workspace --release first)" >&2
  exit 1
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

STAGE="$WORK/dmg-root"
APP="$STAGE/ModDeck.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" "$OUT_DIR"

install -m 0755 "$BIN" "$APP/Contents/MacOS/moddeck"
if [[ -x "$CLI" ]]; then
  install -m 0755 "$CLI" "$APP/Contents/MacOS/moddeck-cli"
fi

# Build AppIcon.icns from assets/moddeck-mark.png using macOS sips + iconutil.
ICONSET="$WORK/AppIcon.iconset"
mkdir -p "$ICONSET"
SRC_PNG="$ROOT/assets/moddeck-mark.png"
for sz in 16 32 64 128 256 512; do
  sips -z "$sz" "$sz" "$SRC_PNG" --out "$ICONSET/icon_${sz}x${sz}.png" >/dev/null
  sz2=$((sz * 2))
  sips -z "$sz2" "$sz2" "$SRC_PNG" --out "$ICONSET/icon_${sz}x${sz}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

cat > "$APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>ModDeck</string>
  <key>CFBundleDisplayName</key>
  <string>ModDeck</string>
  <key>CFBundleIdentifier</key>
  <string>dev.moddeck.app</string>
  <key>CFBundleVersion</key>
  <string>${VERSION}</string>
  <key>CFBundleShortVersionString</key>
  <string>${VERSION}</string>
  <key>CFBundleExecutable</key>
  <string>moddeck</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
EOF

# Ad-hoc sign so Apple Silicon macOS launches the bundle cleanly.
codesign --force --deep --sign - "$APP"

ln -s /Applications "$STAGE/Applications"

OUT_FILE="$OUT_DIR/ModDeck-${VERSION}-macos-${ARCH}.dmg"
rm -f "$OUT_FILE"
hdiutil create \
  -volname "ModDeck ${VERSION}" \
  -srcfolder "$STAGE" \
  -ov \
  -format UDZO \
  "$OUT_FILE"

(
  cd "$OUT_DIR"
  shasum -a 256 "$(basename "$OUT_FILE")" > "$(basename "$OUT_FILE").sha256"
)

echo "Packaged single-file macOS DMG:"
ls -lh "$OUT_FILE"
