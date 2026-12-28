// Offline evidence summary. No inference about device or release performance.
'use strict';
const fs = require('node:fs');
const assert = require('node:assert/strict');

function summarize(verification, unity, exports) {
  assert.match(verification, /^=== ALL HCGF ULTRA VERIFICATION GATES PASSED ===$/m);
  assert.match(unity, /^=== ALL ISOLATED UNITY TESTS PASSED ===$/m);
  const rows = (verification + '\n' + unity).split(/\r?\n/)
    .filter(line => /^\s*\[(PERF|BENCH)\] /.test(line)).map(line => line.trim());
  for (const token of ['FileBucketStore 4KiB', 'HotProgress Commit:', 'sceneToHudMs=', 'Trail cycles=20',
    'delegate initial=0 ', 'delegate initial=1024 ', 'delegate initial=4096 ', 'commercial day=365 ']) {
    assert(rows.some(line => line.includes(token)), 'Missing ' + token);
  }
  for (const profile of ['Minimal', 'IAA', 'Hybrid']) {
    for (const field of ['IL=', 'registrationAllocations=']) {
      assert(rows.some(line => line.startsWith('[PERF] ' + profile + ' ' + field)), profile + ' missing ' + field);
    }
  }
  for (const [name, log] of Object.entries(exports)) {
    const main = log.match(/^Main folder excluding subpackages: (\d+) bytes$/m);
    assert(main && Number(main[1]) <= 4 * 1024 * 1024, 'Invalid main folder ' + name);
    const packages = log.split(/\r?\n/).filter(line => / bytes, player matches$/.test(line));
    assert.equal(packages.length, 2, name + ' requires two verified packages');
    rows.push(name + ' development mainFolderBytes=' + main[1], ...packages);
  }
  return rows.join('\n');
}

if (require.main === module) {
  const args = process.argv.slice(2);
  assert(args.length === 2 || args.length === 4, 'Usage: node orbit-perf.cjs verify.log unity.log [wx.log tt.log]');
  const [verify, unity, wx, tt] = args.map(file => fs.readFileSync(file, 'utf8'));
  console.log(summarize(verify, unity, args.length === 4 ? { WeChat: wx, Douyin: tt } : {}));
}
module.exports = { summarize };
