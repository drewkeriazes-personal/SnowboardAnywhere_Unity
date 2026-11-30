// U-50: a scripted TS ride on synth for the snow effects' compare stills. Every frame's rider state (what Spray.update
// reads, and its spawn count) and the shot cameras go into <out>/<day>.json, the TS stills into ts-<day>-<label>.png.
// SnowVfxStill replays the file in Unity. Days: groomer (Blue Streak, mid season, no new snow), powder (Fall Line on a
// powder day, 40 cm loose), storm (the groomer ride in the storm preset, for the falling snow). Noon, weather off.
// Run from the TS game dir after `npx vite build --outDir <dist>`; nothing is written in the TS checkout:
//   SHOT_DIST=<dist> SHOT_PACKS=<packs> node <this repo>/tools/vfx/spray_ride.mjs <groomer|powder|storm> <out> --gpu
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const tool = (f) => pathToFileURL(path.resolve('tools', f)).href; // the TS game's own still tools
const { launchBrowser } = await import(tool('browser.mjs'));
const { DIST, PACKS } = await import(tool('paths.mjs'));

const args = process.argv.slice(2);
const pos = args.filter((a) => !a.startsWith('--'));
const dayName = pos[0], outDir = pos[1];
fs.mkdirSync(outDir, { recursive: true });
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.webp': 'image/webp', '.bin': 'application/octet-stream', '.css': 'text/css', '.wasm': 'application/wasm' };
const server = http.createServer((req, res) => {
  const u = decodeURIComponent(req.url.split('?')[0]);
  const [root, rel] = u.startsWith('/packs/') ? [PACKS, u.slice('/packs/'.length)] : [DIST, u];
  const p = path.join(root, rel);
  if (!p.startsWith(root) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { res.writeHead(404); res.end(); return; }
  res.writeHead(200, { 'content-type': types[path.extname(p)] ?? 'application/octet-stream' });
  fs.createReadStream(p).pipe(res);
});
await new Promise((r) => server.listen(0, r));
const browser = await launchBrowser(args);
const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
const errors = [];
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
page.on('pageerror', (e) => errors.push(`pageerror: ${e.message}`));
await page.goto(`http://localhost:${server.address().port}/index.html?pack=synth&headless&time=12&${dayName === 'powder' ? 'x=296.6&y=-900' : 'x=-311.7&y=-900'}&h=0`);
await page.waitForFunction(() => window.__step, null, { timeout: 90000 });
page.setDefaultTimeout(300000);

const frames = [], shots = [];
const record = () => page.evaluate(() => {
  const s = window.__sim, r = s.rider, v = s.riderView;
  return { x: r.x, y: r.y, z: r.z, vx: r.vx, vy: r.vy, vz: r.vz, speed: r.speed, edge: r.edge, boardYaw: r.boardYaw, sw: r.switch, goofy: r.goofy,
    normal: [...r.normal], onGround: r.onGround, landingShock: r.landingShock, skid: r.skid, scrape: r.scrape, hardCarve: r.hardCarve, lean: r.lean ?? 0,
    powder: r.snow.powder, slush: r.snow.slush, chop: r.snow.chop, ice: r.snow.ice, depth: r.snow.depth, kind: r.snow.kind,
    rock: r.surface.rock, scree: r.surface.scree, crashed: r.crashed, onFoot: r.onFoot, surf: [v.surf.x, v.surf.y, v.surf.z], spawned: v.spray.spawned };
});
const ride = async (n) => { for (let i = 0; i < n; i++) { await page.evaluate(() => window.__step(1, 1 / 60)); frames.push(await record()); } };
/** a still from `back` m behind the rider along its travel, `side` m to its right, `up` m above, looking at the board (one frame steps) */
async function shot(label, back, side, up) {
  const res = await page.evaluate(({ back, side, up }) => {
    const s = window.__sim, r = s.rider, c = s.cam;
    const prev = c.mode;
    const sp = Math.hypot(r.vx, r.vy);
    const yaw = sp > 0.5 ? Math.atan2(r.vx, r.vy) : r.heading;
    const fx = Math.sin(yaw), fz = -Math.cos(yaw), rgx = -fz, rgz = fx;
    const tx = r.x, ty = r.z + 0.4, tz = -r.y;
    const cx = tx - fx * back + rgx * side, cz = tz - fz * back + rgz * side;
    const gc = s.pack.groundHeight(cx, -cz), cy = Math.max(r.z, Number.isNaN(gc) ? r.z : gc) + up;
    c.mode = 'free'; c.freePos.set(cx, cy, cz);
    const dx = tx - cx, dy = ty - cy, dz = tz - cz, l = Math.hypot(dx, dy, dz);
    c.yaw = Math.atan2(dx, -dz); c.pitch = Math.asin(dy / l);
    const url = window.__shot();
    c.mode = prev;
    const cam = c.camera;
    return { url, cam: { pos: [cam.position.x, cam.position.y, cam.position.z], quat: [cam.quaternion.x, cam.quaternion.y, cam.quaternion.z, cam.quaternion.w], fov: cam.fov } };
  }, { back, side, up });
  frames.push(await record());
  fs.writeFileSync(path.join(outDir, `ts-${dayName}-${label}.png`), Buffer.from(res.url.split(',')[1], 'base64'));
  shots.push({ label, frame: frames.length - 1, cam: res.cam });
  const f = frames.at(-1);
  console.log(label, `frame ${frames.length - 1} speed ${f.speed.toFixed(1)} edge ${(f.edge * 180 / Math.PI).toFixed(0)} deg skid ${f.skid.toFixed(2)} ${f.kind} depth ${f.depth.toFixed(2)} ground ${f.onGround} shock ${f.landingShock.toFixed(2)} spawned ${f.spawned}`);
}

const key = async (k, down) => (down ? page.keyboard.down(k) : page.keyboard.up(k));
// settle, then the day
await page.evaluate(() => { for (let i = 0; i < 30; i++) window.__step(1, 1 / 60); });
await page.waitForTimeout(1500);
const powder = dayName === 'powder';
await page.evaluate(({ powder, storm }) => {
  const s = window.__sim;
  s.settings.newSnow = powder ? 'powder' : 'none'; s.settings.snowDay = powder ? 'fresh' : 'mid'; s.settings.timeOfDay = 12;
  if (s.settings.quality === 'low') s.settings.quality = 'medium';
  s.applySettings('newSnow');
  s.setWeather(storm ? 'storm' : 'off');
  for (let i = 0; i < 30; i++) window.__step(1, 1 / 60);
  s.riderView.spray.clear();
}, { powder, storm: dayName === 'storm' });
// tuck to speed, then carve to the right; shots mid carve
await key('ArrowUp', true);
for (let i = 0; i < 30; i++) { await ride(10); if (frames.at(-1).speed > 11) break; }
await key('ArrowUp', false);
await key('ArrowRight', true);
await ride(40); await shot('carve-chase', 5, 1.5, 1.4);
await ride(10); await shot('carve-side', 1.5, -4.5, 1.0);
await key('ArrowRight', false);
await ride(30);
// a drop from 1.8 m: the landing burst, 0.25 s and 1 s after touchdown
await page.evaluate(() => { const r = window.__sim.rider; r.z += 1.8; r.vz = 1.5; r.onGround = false; });
for (let i = 0; i < 120; i++) { await ride(1); if (frames.at(-1).onGround) break; }
await ride(14); await shot('landing', 3, 2.5, 0.9);
await ride(45); await shot('landing-after', 4, 3.5, 1.2);
fs.writeFileSync(path.join(outDir, `${dayName}.json`), JSON.stringify({ day: dayName, dt: 1 / 60, frames, shots }));
console.log('console errors:', errors.length); for (const e of errors.slice(0, 5)) console.log('  ', e.slice(0, 200));
await browser.close();
server.close();
