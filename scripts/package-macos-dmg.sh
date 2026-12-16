#!/usr/bin/env bash
# Package ModDeck Rust + GPUI into a single-file macOS .dmg disk image.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${1:-$(grep '^version =' "$ROOT/Cargo.toml" | head -n1 | cut -d'"' -f2)}"
ARCH="${2:-$(uname -m)}"
OUT_DIR="${3:-$ROOT/dist}"
TARGET_DIR="${CARGO_TARGET_DIR:-$ROOT/target}"

# Preflight: this script drives macOS-only tooling (sips/iconutil/codesign/
# hdiutil/shasum); fail with a clear message instead of a late cryptic error.
if [[ "$(uname -s)" != "Darwin" ]]; then
  echo "error: package-macos-dmg.sh requires macOS (got $(uname -s))" >&2
  exit 1
fi
for tool in sips iconutil codesign hdiutil shasum plutil; do
  if ! command -v "$tool" >/dev/null 2>&1; then
    echo "error: required tool '$tool' not found in PATH" >&2
    exit 1
  fi
done

# Validate the user-supplied version so it cannot break filenames, the
# Info.plist XML, or the DMG volume name.
if [[ ! "$VERSION" =~ ^[0-9A-Za-z._+-]+$ ]]; then
  echo "error: invalid VERSION '$VERSION' (expected [0-9A-Za-z._+-]+)" >&2
  exit 1
fi

# Normalize Apple Silicon arch label to Rust's aarch64 convention.
if [[ "$ARCH" == "arm64" ]]; then
  ARCH="aarch64"
fi

# Resolve the Rust target directory for the requested arch so the binary is
# actually built for the arch the DMG claims (cross-builds use
# target/<triple>/release).
case "$ARCH" in
  aarch64) RUST_TARGET="aarch64-apple-darwin" ;;
  x86_64)  RUST_TARGET="x86_64-apple-darwin" ;;
  *)
    echo "error: unsupported ARCH '$ARCH' (expected arm64/aarch64 or x86_64)" >&2
    exit 1
    ;;
esac

BIN=""
for candidate in "$TARGET_DIR/$RUST_TARGET/release/moddeck" "$TARGET_DIR/release/moddeck"; do
  if [[ -x "$candidate" ]]; then
    BIN="$candidate"
    break
  fi
done
if [[ -z "$BIN" ]]; then
  echo "error: release binary not found at $TARGET_DIR/$RUST_TARGET/release/moddeck (run cargo build --workspace --release first)" >&2
  exit 1
fi
CLI=""
for candidate in "$TARGET_DIR/$RUST_TARGET/release/moddeck-cli" "$TARGET_DIR/release/moddeck-cli"; do
  if [[ -x "$candidate" ]]; then
    CLI="$candidate"
    break
  fi
done

# Assert the binary's Mach-O architecture matches the requested ARCH so the
# artifact is never mislabeled (e.g. an arm64 binary shipped as x86_64).
assert_macho_arch() {
  local binary="$1" want="$2" got=""
  if command -v lipo >/dev/null 2>&1; then
    got="$(lipo -archs "$binary" 2>/dev/null || true)"
  fi
  if [[ -z "$got" ]] && command -v file >/dev/null 2>&1; then
    got="$(file -b "$binary" 2>/dev/null | grep -oE 'x86_64|aarch64|arm64' | head -n1 || true)"
  fi
  if [[ -z "$got" ]]; then
    echo "error: unable to determine architecture of $binary (lipo/file unavailable)" >&2
    exit 1
  fi
  if [[ "$want" == "aarch64" && "$got" != *aarch64* && "$got" != *arm64* ]] \
    || [[ "$want" == "x86_64" && "$got" != *x86_64* ]]; then
    echo "error: $binary architecture ($got) does not match requested ARCH '$want'" >&2
    exit 1
  fi
}
assert_macho_arch "$BIN" "$ARCH"
if [[ -n "$CLI" ]]; then
  assert_macho_arch "$CLI" "$ARCH"
fi

# Apple requires CFBundleVersion to be digits and dots only: strip any semver
# prerelease/build suffix (`1.0.0-beta.3` -> `1.0.0`). The full marketing
# version stays in CFBundleShortVersionString.
BUNDLE_VERSION="$(printf %s "$VERSION" | sed 's/[-+].*//')"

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
for sz in 16 32 128 256 512; do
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
  <string>${BUNDLE_VERSION}</string>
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

# Validate the generated plist before signing/packaging.
plutil -lint "$APP/Contents/Info.plist"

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

# Verify the image before reporting success (a corrupt/truncated DMG must not
# be published with a matching checksum).
hdiutil verify "$OUT_FILE"

echo "Packaged single-file macOS DMG:"
ls -lh "$OUT_FILE"
