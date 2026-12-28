// ORBIT_LOCAL_INPUT_TRACE_V1
;(function () {
  var down = 0, up = 0, cancel = 0, show = 0, hide = 0;
  function trace(event) {
    console.log('[OrbitInput] ' + event + ' down=' + down + ' up=' + up +
      ' cancel=' + cancel + ' show=' + show + ' hide=' + hide);
  }
  wx.onTouchStart(function () { down++; trace('start'); });
  wx.onTouchEnd(function () { up++; trace('end'); });
  wx.onTouchCancel(function () { cancel++; trace('cancel'); });
  wx.onShow(function () { show++; trace('show'); });
  wx.onHide(function () { hide++; trace('hide'); });
  trace('ready');
  var ticks = 0;
  var timer = setInterval(function () {
    trace('tick');
    if (++ticks === 36) clearInterval(timer);
  }, 5000);
})();
