#!/usr/bin/env bash
# Package ModDeck Rust + GPUI into a single-file Linux AppImage + SHA256SUMS.txt.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${1:-$(grep '^version =' "$ROOT/Cargo.toml" | head -n1 | cut -d'"' -f2)}"
ARCH="${2:-$(uname -m)}"
OUT_DIR="${3:-$ROOT/dist}"
TARGET_DIR="${CARGO_TARGET_DIR:-$ROOT/target}"

BIN="$TARGET_DIR/release/moddeck"
CLI="$TARGET_DIR/release/moddeck-cli"

if [[ ! -x "$BIN" ]]; then
  echo "error: release binary not found at $BIN (run cargo build --workspace --release first)" >&2
  exit 1
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

APPDIR="$WORK/ModDeck.AppDir"
mkdir -p \
  "$APPDIR/usr/bin" \
  "$APPDIR/usr/share/applications" \
  "$APPDIR/usr/share/icons/hicolor/256x256/apps" \
  "$APPDIR/usr/share/icons/hicolor/scalable/apps" \
  "$OUT_DIR"

install -m 0755 "$BIN" "$APPDIR/usr/bin/moddeck"
if [[ -x "$CLI" ]]; then
  install -m 0755 "$CLI" "$APPDIR/usr/bin/moddeck-cli"
fi

cp "$ROOT/assets/moddeck-mark.png" "$APPDIR/moddeck.png"
cp "$ROOT/assets/moddeck-mark.png" "$APPDIR/usr/share/icons/hicolor/256x256/apps/moddeck.png"
cp "$ROOT/assets/moddeck-mark.svg" "$APPDIR/usr/share/icons/hicolor/scalable/apps/moddeck.svg"
ln -sf moddeck.png "$APPDIR/.DirIcon"

cat > "$APPDIR/moddeck.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=ModDeck
GenericName=Console Mod Manager
Comment=Native console mod manager for PlayStation 3, PS4, and Xbox 360
Exec=moddeck %U
Icon=moddeck
Terminal=false
Categories=Game;Utility;
StartupWMClass=moddeck
EOF
cp "$APPDIR/moddeck.desktop" "$APPDIR/usr/share/applications/moddeck.desktop"

cat > "$APPDIR/AppRun" <<'EOF'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
export PATH="$HERE/usr/bin:$PATH"
exec "$HERE/usr/bin/moddeck" "$@"
EOF
chmod 0755 "$APPDIR/AppRun"

APPIMAGETOOL="$WORK/appimagetool.AppImage"
TOOL_URL="https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-${ARCH}.AppImage"
echo "Fetching appimagetool (${ARCH})..."
curl -fsSL -o "$APPIMAGETOOL" "$TOOL_URL"
chmod +x "$APPIMAGETOOL"

# Extract appimagetool so packaging works cleanly without FUSE in containers/VMs.
(
  cd "$WORK"
  "$APPIMAGETOOL" --appimage-extract >/dev/null
)

OUT_FILE="$OUT_DIR/ModDeck-${VERSION}-linux-${ARCH}.AppImage"
rm -f "$OUT_FILE"
ARCH="$ARCH" "$WORK/squashfs-root/AppRun" --no-appstream "$APPDIR" "$OUT_FILE"
chmod +x "$OUT_FILE"

# Smoke-verify the packaged AppImage without requiring FUSE.
echo "Verifying AppImage --version and --smoke..."
"$OUT_FILE" --appimage-extract-and-run --version
SMOKE_OUT="$("$OUT_FILE" --appimage-extract-and-run --smoke)"
echo "$SMOKE_OUT"
echo "$SMOKE_OUT" | grep -q "SHELL-SHOWN"
echo "$SMOKE_OUT" | grep -q "EXIT-OK"

(
  cd "$OUT_DIR"
  sha256sum "$(basename "$OUT_FILE")" > "$(basename "$OUT_FILE").sha256"
)

echo "Packaged single-file Linux AppImage:"
ls -lh "$OUT_FILE"
