#!/usr/bin/env bash
set -euo pipefail

# Runs Unity EditMode and PlayMode tests in an isolated copy under /tmp for BOTH:
#   1. Host project (framework + starter Boot.unity tests)
#   2. Standalone Sample project (Samples/OrbitMergeFlagship with real OrbitMergeFlagship.unity PlayMode tests)

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
ISO_DIR="/tmp/hcgf-ultra-unity-test-$$"
MODE="${1:-all}" # edit | play | sample | all

if [ ! -x "$UNITY_BIN" ]; then
  echo "[ERROR] Unity binary not found at: $UNITY_BIN" >&2
  exit 1
fi

trap 'rm -rf "$ISO_DIR"' EXIT
mkdir -p "$ISO_DIR"

echo "=== Copying isolated Unity workspace to $ISO_DIR ==="
rsync -a \
  --exclude '/Library/' \
  --exclude '/Temp/' \
  --exclude '/Logs/' \
  --exclude '/UserSettings/' \
  --exclude '/.git/' \
  --exclude '/TargetPlatforms/' \
  --exclude '/Server/' \
  --exclude 'Samples/*/Library/' \
  --exclude 'Samples/*/Temp/' \
  --exclude 'Samples/*/Logs/' \
  --exclude 'Samples/*/UserSettings/' \
  --exclude 'Tools/DotNet/**/bin/' \
  --exclude 'Tools/DotNet/**/obj/' \
  "$REPO_ROOT/" "$ISO_DIR/"

run_platform() {
  local proj_path="$1"
  local label="$2"
  local platform="$3"
  local results="$ISO_DIR/TestResults-${label}-${platform}.xml"
  local logfile="$ISO_DIR/Unity-${label}-${platform}.log"
  local timeout_sec="${UNITY_TEST_TIMEOUT_SEC:-300}"
  echo "=== Running Unity Batchmode [$label] $platform Tests (timeout=${timeout_sec}s) ==="
  set +e
  "$UNITY_BIN" -batchmode -nographics -projectPath "$proj_path" \
    -runTests -testPlatform "$platform" \
    -testResults "$results" \
    -logFile "$logfile" &
  local unity_pid=$!

  local elapsed=0
  local timed_out=0
  while kill -0 "$unity_pid" 2>/dev/null; do
    if [ "$elapsed" -ge "$timeout_sec" ]; then
      timed_out=1
      echo "[ERROR] Unity [$label] $platform timed out after ${timeout_sec}s; terminating PID $unity_pid..." >&2
      kill -TERM "$unity_pid" 2>/dev/null || true
      sleep 2
      kill -KILL "$unity_pid" 2>/dev/null || true
      break
    fi
    sleep 1
    elapsed=$((elapsed + 1))
  done

  wait "$unity_pid"
  local rc=$?
  set -e

  if [ "$timed_out" -eq 1 ] || [ ! -f "$results" ]; then
    echo "[ERROR] Unity [$label] $platform test results missing (exit=$rc, timed_out=$timed_out). Tail of log:" >&2
    grep -E "error CS|Compiler Error" "$logfile" | head -n 30 >&2 || tail -n 60 "$logfile" >&2 || true
    exit 1
  fi

  local summary
  summary=$(grep -m1 '<test-run ' "$results" || true)
  echo "  Result ($label/$platform): $summary"
  if [ "$rc" -ne 0 ]; then
    echo "[ERROR] Unity [$label] $platform tests failed (exit=$rc)." >&2
    grep -E '<failure|<message>' "$results" | head -n 30 >&2 || true
    exit 1
  fi
}

case "$MODE" in
  edit)
    run_platform "$ISO_DIR" "Host" EditMode
    ;;
  play)
    run_platform "$ISO_DIR" "Host" PlayMode
    ;;
  sample)
    run_platform "$ISO_DIR/Samples/OrbitMergeFlagship" "SampleFlagship" PlayMode
    ;;
  all)
    run_platform "$ISO_DIR" "Host" EditMode
    run_platform "$ISO_DIR" "Host" PlayMode
    if [ -d "$ISO_DIR/Samples/OrbitMergeFlagship" ]; then
      run_platform "$ISO_DIR/Samples/OrbitMergeFlagship" "SampleFlagship" PlayMode
    fi
    ;;
  *)
    echo "Usage: $0 [edit|play|sample|all]" >&2
    exit 2
    ;;
esac

echo "=== ALL ISOLATED UNITY TESTS PASSED ==="
