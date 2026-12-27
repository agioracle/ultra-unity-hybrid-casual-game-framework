'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const test = require('node:test');
const { brotliCompressSync } = require('node:zlib');
const { checkStage } = require('./orbit-release.cjs');

function fixture(t, platform = 'WeChat') {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-stage-'));
    t.after(() => fs.rmSync(root, { recursive: true, force: true }));
    const wx = platform === 'WeChat';
    const game = wx ? 'minigame' : 'tt-minigame';
    const raw = path.join(root, 'raw'), copy = path.join(root, 'copy'), archive = path.join(root, 'archive');
    const player = path.join(raw, 'webgl/Build');
    const original = path.join(raw, game), staged = path.join(copy, game);
    for (const dir of [player, original, archive]) fs.mkdirSync(dir, { recursive: true });
    const put = (dir, name, data) => fs.writeFileSync(path.join(dir, name), data);
    const config = urlCheck => JSON.stringify({ appid: 'test', setting: { urlCheck } });
    put(original, 'project.config.json', config(wx ? false : undefined));
    const js = ['texImage3D', 'texSubImage3D'].map(op =>
        "GLctx['" + op + "'](target, heap, pixels >> heapAccessShiftForWebGLHeap(heap))").join(';');
    put(player, 'webgl.framework.js', js);
    const framework = wx ? 'webgl.wasm.framework.unityweb.js' : 'webgl.framework.js';
    put(original, framework, js);
    put(player, 'webgl.wasm', 'sample');
    put(player, 'webgl.data', 'sample');
    const map = '{"0":"func.1"}';
    put(player, 'webgl.symbols.json', map);
    fs.cpSync(raw, copy, { recursive: true });
    if (wx) put(staged, 'project.config.json', config(true));
    const name = wx ? 'webgl.wasm.symbols.unityweb' : 'webgl.symbols.json';
    for (const dir of [original, archive]) {
        put(dir, name, wx ? map : '{"0":"func"}');
        if (wx) put(dir, name + '.br', brotliCompressSync(map));
    }
    const run = () => checkStage(platform, raw, copy, archive, 'test');
    return { run, put, config, raw, copy, original, staged, archive, framework, name };
}

for (const platform of ['WeChat', 'Douyin']) {
    test(platform + ' accepts only the intended changes and redacts identity', t => {
        const { run, put, config, staged } = fixture(t, platform);
        const report = run();
        assert.equal(report.symbolCount, 1);
        assert.equal(report.urlCheck, platform === 'WeChat' ? true : null);
        assert(!JSON.stringify(report).includes('test'));
        put(staged, 'project.config.json', config(false));
        assert.throws(run, /Domain checking/);
    });
    test(platform + ' checks archived symbols against the raw SDK file', t => {
        const { run, put, archive, name } = fixture(t, platform);
        put(archive, name, '{"0":"other"}');
        assert.throws(run, /Archived symbols/);
    });
}

test('stale Brotli file fails even when copied faithfully', t => {
    const { run, put, original, archive, name } = fixture(t);
    for (const dir of [original, archive]) put(dir, name + '.br', brotliCompressSync('stale'));
    assert.throws(run, /Stale compressed/);
});

test('private IDE config, extra symbols and script edits are rejected', t => {
    const { run, put, staged, name, framework } = fixture(t);
    put(staged, name, 'retained');
    assert.throws(run, /Import copy drift/);
    put(staged, framework, 'patched');
    assert.throws(run, /Unexpected framework/);
    put(staged, 'project.private.config.json', '{}');
    assert.throws(run, /private config/);
});

test('runtime symbol references require review', t => {
    const { run, put, original, staged, name } = fixture(t, 'Douyin');
    for (const dir of [original, staged]) put(dir, 'game.js', 'fetch("' + name + '")');
    assert.throws(run, /runtime symbol reference/);
});
