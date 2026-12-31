#!/usr/bin/env bash
set -euo pipefail

# Generates real Unity scene assets for BOTH:
#   1. Host starter project: Assets/Game/Scenes/Boot.unity + EditorBuildSettings.asset
#   2. Standalone Flagship Sample: Samples/Verification/OrbitMergeFlagship/Assets/Game/Scenes/OrbitMergeFlagship.unity
# Runs inside isolated /tmp copies so it NEVER conflicts with an open Unity Editor lockfile.

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
ISO_DIR="/tmp/hcgf-ultra-scene-gen-$$"

if [ ! -x "$UNITY_BIN" ]; then
  echo "[ERROR] Unity binary not found at: $UNITY_BIN" >&2
  exit 1
fi

trap 'rm -rf "$ISO_DIR"' EXIT
mkdir -p "$ISO_DIR"

echo "=== Copying isolated workspace (Host + Packages + Standalone Sample) to $ISO_DIR ==="
rsync -a \
  --exclude '/Library/' \
  --exclude '/Temp/' \
  --exclude '/Logs/' \
  --exclude '/UserSettings/' \
  --exclude '/.git/' \
  --exclude '/TargetPlatforms/' \
  --exclude '/Server/' \
  --exclude 'Samples/Verification/*/Library/' \
  --exclude 'Samples/Verification/*/Temp/' \
  --exclude 'Samples/Verification/*/Logs/' \
  --exclude 'Samples/Verification/*/UserSettings/' \
  --exclude 'Tools/DotNet/**/bin/' \
  --exclude 'Tools/DotNet/**/obj/' \
  "$REPO_ROOT/" "$ISO_DIR/"

echo "=== [1/2] Building Host Assets/Game/Scenes/Boot.unity ==="
if ! "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$ISO_DIR" \
  -executeMethod HCGF.Studio.Editor.BootSceneBuilderMenu.BuildBootSceneBatchmode \
  -logFile "$ISO_DIR/Unity-BootScene.log"; then
  grep -E "error CS|Compiler Error" "$ISO_DIR/Unity-BootScene.log" | head -n 30 >&2 || tail -n 40 "$ISO_DIR/Unity-BootScene.log" >&2
  exit 1
fi

mkdir -p "$REPO_ROOT/Assets/Game/Scenes"
cp "$ISO_DIR/Assets/Game/Scenes/Boot.unity" "$REPO_ROOT/Assets/Game/Scenes/Boot.unity"
cp "$ISO_DIR/Assets/Game/Scenes/Boot.unity.meta" "$REPO_ROOT/Assets/Game/Scenes/Boot.unity.meta"
cp "$ISO_DIR/ProjectSettings/EditorBuildSettings.asset" "$REPO_ROOT/ProjectSettings/EditorBuildSettings.asset"

SAMPLE_ISO="$ISO_DIR/Samples/Verification/OrbitMergeFlagship"
if [ -d "$SAMPLE_ISO" ]; then
  echo "=== [2/2] Building Standalone Samples/Verification/OrbitMergeFlagship/Assets/Game/Scenes/OrbitMergeFlagship.unity ==="
  if ! "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$SAMPLE_ISO" \
    -executeMethod Game.Editor.OrbitMergeSceneBuilder.BuildScene \
    -logFile "$ISO_DIR/Unity-FlagshipScene.log"; then
    grep -E "error CS|Compiler Error" "$ISO_DIR/Unity-FlagshipScene.log" | head -n 30 >&2 || tail -n 40 "$ISO_DIR/Unity-FlagshipScene.log" >&2
    exit 1
  fi

  mkdir -p "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/Assets/Game/Scenes"
  cp "$SAMPLE_ISO/Assets/Game/Scenes/OrbitMergeFlagship.unity" "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/Assets/Game/Scenes/OrbitMergeFlagship.unity"
  cp "$SAMPLE_ISO/Assets/Game/Scenes/OrbitMergeFlagship.unity.meta" "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/Assets/Game/Scenes/OrbitMergeFlagship.unity.meta"
  cp "$SAMPLE_ISO/ProjectSettings/EditorBuildSettings.asset" "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/ProjectSettings/EditorBuildSettings.asset"
  rsync -a --include='*/' --include='*.meta' --exclude='*' \
    "$SAMPLE_ISO/Assets/" "$REPO_ROOT/Samples/Verification/OrbitMergeFlagship/Assets/"
fi

echo "=== Generated real Boot.unity & Standalone OrbitMergeFlagship.unity successfully ==="
