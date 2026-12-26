// Real loopback requests to the sample BFF. Never accepts a remote URL or a user database.
const assert = require('node:assert/strict');
const { execFileSync, spawn } = require('node:child_process');
const { randomUUID } = require('node:crypto');
const { once } = require('node:events');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { createInterface } = require('node:readline');
const test = require('node:test');

test('sample BFF save methods and entitlement views survive process restart', async t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-bff-test-'));
  const bin = path.join(dir, process.platform === 'win32' ? 'bff.exe' : 'bff');
  const secret = randomUUID();
  let child, origin;

  async function stop() {
    if (child && child.exitCode === null && child.signalCode === null) {
      const done = once(child, 'exit');
      child.kill();
      await done;
    }
  }
  t.after(async () => {
    await stop();
    fs.rmSync(dir, { recursive: true, force: true });
  });
  execFileSync('go', ['build', '-o', bin, './cmd/hcgf-bff'], {
    cwd: path.resolve(__dirname, '../../Server/hcgf-bff')
  });

  async function boot() {
    child = spawn(bin, [], {
      cwd: dir, stdio: ['ignore', 'ignore', 'pipe'],
      env: {
        PORT: '0', GIN_MODE: 'release', HCGF_BIND_HOST: '127.0.0.1',
        HCGF_ALLOW_INSECURE_DEV_AUTH: 'true', HCGF_WEBHOOK_SECRET: secret,
        HCGF_SQLITE_PATH: path.join(dir, 'state.db')
      }
    });
    const lines = createInterface({ input: child.stderr });
    const timer = setTimeout(() => child.kill(), 15000);
    try {
      for await (const line of lines) {
        const match = line.match(/listening on (127\.0\.0\.1:\d+)$/);
        if (match) {
          origin = 'http://' + match[1];
          return;
        }
        if (line.includes('bind:')) throw Error(line);
      }
      throw Error('BFF exited before listening');
    } finally {
      clearTimeout(timer);
      lines.close();
      child.stderr.resume();
    }
  }

  async function request(method, route, token, status, data, extra = {}) {
    const headers = { 'Content-Type': 'application/json', ...extra };
    if (token) headers.Authorization = 'Bearer ' + token;
    const res = await fetch(origin + '/v1/' + route, {
      method, headers, body: JSON.stringify(data), redirect: 'error', signal: AbortSignal.timeout(5000)
    });
    assert.equal(res.status, status, method + ' ' + route + ' returned ' + res.status);
    return res.json();
  }
  const get = (route, token) => request('GET', route, token, 200);
  const login = scopeId => request('POST', 'auth/session', null, 200, { scopeId });
  const views = ['account/entitlements', 'monetization/state'];
  async function state(owner, rights, revoked) {
    const [a, b] = await Promise.all(views.map(route => get(route, owner.token)));
    assert.deepEqual(a, b);
    assert.equal(a.scopeId, owner.scopeId);
    assert.deepEqual(a.entitlements, rights);
    assert.deepEqual(a.revocations.map(x => x.revocationId), revoked);
    return a;
  }

  await boot();
  const a = await login('com.studio.orbit|app|playerA');
  const b = await login('com.studio.orbit|app|playerB');
  assert.ok(a.token && b.token && a.scopeId !== b.scopeId);
  const route = 'save?bucket=ColdArchive';
  const first = { expectedVersion: 0, payloadBase64: 'Aw==' };
  const saved = new Map();
  for (const [create, update, owner] of [['PUT', 'POST', a], ['POST', 'PUT', b]]) {
    const { token } = owner;
    const second = { expectedVersion: 1, payloadBase64: owner === a ? 'Bw==' : 'BQ==' };
    await request(create, route, null, 401, first);
    const v1 = await request(create, route, token, 200, first);
    assert.equal(v1.version, 1);
    assert.equal(v1.scopeId, owner.scopeId);
    assert.equal(v1.payloadBase64, first.payloadBase64);
    const missing = await request(create, route, token, 400, { expectedVersion: 1 });
    assert.equal(missing.error, 'invalid_save_request');
    await request(create, route, token, 400, { payloadBase64: second.payloadBase64 });
    await request(create, route, token, 400, { ...second, payloadBase64: null });
    await request(create, route, token, 400, { ...second, expectedVersion: null });
    await request(create, route, token, 400, { ...second, expectedVersion: -1 });
    await request(create, 'save?bucket=CommercialLedger', token, 403, first);
    await request(create, route, token, 403, second, { 'X-Server-Authority-Token': 'invalid' });
    assert.deepEqual(await get(route, token), v1);
    const conflict = await request(update, route, token, 409, first);
    assert.equal(conflict.error, 'version_conflict');
    assert.deepEqual(conflict.remote, v1);
    const v2 = await request(update, 'save', token, 200, { ...second, bucket: 'ColdArchive' });
    saved.set(owner, v2);
    assert.equal(v2.scopeId, owner.scopeId);
    assert.equal(v2.bucket, 'ColdArchive');
    assert.equal(v2.version, 2);
    assert.equal(v2.payloadBase64, second.payloadBase64);
    assert.deepEqual(await get(route, token), v2);
    assert.equal((await get('save', token)).version, 0);
    assert.equal((await get('save?bucket=CommercialLedger', token)).version, 0);
  }
  t.diagnostic('Both PUT/POST orders: 401, v1, 400/403 preserved v1, 409 with remote, v2, hot v0');
  for (const view of views) await request('GET', view, null, 401);
  await state(a, [], []);
  const receipt = { storeId: 'apple', productId: 'no_ads_pack', receiptToken: randomUUID() };
  const order = await request('POST', 'iap/verify-receipt', a.token, 200, receipt);
  assert.equal(order.status, 'PAID');
  assert.ok(order.orderId);
  const paid = await state(a, ['no_ads'], []);
  await state(b, [], []);
  await stop();
  await boot();
  assert.deepEqual(await state(a, ['no_ads'], []), paid);
  assert.equal((await get('wallet/gems', a.token)).balance, 100);
  for (const owner of [a, b]) {
    const save = await get(route, owner.token);
    assert.deepEqual(save, saved.get(owner));
  }
  const refund = { orderId: order.orderId, revocationId: 'refund-A' };
  await request('POST', 'iap/refund', a.token, 403, refund);
  assert.deepEqual(await state(a, ['no_ads'], []), paid);
  for (let attempt = 0; attempt < 2; attempt++) {
    await request('POST', 'iap/refund', a.token, 200, refund, { 'X-Webhook-Secret': secret });
    const result = await state(a, [], ['refund-A']);
    assert.equal(result.revocations[0].orderId, order.orderId);
    assert.equal(result.revocations[0].entitlementId, 'no_ads');
    assert.equal((await get('wallet/gems', a.token)).balance, 0);
    await state(b, [], []);
  }
  t.diagnostic('Both views: 401, empty, dev grant, restart, denied refund, refund x2, one revocation, B isolated');
});
