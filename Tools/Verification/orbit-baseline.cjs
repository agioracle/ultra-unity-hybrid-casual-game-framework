// Read-only evidence collector for the three isolated OrbitMerge runners.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const assert = require('node:assert/strict');

const repo = path.resolve(__dirname, '../..');
const sample = 'Samples/Verification/OrbitMergeFlagship';
const inputs = ['Assets', 'Packages', 'ProjectSettings', 'Sources'].map(p => sample + '/' + p);
const adapters = { WeChat: 'BuildWX/minigame', Douyin: 'BuildTT/tt-minigame' };
const digest = data => createHash('sha256').update(data).digest('hex');

function inventory(root, paths) {
    const hashes = {};
    function visit(name) {
        const file = path.join(root, name);
        const info = fs.lstatSync(file);
        if (info.isDirectory()) {
            for (const entry of fs.readdirSync(file).sort())
                if (entry !== '.DS_Store') visit(name + '/' + entry);
        } else {
            assert(info.isFile(), 'Unsupported input or symlink: ' + name);
            hashes[name] = digest(fs.readFileSync(file));
        }
    }
    for (const name of [...paths].sort()) visit(name);
    return hashes;
}

function differences(a, b) {
    return [...new Set([...Object.keys(a), ...Object.keys(b)])].filter(k => a[k] !== b[k]);
}

function shared(root) {
    const packages = fs.readdirSync(path.join(root, 'Packages')).filter(p => p.startsWith('com.hcgf.') && !p.endsWith('.meta'));
    assert.equal(packages.length, 8, 'Expected all eight framework packages');
    return inventory(root, [...inputs, ...packages.map(p => 'Packages/' + p)]);
}

function snapshot() {
    const server = 'Server/hcgf-bff/';
    const sources = inventory(repo, ['cmd', 'internal', 'migrations', 'go.mod', 'go.sum'].map(p => server + p));
    const runners = inventory(repo, ['Tools/Scripts', 'Tools/Verification/WeChat', 'Tools/Verification/Douyin',
        'Tools/Verification/WebGL', 'Tools/Verification/orbit-baseline.cjs']);
    const files = { ...shared(repo), ...sources, ...runners };
    return { baseline: digest(JSON.stringify(files)), files };
}

function sdkHash(sdk) {
    if (!sdk) return null;
    if (fs.statSync(sdk).isFile()) return digest(fs.readFileSync(sdk));
    return digest(JSON.stringify(inventory(sdk, ['.'])));
}

function renderSettingsGuid(project, expected) {
    const asset = path.join(project, 'Assets/UniversalRenderPipelineGlobalSettings.asset');
    const graphics = path.join(project, 'ProjectSettings/GraphicsSettings.asset');
    assert(fs.existsSync(asset) && fs.existsSync(asset + '.meta'), 'Missing URP settings asset or metadata');
    const guid = /^guid: ([a-f0-9]{32})$/m.exec(fs.readFileSync(asset + '.meta', 'utf8'))?.[1];
    assert(guid, 'Missing URP settings GUID');
    const reference = /^\s*UnityEngine\.Rendering\.Universal\.UniversalRenderPipeline: \{fileID: (\d+), guid: ([a-f0-9]{32}), type: 2\}$/m
        .exec(fs.readFileSync(graphics, 'utf8'));
    assert(reference && reference[2] === guid &&
        fs.readFileSync(asset, 'utf8').split(/\r?\n/).includes('--- !u!114 &' + reference[1]),
        'Invalid URP settings reference in GraphicsSettings.asset');
    if (expected) assert.equal(guid, expected, 'Unity regenerated the URP settings GUID');
    return guid;
}

function checkMetadata(changes, original) {
    const drift = changes.filter(k => k.endsWith('.meta') && Object.hasOwn(original, k));
    assert(!drift.length, 'Existing Unity metadata changed or deleted: ' + drift.slice(0, 10).join(', '));
}

function compare(records, original = shared(repo)) {
    assert.deepEqual(records.map(x => x.platform), ['Editor', 'WeChat', 'Douyin']);
    for (const r of records) {
        assert(r.baseline, 'Missing source fingerprint');
        assert.equal(r.baseline, records[0].baseline, 'Mixed source baselines: ' + r.platform);
        assert.equal(r.lock, records[0].lock, 'UPM dependency drift: ' + r.platform);
        assert(r.output && r.lock && r.effective, 'Incomplete build: ' + r.platform);
        checkMetadata([...r.changes || [], ...Object.keys(r.changedFiles || {})], original);
    }
    assert.deepEqual(records[1].profile, records[2].profile, 'Mini-game development profiles differ');
}

