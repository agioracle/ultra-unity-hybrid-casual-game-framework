// Read-only check of an Orbit non-development export before IDE import.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const { brotliDecompressSync } = require('node:zlib');
const { inventory, differences } = require('./orbit-baseline.cjs');
const { adapt } = require('./WebGL/texture-depth.cjs');

function checkStage(platform, raw, copy, archive, appId) {
    assert(['WeChat', 'Douyin'].includes(platform), 'Specify WeChat or Douyin');
    assert(appId && appId.trim(), 'Supply the expected test AppID');
    const wx = platform === 'WeChat';
    const game = wx ? 'minigame' : 'tt-minigame';
    const player = 'webgl/Build/';
    const roots = [raw, copy, archive].map(p => fs.realpathSync(p) + path.sep);
    for (const [i, root] of roots.entries())
        assert(!roots.some((other, j) => i !== j && root.startsWith(other)), 'Use separate directories');
    const expected = inventory(raw, [game, 'webgl']);
    const actual = inventory(copy, [game, 'webgl']);
    const read = (root, name) => fs.readFileSync(path.join(root, name), 'utf8');
    const project = game + '/project.config.json';
    const config = JSON.parse(read(raw, project));
    const staged = JSON.parse(read(copy, project));
    assert(config.appid === appId && staged.appid === appId, 'Unexpected test AppID');
    assert(!actual[game + '/project.private.config.json'], 'Remove IDE private config from the import copy');
    if (wx) {
        assert(typeof config.setting?.urlCheck === 'boolean', 'Missing WeChat urlCheck');
        config.setting.urlCheck = true;
    }
    assert(staged.setting?.urlCheck === true || (!wx && !Object.hasOwn(staged.setting || {}, 'urlCheck')),
        'Domain checking disabled or invalid');
    assert(require('node:util').isDeepStrictEqual(config, staged), 'Unexpected project config changes');
    delete expected[project];
    delete actual[project];

    const name = wx ? 'webgl.wasm.symbols.unityweb' : 'webgl.symbols.json';
    const symbols = wx ? [name, name + '.br'] : [name];
    const archived = inventory(archive, symbols);
    for (const file of symbols) {
        assert(archived[file] === expected[game + '/' + file], 'Archived symbols differ from SDK: ' + file);
        delete expected[game + '/' + file];
    }
    const map = player + 'webgl.symbols.json';
    const sdk = JSON.parse(read(archive, name));
    const keys = Object.keys(sdk);
    assert(keys.length && keys.every(k => /^\d+$/.test(k) && typeof sdk[k] === 'string' && sdk[k]),
        'Invalid SDK symbol map');
    // Douyin rewrites some demangled names. Compare IDs and retain both versions.
    assert.deepEqual(keys, Object.keys(JSON.parse(read(raw, map))), 'Player symbol IDs differ');
    if (wx) {
        assert(archived[name] === expected[map], 'WeChat symbol map differs from Player');
        assert(brotliDecompressSync(fs.readFileSync(path.join(archive, name + '.br')))
            .equals(fs.readFileSync(path.join(archive, name))), 'Stale compressed symbols');
    }
    const framework = game + '/' + (wx ? 'webgl.wasm.framework.unityweb.js' : 'webgl.framework.js');
    const fixed = adapt(read(raw, framework), read(raw, player + 'webgl.framework.js'));
    assert(read(copy, framework) === fixed, 'Unexpected framework edits or missing texture fix');
    delete expected[framework];
    delete actual[framework];
    assert.deepEqual(differences(expected, actual), [], 'Import copy drift');
    for (const file of [...Object.keys(actual), framework]) {
        if (file.startsWith(game + '/') && /\.(js|json)$/i.test(file))
            assert(!read(copy, file).includes(name), 'Review runtime symbol reference: ' + file);
    }
    return { platform, urlCheck: staged.setting?.urlCheck ?? null, symbolCount: keys.length,
        archived, playerSymbols: expected[map], wasm: expected[player + 'webgl.wasm'],
        data: expected[player + 'webgl.data'] };
}

if (require.main === module) {
    const [platform, raw, copy, archive] = process.argv.slice(2);
    assert(archive, 'Usage: node orbit-release.cjs WeChat|Douyin RAW COPY ARCHIVE');
    const report = checkStage(platform, raw, copy, archive, process.env[platform.toUpperCase() + '_APP_ID']);
    const checks = execFileSync(process.execPath, [path.join(__dirname, platform, 'check-export.cjs'), copy],
        { encoding: 'utf8' });
    console.log(JSON.stringify({ ...report, checks: checks.trim().split(/\r?\n/) }, null, 2));
}
module.exports = { checkStage };
