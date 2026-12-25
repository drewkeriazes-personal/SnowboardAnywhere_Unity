// FEAT-450 (U-61): the TS rider at the fixed sim states in fixtures/rider-states.json, shot the way the Unity tool
// (unity/Assets/Game/Rider/Editor/RiderStills.cs) shoots them, so the two can be judged side by side. It drives the
// TS RiderView directly (restart, then 60 updates of 1/60 s, no sim step), draws only the rider on a plain backdrop and
// writes ts-<state>-<toe|heel>.png and .jpg. The crash states (FEAT-451) step a fresh sim rider on a plane instead. Read-only on the TS checkout: it serves its built game/dist (run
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

for (const s of states.filter((s) => !s.skate)) { // the skating ones are Unity's own
  const shots = await page.evaluate((s) => {
    const sim = window.__sim, r = sim.rider, rv = sim.riderView, scene = sim.scene, renderer = sim.renderer;
    rv.absorb.update = () => {}; rv.absorb.reset(); // no mogul absorb: the Unity view has none yet
    let rr = r, lookY = 0.9, ragdoll = null, slope = null, note = '';
    const random = Math.random;
    if (s.crash) {
      // FEAT-451: a fresh rider on an exact plane rides down, crashes and runs `frames` frames of sim and view, with
      // the ragdoll on the same plane and Math.random pinned from the crash on
      const tn = Math.tan(s.deg * Math.PI / 180), k = 1 / Math.hypot(tn, 1);
      const P = { mask: null, coarseFallbacks: 0, mogulAmp: () => 0, groundHeight: (x, y) => -tn * y, groundNormal: (x, y, o = [0, 0, 1]) => { o[0] = 0; o[1] = tn * k; o[2] = k; return o; } };
      const input = { steer: 0, tuck: false, brake: false, jumpHeld: false, jumpReleased: false, grab: false };
      rr = new r.constructor(P, null);
      rr.fallLine = 1; rr.surface.groomed = 1;
      rr.reset(0, 0, 0);
      rr.vy = rr.speed = s.speed; rr.vz = -tn * s.speed;
      ragdoll = rv.ragdoll; rv.ragdoll = new ragdoll.constructor(P, null);
      rv.restart();
      for (let i = 0; i < 30; i++) { rr.update(1 / 60, input); rv.update(rr, 1 / 60, false, false, false); }
      Math.random = () => s.tumble;
      rr.crash(1.3);
      for (let i = 0; i < s.frames; i++) { rr.update(1 / 60, input); rv.update(rr, 1 / 60, false, false, false); }
      lookY = 0.5;
      note = `sim at y ${rr.y.toFixed(2)} m, speed ${rr.speed.toFixed(2)} m/s, crashed ${rr.crashed > 0}, ragdoll ${rv.ragdoll.active}, recover ${rv.recoverT.toFixed(2)} s`;
      // the snow: 40 m across, 160 m down the fall line, centred 60 m north of the start (as RiderStills.cs draws it)
      let mesh = null;
      rv.group.traverse((o) => { if (!mesh && o.isMesh) mesh = o; });
      const geo = new mesh.geometry.constructor(), c = Math.cos(s.deg * Math.PI / 180), v = [];
      for (const n of [60 - 80 * c, 60 + 80 * c]) for (const x of [-20, 20]) v.push(x, -tn * n, -n);
      geo.setAttribute('position', new mesh.geometry.attributes.position.constructor(new Float32Array(v), 3));
      geo.setIndex([0, 2, 1, 1, 2, 3]);
      geo.computeVertexNormals();
      const mat = new mesh.material.constructor({ color: 0xffffff, side: 2 });
      slope = new mesh.constructor(geo, mat);
    } else {
      r.reset(0, 0, 0);
      r.goofy = !!s.goofy; r.switch = !!s.switch; r.onGround = true;
      r.normal[0] = 0; r.normal[1] = 0; r.normal[2] = 1;
      r.snow.depth = 0; // no set-down into powder
      r.vx = 0; r.vy = r.speed = s.speed; r.edge = r.edgeTarget = s.edge ?? 0; r.lateralG = s.lateralG ?? 0; r.turnRate = s.turnRate ?? 0;
      r.hardCarve = s.hardCarve ?? 0; r.jumpCharge = s.jumpCharge ?? 0; r.lean = r.leanTarget = s.lean ?? 0; r.squat = s.squat ?? 0;
      r.pressing = !!s.pressing; r.pressBalance = s.pressBalance ?? 0; r.pressDir = s.pressing ? Math.sign(s.lean) : 0;
      rv.restart();
      for (let i = 0; i < 60; i++) {
        if (i === s.flipAt) r.switch = !r.switch; // the ease after a 180
        if (i === s.popAt) r.onGround = false; // the pop
        rv.update(r, 1 / 60, !!s.tuck, false, false);
      }
    }
    // only the rider: hide everything that is not on its path from the scene (lights stay)
    const hidden = [];
    for (let o = rv.group; o.parent; o = o.parent) for (const c of o.parent.children) if (c !== o && !c.isLight && c.visible) { c.visible = false; hidden.push(c); }
    if (slope) scene.add(slope);
    const bg = scene.background, fog = scene.fog;
    scene.background = null; scene.fog = null;
    renderer.setClearColor(0xd9e0eb, 1);
    const cam = sim.cam.camera.clone();
    cam.fov = 70; cam.near = 0.05; cam.aspect = renderer.domElement.width / renderer.domElement.height; cam.updateProjectionMatrix();
    const g = rv.group.position, out = [];
    for (const [side, label] of [[1, 'toe'], [-1, 'heel']]) {
      // tools/rider.mjs's side view at heading 0: right is +x, ahead is -z (three.js)
      // the rig's own toe or heel side: drawn turned round (switch or goofy) that is the heading's other side
      cam.position.set(g.x + side * rv.fl * 3.2, rr.z + 1.2, g.z - 0.8);
      cam.lookAt(g.x, rr.z + lookY, g.z);
      renderer.render(scene, cam);
      out.push({ label, png: renderer.domElement.toDataURL('image/png'), jpg: renderer.domElement.toDataURL('image/jpeg', 0.9) });
    }
    for (const c of hidden) c.visible = true;
    scene.background = bg; scene.fog = fog;
    if (slope) { scene.remove(slope); slope.geometry.dispose(); slope.material.dispose(); }
    Math.random = random;
    if (ragdoll) {
      // restart() leaves the board where the ragdoll hung it from the foot, so put it back under the bindings first
      for (const c of rv.rig.carriers) c.rest.decompose(c.obj.position, c.obj.quaternion, c.obj.scale);
      rv.ragdoll.stop(); rv.ragdoll = ragdoll; rv.restart();
    }
    return { out, gap: rv.footGap, lean: rv.leanAngle, flex: rv.flex, tip: rv.tipF.x, note };
  }, s);
  for (const o of shots.out) for (const ext of ['png', 'jpg']) fs.writeFileSync(path.join(outDir, `ts-${s.name}-${o.label}.${ext}`), Buffer.from(o[ext].split(',')[1], 'base64'));
  if (shots.note) console.log(`${s.name}: ${shots.note}`);
  else console.log(`${s.name}: foot gap ${shots.gap.toFixed(4)} m, lean ${shots.lean.toFixed(3)} rad, flex ${shots.flex.toFixed(3)}, tip ${shots.tip.toFixed(3)} rad`);
}
await browser.close();
server.close();
