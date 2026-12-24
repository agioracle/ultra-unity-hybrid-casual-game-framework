#!/usr/bin/env bash
set -euo pipefail

# Generates real Unity scene assets (Assets/Game/Scenes/Boot.unity and
# Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity) + EditorBuildSettings.asset
# inside an isolated /tmp copy so it NEVER conflicts with an open Unity Editor lockfile.

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
ISO_DIR="/tmp/hcgf-ultra-scene-gen-$$"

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
  --exclude '/Samples/' \
  --exclude 'Tools/DotNet/**/bin/' \
  --exclude 'Tools/DotNet/**/obj/' \
  "$REPO_ROOT/" "$ISO_DIR/"

echo "=== Building Assets/Game/Scenes/Boot.unity ==="
if ! "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$ISO_DIR" \
  -executeMethod HCGF.Studio.Editor.BootSceneBuilderMenu.BuildBootSceneBatchmode \
  -logFile "$ISO_DIR/Unity-BootScene.log"; then
  grep -E "error CS|Compiler Error" "$ISO_DIR/Unity-BootScene.log" | head -n 30 >&2 || tail -n 40 "$ISO_DIR/Unity-BootScene.log" >&2
  exit 1
fi

echo "=== Building Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity ==="
if ! "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$ISO_DIR" \
  -executeMethod HCGF.Samples.OrbitMergeFlagship.Editor.OrbitMergeFlagshipSceneBuilder.BuildFlagshipScene \
  -logFile "$ISO_DIR/Unity-FlagshipScene.log"; then
  grep -E "error CS|Compiler Error" "$ISO_DIR/Unity-FlagshipScene.log" | head -n 30 >&2 || tail -n 40 "$ISO_DIR/Unity-FlagshipScene.log" >&2
  exit 1
fi

mkdir -p "$REPO_ROOT/Assets/Game/Scenes"
cp "$ISO_DIR/Assets/Game/Scenes/Boot.unity" "$REPO_ROOT/Assets/Game/Scenes/Boot.unity"
cp "$ISO_DIR/Assets/Game/Scenes/Boot.unity.meta" "$REPO_ROOT/Assets/Game/Scenes/Boot.unity.meta"
cp "$ISO_DIR/ProjectSettings/EditorBuildSettings.asset" "$REPO_ROOT/ProjectSettings/EditorBuildSettings.asset"

cp "$ISO_DIR/Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity" "$REPO_ROOT/Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity"
cp "$ISO_DIR/Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity.meta" "$REPO_ROOT/Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity.meta"

# Also copy generated .meta files for new Assets/Samples files so GUIDs stay stable in git
rsync -a --include='*/' --include='*.meta' --exclude='*' \
  "$ISO_DIR/Assets/Samples/" "$REPO_ROOT/Assets/Samples/"

echo "=== Generated real Boot.unity & OrbitMergeFlagship.unity successfully ==="
