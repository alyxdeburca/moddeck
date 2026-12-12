#!/usr/bin/env bash
# Capture the spike window on a live Wayland/Hyprland session, with content
# validation. Xvfb cannot present GPUI frames (no DRI3 on its X server), so
# captures must run against a real compositor session.
#
# Usage: scripts/capture-wayland.sh <binary> <out.png>
# Exit codes: 0 = captured & validated, 1 = failure,
#             2 = no live Wayland display on this machine (skip, by design).
set -uo pipefail

BIN="${1:?usage: capture-wayland.sh <binary> <out.png>}"
OUT="${2:?usage: capture-wayland.sh <binary> <out.png>}"
mkdir -p "$(dirname "$OUT")"

if [[ ! -x "$BIN" ]]; then
    echo "CAPTURE-FAIL: binary not found or not executable: $BIN"
    exit 1
fi

XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}"
WD="${WAYLAND_DISPLAY:-wayland-1}"
if [[ ! -e "$XDG_RUNTIME_DIR/$WD.lock" ]]; then
    echo "CAPTURE-SKIPPED: no live Wayland display at $XDG_RUNTIME_DIR/$WD"
    exit 2
fi
export WAYLAND_DISPLAY="$WD"
export HYPRLAND_INSTANCE_SIGNATURE="${HYPRLAND_INSTANCE_SIGNATURE:-$(ls "$XDG_RUNTIME_DIR/hypr" 2>/dev/null | head -1 || true)}"

"$BIN" --exit-after-ms 12000 &
APP=$!
trap 'kill $APP 2>/dev/null || true' EXIT

measure() {
    # Mean grayscale brightness: ~0 means the frame is black.
    magick "$OUT" -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || convert "$OUT" -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || echo 0
}

measure_vermilion() {
    # Fraction of pixels near Signal Vermilion #ff5a26 (CTA + top rail).
    # A real spike frame is ~1.2%+; desktop/browser backgrounds are far below.
    magick "$OUT" -fuzz 8% -fill white -opaque "#ff5a26" -fill black +opaque white \
        -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || convert "$OUT" -fuzz 8% -fill white -opaque "#ff5a26" -fill black +opaque white \
            -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || echo 0
}

valid() {
    awk -v m="$(measure)" -v v="$(measure_vermilion)" \
        'BEGIN { exit (m + 0 > 0.02 && v + 0 > 0.006) ? 0 : 1 }'
}

window_geo() {
    hyprctl -j clients 2>/dev/null | python3 -c '
import json, sys
try:
    for c in json.load(sys.stdin):
        if "spike" in c.get("title", ""):
            x, y = c["at"]; w, h = c["size"]
            print(f"{x},{y} {w}x{h}"); break
except Exception:
    pass' 2>/dev/null || true
}

capture_once() {
    local geo
    geo="$(window_geo)"
    if [[ -z "$geo" ]]; then
        echo "CAPTURE-NO-WINDOW: spike window not found on the compositor"
        return 1
    fi
    grim -g "$geo" "$OUT"
    echo "CAPTURE-WINDOW: geo=$geo"
}

# The window may map late; poll for it instead of falling back to full screen.
ok=""
for attempt in 1 2 3; do
    if capture_once && valid; then
        ok=1
        break
    fi
    sleep 3
done

if [[ -n "$ok" ]]; then
    echo "CAPTURE-OK: $OUT ($(stat -c%s "$OUT") bytes, vermilion=$(measure_vermilion))"
    exit 0
fi

echo "CAPTURE-INVALID: could not capture a validated spike window (vermilion=$(measure_vermilion))"
exit 1
