// Smoke test for the DWG writer: writes a drawing with every supported
// command, checks the file is a DWG R2000 and reads it back with LibreDWG.
import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
const require = createRequire(import.meta.url);
const DwgWriter = require(process.argv[2] || '../../out/dwgwriter.js');
const M = await DwgWriter();
const T = (...a) => a.join('\t');
const script = [
  T('LT', 'DASHED', 'Dashed __ __', 6, -3),
  T('LT', 'CENTER', 'Center ____ _ ____', 12, -3, 3, -3),
  T('LA', '0', 7, 1, 0, 0, 1, 25, ''),
  T('LA', 'Outline', 4, 1, 0, 0, 1, 50, ''),
  T('LA', 'Center', 1, 1, 0, 0, 1, 18, 'CENTER'),
  T('LA', 'Frozen', 3, 1, 1, 0, 1, 25, ''),
  T('LA', 'NoPlot', 2, 0, 0, 1, 0, 13, 'DASHED'),
  T('BLK', 'TAG', 0, 0),
  T('P', '0', 0, -1, ''),
  T('CIRC', 0, 0, 5),
  T('ATTD', -2, -1, 2.5, 'NO', 'Number', '1'),
  T('ATTD', -2, -4, 2.5, 'HID', 'Hidden', 'x', 1),
  T('EBLK'),
  T('P', 'Outline', 256, -1, ''),
  T('LINE', 0, 0, 100, 0),
  T('PL', 1, 4, 0, 0, 0, 50, 0, 0.5, 50, 30, 0, 0, 30, 0),
  T('P', 'Center', 1, 35, 'CENTER'),
  T('CIRC', 25, 15, 8),
  T('ARC', 25, 15, 12, 0, 90),
  T('PNT', 60, 10),
  T('TEXT', 0, -10, 3.5, 0, 'Draftline ñ test'),
  T('MTXT', 0, -20, 80, 2.5, 'Line one\\PLine two'),
  T('ELL', 80, 40, 10, 0, 0.5),
  T('SPL', 3, 0, 60, 20, 70, 40, 60),
  T('XL', 0, 0, 1, 1),
  T('RAY', 0, 0, 1, 0),
  T('SOLH', 4, 70, 0, 90, 0, 90, 20, 70, 20),
  T('INS', 120, 10, 1, 1, 0, 'TAG'),
  T('ATTR', 118, 9, 2.5, 'NO', '7'),
  T('ATTR', 118, 6, 2.5, 'HID', 'secret', 1),
].join('\n');
M.FS.writeFile('/in.txt', script);
const err = M.ccall('dl_write_dwg', 'number', ['string', 'string'], ['/in.txt', '/out.dwg']);
console.log('write error bits:', err);
const out = M.FS.readFile('/out.dwg');
const ver = new TextDecoder().decode(out.slice(0, 6));
console.log('bytes:', out.length, 'version:', ver);
writeFileSync('test-out.dwg', out);
const n = M.ccall('dl_count_dwg', 'number', ['string'], ['/out.dwg']);
console.log('objects read back:', n);
if (err >= 128 || ver !== 'AC1015' || n < 20) { console.error('FAILED'); process.exit(1); }
console.log('OK');
