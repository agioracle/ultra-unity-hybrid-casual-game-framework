// Verify the SDK emitted the current player, not just a project template.
const fs = require("node:fs");
const path = require("node:path");
const zlib = require("node:zlib");
const assert = require("node:assert/strict");
const root = process.argv[2];
const game = path.join(root, "minigame");
const player = path.join(root, "webgl", "Build");
const config = JSON.parse(fs.readFileSync(path.join(game, "game.json"), "utf8"));
const script = fs.readFileSync(path.join(game, "game.js"), "utf8");
assert.ok(!script.includes("ORBIT_LOCAL_INPUT_TRACE_") && !script.includes("[OrbitInput]") &&
  !script.includes("[OrbitWorker]") && !script.includes("Orbit calibration"),
  "Local input trace is present in the exported game.js");
const runtime = fs.readFileSync(path.join(game, "webgl.wasm.framework.unityweb.js"), "utf8");
for (const name of ["HcgfWeChatStorage", "writeVerified", "wx.getStorageSync", "wx.setStorageSync", "wx.removeStorageSync"])
  assert.ok(runtime.includes(name), "Missing HcgfWeChatStorage synchronous call: " + name);
// Read the SDK's flat config literal without executing the exported scripts.
const namespace = fs.readFileSync(path.join(game, "unity-namespace.js"), "utf8")
  .replace(/\/\*[\s\S]*?\*\/|\/\/[^\r\n]*/g, "");
const monitor = namespace.match(/\bunityNamespace\.monitorConfig\s*=\s*\{([^{}]*)\}/);
assert.ok(monitor, "Missing unityNamespace.monitorConfig");
function requireFlag(key, expected) {
  const entries = monitor[1].split(",").map(part => part.trim())
    .filter(part => part.split(":")[0].trim() === key);
  assert.equal(entries.length, 1, "Expected one monitorConfig." + key);
  assert.equal(entries[0].slice(entries[0].indexOf(":") + 1).trim(), String(expected),
    "Unexpected monitorConfig." + key);
}
requireFlag("showSuggestModal", process.env.ORBIT_WX_SUGGEST_MODAL === "1");
requireFlag("enableMonitor", true);
function positiveSetting(key) {
  const found = [...namespace.matchAll(new RegExp("\\b" + key + "\\s*:\\s*(\\d+)\\s*[,}]", "g"))];
  assert.equal(found.length, 1, "Expected one numeric " + key);
  const value = Number(found[0][1]);
  assert.ok(Number.isSafeInteger(value) && value > 0, "Invalid " + key);
  return value;
}
const cacheMiB = positiveSetting("maxStorage");
assert.ok(cacheMiB <= 8, "maxStorage leaves less than 2 MiB for save data");
assert.ok(positiveSetting("releaseMemorySize") <= cacheMiB * 1024 * 1024, "releaseMemorySize exceeds cache");
const appId = JSON.parse(fs.readFileSync(path.join(game, "project.config.json"), "utf8")).appid;
const bootId = script.match(/\bAPPID:\s*['"]([^'"]+)['"]/);
if (!appId || !bootId || bootId[1] !== appId ||
    (process.env.WECHAT_APP_ID && process.env.WECHAT_APP_ID !== appId))
  throw new Error("WeChat AppID mismatch between selected test project, game.js and project.config.json");
const dataSize = script.match(/\bDATA_FILE_SIZE:\s*['"](\d+)['"]/);
assert.ok(dataSize, "Missing DATA_FILE_SIZE");
const packages = new Set(config.subpackages.map(p => p.root.replace(/\/$/, "")));
function size(dir, exclude = new Set()) {
  return fs.readdirSync(dir, {withFileTypes:true}).reduce((sum, item) => {
    if (exclude.has(item.name)) return sum;
    const file = path.join(dir, item.name);
    return sum + (item.isDirectory() ? size(file) : fs.statSync(file).size);
  }, 0);
}
const mainBytes = size(game, packages);
assert.ok(mainBytes <= 4 * 1024 * 1024, "main package over 4 MiB before packaging");
for (const [name, key, source, suffix] of [
  ["wasmcode", "CODE", "webgl.wasm", "webgl.wasm.code.unityweb.wasm.br"],
  ["data-package", "DATA", "webgl.data", "webgl.data.unityweb.bin.txt"]
]) {
  assert.ok(packages.has(name), name);
  const match = script.match(new RegExp(key + "_FILE_MD5:\\s*['\"]([a-f0-9]+)['\"]"));
  assert.ok(match, key);
  const dir = path.join(game, name);
  const candidates = fs.readdirSync(dir).filter(f => f.endsWith("." + suffix));
  assert.equal(candidates.length, 1, "Expected exactly one " + suffix);
  const bytes = fs.readFileSync(path.join(game, name, match[1] + "." + suffix));
  assert.ok(bytes.length, "Empty subpackage: " + name);
  if (key === "DATA")
    assert.equal(bytes.length, Number(dataSize[1]), "DATA_FILE_SIZE differs from uncompressed data package");
  const decoded = suffix.endsWith(".br") ? zlib.brotliDecompressSync(bytes) : bytes;
  assert.ok(decoded.equals(fs.readFileSync(path.join(player, source))), source + " mismatch");
  console.log(name, bytes.length, "bytes, player matches");
}
console.log("Main folder excluding subpackages:", mainBytes, "bytes");
