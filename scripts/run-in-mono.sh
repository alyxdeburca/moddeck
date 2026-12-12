#!/bin/bash
# Runs inside the mono:6.12 container as root. $1 = bin folder (relative to src/ModDeck Mono/bin), rest = app arguments.
set -u
BIN="/work/src/ModDeck Mono/bin/$1"; shift
bash /scripts/prep-container.sh > /tmp/prep.log 2>&1 || { cat /tmp/prep.log; }
grep -A30 "FC-DIAG installed" /tmp/prep.log | head -34
command -v xvfb-run >/dev/null || { echo "NO-XVFB"; cat /tmp/prep.log; exit 11; }
cd "$BIN" || exit 9
timeout ${CAP_TIMEOUT:-600} xvfb-run -a -s "-screen 0 1920x1080x24" mono ArisenStudioMono.exe "$@"
