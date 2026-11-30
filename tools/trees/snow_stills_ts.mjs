// U-47: the TS side of TreeSnowCapture's stills: replays its sequence.json (the eye pose and, per frame, dt and the scripted
// rider) through the TS game's own TreeBrush on the real vail trees, and shoots the same moments.
// node tools/trees/snow_stills_ts.mjs <TS game dir> <TS dist dir> <sequence.json> <out dir> [--size 960x540]
//   e.g. node tools/trees/snow_stills_ts.mjs C:/Users/Drew/git/SnowboardAnywhere/game <scratch>/tsdist docs/compare/unity/vail/tree-snow/sequence.json docs/compare/unity/vail/tree-snow/ts
// The dist is `npx vite build --outDir <scratch>/tsdist` from the TS game dir (outside the checkout); packs come from
// SHOT_PACKS. The browser is the TS tools' (tools/browser.mjs, the real GPU on Windows). Through window.__sim: the game's
// own per-frame treeBrush.update is switched off and the prototype's is called with the scripted rider before each frame,
// and the trees' snow is held at the capture's day (load 1, no melt, ghost 1). A still is window.__shot (one more 1/60 s
// frame). Writes ts-<shot>.jpg into the out dir; SNOW_DEBUG=1 logs what the server could not find.
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const args = process.argv.slice(2);
const [GAME, distArg, SEQ, OUT] = args.filter((a, i) => !a.startsWith('--') && args[i - 1] !== '--size');
const DIST = path.resolve(distArg);
const [vw, vh] = (args.includes('--size') ? args[args.indexOf('--size') + 1] : '960x540').split('x').map(Number);
const { launchBrowser } = await import(pathToFileURL(path.join(GAME, 'tools', 'browser.mjs')).href);
const { PACKS } = await import(pathToFileURL(path.join(GAME, 'tools', 'paths.mjs')).href);
const seq = JSON.parse(fs.readFileSync(SEQ, 'utf8'));
fs.mkdirSync(OUT, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.webp': 'image/webp', '.css': 'text/css' };
const server = http.createServer((req, res) => {
  const u = decodeURIComponent(req.url.split('?')[0]);
  const [root, rel] = u.startsWith('/packs/') ? [PACKS, u.slice('/packs/'.length)] : [DIST, u];
  const p = path.join(root, rel);
  if (!p.startsWith(root) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { if (process.env.SNOW_DEBUG) console.log('404', u); res.writeHead(404); res.end(); return; }
  res.writeHead(200, { 'content-type': types[path.extname(p)] ?? 'application/octet-stream' });
  fs.createReadStream(p).pipe(res);
});
await new Promise((r) => server.listen(0, r));
const browser = await launchBrowser(['--gpu']);
const page = await browser.newPage({ viewport: { width: vw, height: vh }, deviceScaleFactor: 1 });
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
const e = seq.eye;
await page.goto(`http://localhost:${server.address().port}/index.html?pack=vail&headless&cam=eye&x=${e.x}&y=${e.y}`);
await page.waitForFunction(() => window.__step, null, { timeout: 120000 }).catch((x) => { console.log(errors.join('\n')); throw x; });
page.setDefaultTimeout(300000);
await page.evaluate(() => window.__sim.setWeather('clear'));
await page.evaluate((p) => window.__sim.eyeAt(p.x, p.y, p.h, p.pitch, p.fov, p.eye), e);
// settle as shoot_spots.mjs does
for (let i = 0, quiet = 0; i < 80 && quiet < 3; i++) {
  await page.evaluate(() => window.__step(4, 1 / 60));
  await page.waitForTimeout(250);
  const busy = await page.evaluate(() => {
    const s = window.__sim, p = s.pack;
    return [p.fine, p.mid, p.far, p.mask].reduce((n, t) => n + (t?.pending?.size ?? 0), 0) + [...(s.veg.cells?.values?.() ?? [])].filter((c) => c.loading).length + s.terrain.stats.builds;
  });
  quiet = busy === 0 ? quiet + 1 : 0;
}
await page.evaluate(() => {
  const s = window.__sim, tb = s.treeBrush, kit = s.veg.kit, set = kit.setSnow.bind(kit);
  window.__tbUpdate = Object.getPrototypeOf(tb).update.bind(tb);
  tb.update = () => 0;
  kit.setSnow = () => set({ load: 1, melt: 0, ghost: 1 });
});

const toJpg = (url) => page.evaluate(async (src) => {
  const img = new Image(); img.src = src; await img.decode();
  const c = document.createElement('canvas'); c.width = img.naturalWidth; c.height = img.naturalHeight;
  c.getContext('2d').drawImage(img, 0, 0);
  return c.toDataURL('image/jpeg', 0.9);
}, url);
let chunk = [];
for (const f of seq.frames) {
  chunk.push(f);
  const shot = f[9];
  if (!shot && chunk.length < 120) continue;
  const res = await page.evaluate(([frames, take]) => {
    let released = 0;
    for (const [dt, x, y, z, vx, vy, vz, lastHit, hitSpeed] of frames) {
      window.__tbUpdate({ x, y, z, vx, vy, vz, lastHit, hitSpeed }, dt);
      released += window.__sim.treeBrush.released;
      window.__step(1, dt);
    }
    return { released, total: window.__sim.treeBrush.total, url: take ? window.__shot() : null };
  }, [chunk, !!shot]);
  chunk = [];
  if (!shot) continue;
  fs.writeFileSync(path.join(OUT, `ts-${shot}.jpg`), Buffer.from((await toJpg(res.url)).split(',')[1], 'base64'));
  console.log(`ts-${shot}: ${res.total} particles out in all`);
}
console.log(`page errors: ${errors.length}`); for (const m of errors.slice(0, 5)) console.log('  ', m.slice(0, 300));
await browser.close();
server.close();
