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
