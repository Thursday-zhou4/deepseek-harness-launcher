// Rasterize the DSH whale SVG into a multi-size Windows .ico (PNG-compressed entries).
const fs = require('fs');
const path = require('path');
const sharp = require('C:/Users/16270/.dsh/profiles/node_modules/sharp');

const src = path.join(__dirname, 'dsh-whale.svg');
const out = path.join(__dirname, 'dsh-whale.ico');
const sizes = [16, 24, 32, 48, 64, 128, 256];

(async () => {
  const svg = fs.readFileSync(src);
  const entries = [];
  for (const size of sizes) {
    const buf = await sharp(svg, { density: 384 }).resize(size, size, { fit: 'contain' }).png().toBuffer();
    entries.push({ size, buf });
    console.log(`rendered ${size}x${size}: ${buf.length} bytes`);
  }
  const count = entries.length;
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0); // reserved
  header.writeUInt16LE(1, 2); // type: icon
  header.writeUInt16LE(count, 4);
  let offset = 6 + 16 * count;
  const dirs = [];
  const blobs = [];
  for (const { size, buf } of entries) {
    const d = Buffer.alloc(16);
    d.writeUInt8(size >= 256 ? 0 : size, 0); // width
    d.writeUInt8(size >= 256 ? 0 : size, 1); // height
    d.writeUInt8(0, 2); // palette colors
    d.writeUInt8(0, 3); // reserved
    d.writeUInt16LE(1, 4); // color planes
    d.writeUInt16LE(32, 6); // bits per pixel
    d.writeUInt32LE(buf.length, 8); // bytes in resource
    d.writeUInt32LE(offset, 12); // offset
    dirs.push(d);
    blobs.push(buf);
    offset += buf.length;
  }
  fs.writeFileSync(out, Buffer.concat([header, ...dirs, ...blobs]));
  console.log(`wrote ${out} (${fs.statSync(out).size} bytes)`);
})().catch((e) => { console.error(e); process.exit(1); });
