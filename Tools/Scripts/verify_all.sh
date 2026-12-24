#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_CONTENTS="${UNITY_CONTENTS:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents}"
NS21="$UNITY_CONTENTS/NetStandard/ref/2.1.0/netstandard.dll"
CSC="$UNITY_CONTENTS/DotNetSdkRoslyn/csc.dll"
NET6="$UNITY_CONTENTS/NetCoreRuntime/shared/Microsoft.NETCore.App/6.0.21"
TMP_OUT="/tmp/hcgf-ultra-verify-$$"
mkdir -p "$TMP_OUT"
trap 'rm -rf "$TMP_OUT"' EXIT

export DOTNET_CLI_HOME="/tmp/dotnet-home"
export NUGET_PACKAGES="/tmp/nuget-pkgs"
export GOCACHE="/tmp/go-build-cache"

ANALYZER_DLL="$REPO_ROOT/Packages/com.hcgf.framework/Tools/Analyzers/HCGF.Codegen.dll"
CODEGEN_SRCS=$(find "$REPO_ROOT/Tools/DotNet/HCGF.Codegen" -maxdepth 1 -name '*.cs' 2>/dev/null || true)

if [ -n "$CODEGEN_SRCS" ]; then
  echo "=== [1/5] Rebuild Roslyn 4.3.1 HCGF.Codegen.dll ==="
  mkdir -p "$(dirname "$ANALYZER_DLL")"
  dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
    -r:"$NET6/System.Private.CoreLib.dll" -r:"$NET6/System.Runtime.dll" \
    -r:"$NET6/System.Linq.dll" -r:"$NET6/System.Collections.dll" \
    -r:"$NET6/System.Collections.Immutable.dll" -r:"$NET6/netstandard.dll" \
    -r:"$UNITY_CONTENTS/DotNetSdkRoslyn/Microsoft.CodeAnalysis.dll" \
    -r:"$UNITY_CONTENTS/DotNetSdkRoslyn/Microsoft.CodeAnalysis.CSharp.dll" \
    -out:"$ANALYZER_DLL" \
    $CODEGEN_SRCS
else
  echo "=== [1/5] Roslyn HCGF.Codegen not present yet (M0 mode) ==="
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

  for mod in Config Network Platform UI Audio Feedback Analytics Debug; do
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

  COMM_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.commerce/Runtime" -name '*.cs' 2>/dev/null || true)
  if [ -n "$COMM_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Commerce.dll" $COMM_SRCS
  fi

  for kit in Economy CheckIn Quest Offer BattlePass LimitedEvent Achievement Season Mail Leaderboard Energy; do
    KIT_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.kits.liveops/$kit" -name '*.cs' 2>/dev/null || true)
    if [ -n "$KIT_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.Kit.$kit.dll" $KIT_SRCS
    fi
  done

  for gkit in UtilityAI Rewind Grid Simulation Timeline SpatialQuery SpawnSystem Attributes; do
    GKIT_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.kits.gameplay/$gkit" -name '*.cs' 2>/dev/null || true)
    if [ -n "$GKIT_SRCS" ]; then
      dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
        -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -analyzer:"$ANALYZER_DLL" \
        -out:"$TMP_OUT/HCGF.Kit.$gkit.dll" $GKIT_SRCS
    fi
  done

  YOO_SRCS=$(find "$REPO_ROOT/Packages/com.hcgf.adapter.yooasset/Runtime" -name '*.cs' 2>/dev/null || true)
  if [ -n "$YOO_SRCS" ]; then
    dotnet "$CSC" -nologo -target:library -langversion:9.0 -warnaserror -noconfig -nostdlib \
      -r:"$NS21" -r:"$TMP_OUT/HCGF.Kernel.dll" -r:"$TMP_OUT/HCGF.Contracts.dll" -r:"$TMP_OUT/HCGF.Runtime.dll" -analyzer:"$ANALYZER_DLL" \
      -out:"$TMP_OUT/HCGF.Adapter.YooAsset.dll" $YOO_SRCS
  fi
  echo "  [OK] Unity netstandard2.1 assemblies compiled with 0 warnings."
else
  echo "=== [2/5] Unity netstandard2.1 compilation skipped (M0 mode) ==="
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
    dotnet "$proj_dir/bin/Debug/net9.0/$proj_name.dll"
  done
else
  echo "  (No pure .NET test suites present yet in M0)"
fi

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
fi

if [ -f "$REPO_ROOT/Server/hcgf-bff/go.mod" ]; then
  echo "=== [5/5] Run Go + Gin BFF Tests ==="
  (cd "$REPO_ROOT/Server/hcgf-bff" && go test -v ./...)
else
  echo "=== [5/5] Go BFF not implemented yet (scheduled for M4) ==="
fi

echo "=== ALL HCGF ULTRA VERIFICATION GATES PASSED ==="
