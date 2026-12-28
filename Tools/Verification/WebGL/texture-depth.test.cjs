const test = require('node:test');
const assert = require('node:assert/strict');
const { adapt } = require('./texture-depth.cjs');

const offset = 'heap, pixels >> heapAccessShiftForWebGLHeap(heap)';
const view = 'emscriptenWebGLGetTexPixelData(type, format, width, height, pixels, 0)';
const layered = view.replace('height,', 'height * depth,');
function sample(upload) {
  return [
    'computeUnpackAlignedImageSize(width, height, sizePerPixel, GL.unpackAlignment)',
    "GLctx['texImage2D'](target, " + view + ');',
    "GLctx['texImage3D'](target, pixels);",
    "GLctx['texImage3D'](target, " + upload + ');',
    "GLctx['texSubImage3D'](target, " + upload + ');',
    "GLctx['texSubImage3D'](target, null);"
  ].join('\n');
}
const unity = sample(offset);
test('non-development WebGL uses compact calls but the TTSDK inserts spaced pixel views', () => {
  const compact = s => s.replaceAll("'", '"').replace(/\s+/g, '').replaceAll(';', '}');
  const player = compact(unity);
  const converted = player.replaceAll(compact(offset), view);
  const expected = player.replaceAll(compact(offset), layered);
  assert.equal(adapt(converted, player), expected);
  assert.equal(adapt(expected, player), expected);
  assert.equal(adapt(player, player), player);
  assert.throws(() => adapt(converted + converted, player), /Review mini-game/);
  assert.throws(() => adapt(converted, player + player), /Review Unity/);
  assert.throws(() => adapt(converted.replace('GL.unpackAlignment', '1'), player), /Review mini-game/);
});
test('only 3D client views include depth, repeated runs and native offsets are safe', () => {
  assert.equal(adapt(sample(view), unity), sample(layered));
  assert.equal(adapt(sample(layered), unity), sample(layered));
  assert.equal(adapt(unity, unity), unity);
});
test('unknown or ambiguous SDK output requires review before writing', () => {
  for (const code of [sample('other'), sample(view).repeat(2), sample(view).replace('GL.unpackAlignment', '1')])
    assert.throws(() => adapt(code, unity), /Review mini-game/);
  assert.throws(() => adapt(sample(view), ''), /Review Unity/);
});