function main([action, platform, root, sdk]) {
    const dir = process.env.ORBIT_EVIDENCE_DIR;
    assert(dir && path.isAbsolute(dir), 'Set ORBIT_EVIDENCE_DIR to an absolute path outside the workspace');
    const read = name => JSON.parse(fs.readFileSync(path.join(dir, name + '.json'), 'utf8'));
    const save = (name, obj) => fs.writeFileSync(path.join(dir, name + '.json'), JSON.stringify(obj, null, 2) + '\n',
        { flag: 'wx', mode: 0o600 });
    if (action === 'compare') {
        const records = ['Editor', 'WeChat', 'Douyin'].map(read);
        compare(records);
        assert.equal(records[0].baseline, snapshot().baseline, 'Current workspace differs from the tested baseline');
        console.log('Matching inputs and resolved dependencies. Inspect platform deltas and runtime results separately.', records[0].baseline);
        return;
    }
    assert(['Editor', 'WeChat', 'Douyin'].includes(platform));
    const current = snapshot();
    const renderGuid = renderSettingsGuid(path.join(repo, sample));
    renderSettingsGuid(path.join(root, sample), renderGuid);
    if (action === 'begin') {
        const drift = differences(shared(repo), shared(root));
        assert(!drift.length, 'Isolation copy drift: ' + drift.slice(0, 10).join(', '));
        save(platform + '-inputs', { ...current, sdk: sdkHash(sdk) });
        console.log('Orbit baseline', platform, current.baseline);
        return;
    }
    assert.equal(action, 'finish');
    const start = read(platform + '-inputs');
    assert.equal(start.baseline, current.baseline, 'Source changed during build');
    assert.equal(start.sdk, sdkHash(sdk), 'SDK input changed during build');
    const original = Object.fromEntries(Object.entries(start.files)
        .filter(([name]) => name.startsWith('Packages/') || name.startsWith(sample + '/')));
    const effective = shared(root);
    const changes = differences(original, effective);
    checkMetadata(changes, original);
    const immutable = changes.filter(k => !k.endsWith('.meta') && (
        k.startsWith('Packages/') || k.startsWith(sample + '/Sources/') ||
        k.startsWith(sample + '/ProjectSettings/HCGF/') ||
        (k.startsWith(sample + '/Assets/Game/') &&
            !['Bootstrap/Game.Bootstrap.asmdef', 'Bootstrap/Generated/MiniGameDevelopment.g.cs',
                'Scenes/OrbitMergeFlagship.unity'].includes(k.slice((sample + '/Assets/Game/').length)))));
    assert(!immutable.length, 'Unexpected changes in common inputs: ' + immutable.slice(0, 10).join(', '));
    const project = path.join(root, sample);
    const editor = platform === 'Editor';
    const output = editor ? inventory(root, fs.readdirSync(root).filter(p => /^TestResults-.*\.xml$/.test(p))) :
        inventory(project, [adapters[platform]]);
    assert(Object.keys(output).length, 'Missing test results or export');
    if (editor) assert(output['TestResults-SampleFlagship-PlayMode.xml'], 'Missing flagship tests');
    const lock = effective[sample + '/Packages/packages-lock.json'];
    assert(lock, 'Missing resolved UPM lock');
    let profile, providers;
    if (!editor) {
        const scene = fs.readFileSync(path.join(project, 'Assets/Game/Scenes/OrbitMergeFlagship.unity'), 'utf8');
        const selection = fs.readFileSync(path.join(project, 'Assets/Game/Bootstrap/Generated/MiniGameDevelopment.g.cs'), 'utf8');
        providers = [...selection.matchAll(/"(hcgf\.[a-zA-Z0-9.<>_-]+)"/g)].map(m => m[1]).sort();
        assert(providers.includes('hcgf.platform.' + platform.toLowerCase()), 'Wrong platform selection');
        profile = { port: Number(scene.match(/_developmentBffPort: (\d+)/)[1]),
            https: scene.match(/_developmentBffHttps: ([01])/)[1] === '1',
            ads: process.env.ORBIT_AD_MODE || 'sim' };
        assert.equal(profile.port, Number(process.env.ORBIT_BFF_PORT || 0));
        assert.equal(profile.https, process.env.ORBIT_BFF_HTTPS === '1');
        assert.equal(providers.includes('hcgf.online.cloud.http'), profile.port > 0);
        assert.equal(providers.includes('hcgf.monetization.ads.sim'), profile.ads === 'sim');
    }
    save(platform, { platform, baseline: start.baseline, sdk: start.sdk, lock, profile, providers,
        changes, effective: digest(JSON.stringify(effective)), output: digest(JSON.stringify(output)),
        artifacts: output, changedFiles: Object.fromEntries(changes.map(k => [k, effective[k] || null])) });
    console.log('Orbit evidence', platform, 'changed paths:', changes.length, 'output files:', Object.keys(output).length);
}

module.exports = { inventory, differences, compare, renderSettingsGuid };
if (require.main === module) main(process.argv.slice(2));
