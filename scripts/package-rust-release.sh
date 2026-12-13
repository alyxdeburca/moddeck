#!/usr/bin/env bash
# Package ModDeck Rust + GPUI release artifacts (.tar.gz, .zip, SHA256SUMS.txt).
# PLAN.md §14 / Phase 8.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${1:-$(grep '^version =' "$ROOT/Cargo.toml" | head -n1 | cut -d'"' -f2)}"
ARCH="$(uname -m)"
OUT_DIR="${2:-$ROOT/dist}"
TARGET_DIR="${CARGO_TARGET_DIR:-$ROOT/target}"
BUNDLE_NAME="moddeck-${VERSION}-linux-${ARCH}"
STAGE="$OUT_DIR/$BUNDLE_NAME"

rm -rf "$STAGE"
mkdir -p "$STAGE/assets"

BIN="$TARGET_DIR/release/moddeck"
CLI="$TARGET_DIR/release/moddeck-cli"

if [[ ! -x "$BIN" ]]; then
  echo "error: release binary not found at $BIN (run cargo build --workspace --release first)" >&2
  exit 1
fi

install -m 0755 "$BIN" "$STAGE/moddeck"
if [[ -x "$CLI" ]]; then
  install -m 0755 "$CLI" "$STAGE/moddeck-cli"
fi
cp "$ROOT/assets/moddeck-mark.svg" "$ROOT/assets/moddeck-mark.png" "$STAGE/assets/"
cp "$ROOT/README.md" "$STAGE/"
[[ -f "$ROOT/LICENSE-UPSTREAM.md" ]] && cp "$ROOT/LICENSE-UPSTREAM.md" "$STAGE/"

mkdir -p "$OUT_DIR"
tar -C "$OUT_DIR" -czf "$OUT_DIR/${BUNDLE_NAME}.tar.gz" "$BUNDLE_NAME"
if command -v zip >/dev/null 2>&1; then
  (cd "$OUT_DIR" && zip -rq "${BUNDLE_NAME}.zip" "$BUNDLE_NAME")
fi

(
  cd "$OUT_DIR"
  sha256sum "${BUNDLE_NAME}.tar.gz" $( [[ -f "${BUNDLE_NAME}.zip" ]] && echo "${BUNDLE_NAME}.zip" ) > SHA256SUMS.txt
)

echo "Packaged release artifacts in $OUT_DIR:"
ls -lh "$OUT_DIR/${BUNDLE_NAME}."* "$OUT_DIR/SHA256SUMS.txt"
