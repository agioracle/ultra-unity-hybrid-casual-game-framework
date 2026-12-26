// ORBIT_LOCAL_INPUT_TRACE_V1
// Baseline before touching the canvas: no worker, plugins or Unity.
const canvas = wx.createCanvas();
const ctx = canvas.getContext("2d");
let echo;

function draw(state, title) {
  console.log("[OrbitWorker] " + state);
  ctx.fillStyle = state === "pong" ? "#086045" : "#142343";
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  ctx.fillStyle = "white";
  ctx.font = (canvas.width / 18) + "px sans-serif";
  ctx.textAlign = "center";
  ctx.fillText("Native worker", canvas.width / 2, canvas.height * 0.35);
  ctx.fillText(title, canvas.width / 2, canvas.height * 0.45);
}

wx.onTouchEnd(() => {
  if (echo) return;
  draw("start", "Waiting for reply");
  echo = wx.createWorker("workers/echo.js");
  echo.onMessage(msg => {
    if (msg.kind === "pong") draw("pong", "Ping / pong received");
  });
  echo.postMessage({ kind: "ping" });
});
draw("ready", "Tap to start worker");
