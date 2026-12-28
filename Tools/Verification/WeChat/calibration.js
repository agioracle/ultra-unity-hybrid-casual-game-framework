// ORBIT_LOCAL_INPUT_TRACE_V1
// Standalone simulator control only. Show the last contact in memory, never log it.
const canvas = wx.createCanvas();
const ctx = canvas.getContext("2d");
let down = 0, up = 0, cancel = 0, hide = 0, show = 0;
let last = null;

function draw() {
  const w = canvas.width, h = canvas.height;
  const {windowWidth: width, windowHeight: height} = wx.getWindowInfo();
  ctx.fillStyle = "#102346";
  ctx.fillRect(0, 0, w, h);
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.font = w / 20 + "px sans-serif";
  ctx.fillStyle = "#ffffff";
  const labels = ["Orbit calibration", width + "x" + height + " / " + w + "x" + h,
    "D" + down + " U" + up + " C" + cancel + " H" + hide + " S" + show,
    last ? "client " + last.join(", ") : "No contact"];
  labels.forEach((text, i) => ctx.fillText(text, w / 2, h * (0.32 + 0.055 * i)));
  for (const [x,y] of [[0.2,0.2],[0.8,0.2],[0.5,0.6],[0.2,0.8],[0.8,0.8]]) {
    ctx.fillStyle = "#39d4cf";
    ctx.fillRect(w*x-12, h*y-12, 24, 24);
  }
  if (last && width > 0 && height > 0) {
    ctx.fillStyle = "#ffb344";
    ctx.font = "bold " + w / 9 + "px sans-serif";
    ctx.fillText("+", last[0] * w / width, last[1] * h / height);
  }
}

function contact(event) {
  const point = (event.changedTouches && event.changedTouches[0]) || (event.touches && event.touches[0]);
  last = point && Number.isFinite(point.clientX) && Number.isFinite(point.clientY)
    ? [point.clientX, point.clientY] : null;
  draw();
}

wx.onTouchStart(event => { down++; contact(event); });
wx.onTouchEnd(event => { up++; contact(event); });
wx.onTouchCancel(() => { cancel++; last = null; draw(); });
wx.onHide(() => { hide++; last = null; draw(); });
wx.onShow(() => { show++; draw(); });
draw();
