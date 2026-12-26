// ORBIT_LOCAL_INPUT_TRACE_V1
const canvas = wx.createCanvas();
const ctx = canvas.getContext("2d");
let down = 0, up = 0, hide = 0, show = 0;

function draw() {
  ctx.fillStyle = up ? "#086045" : "#142343";
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  ctx.fillStyle = "#ffffff";
  ctx.font = (canvas.width / 18) + "px sans-serif";
  ctx.textAlign = "center";
  const labels = ["Native canvas", "Touch anywhere", "Down " + down + "   Up " + up, "Hide " + hide + "   Show " + show];
  labels.forEach((label, i) => ctx.fillText(label, canvas.width / 2, canvas.height * (0.25 + i * 0.10)));
}

wx.onTouchStart(() => { down++; draw(); });
wx.onTouchEnd(() => { up++; draw(); });
wx.onHide(() => { hide++; draw(); });
wx.onShow(() => { show++; draw(); });
draw();
