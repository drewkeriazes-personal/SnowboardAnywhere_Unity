// FEAT-450 (U-61): the TS rider at the fixed sim states in fixtures/rider-states.json, shot the way the Unity tool
// (unity/Assets/Game/Rider/Editor/RiderStills.cs) shoots them, so the two can be judged side by side. It drives the
// TS RiderView directly (restart, then 60 updates of 1/60 s, no sim step), draws only the rider on a plain backdrop and
// writes ts-<state>-<toe|heel>.png and .jpg. Read-only on the TS checkout: it serves its built game/dist (run
// `npx vite build` in game/ first if it is stale) and the packs under SHOT_PACKS.
//   SHOT_PACKS=C:\Users\Drew\Projects\SA_Unity\packs node tools/ts_rider_stills.mjs <ts-checkout> [outDir] --gpu
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const args = process.argv.slice(2), pos = args.filter((a) => !a.startsWith('--'));
const ts = path.resolve(pos[0] ?? 'C:/Users/Drew/git/SnowboardAnywhere');
const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const outDir = path.resolve(pos[1] ?? path.join(repo, 'docs', 'compare', 'unity', 'rider'));
const { launchBrowser } = await import(pathToFileURL(path.join(ts, 'game', 'tools', 'browser.mjs')).href);
const { DIST, PACKS } = await import(pathToFileURL(path.join(ts, 'game', 'tools', 'paths.mjs')).href);
const { states } = JSON.parse(fs.readFileSync(path.join(repo, 'fixtures', 'rider-states.json'), 'utf8'));
fs.mkdirSync(outDir, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.webp': 'image/webp', '.css': 'text/css' };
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
const page = await browser.newPage({ viewport: { width: 960, height: 720 }, deviceScaleFactor: 1 });
await page.goto(`http://localhost:${server.address().port}/index.html?pack=synth&headless`);
await page.waitForFunction(() => window.__step, null, { timeout: 120000 });
await page.evaluate(() => window.__step(30, 1 / 60)); // let the world settle once

for (const s of states) {
  const shots = await page.evaluate((s) => {
    const sim = window.__sim, r = sim.rider, rv = sim.riderView, scene = sim.scene, renderer = sim.renderer;
    rv.absorb.update = () => {}; rv.absorb.reset(); // no mogul absorb: the Unity view has none yet
    r.reset(0, 0, 0);
    r.goofy = !!s.goofy; r.switch = !!s.switch; r.onGround = true;
    r.normal[0] = 0; r.normal[1] = 0; r.normal[2] = 1;
    r.snow.depth = 0; // no set-down into powder
    r.vx = 0; r.vy = r.speed = s.speed; r.edge = r.edgeTarget = s.edge ?? 0; r.lateralG = s.lateralG ?? 0; r.turnRate = s.turnRate ?? 0;
    r.hardCarve = s.hardCarve ?? 0; r.jumpCharge = s.jumpCharge ?? 0; r.lean = r.leanTarget = s.lean ?? 0;
    r.pressing = !!s.pressing; r.pressBalance = s.pressBalance ?? 0; r.pressDir = s.pressing ? Math.sign(s.lean) : 0;
    rv.restart();
    for (let i = 0; i < 60; i++) {
      if (i === s.flipAt) r.switch = !r.switch; // the ease after a 180
      if (i === s.popAt) r.onGround = false; // the pop
      rv.update(r, 1 / 60, !!s.tuck, false, false);
    }
    // only the rider: hide everything that is not on its path from the scene (lights stay)
    const hidden = [];
    for (let o = rv.group; o.parent; o = o.parent) for (const c of o.parent.children) if (c !== o && !c.isLight && c.visible) { c.visible = false; hidden.push(c); }
    const bg = scene.background, fog = scene.fog;
    scene.background = null; scene.fog = null;
    renderer.setClearColor(0xd9e0eb, 1);
    const cam = sim.cam.camera.clone();
    cam.fov = 70; cam.near = 0.05; cam.aspect = renderer.domElement.width / renderer.domElement.height; cam.updateProjectionMatrix();
    const g = rv.group.position, out = [];
    for (const [side, label] of [[1, 'toe'], [-1, 'heel']]) {
      // tools/rider.mjs's side view at heading 0: right is +x, ahead is -z (three.js)
      // the rig's own toe or heel side: drawn turned round (switch or goofy) that is the heading's other side
      cam.position.set(g.x + side * rv.fl * 3.2, r.z + 1.2, g.z - 0.8);
      cam.lookAt(g.x, r.z + 0.9, g.z);
      renderer.render(scene, cam);
      out.push({ label, png: renderer.domElement.toDataURL('image/png'), jpg: renderer.domElement.toDataURL('image/jpeg', 0.9) });
    }
    for (const c of hidden) c.visible = true;
    scene.background = bg; scene.fog = fog;
    return { out, gap: rv.footGap, lean: rv.leanAngle, flex: rv.flex, tip: rv.tipF.x };
  }, s);
  for (const o of shots.out) for (const ext of ['png', 'jpg']) fs.writeFileSync(path.join(outDir, `ts-${s.name}-${o.label}.${ext}`), Buffer.from(o[ext].split(',')[1], 'base64'));
  console.log(`${s.name}: foot gap ${shots.gap.toFixed(4)} m, lean ${shots.lean.toFixed(3)} rad, flex ${shots.flex.toFixed(3)}, tip ${shots.tip.toFixed(3)} rad`);
}
await browser.close();
server.close();
