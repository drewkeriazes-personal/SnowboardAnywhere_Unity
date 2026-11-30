// U-14 (FEAT-406): the TS game at the same four views, in real Chrome (Playwright's `chrome` channel; --chromium for
// Playwright's own Chromium, as the TS repo's tools use). GPU time is the TS repo's game/tools/gpu_ab.mjs method: the
// `?headless` page stepped by window.__step, EXT_disjoint_timer_query_webgl2 round each frame, 16-frame bursts after 10
// warm-up frames, --rounds bursts per view, on the High preset at pixel ratio 1. Also: main-thread ms per stepped frame
// (no readback), draw calls and triangles (renderer.info, shadow pass included), the JS heap after a forced collection,
// and the browser's process tree memory (procmem.ps1, by its profile folder). Time to first ride: a cold profile from
// browser launch to riding at the Born Free start (the menu's Ride pressed as soon as it shows) with no tiles in flight,
// no vegetation pending and no terrain builds, in the game's own frame loop.
// node tools/spike_measure/ts.mjs --dist <TS vite build> [--packs <packs folder>] [--out <dir>] [--rounds 8]
//   [--size 1920x1080] [--chromium] [--headless] [--ts <TS checkout>/game, for its playwright]
// Build the TS game first: in the TS checkout's game/, `npx vite build --outDir <somewhere outside the checkout>`.
import { createRequire } from 'node:module';
import http from 'node:http';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { HERE, flag, opt, procmem, stamp, stats, views } from './common.mjs';

const dist = path.resolve(opt('--dist', path.join(HERE, 'ts-dist')));
const packs = path.resolve(opt('--packs', process.env.SBA_PACKS ?? path.join(HERE, 'packs')));
const out = path.resolve(opt('--out', path.join(HERE, `results-${os.hostname()}-${stamp()}`)));
const rounds = Number(opt('--rounds', 8));
const [W, H] = opt('--size', '1920x1080').split('x').map(Number);
const channel = flag('--chromium') ? undefined : 'chrome';
const headless = flag('--headless');
if (!fs.existsSync(path.join(dist, 'index.html'))) throw new Error(`no TS build in ${dist} (--dist)`);
if (!fs.existsSync(path.join(packs, 'vail', 'meta.json'))) throw new Error(`no vail pack in ${packs} (--packs)`);
fs.mkdirSync(out, { recursive: true });

// playwright-core beside this script (the laptop kit's npm install), else the TS checkout's playwright
const load = async () => {
  try { return (await import('playwright-core')).chromium; } catch { /* not installed here */ }
  const ts = path.resolve(opt('--ts', 'C:/Users/Drew/git/SnowboardAnywhere/game'));
  return createRequire(path.join(ts, 'package.json'))('playwright').chromium;
};
const chromium = await load();

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.jpg': 'image/jpeg', '.webp': 'image/webp', '.bin': 'application/octet-stream', '.css': 'text/css', '.woff2': 'font/woff2', '.mp3': 'audio/mpeg' };
const server = http.createServer((req, res) => {
  const u = decodeURIComponent(req.url.split('?')[0]);
  const [root, rel] = u.startsWith('/packs/') ? [packs, u.slice('/packs/'.length)] : [dist, u === '/' ? 'index.html' : u];
  const p = path.join(root, rel);
  if (!p.startsWith(root) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { res.writeHead(404); res.end(); return; }
  res.writeHead(200, { 'content-type': types[path.extname(p)] ?? 'application/octet-stream' });
  fs.createReadStream(p).pipe(res);
});
await new Promise((r) => server.listen(0, r));
const base = `http://localhost:${server.address().port}/index.html?pack=vail&weather=clear`;

// as tools/browser.mjs on the real GPU, plus no throttling of a window that is behind another or off the screen
const GPU_ARGS = ['--use-angle=d3d11', '--enable-gpu', '--ignore-gpu-blocklist', '--enable-precise-memory-info',
  '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', '--disable-features=CalculateNativeWinOcclusion'];
// the High preset at pixel ratio 1 (gpu_ab.mjs PRESETS.high), and no gamepads (browser.mjs hidePads)
const seed = () => {
  localStorage.setItem('settings', JSON.stringify({ v: 1, quality: 'high', shadows: true, treeDensity: 1, forestDensity: 1, pixelRatio: 1 }));
  Object.defineProperty(Navigator.prototype, 'getGamepads', { configurable: true, writable: true, value: () => [] });
};
const launch = async () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'sba-ts-measure-'));
  const ctx = await chromium.launchPersistentContext(dir, { channel, headless, args: GPU_ARGS, viewport: { width: W, height: H }, deviceScaleFactor: 1 });
  await ctx.addInitScript(seed);
  const page = ctx.pages()[0] ?? await ctx.newPage();
  page.setDefaultTimeout(600000);
  page.on('pageerror', (e) => console.log(`pageerror: ${e.message.slice(0, 300)}`));
  return { ctx, page, dir, close: async () => { await ctx.close(); fs.rmSync(dir, { recursive: true, force: true }); } };
};
const busy = (page) => page.evaluate(() => {
  const s = window.__sim, p = s.pack;
  return [p.fine, p.mid, p.far, p.mask].reduce((n, t) => n + (t?.pending?.size ?? 0), 0) + s.veg.pending + s.terrain.stats.builds;
});
const all = views();
const bf = all.find((v) => v.id === 'born-free');
const r = { game: 'ts', browser: channel ?? 'playwright-chromium', headless, size: `${W}x${H}`, packs, rounds, views: [] };

