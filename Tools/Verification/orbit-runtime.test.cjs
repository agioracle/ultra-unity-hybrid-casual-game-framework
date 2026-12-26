'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { createHash } = require('node:crypto');
const { inventory } = require('./orbit-baseline.cjs');
const { inspect } = require('./orbit-runtime.cjs');

function fixture(t) {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-runtime-'));
    t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
    const src = path.join(dir, 'BuildWX/minigame');
    const dst = path.join(dir, 'ide');
    fs.mkdirSync(path.join(src, 'wasmcode'), { recursive: true });
    const put = (name, value, root = dst) => fs.writeFileSync(path.join(root, name), JSON.stringify(value));
    put('project.config.json', { appid: 'test-id', setting: { urlCheck: true } }, src);
    put('game.json', {}, src);
    put('game.js', 'start', src);
    put('wasmcode/main.wasm', 'a', src);
    fs.cpSync(src, dst, { recursive: true });
    const artifacts = inventory(dir, ['BuildWX/minigame']);
    const output = createHash('sha256').update(JSON.stringify(artifacts)).digest('hex');
    const record = { platform: 'WeChat', artifacts, output };
    return { src, dst, put, record, check: () => inspect(record, src, dst, 'test-id') };
}

test('reports IDE changes and private URL override separately without exposing ID or writing files', t => {
    const { dst, put, check } = fixture(t);
    put('project.config.json', { appid: 'test-id', projectname: 'local' });
    put('project.private.config.json', { setting: { urlCheck: false } });
    const before = inventory(dst, ['.']);
    const result = check();
    assert.equal(result.matchedFilesExcludingProjectConfig, 3);
    assert.deepEqual(result.urlCheck, { exported: true, opened: null, privateOverride: false });
    assert(!JSON.stringify(result).includes('test-id'));
    assert.deepEqual(inventory(dst, ['.']), before);
});

test('rejects stale code, missing entry point and substituted subpackage', t => {
    const { put, check, dst } = fixture(t);
    put('extra.js', 'stale');
    assert.throws(check, /extra.js/);
    fs.unlinkSync(path.join(dst, 'extra.js'));
    put('wasmcode/main.wasm', 'b');
    assert.throws(check, /main.wasm/);
    put('wasmcode/main.wasm', 'a');
    fs.unlinkSync(path.join(dst, 'game.js'));
    assert.throws(check, /game.js/);
});

test('rejects a changed original even if the runtime copy matches it', t => {
    const { put, check, src } = fixture(t);
    put('game.js', 'new', src);
    put('game.js', 'new');
    assert.throws(check, /Original export changed/);
});

test('rejects stale manifest hashes', t => {
    const { check, record } = fixture(t);
    delete record.artifacts['BuildWX/minigame/game.js'];
    assert.throws(check, /Inconsistent export manifest/);
});

test('rejects wrong project or private identity and invalid check flags', t => {
    const { put, check } = fixture(t);
    put('project.private.config.json', { appid: 'other' });
    assert.throws(check, /Unexpected test AppID/);
    put('project.private.config.json', { setting: { urlCheck: 'false' } });
    assert.throws(check, /Invalid urlCheck/);
    put('project.private.config.json', {});
    put('project.config.json', { appid: 'other' });
    assert.throws(check, /Unexpected test AppID/);
});

test('ignores the known IDE log only, not executable files in its directory', t => {
    const { dst, put, check } = fixture(t);
    const log = '.plugincache/codesplit/log/';
    fs.mkdirSync(path.join(dst, log), { recursive: true });
    put(log + 'latest.log', 'diagnostic');
    check();
    put(log + 'extra.js', 'stale');
    assert.throws(check, /extra.js/);
});

test('rejects an in-place run or a linked runtime file', t => {
    const { src, dst, record, check } = fixture(t);
    assert.throws(() => inspect(record, src, src, 'test-id'), /separate IDE copy/);
    fs.unlinkSync(path.join(dst, 'game.js'));
    fs.symlinkSync(path.join(src, 'game.js'), path.join(dst, 'game.js'));
    assert.throws(check, /symlink/);
});
