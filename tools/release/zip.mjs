// The release zips' writer, shared by package.mjs (the players) and music.mjs (the music bundle).
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

// skips Unity's debug folders (Burst's *_DoNotShip, IL2CPP's *_ButDontShipItWithYourGame); entries in name order
export function walk(dir, prefix, out) {
  const ents = fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
  for (const d of ents) {
    const full = path.join(dir, d.name), name = `${prefix}/${d.name}`;
    if (/DoNotShip|DontShip/i.test(d.name)) continue;
    if (d.isDirectory()) { out.push({ name: `${name}/`, dir: true }); walk(full, name, out); }
    else out.push({ name, data: fs.readFileSync(full) });
  }
}

// A plain zip (no zip64, so under 4 GB) whose entries carry Unix modes, so the Mac player's binaries keep their exec
// bit when Finder unpacks it (tar.exe on Windows would drop it). Mach-O files are 0755, the rest 0644.
// `store` keeps the bytes as they are (audio is compressed already) and `date` fixes the entries' time: with both, the
// same files always make the same zip, so a pinned sha256 can be checked again by rebuilding.
export function writeZip(file, entries, { store = false, date = new Date() } = {}) {
  const parts = [], central = [];
  let offset = 0;
  const dosTime = (date.getHours() << 11) | (date.getMinutes() << 5) | (date.getSeconds() >> 1);
  const dosDate = ((date.getFullYear() - 1980) << 9) | ((date.getMonth() + 1) << 5) | date.getDate();
  for (const e of entries) {
    const name = Buffer.from(e.name, 'utf8'), data = e.data ?? Buffer.alloc(0);
    const deflate = !e.dir && !store;
    const packed = deflate ? zlib.deflateRawSync(data, { level: 6 }) : data;
    const method = deflate ? 8 : 0, crc = zlib.crc32(data);
    const macho = data.length >= 4 && [0xfeedfacf, 0xbebafeca].includes(data.readUInt32LE(0)); // thin, or fat (CA FE BA BE)
    const mode = e.dir ? 0o40755 : macho ? 0o100755 : 0o100644;
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0); local.writeUInt16LE(20, 4); local.writeUInt16LE(0x0800, 6); local.writeUInt16LE(method, 8);
    local.writeUInt16LE(dosTime, 10); local.writeUInt16LE(dosDate, 12); local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(packed.length, 18); local.writeUInt32LE(data.length, 22); local.writeUInt16LE(name.length, 26);
    const cen = Buffer.alloc(46);
    cen.writeUInt32LE(0x02014b50, 0); cen.writeUInt16LE((3 << 8) | 20, 4); cen.writeUInt16LE(20, 6); cen.writeUInt16LE(0x0800, 8);
    cen.writeUInt16LE(method, 10); cen.writeUInt16LE(dosTime, 12); cen.writeUInt16LE(dosDate, 14); cen.writeUInt32LE(crc, 16);
    cen.writeUInt32LE(packed.length, 20); cen.writeUInt32LE(data.length, 24); cen.writeUInt16LE(name.length, 28);
    cen.writeUInt32LE(((mode << 16) | (e.dir ? 0x10 : 0)) >>> 0, 38); cen.writeUInt32LE(offset, 42);
    parts.push(local, name, packed);
    central.push(cen, name);
    offset += local.length + name.length + packed.length;
    if (offset > 0xffffffff) throw new Error(`${file} passes 4 GB, which needs zip64`);
  }
  const size = central.reduce((n, b) => n + b.length, 0);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(entries.length, 8); end.writeUInt16LE(entries.length, 10);
  end.writeUInt32LE(size, 12); end.writeUInt32LE(offset, 16);
  fs.writeFileSync(file, Buffer.concat([...parts, ...central, end]));
}
