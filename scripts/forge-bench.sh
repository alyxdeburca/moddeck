#!/usr/bin/env bash
# Local counterpart to .github/workflows/forge-bench.yml.
#
# Runs the same measurements on this machine so the CI numbers have a
# reference point:
#
#   cold   fresh store, fresh target dir  — what every clean CI run pays
#   warm   reused store, fresh target dir — what a cached CI run pays
#   llvm   plain cargo build --release    — the baseline
#
# Usage:
#   scripts/forge-bench.sh [--workdir DIR] [--out DIR] [--skip llvm,warm,cold]
#
# Requires forge on PATH or at ~/.forge/bin/forge (https://github.com/0xtlt/forge).
set -euo pipefail

WORKDIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_BASE="${TMPDIR:-/tmp}/forge-bench"
SKIP=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --workdir) WORKDIR="$2"; shift 2 ;;
    --out)     OUT_BASE="$2"; shift 2 ;;
    --skip)    SKIP=",$2,"; shift 2 ;;
    -h|--help) sed -n '2,16p' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done

FORGE="${FORGE:-$(command -v forge || true)}"
if [[ -z "$FORGE" && -x "$HOME/.forge/bin/forge" ]]; then
  FORGE="$HOME/.forge/bin/forge"
fi
if [[ -z "$FORGE" ]]; then
  echo "forge not found — install it first (see https://github.com/0xtlt/forge)" >&2
  exit 1
fi

cd "$WORKDIR"
mkdir -p "$OUT_BASE"
STAMP="$(date +%Y%m%d-%H%M%S)"
RESULTS="$OUT_BASE/results-$STAMP.txt"
COLD_STORE="$OUT_BASE/store-$STAMP"      # discarded: guarantees an empty store
WARM_STORE="$OUT_BASE/store-warm"        # persists between runs: the "cache"

log() { printf '%s\n' "$*" | tee -a "$RESULTS"; }

timed() { # timed <label> <command...>
  local label="$1"; shift
  local start end
  start=$(date +%s)
  "$@" > "$OUT_BASE/$label.log" 2>&1 || { tail -60 "$OUT_BASE/$label.log"; return 1; }
  tail -3 "$OUT_BASE/$label.log"
  end=$(date +%s)
  echo $((end - start))
}

log "forge-bench $STAMP"
log "workdir: $WORKDIR"
log "forge:   $("$FORGE" --version | head -1)"
log "rustc:   $(rustc --version)"
log "cores:   $(nproc)"
log ""

if [[ "$SKIP" != *",llvm,"* ]]; then
  log "== llvm baseline (cargo build --release) =="
  rm -rf "$OUT_BASE/target-llvm-$STAMP"
  llvm_s=$(timed llvm-baseline \
    cargo build --release --workspace --target-dir "$OUT_BASE/target-llvm-$STAMP")
  log "llvm: ${llvm_s}s"
fi

if [[ "$SKIP" != *",cold,"* ]]; then
  log "== forge cold (empty store) =="
  rm -rf "$COLD_STORE" "$OUT_BASE/target-cold-$STAMP"
  # FORGE_STORE overrides $FORGE_HOME/config.toml, so the developer's own
  # store is neither read nor written.
  cold_s=$(FORGE_STORE="$COLD_STORE" timed forge-cold \
    "$FORGE" build --release --workspace --locked \
      --target-dir "$OUT_BASE/target-cold-$STAMP")
  log "forge cold: ${cold_s}s"
  rm -rf "$COLD_STORE"
fi

if [[ "$SKIP" != *",warm,"* ]]; then
  log "== forge warm (reused store, fresh target) =="
  mkdir -p "$WARM_STORE"
  rm -rf "$OUT_BASE/target-warm-$STAMP"
  warm_s=$(FORGE_STORE="$WARM_STORE" timed forge-warm \
    "$FORGE" build --release --workspace --locked \
      --target-dir "$OUT_BASE/target-warm-$STAMP")
  log "forge warm: ${warm_s}s  (store: $(du -sh "$WARM_STORE" | cut -f1))"

  # A second run proves the store is intact rather than merely newer.
  rm -rf "$OUT_BASE/target-warm2-$STAMP"
  warm2_s=$(FORGE_STORE="$WARM_STORE" timed forge-warm2 \
    "$FORGE" build --release --workspace --locked \
      --target-dir "$OUT_BASE/target-warm2-$STAMP")
  log "forge warm again: ${warm2_s}s"

  log "== forge test suite =="
  mkdir -p "$OUT_BASE/target-test-$STAMP"
  test_s=$(FORGE_STORE="$WARM_STORE" timed forge-test \
    "$FORGE" test --workspace --locked \
      --target-dir "$OUT_BASE/target-test-$STAMP")
  grep -E '^test result:' "$OUT_BASE/forge-test.log" \
    | awk -F'[ ;]+' '{p+=$4; f+=$6} END{print "passed="p" failed="f}' | tee -a "$RESULTS"
  log "forge test: ${test_s}s"
fi

log ""
log "summary written to $RESULTS"
