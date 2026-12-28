const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const os = require("node:os");
const { spawnSync } = require("node:child_process");
const { brotliCompressSync } = require("node:zlib");
const { test } = require("node:test");

function fixture(t) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "wechat-check-"));
  t.after(() => fs.rmSync(root, { recursive: true, force: true }));
  const game = path.join(root, "minigame");
  const player = path.join(root, "webgl", "Build");
  for (const folder of [player, path.join(game,"wasmcode"), path.join(game,"data-package")])
    fs.mkdirSync(folder, { recursive: true });
  const write = (name, text) => fs.writeFileSync(path.join(game, name), text);
  write("webgl.wasm.framework.unityweb.js", "GameGlobal['HcgfWeChatStorage'] = {read: wx.getStorageSync, writeVerified: wx.setStorageSync, remove: wx.removeStorageSync};");
  write("project.config.json", '{"appid":"test"}');
  const writeMonitor = monitor => write("unity-namespace.js", "const unityNamespace = {maxStorage:8,releaseMemorySize:1048576};\n" + monitor);
  writeMonitor("unityNamespace.monitorConfig = {\n // monitor\n showSuggestModal: false,\n enableMonitor: true,\n};");
  write("game.json", '{"subpackages":[{"root":"wasmcode/"},{"root":"data-package/"}]}');
  write("game.js", "const cfg = {APPID:'test', DATA_FILE_SIZE:'4', DATA_FILE_MD5:'aa', CODE_FILE_MD5:'bb'};");
  write("wasmcode/bb.webgl.wasm.code.unityweb.wasm.br", brotliCompressSync("wasm"));
  write("data-package/aa.webgl.data.unityweb.bin.txt", "data");
  fs.writeFileSync(path.join(player, "webgl.wasm"), "wasm");
  fs.writeFileSync(path.join(player, "webgl.data"), "data");
  function check(error, id = "test", modal = "0") {
    const result = spawnSync(process.execPath, [path.join(__dirname, "check-export.cjs"), root], {
      encoding: "utf8", env: { ...process.env, WECHAT_APP_ID: id, ORBIT_WX_SUGGEST_MODAL: modal }
    });
    if (result.error) throw result.error;
    if (!error) return assert.equal(result.status, 0, result.stderr);
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, error);
  }
  return { write, writeMonitor, check, root, game };
}

test("accepts matching player and uncompressed data", t => fixture(t).check());
test("requires a non-blocking monitor unless explicitly reproducing the dialog", t => {
  const { writeMonitor, check } = fixture(t);
  check(/showSuggestModal/, "test", "1");
  writeMonitor("unityNamespace.monitorConfig = { showSuggestModal: true, enableMonitor: true };");
  check(/showSuggestModal/);
  check(null, "test", "1");
});
test("rejects disabled monitoring and ignores comments or unrelated config", t => {
  const { writeMonitor, check } = fixture(t);
  writeMonitor("unityNamespace.monitorConfig = { showSuggestModal: false, enableMonitor: false };");
  check(/enableMonitor/);
  writeMonitor("const other = {showSuggestModal:false}; unityNamespace.monitorConfig = { // showSuggestModal:false\n enableMonitor:true };");
  check(/showSuggestModal/);
});
test("rejects a large cache or a release target exceeding the cache", t => {
  const { write, check } = fixture(t);
  const flags = "unityNamespace.monitorConfig = {showSuggestModal:false,enableMonitor:true};";
  write("unity-namespace.js", "const unityNamespace = {maxStorage:200,releaseMemorySize:1048576};" + flags);
  check(/maxStorage/);
  write("unity-namespace.js", "const unityNamespace = {maxStorage:8,releaseMemorySize:31457280};" + flags);
  check(/releaseMemorySize/);
});
test("rejects stale size with matching binaries", t => {
  const { write, check } = fixture(t);
  write("game.js", "const cfg = {APPID:'test', DATA_FILE_SIZE:'3', DATA_FILE_MD5:'aa', CODE_FILE_MD5:'bb'};");
  check(/DATA_FILE_SIZE/);
});
test("rejects a different selected project", t => fixture(t).check(/AppID/, "other"));
test("rejects a mismatch between the boot script and project without an env override", t => {
  const { write, check } = fixture(t);
  write("project.config.json", '{"appid":"different"}');
  check(/AppID/, "");
});
test("rejects leftovers from a previous export", t => {
  const { write, check } = fixture(t);
  write("data-package/cc.webgl.data.unityweb.bin.txt", "old");
  check(/Expected exactly one/);
});
test("rejects a same-size stale player", t => {
  const { write, check } = fixture(t);
  write("data-package/aa.webgl.data.unityweb.bin.txt", "xxxx");
  check(/webgl.data mismatch/);
});

