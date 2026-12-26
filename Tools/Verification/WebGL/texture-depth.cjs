// Mini-game converters can replace WebGL2 heap+offset uploads with a WebGL1-style
// typed view. The 2D helper needs the row count across all depth slices.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

function adapt(source, unity) {
  const original = 'heap, pixels >> heapAccessShiftForWebGLHeap(heap)';
  const flat = 'emscriptenWebGLGetTexPixelData(type, format, width, height, pixels, 0)';
  const layered = flat.replace('height,', 'height * depth,');
  for (const op of ['texImage3D', 'texSubImage3D']) {
    const prefix = "GLctx['" + op + "'](";
    const calls = unity.split('\n').filter(line => line.includes(prefix) && line.endsWith(original + ');'));
    assert.equal(calls.length, 1, 'Review Unity upload for ' + op);
    const native = calls[0].trim();
    const truncated = native.replace(original, flat);
    const fixed = native.replace(original, layered);
    const matches = [native, truncated, fixed].map(call => source.split(call).length - 1);
    assert.equal(matches.reduce((a, b) => a + b), 1, 'Review mini-game upload for ' + op);
    if (matches[1]) {
      assert.ok(source.includes('computeUnpackAlignedImageSize(width, height, sizePerPixel, GL.unpackAlignment)'),
        'Review mini-game pixel view sizing');
      source = source.replace(truncated, fixed);
    }
  }
  return source;
}

if (require.main === module) {
  const [platform, root] = process.argv.slice(2);
  assert.ok(platform === 'WeChat' || platform === 'Douyin', 'Specify WeChat or Douyin');
  const file = platform === 'WeChat'
    ? path.join(root, 'minigame', 'webgl.wasm.framework.unityweb.js')
    : path.join(root, 'tt-minigame', 'webgl.framework.js');
  const unity = fs.readFileSync(path.join(root, 'webgl', 'Build', 'webgl.framework.js'), 'utf8');
  const source = fs.readFileSync(file, 'utf8');
  const result = adapt(source, unity);
  if (result !== source) {
    fs.writeFileSync(file, result);
    console.log('Adjusted ' + platform + ' 3D pixel views for depth');
  }
}
module.exports = { adapt };
