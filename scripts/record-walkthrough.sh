#!/bin/bash
# Runs inside mono:6.12 as root. Records real X11 walkthrough MP4 videos and extra live screenshots.
set -u

BIN="/work/src/Arisen Studio Mono/bin/Release"
OUT_REC="/work/captures/recordings"
OUT_SHOTS="/work/captures/walkthrough"
mkdir -p "$OUT_REC" "$OUT_SHOTS"

bash /scripts/prep-container.sh > /tmp/prep-rec.log 2>&1 || cat /tmp/prep-rec.log
apt-get install -y --no-install-recommends ffmpeg > /tmp/ffmpeg-install.log 2>&1 || { cat /tmp/ffmpeg-install.log; exit 12; }
command -v ffmpeg >/dev/null || { echo "NO-FFMPEG"; exit 13; }

Xvfb :99 -screen 0 1558x828x24 -ac &
XVFB_PID=$!
trap 'kill "$XVFB_PID" 2>/dev/null || true' EXIT
sleep 1

export DISPLAY=:99

record_one() {
    local mode="$1"
    local out_mp4="$2"
    shift 2
    local workdir="$OUT_SHOTS/$mode"
    rm -rf "$workdir"
    mkdir -p "$workdir"

    echo "=== Recording walkthrough: $mode -> $out_mp4 ==="
    (
        cd "$BIN" || exit 9
        ARISEN_CAPTURE_LIVE=1 ARISEN_WALKTHROUGH="$mode" timeout 120 mono ArisenStudioMono.exe --smoke --page dashboard --capture "$workdir" "$@"
    ) &
    local app_pid=$!

    local waited=0
    while [ ! -f "$workdir/ready" ] && kill -0 "$app_pid" 2>/dev/null && [ "$waited" -lt 350 ]; do
        sleep 0.2
        waited=$((waited + 1))
    done

    if [ ! -f "$workdir/ready" ]; then
        echo "WALKTHROUGH-ERROR $mode never became ready"
        kill "$app_pid" 2>/dev/null || true
        wait "$app_pid" 2>/dev/null || true
        return 1
    fi

    ffmpeg -nostdin -y -loglevel warning -f x11grab -framerate 24 -video_size 1558x828 -i :99 \
        -c:v libx264 -pix_fmt yuv420p -crf 18 -preset veryfast -movflags +faststart \
        "$out_mp4" &
    local ff_pid=$!

    local rec_wait=0
    while [ ! -f "$workdir/done" ] && kill -0 "$app_pid" 2>/dev/null && [ "$rec_wait" -lt 300 ]; do
        sleep 0.2
        rec_wait=$((rec_wait + 1))
    done

    kill -INT "$ff_pid" 2>/dev/null || true
    wait "$ff_pid" 2>/dev/null || true
    wait "$app_pid" 2>/dev/null || true

    cp -f "$workdir"/*.png "$OUT_SHOTS/" 2>/dev/null || true
    rm -f "$workdir/ready" "$workdir/done"
    ls -lh "$out_mp4" || true
}

record_one libraries "$OUT_REC/moddeck-libraries-walkthrough.mp4" || true
record_one details "$OUT_REC/moddeck-details-and-settings.mp4" || true
record_one xbox "$OUT_REC/moddeck-xbox360-and-wizard.mp4" --page-platform xbox360 || true

ls -lh "$OUT_REC" "$OUT_SHOTS"
