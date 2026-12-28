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

test('sample BFF saves, entitlements and reward replays across processes', async t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'orbit-bff-test-'));
  const bin = path.join(dir, process.platform === 'win32' ? 'bff.exe' : 'bff');
  const secret = randomUUID();
  let origin;
  const running = new Set();

  async function stop() {
    for (const child of running) {
      if (child.exitCode !== null || child.signalCode !== null) continue;
      const done = once(child, 'exit');
      child.kill();
      await done;
    }
    running.clear();
  }
  t.after(async () => {
    await stop();
    fs.rmSync(dir, { recursive: true, force: true });
  });
  execFileSync('go', ['build', '-o', bin, './cmd/hcgf-bff'], {
    cwd: path.resolve(__dirname, '../../Server/hcgf-bff')
  });

  async function boot(dev = true, file = 'state.db', expectMismatch = false) {
    const child = spawn(bin, [], {
      cwd: dir, stdio: ['ignore', 'ignore', 'pipe'],
      env: {
        PORT: '0', GIN_MODE: 'release', HCGF_BIND_HOST: '127.0.0.1',
        HCGF_ALLOW_INSECURE_DEV_AUTH: String(dev), HCGF_WEBHOOK_SECRET: secret,
        HCGF_SQLITE_PATH: path.join(dir, file)
      }
    });
    running.add(child);
    const exited = once(child, 'exit');
    const lines = createInterface({ input: child.stderr });
    const timer = setTimeout(() => child.kill(), 15000);
    try {
      for await (const line of lines) {
        const match = line.match(/listening on (127\.0\.0\.1:\d+)$/);
        if (match) {
          assert.equal(expectMismatch, false, 'wrong-mode BFF started listening');
          return 'http://' + match[1];
        }
        if (expectMismatch && line.includes('SQLite environment mismatch')) {
          const [code] = await exited;
          assert.equal(code, 1);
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

  async function request(method, route, token, status, data, extra = {}, server = origin) {
    const headers = { 'Content-Type': 'application/json', ...extra };
    if (token) headers.Authorization = 'Bearer ' + token;
    const res = await fetch(server + '/v1/' + route, {
      method, headers, body: JSON.stringify(data), redirect: 'error', signal: AbortSignal.timeout(5000)
    });
    if (Array.isArray(status)) {
      assert.ok(status.includes(res.status), method + ' ' + route + ' returned ' + res.status);
      return { status: res.status, body: await res.json() };
    }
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

  origin = await boot();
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
  await boot(false, 'state.db', true);
  const closed = await boot(false, 'production.db');
  await request('POST', 'auth/session', null, 501, { scopeId: a.scopeId }, {}, closed);
  await boot(true, 'production.db', true);
  await stop();
  t.diagnostic('Wrong-mode reuse refused before listen in both directions. Separate production DB without verifier returned 501');
  origin = await boot();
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
    assert.equal(result.revocations[0].orderStatus, 'REFUNDED');
    assert.equal((await get('wallet/gems', a.token)).balance, 0);
    await state(b, [], []);
  }
  t.diagnostic('Both views: 401, empty, dev grant, restart, denied refund, refund x2, one revocation, B isolated');

  // Same database, different OS processes and independent SQLite connections.
  const peer = await boot();
  assert.notEqual(peer, origin);
  // Two live clients race on the same account and bucket with the same base version.
  const current = await get('save', a.token);
  assert.equal(current.version, 0);
  const absent = await request('POST', 'save', a.token, 409, { ...first, expectedVersion: 3 });
  assert.equal(absent.error, 'version_conflict');
  assert.equal(absent.remote.version, 0);
  assert.equal(absent.remote.scopeId, a.scopeId);
  assert.equal(absent.remote.bucket, 'HotProgress');
  let winner = current;
  for (let version = 0; version < 64; version++) {
    const bodies = [0, 1].map(i => ({expectedVersion: version,
      payloadBase64: Buffer.from([version, i]).toString('base64')}));
    const results = await Promise.all([origin, peer].map((server, i) =>
      request(i ? 'POST' : 'PUT', 'save', a.token, [200, 409], bodies[i], {}, server)));
    const index = results.findIndex(r => r.status === 200);
    assert.notEqual(index, -1);
    winner = results[index].body;
    assert.equal(winner.version, version + 1);
    const conflict = results[1 - index];
    assert.equal(conflict.status, 409);
    assert.equal(winner.payloadBase64, bodies[index].payloadBase64);
    assert.equal(conflict.body.error, 'version_conflict');
    assert.deepEqual(conflict.body.remote, winner);
  }
  assert.deepEqual(await get(route, a.token), saved.get(a));
  assert.equal((await get('save', b.token)).version, 0);
  const reward = 'monetization/rewards/fulfill';
  const grants = [{ itemId: 'trial_stars', amount: 7 }, { itemId: 'trial_coins', amount: 4 }];
  const grant = { operationId: randomUUID(), source: 'order_lab', grants };
  const replies = await Promise.all(Array.from({ length: 16 }, (_, i) =>
    request('POST', reward, a.token, 200, grant, {}, i % 2 ? peer : origin)));
  assert.equal(replies.filter(r => r.newlyGranted === true).length, 1);
  const replay = { ...replies[0], newlyGranted: false };
  assert.equal(replay.scopeId, a.scopeId);
  assert.equal(replay.operationId, grant.operationId);
  assert.equal(replay.source, grant.source);
  assert.deepEqual(replay.grants.map(({itemId, amount}) => ({itemId, amount})), grants);
  for (const result of replies) {
    assert.equal(typeof result.newlyGranted, 'boolean');
    assert.deepEqual({ ...result, newlyGranted: false }, replay);
  }
  // Model two BFF instances sharing one WAL database. Each request has a stable identity.
  const webhook = { 'X-Webhook-Secret': secret };
  const pair = (route, token, body, headers = {}) => Promise.all([origin, peer].map(server =>
    request('POST', route, token, 200, body, headers, server)));
  const purchases = [];
  for (let n = 0; n < 16; n++) {
    for (const family of ['receipt', 'push']) {
      const buyer = await login('com.studio.orbit|app|' + family + '_' + n);
      const token = buyer.token;
      const body = family === 'receipt'
        ? { ...receipt, receiptToken: randomUUID(), clientOrderId: randomUUID() }
        : { storeId: 'wechat_midas', productId: receipt.productId, idempotencyKey: randomUUID() };
      const route = family === 'receipt' ? 'iap/verify-receipt' : 'iap/precreate';
      const [created, duplicate] = await pair(route, token, body);
      const { orderId } = created;
      assert.ok(orderId);
      assert.equal(duplicate.orderId, orderId);
      assert.equal(created.status, family === 'receipt' ? 'PAID' : 'PENDING');
      assert.equal(duplicate.status, created.status);
      if (family === 'push') {
        for (const confirmed of await pair('iap/webhook/push', null, { orderId }, webhook)) {
          assert.equal(confirmed.orderId, orderId);
          assert.equal(confirmed.status, 'PAID');
        }
      } else {
        await request('POST', route, token, 409, { ...body, clientOrderId: randomUUID() });
        await request('POST', route, b.token, 409, body);
      }
      await state(buyer, ['no_ads'], []);
      assert.equal((await get('wallet/gems', token)).balance, 100);
      const reversal = { orderId, revocationId: randomUUID() };
      const refunds = await pair('iap/refund', token, reversal, webhook);
      assert.deepEqual(refunds.map(r => r.newlyRevoked).sort(), [false, true]);
      purchases.push({ buyer, route, body, reversal });
    }
  }
  // Different channels contend for one entitlement. Refund can win before a push.
  for (let n = 0; n < 16; n++) {
    const buyer = await login('com.studio.orbit|app|compete_' + n);
    const { token } = buyer;
    const contenders = await Promise.all([origin, peer].map((server, i) =>
      request('POST', 'iap/precreate', token, [200, 409], {
        storeId: i ? 'douyin_pay' : 'wechat_midas',
        productId: receipt.productId, idempotencyKey: randomUUID()
      }, {}, server)));
    assert.deepEqual(contenders.map(r => r.status).sort(), [200, 409]);
    assert.equal(contenders.find(r => r.status === 409).body.error, 'order_pending');
    const { orderId } = contenders.find(r => r.status === 200).body;
    const revocationId = randomUUID();
    const [push, refund] = await Promise.all([
      request('POST', 'iap/webhook/push', null, 200, { orderId }, webhook, n % 2 ? origin : peer),
      request('POST', 'iap/refund', token, 200, { orderId, revocationId }, webhook, n % 2 ? peer : origin)
    ]);
    const final = refund.newlyRevoked ? 'REFUNDED' : 'CANCELLED';
    assert.equal(push.status, refund.newlyRevoked ? 'PAID' : 'CANCELLED');
    assert.equal((await get('iap/orders/' + orderId, token)).status, final);
    assert.equal((await request('POST', 'iap/webhook/push', null, 200, { orderId }, webhook)).status, final);
    const view = await state(buyer, [], [revocationId]);
    assert.equal(view.revocations[0].orderStatus, final);
    assert.equal((await get('wallet/gems', token)).balance, 0);
  }
  t.diagnostic('16 cross-channel races: one reservation, other pending conflict. Push vs refund settled without residual credit or rights');
  // Both servers can receive the same guest transfer before the first reply arrives.
  const transfers = [];
  const migrate = 'account/migrate-guest';
  // IDs are scoped before migration. Two independently paid orders must
  // never share a local fulfillment/refund key after the accounts are joined.
  const owners = await Promise.all(['guest', 'member'].map(id => login('orders|app|' + id)));
  const sharedId = randomUUID();
  const snapshots = [];
  for (const [i, owner] of owners.entries()) {
    const { token } = owner;
    const order = await request('POST', 'iap/verify-receipt', token, 200,
      { ...receipt, receiptToken: randomUUID(), clientOrderId: sharedId });
    const save = await request('PUT', 'save', token, 200, { ...first, payloadBase64: i ? 'BA==' : 'BQ==' });
    snapshots.push({ order, save });
  }
  const move = { migrationId: randomUUID(), fromGuestScopeId: owners[0].scopeId, fromGuestToken: owners[0].token };
  const conflicts = await Promise.all([origin, peer].map(server =>
    request('POST', migrate, owners[1].token, 409, move, {}, server)));
  for (const result of conflicts) assert.equal(result.error, 'operation_owner_conflict');
  async function verifyUnmerged() {
    for (const [i, owner] of owners.entries()) {
      const { order, save } = snapshots[i];
      assert.deepEqual(await get('iap/orders/' + order.orderId, owner.token), order);
      assert.deepEqual(await get('save', owner.token), save);
      assert.equal((await get('wallet/gems', owner.token)).balance, 100);
      await state(owner, ['no_ads'], []);
    }
  }
  await verifyUnmerged();
  for (let n = 0; n < 16; n++) {
    const guest = await login('com.studio.orbit|app|guest_' + n);
    const member = await login('com.studio.orbit|app|member_' + n);
    const body = { fromGuestScopeId: guest.scopeId, fromGuestToken: guest.token, migrationId: randomUUID() };
    const seed = { ...grant, operationId: randomUUID() };
    await request('POST', reward, guest.token, 200, seed);
    await request('PUT', 'save', guest.token, 200, first);
    const results = await Promise.all([origin, peer].map(server =>
      request('POST', migrate, member.token, 200, body, {}, server)));
    for (const result of results) {
      assert.equal(result.status, 'migrated');
      assert.equal(result.migrationId, body.migrationId);
      assert.equal(result.toAuthScopeId, member.scopeId);
    }
    await request('POST', migrate, b.token, 409, body);
    const retry = { ...body, migrationId: randomUUID() };
    await request('POST', migrate, b.token, 409, retry);
    // A rejected destination must not consume the new migration ID.
    await request('POST', migrate, member.token, 200, retry, {}, peer);
    await request('PUT', 'save', guest.token, 409, first);
    transfers.push({ guest, member, body, seed });
  }
  await stop();
  origin = await boot();
  await verifyUnmerged();
  const clean = await login('orders|app|clean');
  for (let i = 0; i < 2; i++) await request('POST', migrate, clean.token, 200, move);
  assert.equal((await get('save', clean.token)).payloadBase64, snapshots[0].save.payloadBase64);
  assert.equal((await get('wallet/gems', clean.token)).balance, 100);
  assert.equal((await request('GET', 'wallet/gems', owners[0].token, 409)).error, 'guest_already_migrated');
  const oldOrder = snapshots[0].order.orderId;
  assert.equal((await get('iap/orders/' + oldOrder, clean.token)).scopeId, clean.scopeId);
  await request('POST', 'iap/refund', null, 200, { orderId: oldOrder, revocationId: 'moved-order' }, webhook);
  await state(clean, [], ['moved-order']);
  assert.equal((await get('wallet/gems', clean.token)).balance, 0);
  await state(owners[1], ['no_ads'], []);
  assert.equal((await get('wallet/gems', owners[1].token)).balance, 100);
  t.diagnostic('Order key collision: two 409s. Both saves, rights, orders and wallets intact across restart. Reused ID to clean fixture, replay and refund isolated.');
  for (const { buyer, route, body, reversal } of purchases) {
    const { token } = buyer;
    const again = await request('POST', route, token, 200, body);
    assert.equal(again.orderId, reversal.orderId);
    assert.equal(again.status, 'REFUNDED');
    if (route === 'iap/precreate') {
      const late = await request('POST', 'iap/webhook/push', null, 200, { orderId: again.orderId }, webhook);
      assert.equal(late.status, 'REFUNDED');
    }
    assert.equal((await request('POST', 'iap/refund', token, 200, reversal, webhook)).newlyRevoked, false);
    assert.equal((await get('iap/orders/' + again.orderId, token)).status, 'REFUNDED');
    const view = await state(buyer, [], [reversal.revocationId]);
    assert.equal(view.revocations[0].orderId, again.orderId);
    if (body.clientOrderId) assert.equal(view.revocations[0].clientOrderId, body.clientOrderId);
    assert.equal((await get('wallet/gems', token)).balance, 0);
  }
  t.diagnostic('16 receipt and 16 push orders: concurrent replay, single credit and refund, restart, late push, both entitlement views and wallet verified');
  for (const { guest, member, body, seed } of transfers) {
    await request('POST', migrate, member.token, 200, body);
    assert.equal((await request('POST', reward, member.token, 200, seed)).newlyGranted, false);
    assert.equal((await request('GET', 'save', guest.token, 409)).error, 'guest_already_migrated');
    const migrated = await get('save', member.token);
    assert.equal(migrated.version, 1);
    assert.equal(migrated.payloadBase64, first.payloadBase64);
    for (const { itemId, amount } of grants) {
      assert.equal((await get('wallet/' + itemId, member.token)).balance, amount);
      assert.equal((await request('GET', 'wallet/' + itemId, guest.token, 409)).error, 'guest_already_migrated');
    }
  }
  t.diagnostic('16 concurrent migration pairs across two processes. Both replies OK, wrong destinations and stale writes 409, rejected IDs reusable. Restart replay: one save and one grant each');
  assert.deepEqual(await get('save', a.token), winner);
  t.diagnostic('64 PUT/POST races, one commit and one matching remote conflict each. Restart v64, other bucket and owner unchanged');
  assert.deepEqual(await request('POST', reward, a.token, 200, grant), replay);
  for (const [owner, body] of [[b, grant], [a, { ...grant, source: 'different' }],
    [a, { ...grant, grants: [...grants].reverse() }],
    [a, { ...grant, grants: [{ ...grants[0], amount: 8 }, grants[1]] }]]) {
    const rejected = await request('POST', reward, owner.token, 409, body);
    assert.equal(rejected.error, 'operation_owner_conflict');
  }
  for (const {itemId, amount} of grants) {
    assert.equal((await get('wallet/' + itemId, a.token)).balance, amount);
    assert.equal((await get('wallet/' + itemId, b.token)).balance, 0);
  }
  t.diagnostic('Two processes, 16 HTTP grants, one commit. Restart replay unchanged. Owner/source/order/amount 409. Wallets A 7/4, B 0/0');
});
