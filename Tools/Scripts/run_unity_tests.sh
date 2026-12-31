#!/usr/bin/env bash
set -euo pipefail

# Runs Unity tests in isolated projects under /tmp:
#   1. Host project (framework + starter Boot.unity tests)
#   2. Prototype (TapForge UI and window transition PlayMode tests)
#   3. Standalone Sample project (Samples/Verification/OrbitMergeFlagship with real OrbitMergeFlagship.unity PlayMode tests)

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
ISO_DIR="$(mktemp -d /tmp/hcgf-ultra-unity-test.XXXXXXXX)"
MODE="${1:-all}" # edit | play | starter | sample | perf | all

if [ ! -x "$UNITY_BIN" ]; then
  echo "[ERROR] Unity binary not found at: $UNITY_BIN" >&2
  exit 1
fi

bff_pid=""
trail_pid=""
# The isolated HTTP fixture must not inherit manual HTTPS experiments.
unset HCGF_TLS_CERT_FILE HCGF_TLS_KEY_FILE HCGF_TEST_BFF_HTTPS
unset HCGF_TRAIL_REPAIR HCGF_TRAIL_PORT HCGF_TEST_RESUME_GRANT
cleanup() {
  if [[ -n "$trail_pid" ]]; then
    kill "$trail_pid" 2>/dev/null || true
    wait "$trail_pid" 2>/dev/null || true
  fi
  if [[ -n "$bff_pid" ]]; then
    kill "$bff_pid" 2>/dev/null || true
    wait "$bff_pid" 2>/dev/null || true
  fi
  rm -rf "$ISO_DIR"
}
trap cleanup EXIT

# Confirm each isolated Order Lab push twice. The game never receives the webhook secret.
confirm_test_push_orders() {
  local orders order attempt count=0
  orders=$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT order_id FROM iap_orders
    WHERE scope_id GLOB 'com.studio.orders__memory__lab_*' AND status='PENDING'
      AND store_id IN ('wechat_midas','douyin_pay') AND product_id IN ('gems_500','no_ads_pack')") || return 1
  while IFS= read -r order; do
    [[ "$order" =~ ^ordB_[a-f0-9]+$ ]] || return 1
    for attempt in 1 2; do
      printf 'header = "X-Webhook-Secret: %s"\n' "$refund_secret" |
        curl -q -fsS --noproxy '*' --max-time 3 -K - -H 'Content-Type: application/json' \
          --data "{\"orderId\":\"$order\"}" -o /dev/null \
          "http://127.0.0.1:$HCGF_TEST_BFF_PORT/v1/iap/webhook/push" || return 1
    done
    count=$((count + 1))
  done <<< "$orders"
  [[ "$count" == 3 ]] || return 1
  touch "$HCGF_TEST_REFUND_MARKER.push.done"
}

