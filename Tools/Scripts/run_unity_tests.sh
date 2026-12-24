#!/usr/bin/env bash
set -euo pipefail

# Runs Unity EditMode and PlayMode tests in an isolated copy under /tmp so it NEVER
# conflicts with an open Unity Editor's Temp/UnityLockfile.

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
ISO_DIR="/tmp/hcgf-ultra-unity-test-$$"
MODE="${1:-all}" # edit | play | all

if [ ! -x "$UNITY_BIN" ]; then
  echo "[ERROR] Unity binary not found at: $UNITY_BIN" >&2
  exit 1
fi

trap 'rm -rf "$ISO_DIR"' EXIT
mkdir -p "$ISO_DIR"

echo "=== Copying isolated Unity workspace to $ISO_DIR ==="
rsync -a \
  --exclude 'Library/' \
  --exclude 'Temp/' \
  --exclude 'Logs/' \
  --exclude 'UserSettings/' \
  --exclude '.git/' \
  --exclude 'TargetPlatforms/' \
  --exclude 'Server/' \
  --exclude 'Samples/' \
  --exclude 'Tools/DotNet/**/bin/' \
  --exclude 'Tools/DotNet/**/obj/' \
  "$REPO_ROOT/" "$ISO_DIR/"

run_platform() {
  local platform="$1"
  local results="$ISO_DIR/TestResults-${platform}.xml"
  local logfile="$ISO_DIR/Unity-${platform}.log"
  echo "=== Running Unity Batchmode $platform Tests ==="
  set +e
  "$UNITY_BIN" -batchmode -nographics -projectPath "$ISO_DIR" \
    -runTests -testPlatform "$platform" \
    -testResults "$results" \
    -logFile "$logfile"
  local rc=$?
  set -e

  if [ ! -f "$results" ]; then
    echo "[ERROR] Unity $platform test results missing (exit=$rc). Tail of log:" >&2
    tail -n 60 "$logfile" >&2 || true
    exit 1
  fi

  local summary
  summary=$(grep -m1 '<test-run ' "$results" || true)
  echo "  Result ($platform): $summary"
  if [ "$rc" -ne 0 ]; then
    echo "[ERROR] Unity $platform tests failed (exit=$rc)." >&2
    grep -E '<failure|<message>' "$results" | head -n 30 >&2 || true
    exit 1
  fi
}

case "$MODE" in
  edit) run_platform EditMode ;;
  play) run_platform PlayMode ;;
  all)  run_platform EditMode; run_platform PlayMode ;;
  *) echo "Usage: $0 [edit|play|all]" >&2; exit 2 ;;
esac

echo "=== ISOLATED UNITY TEST RUN PASSED ==="
