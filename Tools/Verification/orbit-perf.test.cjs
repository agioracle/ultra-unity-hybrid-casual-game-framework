const { test } = require('node:test');
const assert = require('node:assert/strict');
const { summarize } = require('./orbit-perf.cjs');

test('Performance summary requires successful runs, all three profiles and both subpackages', () => {
  const profiles = ['Minimal', 'IAA', 'Hybrid'];
  const verify = ['=== ALL HCGF ULTRA VERIFICATION GATES PASSED ===',
    '[PERF] FileBucketStore 4KiB', '[BENCH] HotProgress Commit:', '[PERF] commercial day=365 pinned=3650',
    ...[0,1024,4096].map(n => '[PERF] delegate initial=' + n + ' bytes=123'),
    ...profiles.map(p => '[PERF] ' + p + ' IL=100')].join('\n');
  const unity = ['=== ALL ISOLATED UNITY TESTS PASSED ===', '[PERF] sceneToHudMs=100', '[PERF] Trail cycles=20',
    ...profiles.map(p => '[PERF] ' + p + ' registrationAllocations=123')].join('\n');
  const game = 'Main folder excluding subpackages: 100 bytes\nwasm 10 bytes, player matches\ndata 10 bytes, player matches';
  assert.match(summarize(verify, unity, { WeChat: game }), /mainFolderBytes=100/);
  assert.throws(() => summarize(verify.replace('PASSED','FAILED'), unity, {}));
  assert.throws(() => summarize(verify, unity.replace('Hybrid','Other'), {}));
  assert.throws(() => summarize(verify, unity, { Douyin: game.split('\ndata')[0] }));
  assert.throws(() => summarize(verify, unity, { WeChat: game.replace('100 bytes','5000000 bytes') }));
});