# Cancel the second lab account's unpaid order without providing the game any webhook credentials.
cancel_test_push_order() {
  local order
  order=$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT order_id FROM iap_orders
    WHERE scope_id GLOB 'com.studio.orders__memory__lab_*' AND status='PENDING'
      AND store_id='douyin_pay' AND product_id='gems_500'") || return 1
  [[ "$order" =~ ^ordB_[a-f0-9]+$ ]] || return 1
  printf 'header = "X-Webhook-Secret: %s"\n' "$refund_secret" |
    curl -q -fsS --noproxy '*' --max-time 3 -K - -H 'Content-Type: application/json' \
      --data "{\"orderId\":\"$order\",\"revocationId\":\"lab_unpaid\"}" -o /dev/null \
      "http://127.0.0.1:$HCGF_TEST_BFF_PORT/v1/iap/refund" || return 1
  [[ "$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT status FROM iap_orders WHERE order_id='$order'")" == CANCELLED ]] || return 1
  touch "$HCGF_TEST_REFUND_MARKER.cancel.done"
}

# The game only signals readiness. Resolve the synthetic order in the private test DB.
refund_test_bundle() {
  local order event reply
  order=$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT order_id FROM iap_orders WHERE product_id='starter_pack' AND store_id='apple' AND status='PAID' AND receipt_token LIKE 'sample-only-%' ORDER BY rowid DESC LIMIT 1") || return 1
  [[ "$order" =~ ^ordA_[a-f0-9]+$ ]] || return 1
  # Confirm an invalid event cannot poison the refund feed, then exercise
  # Unity's maximum OperationId length through the real HTTP sync and replay.
  local max_event code
  printf -v max_event 'lab_%0156d' 1
  [[ "${#max_event}" == 160 ]] || return 1
  for event in 'bad/key' "${max_event}x"; do
    code=$(printf 'header = "X-Webhook-Secret: %s"\n' "$refund_secret" |
      curl -q -sS --noproxy '*' --max-time 3 -K - -H 'Content-Type: application/json' \
        --data "{\"orderId\":\"$order\",\"revocationId\":\"$event\"}" -o /dev/null -w '%{http_code}' \
        "http://127.0.0.1:$HCGF_TEST_BFF_PORT/v1/iap/refund") || return 1
    [[ "$code" == 400 ]] || return 1
  done
  [[ "$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT status FROM iap_orders WHERE order_id='$order'")" == PAID ]] || return 1
  echo "  Confirmed invalid refund keys rejected (400), order still PAID"
  for event in "$max_event" "$max_event" lab_alias; do
    reply=$(printf 'header = "X-Webhook-Secret: %s"\n' "$refund_secret" |
      curl -q -fsS --noproxy '*' --max-time 3 -K - -H 'Content-Type: application/json' \
        --data "{\"orderId\":\"$order\",\"revocationId\":\"$event\"}" \
        "http://127.0.0.1:$HCGF_TEST_BFF_PORT/v1/iap/refund") || return 1
    [[ "$reply" == *'"status":"refunded"'* ]] || return 1
  done
  # Preserve the exact frozen document for a separate partial-bundle read after storage recovery.
  sqlite3 -bail "$ISO_DIR/test.db" "CREATE TABLE fixture_bundle AS SELECT order_id, grants_json FROM iap_orders
    WHERE order_id='$order' AND status='REFUNDED' AND grant_count=2;" || return 1
  [[ "$(sqlite3 -readonly "$ISO_DIR/test.db" 'SELECT COUNT(*) FROM fixture_bundle')" == 1 ]] || return 1
  # Only the runner can interrupt storage in its disposable database.
  sqlite3 -bail "$ISO_DIR/test.db" 'BEGIN IMMEDIATE; ALTER TABLE wallets RENAME TO offline_wallets; ALTER TABLE revocations RENAME TO offline_revocations; COMMIT;' || return 1
  touch "$HCGF_TEST_REFUND_MARKER.done"
}

start_bff() {
  refund_secret=$(openssl rand -hex 24)
  export HCGF_TEST_SESSION_MARKER="$ISO_DIR/session.request"
  export HCGF_TEST_REFUND_MARKER="$ISO_DIR/refund.request"
  (cd "$REPO_ROOT/Server/hcgf-bff" && go build -o "$ISO_DIR/bff" ./cmd/hcgf-bff)
  HCGF_BIND_HOST=127.0.0.1 PORT=0 HCGF_ALLOW_INSECURE_DEV_AUTH=true HCGF_DEV_METEOR_INTERVAL=4 \
    HCGF_WEBHOOK_SECRET="$refund_secret" HCGF_CATALOG_PATH="" HCGF_SQLITE_PATH="$ISO_DIR/test.db" \
    "$ISO_DIR/bff" >"$ISO_DIR/bff.log" 2>&1 &
  bff_pid=$!
  for ((i=0; i<100; i++)); do
    HCGF_TEST_BFF_PORT=$(sed -n 's/.*listening on 127\.0\.0\.1:\([0-9]*\)$/\1/p' "$ISO_DIR/bff.log")
    if [[ -n "$HCGF_TEST_BFF_PORT" ]]; then
      export HCGF_TEST_BFF_PORT
      return
    fi
    kill -0 "$bff_pid" 2>/dev/null || break
    sleep 0.1
  done
  cat "$ISO_DIR/bff.log" >&2
  exit 1
}


echo "=== Copying isolated Unity workspace to $ISO_DIR ==="
rsync -a \
  --exclude '/Library/' \
  --exclude '/Temp/' \
  --exclude '/Logs/' \
  --exclude '/UserSettings/' \
  --exclude '/.git/' \
  --exclude '/.local/' \
  --exclude '/TargetPlatforms/' \
  --exclude '/Server/' \
  --exclude 'Samples/*/Library/' \
  --exclude 'Samples/*/Temp/' \
  --exclude 'Samples/*/Logs/' \
  --exclude 'Samples/*/UserSettings/' \
  --exclude 'Samples/*/*/Library/' \
  --exclude 'Samples/*/*/Temp/' \
  --exclude 'Samples/*/*/Logs/' \
  --exclude 'Samples/*/*/UserSettings/' \
  --exclude 'Tools/DotNet/**/bin/' \
  --exclude 'Tools/DotNet/**/obj/' \
  "$REPO_ROOT/" "$ISO_DIR/"

record_orbit_inputs() {
  if [[ -n "${ORBIT_EVIDENCE_DIR:-}" && ( "$MODE" == sample || "$MODE" == all ) ]]; then
    node "$REPO_ROOT/Tools/Verification/orbit-baseline.cjs" "$1" Editor "$ISO_DIR"
  fi
}
record_orbit_inputs begin

# Use the same packages as the host but never mix the two Game.* assembly sets.
if [[ "$MODE" == starter || "$MODE" == all ]]; then
  starter="$ISO_DIR/Starter"
  mkdir -p "$starter/Assets"
  cp -R "$ISO_DIR/Packages" "$ISO_DIR/ProjectSettings" "$starter/"
  cp -R "$ISO_DIR/Samples/Starters/01_Prototype/Assets/Game" "$starter/Assets/"
  cp -R "$ISO_DIR/Tools/Verification/StarterPlayMode" "$starter/Assets/"
fi

# Optional APFS copy-on-write snapshots of UPM dependencies only. No shared writable
# Library, imported assemblies, test results or editor locks. Unity still resolves the manifest.
if [[ "${HCGF_CLONE_PACKAGE_CACHE:-}" == 1 ]]; then
  [[ "$(uname -s)" == Darwin ]] || { echo "[ERROR] Package cache cloning requires macOS."; exit 1; }
  clone_package_cache() {
    local src="$REPO_ROOT/$1/Library/PackageCache" dst="$ISO_DIR/${2:-$1}/Library"
    [[ -d "$src" && ! -L "$src" ]] || return 0
    mkdir -p "$dst"
    cp -cR "$src" "$dst/PackageCache"
  }
  if [[ "$MODE" != sample && "$MODE" != starter ]]; then clone_package_cache .; fi
  if [[ "$MODE" == starter || "$MODE" == all ]]; then clone_package_cache . Starter; fi
  if [[ "$MODE" == sample || "$MODE" == all ]]; then clone_package_cache Samples/Verification/OrbitMergeFlagship; fi
fi

# Optional local SDK validation. Never change the source project's manifest or package cache.
if [[ -n "${HCGF_YOOASSET_SOURCE:-}" && ( "$MODE" == sample || "$MODE" == all ) ]]; then
  grep -Eq '"name"[[:space:]]*:[[:space:]]*"com.tuyoogame.yooasset"' "$HCGF_YOOASSET_SOURCE/package.json"
  sdk_dir="$ISO_DIR/Samples/Verification/OrbitMergeFlagship/Packages/com.tuyoogame.yooasset"
  mkdir "$sdk_dir"
  rsync -a "$HCGF_YOOASSET_SOURCE/" "$sdk_dir/"
fi

start_trail_server() {
  local package
  package=$(sed -n 's/^\[OrbitMerge\] Offline Trail built at //p' "$ISO_DIR/TrailBuild.log" | head -1)
  [[ -d "$package" && "$package" == */Library/OrbitTrailBundles/*/BuiltIn/OrbitTrailDemo ]] || return 1
  # Move the generated files out of the disposable Unity project before PlayMode.
  mv "$package" "$ISO_DIR/trail-origin"
  (cd "$REPO_ROOT/Server/hcgf-bff" && go build -o "$ISO_DIR/trail-server" ./cmd/trail-assets)
  "$ISO_DIR/trail-server" "$ISO_DIR/trail-origin" >"$ISO_DIR/trail.log" 2>&1 &
  trail_pid=$!
  for ((i=0; i<100; i++)); do
    HCGF_TRAIL_PORT=$(sed -n 's/.*listening on 127\.0\.0\.1:\([0-9]*\)$/\1/p' "$ISO_DIR/trail.log")
    if [[ -n "$HCGF_TRAIL_PORT" ]]; then export HCGF_TRAIL_PORT; return; fi
    kill -0 "$trail_pid" 2>/dev/null || break
    sleep 0.1
  done
  cat "$ISO_DIR/trail.log" >&2
  return 1
}

if [[ "${HCGF_YOOASSET_OFFLINE:-}" == 1 && "${HCGF_YOOASSET_REMOTE:-}" == 1 ]]; then
  echo "[ERROR] Choose one Trail package mode."
  exit 1
fi
if [[ "${HCGF_YOOASSET_OFFLINE:-}" == 1 || "${HCGF_YOOASSET_REMOTE:-}" == 1 ]]; then
  if [[ -z "${sdk_dir:-}" ]]; then
    echo "[ERROR] Built Trail requires sample or all and HCGF_YOOASSET_SOURCE."
    exit 1
  fi
  echo "=== Building Trail AssetBundles ==="
  if ! "$UNITY_BIN" -batchmode -nographics -job-worker-count 2 -quit \
    -projectPath "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" \
    -executeMethod Game.YooTrail.YooTrail.BuildOffline -logFile "$ISO_DIR/TrailBuild.log"; then
    grep -E 'error CS|error HCGF|Exception|[Ee]rror|[Ff]ailed' "$ISO_DIR/TrailBuild.log" | tail -25 || true
    exit 1
  fi
  grep -F '[OrbitMerge] Offline Trail built at' "$ISO_DIR/TrailBuild.log"
  if [[ "${HCGF_YOOASSET_REMOTE:-}" == 1 ]]; then start_trail_server; fi
fi

run_platform() {
  local proj_path="$1"
  local label="$2"
  local platform="$3"
  if [[ "$label" == SampleFlagship ]]; then start_bff; fi
  local extra=()
  if [[ "$label" == Performance ]]; then
    extra=(-testFilter 'Performance_ModuleRegistration;Performance_HudIdleAndInbox;Trail_Buttons_Restart_Win_Unload_Reenter_AndExit')
  fi
  if [[ "$label" == Grant* ]]; then extra=(-testFilter LocalGoBff_GrantIntent_SurvivesPlayerRestart); fi
  if [[ "$label" == TrailWarm || "$label" == TrailRepair ]]; then
    extra=(-testFilter Trail_Buttons_Restart_Win_Unload_Reenter_AndExit)
  fi
  local results="$ISO_DIR/TestResults-${label}-${platform}.xml"
  local logfile="$ISO_DIR/Unity-${label}-${platform}.log"
  local timeout_sec="${UNITY_TEST_TIMEOUT_SEC:-300}"
  echo "=== Running Unity Batchmode [$label] $platform Tests (timeout=${timeout_sec}s) ==="
  set +e
  "$UNITY_BIN" -batchmode -nographics -job-worker-count 2 -projectPath "$proj_path" \
    -runTests -testPlatform "$platform" ${extra[@]+"${extra[@]}"} \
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
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_SESSION_MARKER.offline" && ! -f "$HCGF_TEST_SESSION_MARKER.offline.done" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" 'ALTER TABLE sessions RENAME TO offline_sessions;' &&
        touch "$HCGF_TEST_SESSION_MARKER.offline.done"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_SESSION_MARKER.restore" && ! -f "$HCGF_TEST_SESSION_MARKER.restore.done" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" 'ALTER TABLE offline_sessions RENAME TO sessions;' &&
        touch "$HCGF_TEST_SESSION_MARKER.restore.done"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.cancel" && ! -f "$HCGF_TEST_REFUND_MARKER.cancel.done" && ! -f "$ISO_DIR/cancel.failed" ]]; then
      cancel_test_push_order || { echo "[ERROR] Isolated cancellation failed"; touch "$ISO_DIR/cancel.failed"; }
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.poll" && ! -f "$HCGF_TEST_REFUND_MARKER.poll.done" ]]; then
      # Leave the other channels pending. Only this test order should fail to poll.
      sqlite3 -bail "$ISO_DIR/test.db" "UPDATE iap_orders SET status='FIXTURE_UNAVAILABLE'
        WHERE scope_id GLOB 'com.studio.orders__memory__lab_*' AND store_id='douyin_pay'
        AND status='PENDING' AND product_id='gems_500';" &&
        [[ "$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT COUNT(*) FROM iap_orders WHERE status='FIXTURE_UNAVAILABLE'")" == 1 ]] &&
        touch "$HCGF_TEST_REFUND_MARKER.poll.done"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.push" && ! -f "$HCGF_TEST_REFUND_MARKER.push.done" && ! -f "$ISO_DIR/push.failed" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" "UPDATE iap_orders SET status='PENDING' WHERE status='FIXTURE_UNAVAILABLE';" &&
      confirm_test_push_orders || { echo "[ERROR] Isolated push fixture failed"; touch "$ISO_DIR/push.failed"; }
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER" && ! -f "$HCGF_TEST_REFUND_MARKER.done" && ! -f "$ISO_DIR/refund.failed" ]]; then
      refund_test_bundle || { echo "[ERROR] Isolated refund fixture failed"; touch "$ISO_DIR/refund.failed"; }
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.repair" && ! -f "$HCGF_TEST_REFUND_MARKER.repaired" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" 'BEGIN IMMEDIATE;
        UPDATE iap_orders SET grants_json=(SELECT grants_json FROM fixture_bundle),order_id=order_id||1 WHERE order_id=(SELECT order_id FROM fixture_bundle);
        COMMIT;' && touch "$HCGF_TEST_REFUND_MARKER.repaired"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.relink" && ! -f "$HCGF_TEST_REFUND_MARKER.relinked" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" 'BEGIN IMMEDIATE;
        UPDATE iap_orders SET order_id=(SELECT order_id FROM fixture_bundle) WHERE order_id=(SELECT order_id||1 FROM fixture_bundle);
        CREATE TABLE fixture_events AS SELECT rowid AS original_row,* FROM revocations WHERE order_id=(SELECT order_id FROM fixture_bundle);
        DELETE FROM revocations WHERE order_id=(SELECT order_id FROM fixture_bundle);
        DROP TABLE fixture_bundle; COMMIT;' && touch "$HCGF_TEST_REFUND_MARKER.relinked"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.events" && ! -f "$HCGF_TEST_REFUND_MARKER.events.done" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" 'BEGIN IMMEDIATE;
        INSERT INTO revocations(rowid,revocation_id,scope_id,order_id,created_at_ms,entitlement_id)
          SELECT original_row,revocation_id,scope_id,order_id,created_at_ms,entitlement_id FROM fixture_events;
        DROP TABLE fixture_events; COMMIT;' && touch "$HCGF_TEST_REFUND_MARKER.events.done"
    fi
    if [[ "$label" == SampleFlagship && -f "$HCGF_TEST_REFUND_MARKER.restore" && ! -f "$HCGF_TEST_REFUND_MARKER.online" ]]; then
      sqlite3 -bail "$ISO_DIR/test.db" "BEGIN IMMEDIATE; ALTER TABLE offline_wallets RENAME TO wallets; ALTER TABLE offline_revocations RENAME TO revocations;
        UPDATE iap_orders SET grants_json=json_remove(grants_json, '\$[1]') WHERE order_id=(SELECT order_id FROM fixture_bundle);
        COMMIT;" &&
        touch "$HCGF_TEST_REFUND_MARKER.online"
    fi
    sleep 1
    elapsed=$((elapsed + 1))
  done

  wait "$unity_pid"
  local rc=$?
  set -e

  if [ "$timed_out" -eq 1 ] || [ ! -f "$results" ]; then
    echo "[ERROR] Unity [$label] $platform test results missing (exit=$rc, timed_out=$timed_out). Tail of log:" >&2
    grep -E "error CS|error HCGF|Compiler Error" "$logfile" | head -n 30 >&2 || tail -n 60 "$logfile" >&2 || true
    exit 1
  fi

  local summary
  summary=$(grep -m1 '<test-run ' "$results" || true)
  echo "  Result ($label/$platform): $summary"
  if [[ -n "${HCGF_TEST_RESULTS_DIR:-}" ]]; then
    mkdir -p "$HCGF_TEST_RESULTS_DIR"
    cp "$results" "$HCGF_TEST_RESULTS_DIR/"
  fi
  if [[ "$label" == Starter ]]; then
    local required_case
    for required_case in GameScopeOpensPlayableTapForge ReopenWaitsForHideCompletion FactoryViewSkipsPrefabLoad; do
      if ! grep -Eq "<test-case .* name=\"$required_case\".*result=\"Passed\"" "$results"; then
        echo "[ERROR] Missing or unsuccessful Starter regression $required_case" >&2
        rc=1
      fi
    done
  fi
  if [[ "$label" == TrailRepair ]]; then
    cat "$ISO_DIR/trail.log"
    if ! grep -Fq '[OrbitMerge] Remote Trail outage rejected before opening scene' "$logfile" ||
       ! grep -Fq '[OrbitMerge] Remote Trail one bundle restored' "$logfile" ||
       ! grep -Fq '[OrbitMerge] Remote Trail scene and marker bundles loaded' "$logfile" ||
       [[ $(grep -c '\.bundle' "$ISO_DIR/trail.log" || true) != 9 ||
          $(grep -c 'backup 503 .*orbittrailmarker_.*\.bundle' "$ISO_DIR/trail.log" || true) != 1 ||
          $(grep -c 'primary 503 .*orbittrailmarker_.*\.bundle' "$ISO_DIR/trail.log" || true) != 4 ||
          $(grep -c 'backup serve .*orbittrailmarker_.*\.bundle' "$ISO_DIR/trail.log" || true) != 2 ]]; then
      echo "[ERROR] Expected to download only the missing marker bundle."
      cat "$ISO_DIR/trail.log"
      rc=1
    else
      echo "  Only the missing marker bundle downloaded again."
    fi
  fi
  if [[ "$label" == TrailWarm ]]; then
    if ! grep -Fq '[OrbitMerge] Remote Trail cache reused' "$logfile" ||
       ! grep -Fq '[OrbitMerge] Remote Trail scene and marker bundles loaded' "$logfile" ||
       grep -Fq '[OrbitMerge] Remote Trail two bundles cached' "$logfile" ||
       [[ $(grep -c '\.bundle' "$ISO_DIR/trail.log" || true) != 4 ]]; then
      echo "[ERROR] Restart did not reuse both cached Trail bundles."
      cat "$ISO_DIR/trail.log"
      rc=1
    else
      echo "  Restart loaded both Trail bundles without new bundle requests."
    fi
  fi
  if [[ "$label" == SampleFlagship && -n "${HCGF_YOOASSET_SOURCE:-}" ]]; then
    if [[ "${HCGF_YOOASSET_OFFLINE:-}" == 1 ]] && ! grep -F '[OrbitMerge] Missing Trail bundle rejected before opening scene' "$logfile"; then
      echo "[ERROR] Missing file recovery was not exercised."
      rc=1
    fi
    if [[ "${HCGF_YOOASSET_OFFLINE:-}" == 1 ]] && ! grep -F '[OrbitMerge] Offline Trail scene and marker bundles loaded' "$logfile"; then
      echo "[ERROR] Missing runtime evidence for offline Trail bundles."
      rc=1
    fi
    if [[ "${HCGF_YOOASSET_REMOTE:-}" == 1 ]]; then
      cat "$ISO_DIR/trail.log"
      for event in "two bundles cached" "cache reused" "scene and marker bundles loaded"; do
        if ! grep -Fq "[OrbitMerge] Remote Trail $event" "$logfile"; then
          echo "[ERROR] Missing remote Trail evidence: $event"
          rc=1
        fi
      done
      for asset in orbittrailmarker scenes_orbittrail; do
        if [[ $(grep -c "primary 503 .*${asset}_.*\.bundle" "$ISO_DIR/trail.log" || true) != 1 ||
              $(grep -c "backup serve .*${asset}_.*\.bundle" "$ISO_DIR/trail.log" || true) != 1 ]]; then
          echo "[ERROR] Expected one outage and one backup download for $asset."
          rc=1
        fi
      done
    fi
    if ! grep -Fq '[OrbitMerge] YooAsset Trail manifest ready: 2 tagged assets' "$logfile"; then
      echo "[ERROR] YooAsset Trail did not reach the tagged manifest."
      grep -Ei 'Exception|YooAsset.*failed' "$logfile" | tail -12 || true
      rc=1
    else
      echo "  YooAsset Trail manifest confirmed (scene and prefab, trail tag)."
    fi
  fi
  if [[ "$label" == Performance ]]; then
    grep -Fq '[PERF] Hybrid registrationAllocations=' "$logfile" && grep -Fq '[PERF] sceneToHudMs=' "$logfile" && grep -Fq '[PERF] Trail cycles=20' "$logfile" || rc=1
  fi
  if [[ "$label" == SampleFlagship || "$label" == Performance ]]; then
    grep -E '^\[PERF\]' "$logfile" || true
  fi
  if [[ "$label" == SampleFlagship ]] && ! grep -E '^\[OrbitMerge\] Debug Lab inspected [1-9][0-9]* registered and [0-9]+ disabled modules' "$logfile"; then
    echo "[ERROR] Missing Debug Lab module inspection."
    rc=1
  fi
  if [[ "$label" == SampleFlagship ]]; then
    if ! grep -F '[OrbitMerge] Final ledger write retried without duplicate payment or grant' "$logfile"; then
      echo "[ERROR] Missing post-acknowledgement storage recovery assertions."
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Unpaid cancellation preserved repurchase without refund callback' "$logfile"; then
      echo "[ERROR] Missing cancellation replay assertions."
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Push replay settled three orders once' "$logfile"; then
      echo "[ERROR] Missing push settlement assertions."
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Storage outage preserved paid balance and rights' "$logfile"; then
      echo "[ERROR] Missing storage outage assertions."
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Incomplete refund retained both items and entitlement' "$logfile"; then
      echo "[ERROR] Missing frozen refund recovery" >&2
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Detached refund retained both items and entitlement' "$logfile"; then
      echo "[ERROR] Missing detached refund recovery" >&2
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Missing reversal retained both items and entitlement' "$logfile"; then
      echo "[ERROR] Missing reversal recovery was not exercised" >&2
      rc=1
    fi
    if ! grep -F '[OrbitMerge] Refund replay retained repurchase and wallet matched' "$logfile"; then
      echo "[ERROR] Missing refund webhook and replay assertions."
      rc=1
    fi
    local slide_provider=Local
    if [[ -n "${HCGF_YOOASSET_SOURCE:-}" ]]; then slide_provider=YooAsset; fi
    if ! grep -F "[OrbitMerge] Single Slide solved 4/8/11, Merge restarted, additive retry OK: $slide_provider" "$logfile"; then
      echo "[ERROR] Missing Single scene round trip for $slide_provider."
      rc=1
    fi
    local required_case
    if ! grep -Fq '[OrbitMerge] BFF board restored on fresh disk, reloaded and protected' "$logfile"; then
      echo "[ERROR] Missing cross-device board recovery evidence"
      rc=1
    else
      echo "  Confirmed BFF board recovery and conflict protection"
    fi
    for required_case in Network_StalledLoopback_Timeout_And_Cancel_While_Paused \
      EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas \
      Duel_WinOnce_Restart_AndReturn_ThroughHud \
      Expedition_RefreshesWhileOpen_StopsWhenCached \
      Expedition_Suspend_Settle_Upgrade_AndDailyChest \
      Expedition_Reload_Rollback_AndOfflineStamina \
      Prism_Mirrors_BurstThrottle_And_Three_Stages Prism_AllMirrorLayouts_HaveOneSolutionPerStage \
      Pulse_Chain_Loss_Retry_And_Three_Stages Pulse_Exhaustive_Budget_And_Ring_History \
      Stages_Switch_Clears_Action_And_Resets_The_Previous_Game; do
      if ! grep -Eq "<test-case .* name=\"$required_case\".*result=\"Passed\"" "$results"; then
        echo "[ERROR] Missing or unsuccessful gameplay test $required_case" >&2
        rc=1
      else
        echo "  Confirmed $required_case"
      fi
    done
    local outage_sessions
    outage_sessions=$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT count(*) FROM sessions WHERE scope_id GLOB 'session-outage-*'")
    echo "  Session storage outage issued sessions = $outage_sessions"
    if [[ "$outage_sessions" != 1 ]]; then
      echo "[ERROR] Session storage recovery requires exactly one login" >&2
      rc=1
    fi
    for required_case in LocalGoBff_MigrationPreservesConflictingOrders LocalGoBff_RetiredGuest_CannotResumeCommerce LocalGoBff_SessionStorageOutage_RetainsTokenAndSave LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation LocalGoBff_OrderLab_ReceiptBinding_AndLostAck LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play LocalGoBff_ArchiveRace_Conflict_Union_And_Replay; do
      if ! grep -Eq "<test-case .* name=\"$required_case\".*result=\"Passed\"" "$results"; then
        echo "[ERROR] Missing or unsuccessful Go BFF integration test $required_case" >&2
        tail -20 "$ISO_DIR/bff.log" >&2
        rc=1
      else
        echo "  Confirmed $required_case"
      fi
    done
  fi
  if [[ "$label" == SampleFlagship || "$label" == Grant* ]]; then
    local expected actual
    # Every fresh grant service would need a new session before contacting the BFF.
    # Count sessions as well as rewards so even an idempotent extra replay is visible.
    case "$label" in
      SampleFlagship) expected="0|0|0" ;;
      GrantStart) expected="1|7|1" ;;
      GrantResume|GrantDone) expected="1|7|2" ;;
    esac
    actual=$(sqlite3 -readonly "$ISO_DIR/test.db" "SELECT
      (SELECT count(*) FROM authoritative_rewards WHERE source='rewarded_ad:resume_v1'),
      (SELECT COALESCE(sum(balance),0) FROM wallets WHERE scope_id GLOB 'com.studio.orders__restart__*' AND item_id='vip_gems'),
      (SELECT count(*) FROM sessions WHERE scope_id GLOB 'com.studio.orders__restart__*')")
    echo "  $label grant operations|gems|sessions = $actual"
    if ! grep -Eq '<test-case .* name="LocalGoBff_GrantIntent_SurvivesPlayerRestart".*result="Passed"' "$results" ||
       [[ "$actual" != "$expected" ]]; then
      echo "[ERROR] $label expected grant recovery state $expected"
      rc=1
    fi
  fi
  if [[ "$rc" -ne 0 || "$summary" != *'result="Passed"'* || "$summary" != *'passed="'[1-9]* ]]; then
    grep -E '\[OrbitMerge\] Remote Trail|Exception:|Failed download' "$logfile" | tail -20 || true
    echo "[ERROR] Unity [$label] $platform tests failed (exit=$rc)." >&2
    grep -A 12 -E '<test-case .*result="Failed"|<message>' "$results" | tail -n 60 >&2 || true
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
  starter)
    run_platform "$starter" "Starter" PlayMode
    ;;
  perf)
    run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "Performance" PlayMode
    ;;
  sample)
    run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "SampleFlagship" PlayMode
    ;;
  all)
    run_platform "$ISO_DIR" "Host" EditMode
    run_platform "$ISO_DIR" "Host" PlayMode
    run_platform "$starter" "Starter" PlayMode
    run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "SampleFlagship" PlayMode
    ;;
  *)
    echo "Usage: $0 [edit|play|starter|sample|perf|all]" >&2
    exit 2
    ;;
esac

if [[ -n "$bff_pid" ]]; then
  for phase in GrantStart GrantResume GrantDone; do
    HCGF_TEST_RESUME_GRANT="$phase" run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "$phase" PlayMode
  done
fi

if [[ "${HCGF_YOOASSET_REMOTE:-}" == 1 ]]; then
  run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "TrailWarm" PlayMode
  # Identify the disposable cache entry by content, independent of SDK hash layout.
  cache_root="$ISO_DIR/Samples/Verification/OrbitMergeFlagship/Library/OrbitTrailBundles"
  while IFS= read -r -d '' entry; do
    if cmp -s "$entry" "$ISO_DIR"/trail-origin/*orbittrailmarker_*.bundle; then
      mv "$(dirname "$entry")" "$ISO_DIR/removed-marker"
      break
    fi
  done < <(find "$cache_root" -type f -path '*/Cache/*' -print0)
  [[ -d "$ISO_DIR/removed-marker" ]] || { echo "[ERROR] Cached marker missing."; exit 1; }
  touch "$ISO_DIR/trail-origin/backup.offline"
  export HCGF_TRAIL_REPAIR=1
  run_platform "$ISO_DIR/Samples/Verification/OrbitMergeFlagship" "TrailRepair" PlayMode
fi
record_orbit_inputs finish
echo "=== ALL ISOLATED UNITY TESTS PASSED ==="
