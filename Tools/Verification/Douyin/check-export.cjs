// Offline validation of the development player before importing it into the IDE.
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const root = process.argv[2];
const game = path.join(root, "tt-minigame");
const read = name => JSON.parse(fs.readFileSync(path.join(game, name), "utf8"));
const expected = process.env.DOUYIN_APP_ID;
const appId = read("project.config.json").appid;
if (expected && appId !== expected)
  throw new Error("Exported AppID differs from the selected Douyin test AppID");

// Inspect the TTSDK template without executing code from the export. Its manager
// selects subpackages by name, so identical Player bytes alone are insufficient.
const script = fs.readFileSync(path.join(game, "game.js"), "utf8");
const managers = [...script.matchAll(/^[ \t]*const managerConfig\s*=\s*\{([\s\S]*?)^\s*\};/gm)];
assert.equal(managers.length, 1, "Expected one TTSDK managerConfig");
const lines = managers[0][1].replace(/\/\*[\s\S]*?\*\//g, "").split(/\r?\n/);
function field(key) {
  const entries = lines.filter(line => line.trim().split(":")[0].trim() === key);
  assert.equal(entries.length, 1, "Expected one managerConfig." + key);
  return entries[0].slice(entries[0].indexOf(":") + 1).trim().replace(/,$/, "");
}
function literal(key) {
  const match = field(key).match(/^(['"])([a-zA-Z0-9]*)\1$/);
  assert.ok(match, "Unexpected managerConfig." + key);
  return match[2];
}
assert.ok(literal("APPID") === appId, "game.js APPID differs from project.config.json");
assert.equal(literal("GAME_NAME"), "webgl", "Unexpected GAME_NAME");
assert.equal(field("loadDataPackageFromSubpackage"), "true", "Expected loadDataPackageFromSubpackage");
const dataSize = literal("DATA_FILE_SIZE");
const folders = new Set(read("game.json").subpackages.map(p => p.root.replace(/\/$/, "")));
for (const [folder, suffix, player] of [
  ["wasmcode", ".wasm", "webgl.wasm"], ["data-package", ".bin", "webgl.data"]
]) {
  assert.ok(folders.has(folder), "Missing subpackage: " + folder);
  const dir = path.join(game, folder);
  // The SDK writes an empty entry point. The simulator still requires the file.
  const entry = path.join(dir, "game.js");
  assert.ok(fs.existsSync(entry) && fs.statSync(entry).isFile(), "Missing subpackage entry: " + folder + "/game.js");
  const files = fs.readdirSync(dir).filter(f => f.endsWith(suffix));
  assert.equal(files.length, 1, "Expected exactly one " + suffix);
  const wasm = folder === "wasmcode";
  const prefix = literal(wasm ? "CODE_FILE_MD5" : "DATA_FILE_MD5");
  const tail = wasm ? ".webgl.wasm.code.unityweb.wasm" : ".webgl.data.unityweb.bin";
  assert.ok(/^[a-f0-9]+$/.test(prefix) && files[0] === prefix + tail,
    "game.js does not reference the exported subpackage: " + folder);
  const bytes = fs.readFileSync(path.join(dir, files[0]));
  if (!wasm) assert.equal(String(bytes.length), dataSize, "DATA_FILE_SIZE differs from data-package");
  assert.ok(bytes.length && bytes.equals(fs.readFileSync(path.join(root, "webgl", "Build", player))),
    "Stale or incomplete player: " + player);
  console.log(folder, bytes.length, "bytes, player matches");
}
function size(dir) {
  let total = 0;
  for (const item of fs.readdirSync(dir, {withFileTypes:true})) {
    if (dir === game && item.isDirectory() && folders.has(item.name)) continue;
    const file = path.join(dir, item.name);
    total += item.isDirectory() ? size(file) : fs.statSync(file).size;
  }
  return total;
}
const main = size(game);
assert.ok(main <= 4 * 1024 * 1024, "Development main folder exceeds 4 MiB");
console.log("Main folder excluding subpackages:", main, "bytes");
