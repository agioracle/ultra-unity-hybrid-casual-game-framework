'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { inventory, differences, compare } = require('./orbit-baseline.cjs');

test('detects scene edits, missing profile and extra generated source even when timestamps agree', t => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-proof-'));
    t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
    const put = (name, value) => {
        const file = path.join(dir, name);
        fs.writeFileSync(file, value);
        fs.utimesSync(file, 1, 1);
    };
    put('game.unity', 'A');
    put('profile.json', '{}');
    const first = inventory(dir, ['.']);
    put('game.unity', 'B');
    fs.unlinkSync(path.join(dir, 'profile.json'));
    put('selection.g.cs', 'stale');
    assert.deepEqual(differences(first, inventory(dir, ['.'])).sort(),
        ['./game.unity', './profile.json', './selection.g.cs']);
});

test('rejects differing inputs, resolved dependencies, network profiles and missing exports', () => {
    const records = ['Editor', 'WeChat', 'Douyin'].map(platform => ({
        platform, baseline: 'a', lock: 'b', effective: platform, output: platform, profile: { https: true }
    }));
    compare(records);
    for (const patch of [{ baseline: 'c' }, { lock: 'c' }, { profile: { https: false } }, { output: null }])
        assert.throws(() => compare([records[0], records[1], { ...records[2], ...patch }]));
    assert.throws(() => compare([records[0], records[1], records[1]]));
});

test('rejects missing URP settings, a host reference and a regenerated settings GUID', t => {
    const { renderSettingsGuid } = require('./orbit-baseline.cjs');
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-render-'));
    t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
    const asset = path.join(dir, 'Assets/UniversalRenderPipelineGlobalSettings.asset');
    const graphics = path.join(dir, 'ProjectSettings/GraphicsSettings.asset');
    for (const file of [asset, graphics]) fs.mkdirSync(path.dirname(file));
    const guid = 'a'.repeat(32), other = 'b'.repeat(32);
    const point = id => fs.writeFileSync(graphics,
        '    UnityEngine.Rendering.Universal.UniversalRenderPipeline: {fileID: 11400000, guid: ' + id + ', type: 2}\n');
    fs.writeFileSync(asset + '.meta', 'guid: ' + guid);
    point(other);
    assert.throws(() => renderSettingsGuid(dir), /Missing URP/);
    fs.writeFileSync(asset, '--- !u!114 &11400000\n');
    assert.throws(() => renderSettingsGuid(dir), /reference/);
    point(guid);
    const initial = renderSettingsGuid(dir);
    assert.equal(initial, guid);
    fs.writeFileSync(asset + '.meta', 'guid: ' + other);
    point(other);
    assert.throws(() => renderSettingsGuid(dir, initial), /regenerated/);
});

test('keeps pre-existing Unity metadata immutable while allowing SDK additions', () => {
    const records = ['Editor', 'WeChat', 'Douyin'].map(platform => ({
        platform, baseline: 'a', lock: 'b', effective: platform, output: platform,
        profile: { port: 0, https: false, ads: 'sim' }
    }));
    const game = 'Samples/Verification/OrbitMergeFlagship/Assets/Game/Core/OrbitMergeBoard.cs.meta';
    const adapter = 'Packages/com.hcgf.adapter.wechat/Runtime.meta';
    const original = { [game]: 'game', [adapter]: 'adapter' };
    records[1].changedFiles = { 'Samples/Verification/OrbitMergeFlagship/Assets/SDK/New.cs.meta': 'new' };
    compare(records, original);
    records[2].changedFiles = { [game]: 'modified' };
    assert.throws(() => compare(records, original), /metadata/);
    records[2].changedFiles = { [adapter]: null };
    assert.throws(() => compare(records, original), /metadata/);
});