test("rejects a local touch diagnostic in an export", t => {
  const { game, check } = fixture(t);
  fs.appendFileSync(path.join(game, "game.js"), "\n// ORBIT_LOCAL_INPUT_TRACE_V1");
  check(/input trace/);
});

test("diagnostic runs on a disposable copy only", t => {
  const { game, root, check } = fixture(t);
  const result = spawnSync(process.execPath, [path.join(__dirname, "input-copy.cjs"), root], {
    encoding: "utf8", env: { ...process.env, WECHAT_APP_ID: "test", ORBIT_WX_SUGGEST_MODAL: "0", TMPDIR: root }
  });
  assert.equal(result.status, 0, result.stderr);
  const output = result.stdout.trim();
  assert.ok(output.startsWith(root + path.sep));
  assert.deepEqual(fs.readFileSync(path.join(output, "game.js")), Buffer.concat([
    fs.readFileSync(path.join(game, "game.js")), Buffer.from("\n"),
    fs.readFileSync(path.join(__dirname, "input-trace.js")), Buffer.from("\n")
  ]));
  assert.equal(fs.readFileSync(path.join(output, "data-package/aa.webgl.data.unityweb.bin.txt"), "utf8"), "data");
  check();
});

test("input trace counts events without reading touch details", () => {
  const calls = {}, logs = [];
  let tick, stopped = false;
  const wx = {};
  for (const name of ["TouchStart", "TouchCancel", "TouchEnd", "Show", "Hide"])
    wx["on" + name] = handler => { calls[name] = handler; };
  require("node:vm").runInNewContext(fs.readFileSync(path.join(__dirname, "input-trace.js"), "utf8"), {
    wx, console: { log: line => logs.push(line) },
    setInterval(callback, ms) { assert.equal(ms, 5000); tick = callback; return 42; },
    clearInterval(id) { assert.equal(id, 42); stopped = true; }
  });
  for (const name of ["Show", "TouchStart", "TouchEnd", "TouchStart", "TouchCancel", "Hide", "Show"])
    calls[name](new Proxy({}, { get() { throw Error("unexpected event payload access"); } }));
  for (let i = 0; i < 36; i++) tick();
  assert.equal(stopped, true);
  assert.equal(logs.at(-1), "[OrbitInput] tick down=2 up=1 cancel=1 show=2 hide=1");
});