// ---- time to first ride
{
  const t0 = Date.now();
  const b = await launch();
  r.browserVersion = b.ctx.browser()?.version() ?? null;
  await b.page.goto(`${base}&x=${bf.x}&y=${bf.y}&h=${bf.h}`);
  await b.page.waitForFunction(() => window.__sim && window.__sim.state === 'attract', null, { timeout: 600000 });
  const menu = Date.now() - t0;
  await b.page.keyboard.press('Enter');
  await b.page.waitForFunction(() => window.__sim.state === 'riding');
  const riding = Date.now() - t0;
  let quiet = 0, settledAt = 0;
  while (quiet < 3) {
    const n = await busy(b.page);
    if (n === 0) { if (quiet++ === 0) settledAt = Date.now() - t0; } else quiet = 0;
    await b.page.waitForTimeout(150);
  }
  r.gpu = await b.page.evaluate(() => { const gl = window.__sim.renderer.getContext(), e = gl.getExtension('WEBGL_debug_renderer_info'); return e ? gl.getParameter(e.UNMASKED_RENDERER_WEBGL) : ''; });
  Object.assign(r, { firstRideMs: settledAt, menuMs: menu, ridingMs: riding, firstRideProc: await procmem(b.dir) });
  console.log(`ts first ride: menu ${menu} ms, riding ${riding} ms, settled ${settledAt} ms after launch (${r.gpu})`);
  await b.close();
}

// ---- the views (gpu_ab.mjs's settle and burst)
const b = await launch();
const cdp = await b.ctx.newCDPSession(b.page);
await b.page.goto(`${base}&headless&cam=eye&x=${all[0].x}&y=${all[0].y}&h=${all[0].h}`);
await b.page.waitForFunction(() => window.__step, null, { timeout: 600000 });
await b.page.evaluate(() => { const s = window.__sim; s.settings.timeOfDay = 12; s.applySettings('conditions'); });
const settle = async () => {
  let quiet = 0;
  for (let i = 0; i < 200 && quiet < 3; i++) {
    await b.page.evaluate(() => window.__step(4, 1 / 60));
    await b.page.waitForTimeout(120);
    quiet = (await busy(b.page)) === 0 ? quiet + 1 : 0;
  }
  return quiet >= 3;
};
const burst = async (n = 16) => {
  const ok = await b.page.evaluate((n) => {
    const gl = window.__sim.renderer.getContext(), ext = gl.getExtension('EXT_disjoint_timer_query_webgl2');
    if (!ext) return false;
    for (let i = 0; i < 10; i++) window.__step(1, 1 / 60);
    window.__gq = [];
    for (let i = 0; i < n; i++) {
      const q = gl.createQuery();
      gl.beginQuery(ext.TIME_ELAPSED_EXT, q); window.__step(1, 1 / 60); gl.endQuery(ext.TIME_ELAPSED_EXT);
      window.__gq.push(q);
    }
    gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4));
    return true;
  }, n);
  if (!ok) throw new Error('no EXT_disjoint_timer_query_webgl2 in this browser');
  for (let tries = 0; tries < 400; tries++) {
    await b.page.waitForTimeout(15);
    const ms = await b.page.evaluate(() => {
      const gl = window.__sim.renderer.getContext();
      if (!window.__gq.every((q) => gl.getQueryParameter(q, gl.QUERY_RESULT_AVAILABLE))) return null;
      const t = window.__gq.map((q) => gl.getQueryParameter(q, gl.QUERY_RESULT) / 1e6);
      for (const q of window.__gq) gl.deleteQuery(q);
      return t;
    });
    if (ms) return ms;
  }
  throw new Error('timer queries never finished');
};
for (const v of all) {
  await b.page.evaluate((v) => window.__sim.eyeAt(v.x, v.y, v.h, v.pitch, v.fov, v.eye), v);
  const settled = await settle();
  const gpu = [];
  for (let i = 0; i < rounds; i++) gpu.push(...await burst());
  const frame = await b.page.evaluate(() => {
    const s = window.__sim, cpu = [];
    for (let i = 0; i < 30; i++) { const a = performance.now(); window.__step(1, 1 / 60); cpu.push(performance.now() - a); }
    return { cpu, calls: s.renderer.info.render.calls, triangles: s.renderer.info.render.triangles };
  });
  await cdp.send('HeapProfiler.collectGarbage');
  const heap = await b.page.evaluate(() => performance.memory?.usedJSHeapSize ?? null);
  const vr = { id: v.id, settled, gpuMs: stats(gpu), cpuMainMs: stats(frame.cpu), drawCalls: frame.calls, triangles: frame.triangles, jsHeapMB: heap && heap / 1048576, proc: await procmem(b.dir) };
  r.views.push(vr);
  console.log(`ts ${v.id}: GPU ${vr.gpuMs.median.toFixed(2)} ms (p15 ${vr.gpuMs.p15.toFixed(2)}), main ${vr.cpuMainMs.median.toFixed(2)} ms, ${vr.drawCalls} calls, ${(vr.triangles / 1e6).toFixed(2)} M tris, heap ${vr.jsHeapMB?.toFixed(0)} MB, private ${vr.proc?.privateMB} MB, GPU mem ${vr.proc?.gpuDedicatedMB} MB`);
}
await b.close();
server.close();
const file = path.join(out, `ts-${r.browser}.json`);
fs.writeFileSync(file, JSON.stringify(r, null, 2));
console.log(`wrote ${file}`);
