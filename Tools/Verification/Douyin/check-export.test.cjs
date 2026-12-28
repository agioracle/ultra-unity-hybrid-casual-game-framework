'use strict';
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const test = require('node:test');

const loader = `const managerConfig = {
  APPID: "ttFixture",
  GAME_NAME: "webgl",
  DATA_FILE_SIZE: "4",
  OPT_DATA_FILE_SIZE: "$OPT_DATA_FILE_SIZE",
  DATA_FILE_MD5: "abc123",
  CODE_FILE_MD5: "def456",
  loadDataPackageFromSubpackage: true,
  ...wasmSplitValues,
};
// loadDataPackageFromSubpackage: false,`;

function check(t, script) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-tt-check-'));
  t.after(() => fs.rmSync(root, { recursive: true, force: true }));
  const game = path.join(root, 'tt-minigame');
  const player = path.join(root, 'webgl/Build');
  for (const dir of [player, path.join(game, 'wasmcode'), path.join(game, 'data-package')])
    fs.mkdirSync(dir, { recursive: true });
  const put = (file, value) => fs.writeFileSync(path.join(game, file), value);
  put('project.config.json', '{"appid":"ttFixture"}');
  put('game.json', '{"subpackages":[{"root":"wasmcode"},{"root":"data-package/"}]}');
  put('game.js', script);
  put('wasmcode/game.js', '');
  put('data-package/game.js', '');
  put('wasmcode/def456.webgl.wasm.code.unityweb.wasm', 'code');
  put('data-package/abc123.webgl.data.unityweb.bin', 'data');
  fs.writeFileSync(path.join(player, 'webgl.wasm'), 'code');
  fs.writeFileSync(path.join(player, 'webgl.data'), 'data');
  const result = spawnSync(process.execPath, [path.join(__dirname, 'check-export.cjs'), root], {
    encoding: 'utf8', env: { ...process.env, DOUYIN_APP_ID: 'ttFixture' }
  });
  assert.ifError(result.error);
  assert.doesNotMatch(result.stdout + result.stderr, /ttFixture|ttOther/);
  return result;
}

test('current TTSDK package matches its loader', t => {
  const result = check(t, loader);
  assert.equal(result.status, 0, result.stderr);
});

for (const [name, from, to, message] of [
  ['stale wasm', 'def456', '000000', /wasmcode/],
  ['stale data', 'abc123', '111111', /data-package/],
  ['wrong size', '"4"', '"5"', /DATA_FILE_SIZE/],
  ['wrong game', 'webgl', 'other', /GAME_NAME/],
  ['wrong identity', 'ttFixture', 'ttOther', /APPID/],
  ['remote data', 'true', 'false', /loadDataPackageFromSubpackage/],
  ['commented out', 'CODE_FILE_MD5:', '// CODE_FILE_MD5:', /CODE_FILE_MD5/],
  ['duplicate', 'DATA_FILE_MD5:', 'DATA_FILE_MD5: "abc123",\n  DATA_FILE_MD5:', /DATA_FILE_MD5/]
]) test('reject ' + name, t => {
  const result = check(t, loader.replace(from, to));
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, message);
});