test("native control isolates the runtime and counts only delivered events", t => {
  const { root, check, write } = fixture(t);
  write("project.private.config.json", "{}");
  const result = spawnSync(process.execPath, [path.join(__dirname, "input-copy.cjs"), root, "--native"], {
    encoding: "utf8", env: { ...process.env, WECHAT_APP_ID: "test", ORBIT_WX_SUGGEST_MODAL: "0", TMPDIR: root }
  });
  assert.equal(result.status, 0, result.stderr);
  const control = result.stdout.trim();
  assert.ok(control.startsWith(root + path.sep));
  assert.deepEqual(fs.readdirSync(control).sort(), ["game.js", "game.json", "project.config.json"]);
  const read = file => fs.readFileSync(path.join(control, file), "utf8");
  assert.deepEqual(JSON.parse(read("game.json")), { deviceOrientation: "portrait" });
  assert.equal(JSON.parse(read("project.config.json")).appid, "test");
  assert.match(read("game.js"), /ORBIT_LOCAL_INPUT_TRACE_V1/);
  const labels = [], handlers = {};
  const ctx = { fillRect() { labels.length = 0; }, fillText(text) { labels.push(text); } };
  const wx = { createCanvas: () => ({ width: 390, height: 844, getContext: () => ctx }) };
  for (const name of ["Show", "Hide", "TouchStart", "TouchEnd"])
    wx["on" + name] = fn => { handlers[name] = fn; };
  require("node:vm").runInNewContext(read("game.js"), { wx });
  assert.ok(labels.includes("Down 0   Up 0"));
  for (const name of ["Show", "TouchStart", "TouchEnd", "Hide", "Show"])
    handlers[name](new Proxy({}, { get() { throw Error("event payload read"); } }));
  assert.ok(labels.includes("Down 1   Up 1"));
  assert.ok(labels.includes("Hide 1   Show 2"));
  check();
});

test("rejects a worker diagnostic even when marker comments were stripped", t => {
  const { game, check } = fixture(t);
  fs.appendFileSync(path.join(game, "game.js"), '\nconsole.log("[OrbitWorker] ready");');
  check(/input trace/);
});

test("native worker control starts only on tap and exchanges one message", t => {
  const { root, check } = fixture(t);
  const result = spawnSync(process.execPath, [path.join(__dirname, "input-copy.cjs"), root, "--native-worker"], {
    encoding: "utf8", env: { ...process.env, WECHAT_APP_ID: "test", ORBIT_WX_SUGGEST_MODAL: "0", TMPDIR: root }
  });
  assert.equal(result.status, 0, result.stderr);
  const project = result.stdout.trim();
  assert.ok(project.startsWith(root + path.sep));
  const read = name => fs.readFileSync(path.join(project, name), "utf8");
  assert.deepEqual(JSON.parse(read("game.json")), { deviceOrientation: "portrait", workers: "workers" });
  const run = require("node:vm").runInNewContext;
  let tap, send, receive, starts = 0;
  const logs = [];
  const ctx = { fillRect() {}, fillText() {} };
  const wx = {
    createCanvas: () => ({ width: 390, height: 844, getContext: () => ctx }),
    onTouchEnd(fn) { tap = fn; },
    createWorker(file) {
      starts++;
      assert.equal(file, "workers/echo.js");
      run(read(file), { worker: { onMessage(fn) { send = fn; }, postMessage(msg) { receive(msg); } } });
      return { onMessage(fn) { receive = fn; }, postMessage(msg) { send(msg); } };
    }
  };
  run(read("game.js"), { wx, console: { log(line) { logs.push(line); } } });
  assert.equal(starts, 0);
  tap();
  tap();
  assert.equal(starts, 1);
  assert.deepEqual(logs, ["[OrbitWorker] ready", "[OrbitWorker] start", "[OrbitWorker] pong"]);
  check();
});

test("rejects a build missing the synchronous WeChat slot bridge", t => {
  const { write, check } = fixture(t);
  write("webgl.wasm.framework.unityweb.js", "const WXStorageSetStringSync = () => {};");
  check(/HcgfWeChatStorage/);
});

