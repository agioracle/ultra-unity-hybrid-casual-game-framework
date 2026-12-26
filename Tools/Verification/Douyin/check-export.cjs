// Offline validation of the development player before importing it into the IDE.
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const root = process.argv[2];
const game = path.join(root, "tt-minigame");
const read = name => JSON.parse(fs.readFileSync(path.join(game, name), "utf8"));
const expected = process.env.DOUYIN_APP_ID;
if (expected && read("project.config.json").appid !== expected)
  throw new Error("Exported AppID differs from the selected Douyin test AppID");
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
  const bytes = fs.readFileSync(path.join(dir, files[0]));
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
