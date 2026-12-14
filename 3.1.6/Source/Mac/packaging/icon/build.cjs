// Run npm ci and node build.cjs here only when changing the vector artwork.
const fs = require('node:fs');
const path = require('node:path');
const { Resvg } = require('@resvg/resvg-js');
const file = ext => path.resolve(__dirname, '../../src/Shared-UI/Assets/SilentTyper.' + ext);
const svg = fs.readFileSync(file('svg'), 'utf8');
const sizes = [16,20,24,32,40,48,64,96,128,256];
function png(size) {
  const artwork = size < 40 ? svg.replace('stroke-width="22"', 'stroke-width="26"') : svg;
  return new Resvg(artwork, {fitTo: {mode: 'width', value: size}}).render().asPng();
}
const header = Buffer.alloc(6 + sizes.length * 16);
header.writeUInt16LE(1, 2);
header.writeUInt16LE(sizes.length, 4);
let offset = header.length;
const images = sizes.map((size, i) => {
  const bytes = png(size);
  const pos = 6 + 16 * i;
  header[pos] = header[pos+1] = size % 256;
  header.writeUInt16LE(1, pos+4);
  header.writeUInt16LE(32, pos+6);
  header.writeUInt32LE(bytes.length, pos+8);
  header.writeUInt32LE(offset, pos+12);
  offset += bytes.length;
  return bytes;
});
fs.writeFileSync(file('ico'), Buffer.concat([header, ...images]));
fs.writeFileSync(file('png'), png(256));
fs.writeFileSync(file('tray.png'), png(32));
