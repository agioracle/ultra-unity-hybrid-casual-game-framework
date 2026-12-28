// Check the files loaded by the IDE against an already collected Orbit export.
// No IDE writes, no AppID values or absolute paths in the report.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { isDeepStrictEqual } = require('node:util');
const { inventory, differences, compare } = require('./orbit-baseline.cjs');

const platforms = {
    WeChat: ['BuildWX/minigame', 'WECHAT_APP_ID'],
    Douyin: ['BuildTT/tt-minigame', 'DOUYIN_APP_ID']
};
const config = 'project.config.json';
const local = 'project.private.config.json';
const hash = obj => createHash('sha256').update(JSON.stringify(obj)).digest('hex');

function readConfig(root, name) {
    try {
        const obj = JSON.parse(fs.readFileSync(path.join(root, name), 'utf8'));
        assert(obj && typeof obj === 'object' && !Array.isArray(obj));
        return obj;
    } catch {
        throw Error('Invalid or missing ' + name);
    }
}

function inspect(record, original, runtime, appId) {
    const { platform, baseline } = record;
    assert(Object.hasOwn(platforms, platform), 'Unsupported platform');
    assert(appId && appId.trim(), 'Supply the expected test AppID');
    const [prefix] = platforms[platform];
    assert.notEqual(fs.realpathSync(original), fs.realpathSync(runtime), 'Use a separate IDE copy');
    assert(record.output === hash(record.artifacts), 'Inconsistent export manifest');
    const expected = {};
    for (const [key, value] of Object.entries(record.artifacts)) {
        assert(key.startsWith(prefix + '/'), 'Unexpected export prefix');
        expected['./' + key.slice(prefix.length + 1)] = value;
    }
    for (const name of ['game.js', 'game.json', config]) assert(expected['./' + name], 'Missing ' + name);
    assert(!differences(expected, inventory(original, ['.'])).length, 'Original export changed');
    const actual = inventory(runtime, ['.']);
    const changes = differences(expected, actual).filter(key =>
        key !== './' + config && key !== './' + local &&
        !(platform === 'WeChat' && key === './.plugincache/codesplit/log/latest.log' && !expected[key]));
    assert(!changes.length, 'Runtime file drift: ' + changes.slice(0, 8).join(', '));

    const exported = readConfig(original, config);
    const opened = readConfig(runtime, config);
    const overrides = actual['./' + local] ? readConfig(runtime, local) : {};
    for (const c of [exported, opened, ...(Object.hasOwn(overrides, 'appid') ? [overrides] : [])])
        assert(c.appid === appId, 'Unexpected test AppID');
    const configs = [exported, opened, overrides];
    for (const c of configs) {
        if (Object.hasOwn(c, 'setting')) {
            assert(c.setting && typeof c.setting === 'object' && !Array.isArray(c.setting), 'Invalid setting');
            if (Object.hasOwn(c.setting, 'urlCheck'))
                assert(typeof c.setting.urlCheck === 'boolean', 'Invalid urlCheck');
        }
    }
    return {
        platform, baseline, output: record.output,
        matchedFilesExcludingProjectConfig: Object.keys(expected).filter(k => k !== './' + config && k !== './' + local).length,
        testAppIdMatched: true,
        configChanges: differencesByValue(exported, opened),
        settingChanges: differencesByValue(exported.setting || {}, opened.setting || {}),
        privateKeys: Object.keys(overrides).sort(),
        privateSettings: Object.keys(overrides.setting || {}).sort(),
        urlCheck: { exported: exported.setting?.urlCheck ?? null, opened: opened.setting?.urlCheck ?? null,
            privateOverride: overrides.setting?.urlCheck ?? null }
    };
}

function differencesByValue(a, b) {
    return [...new Set([...Object.keys(a), ...Object.keys(b)])].sort()
        .filter(k => !isDeepStrictEqual(a[k], b[k]));
}

if (require.main === module) {
    const [dir, platform, original, runtime] = process.argv.slice(2);
    assert(runtime && Object.hasOwn(platforms, platform),
        'Usage: node orbit-runtime.cjs EVIDENCE WeChat|Douyin ORIGINAL IDE_COPY');
    const records = ['Editor', 'WeChat', 'Douyin'].map(p =>
        JSON.parse(fs.readFileSync(path.join(dir, p + '.json'), 'utf8')));
    compare(records);
    const record = records.find(r => r.platform === platform);
    console.log(JSON.stringify(inspect(record, original, runtime, process.env[platforms[platform][1]]), null, 2));
}
module.exports = { inspect };
