#!/usr/bin/env bash
set -euo pipefail

# Keep MSBuild project paths identical to NuGet restore paths, including /tmp symlinks.
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd -P)"
if [ -z "${UNITY_CONTENTS:-}" ]; then
  if [ -d "/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents" ]; then
    UNITY_CONTENTS="/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents"
  else
    UNITY_CONTENTS="$(ls -d /Applications/Unity/Hub/Editor/2022.3.*/Unity.app/Contents 2>/dev/null | tail -n 1 || true)"
  fi
fi
NS21="$UNITY_CONTENTS/NetStandard/ref/2.1.0/netstandard.dll"
CSC="$UNITY_CONTENTS/DotNetSdkRoslyn/csc.dll"
NET6="$(ls -d "$UNITY_CONTENTS/NetCoreRuntime/shared/Microsoft.NETCore.App/"* 2>/dev/null | tail -n 1 || true)"
TMP_OUT="/tmp/hcgf-ultra-verify-$$"
mkdir -p "$TMP_OUT"
trap 'rm -rf "$TMP_OUT"' EXIT

export DOTNET_CLI_HOME="/tmp/dotnet-home"
export NUGET_PACKAGES="/tmp/nuget-pkgs"
export GOCACHE="/tmp/go-build-cache"

ANALYZER_DLL="$REPO_ROOT/Packages/com.hcgf.framework/Tools/Analyzers/HCGF.Codegen.dll"
# Stable source ordering and deterministic PE metadata keep independent runners comparable.
collect_codegen_sources() {
  local LC_ALL=C
  CODEGEN_SRCS=("$REPO_ROOT"/Tools/DotNet/HCGF.Codegen/*.cs)
}
collect_codegen_sources

if [ -f "${CODEGEN_SRCS[0]}" ]; then
  echo "=== [1/5] Rebuild Roslyn 4.3.1 HCGF.Codegen.dll ==="
  mkdir -p "$(dirname "$ANALYZER_DLL")"
  dotnet "$CSC" -nologo -target:library -deterministic+ -langversion:9.0 -warnaserror -noconfig -nostdlib \
    -r:"$NET6/System.Private.CoreLib.dll" -r:"$NET6/System.Runtime.dll" \
    -r:"$NET6/System.Linq.dll" -r:"$NET6/System.Collections.dll" \
    -r:"$NET6/System.Collections.Immutable.dll" -r:"$NET6/netstandard.dll" \
    -r:"$UNITY_CONTENTS/DotNetSdkRoslyn/Microsoft.CodeAnalysis.dll" \
    -r:"$UNITY_CONTENTS/DotNetSdkRoslyn/Microsoft.CodeAnalysis.CSharp.dll" \
    -out:"$TMP_OUT/HCGF.Codegen.dll" \
    "${CODEGEN_SRCS[@]}"
  if ! cmp -s "$TMP_OUT/HCGF.Codegen.dll" "$ANALYZER_DLL"; then
    if [ "${HCGF_CHECK_PACKAGED_ANALYZER:-0}" = 1 ]; then
      echo "Packaged HCGF.Codegen.dll differs from source. Rebuild with the pinned Unity compiler before packaging." >&2
      exit 1
    fi
    cp "$TMP_OUT/HCGF.Codegen.dll" "$ANALYZER_DLL"
  fi
elif [ "${HCGF_CHECK_PACKAGED_ANALYZER:-0}" = 1 ]; then
  echo "Cannot verify packaged analyzer without HCGF.Codegen sources." >&2
  exit 1
else
  echo "=== [1/5] Roslyn HCGF.Codegen sources not found; skipping ==="
fi

API_DIR_ARG=""
KERNEL_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Kernel" -name '*.cs' 2>/dev/null || true)
if [ -n "$KERNEL_SRCS" ] && [ -f "$ANALYZER_DLL" ]; then
  echo "=== [2/5] Verify Unity 2022.3 netstandard2.1 Compilation (-warnaserror) ==="
  dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
    -r:"$NS21" -analyzer:"$ANALYZER_DLL" \
    -out:"$TMP_OUT/HCGF.Kernel.dll" $KERNEL_SRCS

  CONTRACTS_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Contracts" -name '*.cs' 2>/dev/null || true)
  if [ -n "$CONTRACTS_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Contracts.dll" \
      "$REPO_ROOT/Tools/DotNet/HCGF.Contracts.CompileVerify/UniTaskCompileStub.cs" $CONTRACTS_SRCS
    API_DIR_ARG="--api-dir $TMP_OUT"
  fi

  RUNTIME_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Runtime" -name '*.cs' 2>/dev/null || true)
  if [ -n "$RUNTIME_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Runtime.dll" $RUNTIME_SRCS
  fi

  TOOLING_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Tools/ToolingCore" -name '*.cs' 2>/dev/null || true)
  if [ -n "$TOOLING_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Tooling.Core.dll" $TOOLING_SRCS
  fi

  GAMECORE_SRCS=$(find "$REPO_ROOT/Assets/Game/Core" -name '*.cs' 2>/dev/null || true)
  if [ -n "$GAMECORE_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/Game.Core.dll" $GAMECORE_SRCS
  fi

  ACME_BP_SRCS=$(find "$REPO_ROOT/Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass/Runtime" -name '*.cs' 2>/dev/null || true)
  if [ -n "$ACME_BP_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/Acme.BattlePass.dll" $ACME_BP_SRCS
  fi

  for mod in Config Network Platform UI Audio Analytics Debug Economy; do
    MOD_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Modules/$mod" -name '*.cs' 2>/dev/null || true)
    if [ -n "$MOD_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.$mod.dll" $MOD_SRCS
    fi
  done

  for adp in native wechat douyin; do
    ADP_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.$adp/Runtime" -name '*.cs' 2>/dev/null || true)
    if [ -n "$ADP_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Platform.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.Adapter.$adp.dll" $ADP_SRCS
    fi
  done

  ONLINE_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.online/Runtime" -maxdepth 2 -name '*.cs' -not -path '*/Simulation/*' 2>/dev/null || true)
  if [ -n "$ONLINE_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Online.dll" $ONLINE_SRCS
  fi

  ONLINE_SIM_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.online/Runtime/Simulation" -name '*.cs' 2>/dev/null || true)
  if [ -n "$ONLINE_SIM_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Online.Simulation.dll" $ONLINE_SIM_SRCS
  fi

  MON_CORE_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.monetization/Runtime/Core" -name '*.cs' 2>/dev/null || true)
  if [ -n "$MON_CORE_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Monetization.Core.dll" $MON_CORE_SRCS
  fi

  MON_ADS_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.monetization/Runtime/Ads" -name '*.cs' 2>/dev/null || true)
  if [ -n "$MON_ADS_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -r:"$TMP_OUT/HCGF.Monetization.Core.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Monetization.Ads.dll" $MON_ADS_SRCS
  fi

  MON_IAP_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.monetization/Runtime/Purchases" -name '*.cs' 2>/dev/null || true)
  if [ -n "$MON_IAP_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -r:"$TMP_OUT/HCGF.Monetization.Core.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Monetization.Purchases.dll" $MON_IAP_SRCS
  fi

  MON_OPP_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.monetization/Runtime/Opportunities" -name '*.cs' 2>/dev/null || true)
  if [ -n "$MON_OPP_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Monetization.Opportunities.dll" $MON_OPP_SRCS
  fi

  MON_SIM_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.monetization/Runtime/Simulation" -name '*.cs' 2>/dev/null || true)
  if [ -n "$MON_SIM_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Monetization.Simulation.dll" $MON_SIM_SRCS
  fi

  ALGO_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.algorithms/Runtime" -name '*.cs' 2>/dev/null || true)
  if [ -n "$ALGO_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Algorithms.dll" $ALGO_SRCS
  fi

  FEAT_TPL_SRCS=$(find "$REPO_ROOT/Tools/Templates/Features" -name '*.cs' 2>/dev/null || true)
  if [ -n "$FEAT_TPL_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/Game.FeatureTemplates.Verify.dll" $FEAT_TPL_SRCS
  fi

  for starter in 01_Prototype 02_IAA 03_Hybrid; do
    ST_CORE=$(find "$REPO_ROOT/Samples/Starters/$starter/Assets/Game/Core" -name '*.cs' 2>/dev/null || true)
    ST_FEAT=$(find "$REPO_ROOT/Samples/Starters/$starter/Assets/Game/Features" -name '*.cs' 2>/dev/null || true)
    if [ -n "$ST_CORE" ] && [ -n "$ST_FEAT" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/Starter.$starter.Core.dll" $ST_CORE
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.UI.dll" \
        -r:"$TMP_OUT/Starter.$starter.Core.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/Starter.$starter.Features.dll" $ST_FEAT
    fi
  done

  YOO_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.yooasset/Runtime" -maxdepth 1 -name '*.cs' 2>/dev/null || true)
  if [ -n "$YOO_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Adapter.YooAsset.dll" $YOO_SRCS
  fi

  # Compile SDK-gated Bridge assemblies against compile-only stubs so #if HCGF_HAS_* code never bitrots!
  STUB_SRC="$REPO_ROOT/Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs"
  if [ -f "$STUB_SRC" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -define:UNITY_5_3_OR_NEWER \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Contracts.dll" \
      -out:"$TMP_OUT/HCGF.BridgeStubs.dll" \
      "$STUB_SRC" "$REPO_ROOT/Packages/com.hcgf.framework/Runtime/Settings/HcgfModuleSettingsAsset.cs"

    WX_BRIDGE_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.wechat/Runtime/Bridge" -name '*.cs' 2>/dev/null || true)
    if [ -n "$WX_BRIDGE_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -define:UNITY_5_3_OR_NEWER\;HCGF_HAS_WECHAT_SDK \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" \
        -r:"$TMP_OUT/HCGF.Platform.dll" -r:"$TMP_OUT/HCGF.Adapter.wechat.dll" -r:"$TMP_OUT/HCGF.BridgeStubs.dll" \
        -analyzer:"$ANALYZER_DLL" -out:"$TMP_OUT/HCGF.Adapter.WeChat.Bridge.dll" $WX_BRIDGE_SRCS
    fi

    DY_BRIDGE_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.douyin/Runtime/Bridge" -name '*.cs' 2>/dev/null || true)
    if [ -n "$DY_BRIDGE_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -define:UNITY_5_3_OR_NEWER\;HCGF_HAS_DOUYIN_SDK \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" \
        -r:"$TMP_OUT/HCGF.Platform.dll" -r:"$TMP_OUT/HCGF.Adapter.douyin.dll" -r:"$TMP_OUT/HCGF.BridgeStubs.dll" \
        -analyzer:"$ANALYZER_DLL" -out:"$TMP_OUT/HCGF.Adapter.Douyin.Bridge.dll" $DY_BRIDGE_SRCS
    fi

    YOO_BRIDGE_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.yooasset/Runtime/Bridge" -name '*.cs' 2>/dev/null || true)
    if [ -n "$YOO_BRIDGE_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -define:UNITY_5_3_OR_NEWER\;HCGF_HAS_YOOASSET \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" \
        -r:"$TMP_OUT/HCGF.Adapter.YooAsset.dll" -r:"$TMP_OUT/HCGF.BridgeStubs.dll" \
        -analyzer:"$ANALYZER_DLL" -out:"$TMP_OUT/HCGF.Adapter.YooAsset.Bridge.dll" $YOO_BRIDGE_SRCS
    fi

    # Compile UI (with R3 + PrimeTween + TMP) and Audio under UNITY_5_3_OR_NEWER
    UI_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Modules/UI" -name '*.cs' 2>/dev/null || true)
    if [ -n "$UI_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -define:UNITY_5_3_OR_NEWER\;HCGF_HAS_R3\;HCGF_HAS_PRIMETWEEN \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" \
        -r:"$TMP_OUT/HCGF.BridgeStubs.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.UI.UnityR3PrimeTween.dll" $UI_SRCS
    fi

    AUDIO_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.framework/Modules/Audio" -name '*.cs' 2>/dev/null || true)
    if [ -n "$AUDIO_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -define:UNITY_5_3_OR_NEWER \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" \
        -r:"$TMP_OUT/HCGF.BridgeStubs.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.Audio.Unity.dll" $AUDIO_SRCS
    fi
  fi
  echo "  [OK] Unity netstandard2.1 + SDK Bridge assemblies compiled with 0 warnings."
else
  echo "=== [2/5] Unity netstandard2.1 compilation skipped (Kernel or Codegen missing) ==="
fi

echo "=== [3/5] Run Pure .NET Verification Suites ==="
TEST_PROJS=$(find "$REPO_ROOT/Tools/DotNet/Tests" -maxdepth 2 -name '*.csproj' 2>/dev/null | sort || true)
if [ -n "$TEST_PROJS" ]; then
  for csproj in $TEST_PROJS; do
    proj_dir="$(dirname "$csproj")"
    proj_name="$(basename "$csproj" .csproj)"
    echo "--- $proj_name ---"
    dotnet msbuild "$csproj" -t:Restore -m:1 -nr:false -v:quiet
    dotnet msbuild "$csproj" -m:1 -nr:false -p:UseSharedCompilation=false -v:quiet
    dotnet "$proj_dir/bin/Debug/net9.0/$proj_name.dll" | tee -a "$TMP_OUT/tests.log"
  done
  "$REPO_ROOT/Tools/Scripts/check_v2_regressions.sh" "$TMP_OUT/tests.log"
else
  echo "No pure .NET test suites found" >&2
  exit 1
fi

echo "--- Standalone Pulse consumer ---"
dotnet run --project "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/Verification/Pulse/Pulse.csproj" -c Release

echo "=== [4/5] Run Zero-Waiver Baseline, Lock & Anti-Drift Gate ==="
GATE_CSPROJ="$REPO_ROOT/Tools/DotNet/HCGF.BaselineGate/HCGF.BaselineGate.csproj"
dotnet msbuild "$GATE_CSPROJ" -t:Restore -m:1 -nr:false -v:quiet
dotnet msbuild "$GATE_CSPROJ" -m:1 -nr:false -p:UseSharedCompilation=false -v:quiet
dotnet "$REPO_ROOT/Tools/DotNet/HCGF.BaselineGate/bin/Debug/net9.0/HCGF.BaselineGate.dll" $API_DIR_ARG

CLI_CSPROJ="$REPO_ROOT/Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj"
if [ -f "$CLI_CSPROJ" ]; then
  dotnet msbuild "$CLI_CSPROJ" -t:Restore -m:1 -nr:false -v:quiet
  dotnet msbuild "$CLI_CSPROJ" -m:1 -nr:false -p:UseSharedCompilation=false -v:quiet
  CLI_DLL="$REPO_ROOT/Tools/DotNet/HCGF.Cli/bin/Debug/net9.0/HCGF.Cli.dll"
  dotnet "$CLI_DLL" ownership --project "$REPO_ROOT"
  if [ -f "$REPO_ROOT/ProjectSettings/HCGF/hcgf-lock.json" ]; then
    dotnet "$CLI_DLL" lock --verify --project "$REPO_ROOT"
  fi
  dotnet "$CLI_DLL" doctor --release --project "$REPO_ROOT"
  dotnet "$CLI_DLL" platform validate --project "$REPO_ROOT"
  SAMPLE="$REPO_ROOT/Samples/Verification/OrbitMergeFlagship"
  echo "=== Check standalone sample package links, lock, tables and platform profiles ==="
  dotnet "$CLI_DLL" ownership --project "$SAMPLE"
  dotnet "$CLI_DLL" lock --verify --project "$SAMPLE"
  dotnet "$CLI_DLL" config check --project "$SAMPLE"
  dotnet "$CLI_DLL" doctor --project "$SAMPLE"
  dotnet "$CLI_DLL" platform validate --project "$SAMPLE"
fi

if command -v node >/dev/null 2>&1; then
  echo "=== [5a/5] Run Node Verification Suites ==="
  for suite in $(find "$REPO_ROOT/Tools/Verification" -maxdepth 3 -name '*.test.cjs' | sort); do
    echo "--- $(basename "$suite") ---"
    node --test "$suite"
  done
fi

if command -v sqlite3 >/dev/null 2>&1 && [ -f "$REPO_ROOT/Tools/Verification/orbit-order-collisions.test.sql" ]; then
  echo "=== [5b/5] Run SQLite Order Collision Verification ==="
  sqlite3 :memory: < "$REPO_ROOT/Tools/Verification/orbit-order-collisions.test.sql"
fi

if [ -f "$REPO_ROOT/Server/hcgf-bff/go.mod" ]; then
  echo "=== [5/5] Run Go + Gin BFF Tests (-race) ==="
  (cd "$REPO_ROOT/Server/hcgf-bff" && go test -race -v ./...)
else
  echo "=== [5/5] Go BFF not present; skipping ==="
fi

echo "=== ALL HCGF ULTRA VERIFICATION GATES PASSED ==="