test("WeChat slot bridge reads host state and reports failed synchronous operations", () => {
  const source = fs.readFileSync(path.resolve(__dirname,
    "../../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre"), "utf8");
  const run = require("node:vm").runInNewContext;
  const slots = new Map([["old", "AQID"]]);
  const wx = {
    getStorageSync: k => slots.get(k) ?? "",
    setStorageSync: (k, v) => slots.set(k, v),
    removeStorageSync: k => slots.delete(k)
  };
  const GameGlobal = {};
  run(source, { GameGlobal });
  assert.equal(GameGlobal.HcgfWeChatStorage, undefined);
  run(source, { GameGlobal, wx });
  const host = GameGlobal.HcgfWeChatStorage;
  const key = "old";
  assert.equal(host.read(key), "AQID");
  assert.equal(host.writeVerified(key, "BAUG"), 1);
  assert.equal(slots.get(key), "BAUG");
  assert.equal(host.remove(key), 1);
  assert.equal(host.read(key), 0);
  wx.setStorageSync = () => { throw Error("quota"); };
  assert.equal(host.writeVerified(key, "value"), -1);
  assert.equal(host.read(key), 0);
  slots.set(key, "old");
  wx.removeStorageSync = () => {};
  assert.equal(host.remove(key), -1);
  wx.getStorageSync = () => { throw Error("unavailable"); };
  assert.equal(host.read(key), -1);
  wx.setStorageSync = (k,v) => slots.set(k,v);
  assert.equal(host.writeVerified(key, "BAUG"), -1);
});

test("WeChat confirms empty ColdArchive frames without conflating absent or dropped writes", () => {
  const source = fs.readFileSync(path.resolve(__dirname,
    "../../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre"), "utf8");
  const slots = new Map();
  const wx = {
    getStorageSync: k => slots.get(k) ?? "",
    setStorageSync: (k, v) => slots.set(k, v),
    removeStorageSync: k => slots.delete(k)
  };
  const GameGlobal = {};
  require("node:vm").runInNewContext(source, { GameGlobal, wx });
  const host = GameGlobal.HcgfWeChatStorage;
  const key = "events";
  const read = () => JSON.stringify(host.read(key));
  const write = value => host.writeVerified(key, value) === 1;
  assert.equal(read(), "0");
  assert.ok(write("AQID"));
  assert.ok(write(""));
  assert.equal(read(), '""');
  assert.ok(write(""));
  assert.ok(write("BAUG"));
  wx.setStorageSync = () => {};
  assert.equal(write(""), false);
  assert.equal(host.read(key), "BAUG");
  assert.equal(host.remove(key), 1);
  assert.equal(write(""), false);
  assert.equal(read(), "0");
});

test("calibration control maps logical touches to canvas pixels without scaling twice", t => {
  const { root, check } = fixture(t);
  const result = spawnSync(process.execPath, [path.join(__dirname, "input-copy.cjs"), root, "--calibrate"], {
    encoding: "utf8", env: { ...process.env, WECHAT_APP_ID: "test", ORBIT_WX_SUGGEST_MODAL: "0", TMPDIR: root }
  });
  assert.equal(result.status, 0, result.stderr);
  const dir = result.stdout.trim();
  assert.deepEqual(fs.readdirSync(dir).sort(), ["game.js", "game.json", "project.config.json"]);
  const script = fs.readFileSync(path.join(dir, "game.js"), "utf8");
  assert.match(script, /ORBIT_LOCAL_INPUT_TRACE_V1/);
  fs.appendFileSync(path.join(root, "minigame", "game.js"), script.slice(script.indexOf("const canvas")));
  check(/input trace/);
  const labels = [], handlers = {};
  const ctx = { fillRect() {}, fillText(text, x, y) { labels.push([text, x, y]); } };
  const wx = {
    createCanvas: () => ({ width: 1170, height: 2532, getContext: () => ctx }),
    getWindowInfo: () => ({windowWidth: 390, windowHeight: 844, pixelRatio: 3})
  };
  for (const name of ["Show", "Hide", "TouchStart", "TouchEnd", "TouchCancel"])
    wx["on" + name] = fn => { handlers[name] = fn; };
  require("node:vm").runInNewContext(script, { wx });
  handlers.Show();
  handlers.TouchStart({touches: [{clientX: 312, clientY: 169}]});
  handlers.TouchEnd({touches: [], changedTouches: [{clientX: 312, clientY: 169}]});
  assert.deepEqual(labels.at(-1), ["+", 936, 507]);
  handlers.TouchCancel({});
  handlers.Hide();
  handlers.Show();
  assert.ok(labels.some(([s]) => s === "D1 U1 C1 H1 S2"));
});
