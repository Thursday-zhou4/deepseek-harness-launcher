// Build a classic (BMP-entry) multi-size ICO for csc /win32icon.
const fs = require('fs');
const path = require('path');
const sharp = require('C:/Users/16270/.dsh/profiles/node_modules/sharp');

const svg = path.join(__dirname, 'dsh-whale.svg');
const out = path.join(__dirname, 'dsh-app.ico');
const sizes = [16, 24, 32, 48, 64, 128, 256];

function bmpEntry(size, bgra) {
  const w = size, h = size;
  const header = Buffer.alloc(40);
  header.writeUInt32LE(40, 0);
  header.writeInt32LE(w, 4);
  header.writeInt32LE(h * 2, 8); // XOR + AND
  header.writeUInt16LE(1, 12);
  header.writeUInt16LE(32, 14);
  header.writeUInt32LE(0, 16);
  header.writeUInt32LE(w * h * 4, 20);
  // pixels bottom-up
  const rows = [];
  for (let y = h - 1; y >= 0; y--) rows.push(bgra.subarray(y * w * 4, (y + 1) * w * 4));
  // AND mask: all zeros (alpha channel handles transparency), rows padded to 32 bits
  const maskRow = Math.ceil(w / 32) * 4;
  const mask = Buffer.alloc(maskRow * h);
  return Buffer.concat([header, ...rows, mask]);
}

(async () => {
  const svgBuf = fs.readFileSync(svg);
  const entries = [];
  for (const size of sizes) {
    const png = await sharp(svgBuf, { density: 384 }).resize(size, size, { fit: 'contain' }).png().toBuffer();
    const raw = await sharp(png).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    const { data, info } = raw;
    const bgra = Buffer.alloc(size * size * 4);
    for (let i = 0; i < size * size; i++) {
      bgra[i * 4] = data[i * 4 + 2];     // B
      bgra[i * 4 + 1] = data[i * 4 + 1]; // G
      bgra[i * 4 + 2] = data[i * 4];     // R
      bgra[i * 4 + 3] = data[i * 4 + 3]; // A
    }
    entries.push({ size, buf: bmpEntry(size, bgra) });
    console.log('built ' + size + 'px entry: ' + entries[entries.length - 1].buf.length + ' bytes');
  }
  const count = entries.length;
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(count, 4);
  let offset = 6 + 16 * count;
  const dirs = [], blobs = [];
  for (const e of entries) {
    const d = Buffer.alloc(16);
    d.writeUInt8(e.size >= 256 ? 0 : e.size, 0);
    d.writeUInt8(e.size >= 256 ? 0 : e.size, 1);
    d.writeUInt8(0, 2);
    d.writeUInt8(0, 3);
    d.writeUInt16LE(1, 4);
    d.writeUInt16LE(32, 6);
    d.writeUInt32LE(e.buf.length, 8);
    d.writeUInt32LE(offset, 12);
    dirs.push(d);
    blobs.push(e.buf);
    offset += e.buf.length;
  }
  fs.writeFileSync(out, Buffer.concat([header, ...dirs, ...blobs]));
  console.log('wrote ' + out + ' (' + fs.statSync(out).size + ' bytes)');
})().catch((e) => { console.error(e); process.exit(1); });
