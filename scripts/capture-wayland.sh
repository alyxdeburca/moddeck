#!/usr/bin/env bash
# Capture the spike window on a VIRTUAL headless output of the live Hyprland
# session, so it never appears on a physical monitor. Requires the window
# rule in ~/.config/hypr/config/windowrules.lua that routes windows titled
# *spike* to the "MODDECK-CAP" output.
#
# (Xvfb cannot present GPUI frames — no DRI3 on its X server — so captures
# must run against a real compositor.)
#
# Usage: scripts/capture-wayland.sh <binary> <out.png>
# Exit codes: 0 = captured & validated, 1 = failure,
#             2 = no live Wayland display on this machine (skip, by design).
set -uo pipefail

BIN="${1:?usage: capture-wayland.sh <binary> <out.png>}"
OUT="${2:?usage: capture-wayland.sh <binary> <out.png>}"
VMON="MODDECK-CAP"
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

create_output() { hyprctl output create headless "$VMON" >/dev/null 2>&1; }
remove_output() { hyprctl output remove "$VMON" >/dev/null 2>&1 || true; }
trap remove_output EXIT
create_output

"$BIN" --exit-after-ms 12000 &
APP=$!
trap 'remove_output; kill $APP 2>/dev/null || true' EXIT

measure_vermilion() {
    # Fraction of pixels near Signal Vermilion #ff5a26 (CTA + top rail).
    # A real spike window crop is ~1.2%+; any other content is far below.
    magick "$OUT" -fuzz 8% -fill white -opaque "#ff5a26" -fill black +opaque white \
        -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || convert "$OUT" -fuzz 8% -fill white -opaque "#ff5a26" -fill black +opaque white \
            -colorspace Gray -format "%[fx:mean]" info: 2>/dev/null \
        || echo 0
}

valid() {
    awk -v v="$(measure_vermilion)" 'BEGIN { exit (v + 0 > 0.006) ? 0 : 1 }'
}

# window info: "<mon_name>|<w>,<h>,<rx>,<ry>" — crop is output-relative
window_info() {
    python3 - "$VMON" <<'PY'
import json, subprocess, sys
vmon = sys.argv[1]
def j(cmd):
    try:
        return json.loads(subprocess.run(cmd, capture_output=True, text=True, timeout=10).stdout)
    except Exception:
        return None
clients = j(["hyprctl", "-j", "clients"]) or []
monitors = j(["hyprctl", "-j", "monitors"]) or []
win = next((c for c in clients if "spike" in c.get("title", "")), None)
if not win:
    sys.exit(0)
mon = next((m for m in monitors if m.get("id") == win.get("monitor")), None)
if not mon:
    print("|")
    sys.exit(0)
# The window is fullscreen on the virtual output (config rule), so the crop
# is the whole output frame — no coordinate math.
print(f"{mon['name']}|{mon['width']},{mon['height']},0,0")
PY
}

capture_once() {
    local info mon geom w h rx ry
    info="$(window_info)"
    [[ -z "$info" ]] && { echo "CAPTURE-NO-WINDOW: spike window not found on the compositor"; return 1; }
    mon="${info%%|*}"
    geom="${info##*|}"
    if [[ "$mon" != "$VMON" ]]; then
        echo "CAPTURE-ON-PHYSICAL: spike window opened on '$mon' instead of the virtual output $VMON (is the window rule loaded?)"
        return 1
    fi
    IFS=, read -r w h rx ry <<< "$geom"
    grim -o "$VMON" "$OUT" || return 1
    magick "$OUT" -crop "${w}x${h}+${rx}+${ry}" +repage "$OUT" 2>/dev/null \
        || convert "$OUT" -crop "${w}x${h}+${rx}+${ry}" +repage "$OUT"
    echo "CAPTURE-WINDOW: monitor=$VMON crop=${w}x${h}+${rx}+${ry}"
}

# The window may map late; poll for it.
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
