#!/usr/bin/env bash
# The .NET suites register tests explicitly. A green suite must not hide a removed registration.
set -euo pipefail
log="${1:?Expected the combined .NET suite log}"
for test_name in \
  Save_ReplayWaitsForDurableClaim Wallet_ReplayWaitsForDurableClaim \
  Save_RejectsUnsupportedKeysBeforeEdit Save_SerializationFailureRollsBackEntireBatch \
  Save_FlushBeforeSessionChange Save_FailedFlushRetainsSession \
  GeneratedCollections_EnforceReadLimitOnCommit GeneratedNestedValues_EvolveWithinTheirOwnFrame \
  GeneratedMigrations_LoadThroughService_WithoutBypassingChains \
  Boot_ConsentResumeEnablesCommercialModules UI_RejectReopenWhileClosing Starters_CompileUnityFeatures
do
  if ! grep -Eq "^[[:space:]]*\[PASS\] ${test_name}[[:space:]]*$" "$log"; then
    echo "Missing or unsuccessful regression: $test_name" >&2
    exit 1
  fi
done
echo "Verified required save, migration, boot, UI and Starter regressions."
