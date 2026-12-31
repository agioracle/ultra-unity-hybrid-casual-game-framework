#!/usr/bin/env bash
# Local development export only. Never import the SDK into the source project.
set -euo pipefail
repo="$(cd "$(dirname "$0")/../.." && pwd)"
unity="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
sdk="${1:?Usage: export_sample_wechat.sh /absolute/path/to/minigame.unitypackage}"
[[ -x "$unity" && "$sdk" = /* && -f "$sdk" ]] || { echo "Missing Unity or SDK package" >&2; exit 1; }
node --test "$repo/Tools/Verification/WeChat/check-export.test.cjs"
node --test "$repo/Tools/Verification/WebGL/texture-depth.test.cjs"
root=$(mktemp -d /tmp/orbit-wechat.XXXXXXXX)
sample=Samples/Verification/OrbitMergeFlagship
project="$root/$sample"
echo "Isolated workspace: $root"
mkdir -p "$project"
cp -R "$repo/Packages" "$root/"
rsync -a "$repo/$sample"/{Assets,Packages,ProjectSettings,Sources} "$project/"
if [[ "${ORBIT_PERF:-0}" == 1 ]]; then
  cp "$repo/Tools/Verification/OrbitPerformance.cs" "$project/Assets/Game/Bootstrap/"
fi
if [[ -n "${ORBIT_EVIDENCE_DIR:-}" ]]; then
  node "$repo/Tools/Verification/orbit-baseline.cjs" begin WeChat "$root" "$sdk"
fi
run_editor() {
  local log="$root/$1.log"
  shift
  "$unity" -batchmode -nographics -quit -projectPath "$project" -buildTarget WebGL -logFile "$log" "$@" ||
    { tail -60 "$log" >&2; exit 1; }
}
run_editor import -importPackage "$sdk"
mkdir -p "$project/Assets/Editor"
cp "$repo/Tools/Verification/WeChat/OrbitWX.cs" "$project/Assets/Editor/"
run_editor configure -executeMethod OrbitWX.Configure
ORBIT_MINIGAME=WeChat run_editor select -executeMethod Game.Editor.OrbitMergeSceneBuilder.ConfigureDevelopmentPlayer
run_editor export -executeMethod OrbitWX.Export
test -s "$project/Library/ScriptAssemblies/HCGF.Adapter.WeChat.Bridge.dll"
out="$project/BuildWX/minigame"
for file in game.js game.json project.config.json; do test -s "$out/$file"; done
if grep -Fq '$DEPLOY_URL' "$out/game.js"; then
  echo "Missing deployment URL in game.js" >&2
  exit 1
fi
echo "Development export: $out"
node "$repo/Tools/Verification/WebGL/texture-depth.cjs" WeChat "$project/BuildWX"
node "$repo/Tools/Verification/WeChat/check-export.cjs" "$project/BuildWX"

if [[ -n "${ORBIT_EVIDENCE_DIR:-}" ]]; then
  node "$repo/Tools/Verification/orbit-baseline.cjs" finish WeChat "$root" "$sdk"
fi
