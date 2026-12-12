#!/usr/bin/env bash
# Capture the spike window on a live Wayland/Hyprland session, with pixel
# validation (Xvfb cannot present GPUI frames — no DRI3 — so captures must
# run against a real compositor session).
#
# Usage: scripts/capture-wayland.sh <binary> <out.png>
# Exit codes: 0 = captured & validated, 1 = failure/black capture,
#             2 = no live Wayland display on this machine (skip, by design).
set -uo pipefail

BIN="${1:?usage: capture-wayland.sh <binary> <out.png>}"
OUT="${2:?usage: capture-wayland.sh <binary> <out.png>}"
mkdir -p "$(dirname "$OUT")"

XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}"
WD="${WAYLAND_DISPLAY:-wayland-1}"
if [[ ! -e "$XDG_RUNTIME_DIR/$WD.lock" ]]; then
    echo "CAPTURE-SKIPPED: no live Wayland display at $XDG_RUNTIME_DIR/$WD"
    exit 2
fi
export WAYLAND_DISPLAY="$WD"
export HYPRLAND_INSTANCE_SIGNATURE="${HYPRLAND_INSTANCE_SIGNATURE:-$(ls "$XDG_RUNTIME_DIR/hypr" 2>/dev/null | head -1 || true)}"

"$BIN" --exit-after-ms 9000 &
APP=$!
trap 'kill $APP 2>/dev/null || true' EXIT

measure() {
    # Mean grayscale brightness: ~0 means the frame is black.
    magick "$OUT" -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || convert "$OUT" -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || echo 0
}

capture_once() {
    sleep 4
    local geo
    geo="$(hyprctl -j clients 2>/dev/null | python3 -c '
import json, sys
try:
    for c in json.load(sys.stdin):
        if "spike" in c.get("title", ""):
            x, y = c["at"]; w, h = c["size"]
            print(f"{x},{y} {w}x{h}"); break
except Exception:
    pass' || true)"
    if [[ -n "$geo" ]]; then
        grim -g "$geo" "$OUT"
    else
        grim "$OUT"
    fi
}

capture_once || exit 1
if awk -v m="$(measure)" 'BEGIN { exit (m + 0 > 0.02) ? 0 : 1 }'; then
    echo "CAPTURE-OK: $OUT ($(stat -c%s "$OUT") bytes, mean=$(measure))"
    exit 0
fi

# One retry in case the window mapped late.
capture_once || exit 1
if awk -v m="$(measure)" 'BEGIN { exit (m + 0 > 0.02) ? 0 : 1 }'; then
    echo "CAPTURE-OK (retry): $OUT ($(stat -c%s "$OUT") bytes)"
    exit 0
fi

echo "CAPTURE-BLACK: window did not render (mean brightness <= 0.02)"
exit 1
