#!/usr/bin/env bash
# Capture the Rust spike window to a PNG (local dev on the-thinker, Hyprland/Wayland).
# Usage: scripts/capture-rust-spike.sh [out.png]
# For headless CI, see .github/workflows/build-rust.yml (xvfb path).
set -euo pipefail

OUT="${1:-captures/moddeck-spike.png}"
mkdir -p "$(dirname "$OUT")"
cd "$(dirname "$0")/.."

BIN="target/debug/moddeck"
[[ -x "target/release/moddeck" ]] && BIN="target/release/moddeck"

# Open the spike, locate its geometry via Hyprland, capture exactly that rect.
"$BIN" --exit-after-ms 6000 &
sleep 2.5

GEO="$(hyprctl -j clients 2>/dev/null | python3 -c "
import json, sys
try:
    for c in json.load(sys.stdin):
        if 'spike' in c.get('title', ''):
            x, y = c['at']; w, h = c['size']
            print(f'{x},{y} {w}x{h}')
            break
except Exception:
    pass
")"

if [[ -n "$GEO" ]]; then
    grim -g "$GEO" "$OUT"
else
    grim "$OUT"   # fallback: whole screen
fi

wait
echo "Captured: $OUT ($(stat -c%s "$OUT") bytes)"
