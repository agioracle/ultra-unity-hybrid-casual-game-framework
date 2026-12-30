#!/usr/bin/env bash
# Local TTSDK development build. Only use a standalone SDK directory.
set -euo pipefail
repo="$(cd "$(dirname "$0")/../.." && pwd)"
unity="${UNITY_BIN:-/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity}"
sdk="${1:?Usage: export_sample_douyin.sh /path/to/com.bytedance.starksdk}"
sdk="${sdk%/}"
[[ -x "$unity" && -s "$sdk/ttsdk.dll" && -s "$sdk/Editor/Tool/ttsdk_tools.dll" ]] ||
  { echo "Missing Unity or TTSDK" >&2; exit 1; }
# Only this development exporter reads the local test account. Never source shell code.
id_file="$repo/.local/orbit/douyin-appid"
if [[ -z "${DOUYIN_APP_ID:-}" && -f "$id_file" ]]; then
  DOUYIN_APP_ID=$(cat "$id_file")
  [[ -n "$DOUYIN_APP_ID" ]] || { echo "Empty local Douyin test AppID" >&2; exit 1; }
fi
if [[ -n "${DOUYIN_APP_ID:-}" ]]; then
  [[ "$DOUYIN_APP_ID" =~ ^tt[a-zA-Z0-9]+$ ]] || { echo "Invalid Douyin test AppID" >&2; exit 1; }
  export DOUYIN_APP_ID
fi
command -v node >/dev/null || { echo "Node.js required to check the development export" >&2; exit 1; }
node --test "$repo/Tools/Verification/Douyin/check-export.test.cjs"
node --test "$repo/Tools/Verification/WebGL/texture-depth.test.cjs"
root=$(mktemp -d /tmp/orbit-douyin.XXXXXXXX)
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
  node "$repo/Tools/Verification/orbit-baseline.cjs" begin Douyin "$root" "$sdk"
fi
target="$project/Assets/Plugins/ByteGame/com.bytedance.starksdk"
mkdir -p "$target" "$project/Assets/Editor"
rsync -a "$sdk/" "$target/"
if [[ -f "$sdk.meta" ]]; then cp "$sdk.meta" "$target.meta"; fi
# TTSDK 6.9.4 editor tools reference Newtonsoft.Json 13 during the first import.
# Opt in only for projects without their own copy. Do not change the shared UPM lock.
if [[ -n "${ORBIT_TT_EDITOR_JSON_DLL:-}" ]]; then
  node - "$project" "$ORBIT_TT_EDITOR_JSON_DLL" <<'NODE'
const fs = require('node:fs');
const path = require('node:path');
const [project, source] = process.argv.slice(2);
const lock = JSON.parse(fs.readFileSync(path.join(project, 'Packages/packages-lock.json'), 'utf8'));
if (lock.dependencies['com.unity.nuget.newtonsoft-json']) {
    throw new Error('Newtonsoft is already provided by UPM. Unset ORBIT_TT_EDITOR_JSON_DLL.');
}
const bytes = fs.readFileSync(source);
const hash = require('node:crypto').createHash('sha256').update(bytes).digest('hex');
if (hash !== '7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e') {
    throw new Error('Expected com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll');
}
fs.writeFileSync(path.join(project, 'Assets/Editor/Newtonsoft.Json.dll'), bytes, { flag: 'wx' });
NODE
fi
cp "$repo/Tools/Verification/Douyin/OrbitTT.cs" "$project/Assets/Editor/"
for method in Configure Export; do
  log="$root/$method.log"
  if [[ "$method" == Export ]]; then
    ORBIT_MINIGAME=Douyin "$unity" -batchmode -nographics -quit -projectPath "$project" -buildTarget WebGL \
      -logFile "$root/select.log" -executeMethod Game.Editor.OrbitMergeSceneBuilder.ConfigureDevelopmentPlayer
  fi
  "$unity" -batchmode -nographics -quit -projectPath "$project" -buildTarget WebGL \
    -logFile "$log" -executeMethod "OrbitTT.$method" || { tail -60 "$log" >&2; exit 1; }
done
test -s "$project/Library/ScriptAssemblies/HCGF.Adapter.Douyin.Bridge.dll"
out="$project/BuildTT/tt-minigame"
for file in game.js game.json project.config.json; do test -s "$out/$file"; done
node "$repo/Tools/Verification/WebGL/texture-depth.cjs" Douyin "$project/BuildTT"
node "$repo/Tools/Verification/Douyin/check-export.cjs" "$project/BuildTT"
echo "Development export: $out"

if [[ -n "${ORBIT_EVIDENCE_DIR:-}" ]]; then
  node "$repo/Tools/Verification/orbit-baseline.cjs" finish Douyin "$root" "$sdk"
fi
