// Never append diagnostic code to the Unity export. Print only the IDE import path.
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { execFileSync } = require("node:child_process");

const controls = new Map([
  ["--native", ["OrbitNativeInput", "native-input.js"]],
  ["--native-worker", ["OrbitNativeWorker", "native-worker.js"]],
  ["--calibrate", ["OrbitCalibration", "calibration.js"]]
]);
const control = controls.get(process.argv[3]);
if (process.argv.length !== 3 && !(process.argv.length === 4 && control))
  throw Error("Usage: node input-copy.cjs <BuildWX> [" + [...controls.keys()].join("|") + "]");
const root = path.resolve(process.argv[2]);
execFileSync(process.execPath, [path.join(__dirname, "check-export.cjs"), root]);
const source = path.join(root, "minigame");
const temp = fs.mkdtempSync(path.join(os.tmpdir(), "orbit-input-"));
const copy = path.join(temp, control ? control[0] : "OrbitInput");
if (control) {
  const project = path.join(source, "project.config.json");
  if (!fs.lstatSync(project).isFile()) throw Error("Expected a regular project config");
  fs.mkdirSync(copy);
  fs.copyFileSync(project, path.join(copy, "project.config.json"));
  const config = { deviceOrientation: "portrait" };
  if (process.argv[3] === "--native-worker") {
    config.workers = "workers";
    fs.mkdirSync(path.join(copy, "workers"));
    fs.writeFileSync(path.join(copy, "workers/echo.js"),
      'worker.onMessage(msg => { if (msg.kind === "ping") worker.postMessage({ kind: "pong" }); });\n');
  }
  fs.writeFileSync(path.join(copy, "game.json"), JSON.stringify(config));
  fs.copyFileSync(path.join(__dirname, control[1]), path.join(copy, "game.js"));
} else {
  fs.cpSync(source, copy, {
    recursive: true,
    filter(file) {
      if (fs.lstatSync(file).isSymbolicLink()) throw Error("Expected a regular export without links");
      return ![".plugincache", "project.private.config.json"].includes(path.basename(file));
    }
  });
  const trace = fs.readFileSync(path.join(__dirname, "input-trace.js"), "utf8");
  fs.appendFileSync(path.join(copy, "game.js"), "\n" + trace + "\n");
}
console.log(copy);
