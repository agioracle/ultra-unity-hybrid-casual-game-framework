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
