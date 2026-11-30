// FEAT-449 (U-60): TS see-through trees on a scripted Vail ride, recorded for the Unity replay
// (unity/Assets/Game/Camera/Editor/SeeThroughStills.cs). treefadecheck's spot (a tall conifer with a clear 40 m line
// up the fall line above it) and moves: ridden down toward it at 8 m/s in the chase camera to 12 m short ("ahead"),
// past its crown with the trunk 2.5 m behind ("crown": the crown between the camera and the rider), straight at it to
// 3.5 m ("hit": about to be hit, solid), then in first person and the helmet cam ("fp", "helmet"). Every frame it records
// the rider (sim and render pose), the camera and the fade uniforms; at each shot ts-<shot>.png and ts-<shot>-off.png
// (the fade at 0 for that frame) and every LOD0 tree within 70 m with its fade, the GLSL of TS TreeFade.ts evaluated in
// JS on the frame's camera and uniforms. Read-only on the TS checkout: it serves a built dist (SHOT_DIST, or the
// checkout's game/dist) and the packs under SHOT_PACKS. Never --cpu.
//   set SHOT_PACKS=C:\Users\Drew\Projects\SA_Unity\packs
//   node tools/ts_seethrough.mjs <ts-checkout> <outDir> --gpu      (writes <outDir>/ts-seethrough.json and the stills)
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const args = process.argv.slice(2), pos = args.filter((a) => !a.startsWith('--'));
const ts = path.resolve(pos[0]);
const outDir = path.resolve(pos[1]);
fs.mkdirSync(outDir, { recursive: true });
const { launchBrowser } = await import(pathToFileURL(path.join(ts, 'game', 'tools', 'browser.mjs')).href);
const { DIST, PACKS } = await import(pathToFileURL(path.join(ts, 'game', 'tools', 'paths.mjs')).href);
console.log('dist', DIST, 'packs', PACKS);
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.webp': 'image/webp', '.bin': 'application/octet-stream', '.css': 'text/css' };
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
page.on('pageerror', (e) => errors.push(`pageerror: ${e.message}`));
await page.goto(`http://localhost:${server.address().port}/index.html?pack=vail&headless`);
await page.waitForFunction(() => window.__step, null, { timeout: 120000 });
page.setDefaultTimeout(600000);

// the recorder: every frame from here on, with the rider (sim and render pose), the camera and the fade uniforms after it
await page.evaluate(() => {
  const s = window.__sim, r = s.rider, u = s.treeFadeUniforms, c = s.cam.camera;
  const v3 = (v) => [v.x, v.y, v.z];
  const hv = new c.position.constructor(), B = () => s.riderView.rig.bones;
  const hands = () => [...v3(B().LeftHand.getWorldPosition(hv)), ...v3(B().RightHand.getWorldPosition(hv)), ...v3(B().Head.getWorldPosition(hv))];
  window.__rec = [];
  // the ground answers near the look-ahead ring (10 to 30 m out), so the Unity replay can ask TS's ground (-tsground)
  let gh = [];
  const ground = s.pack.groundHeight.bind(s.pack);
  s.pack.groundHeight = (x, y) => { const v = ground(x, y), d = Math.hypot(x - r.x, y - r.y); if (d > 9.9 && d < 30.1) gh.push(x, y, v); return v; };
  window.__recStep = (dt) => {
    const kBefore = u.uFadeK.value;
    gh = [];
    window.__step(1, dt);
    const sim = { x: r.x, y: r.y, z: r.z, vx: r.vx, vy: r.vy };
    r.applyRenderPose();
    const rp = { x: r.x, y: r.y, z: r.z, vx: r.vx, vy: r.vy, vz: r.vz, heading: r.heading, boardYaw: r.boardYaw, edge: r.edge, normal: [...r.normal], onGround: r.onGround, speed: r.speed, lateralG: r.lateralG, turnRate: r.turnRate, bury: s.riderView.bury, snowDepth: r.snow.depth, hands: hands() };
    r.restoreSimPose();
    c.updateMatrixWorld();
    window.__rec.push({
      dt, kBefore, gh, on: s.settings.seeThroughTrees !== false && !s.cam.firstPerson, mode: s.cam.mode, sim, rp,
      cam: { p: v3(c.position), q: [c.quaternion.x, c.quaternion.y, c.quaternion.z, c.quaternion.w], fov: c.fov, aspect: c.aspect, near: c.near, far: c.far },
      u: { rider: v3(u.uFadeRider.value), next: v3(u.uFadeNext.value), ahead: v3(u.uFadeAhead.value), aheadSlow: v3(u.uFadeAheadSlow.value), k: u.uFadeK.value },
    });
  };
});

async function settle() {
  for (let i = 0; i < 60; i++) {
    const ok = await page.evaluate(() => {
      const s = window.__sim, r = s.rider;
      s.pack.fine?.request(r.x - 400, r.y - 400, r.x + 400, r.y + 400); s.pack.mask?.request(r.x - 400, r.y - 400, r.x + 400, r.y + 400);
      for (let k = 0; k < 3; k++) window.__recStep(1 / 60);
      return s.veg.pending === 0 && !Number.isNaN(s.pack.fine?.sample(r.x, r.y) ?? 0);
    });
    if (ok) return;
    await page.waitForTimeout(300);
  }
}
await settle();

// treefadecheck's spot: a tall conifer on a 10 to 30 degree slope with a clear 40 m line up the fall line above it
const spot = await page.evaluate(() => {
  const s = window.__sim, r = s.rider, gh = (x, y) => s.pack.groundHeight(x, y);
  const trees = [];
  for (const c of s.veg.cells.values()) { const d = c.data; if (!d) continue; for (let i = 0; i < d.length; i += 6) trees.push([d[i], d[i + 1], d[i + 2], d[i + 3], d[i + 4], d[i + 5]]); }
  const near = trees.filter((t) => { const d = Math.hypot(t[0] - r.x, t[1] - r.y); return d > 300 && d < 1400 && t[5] === 0 && t[3] >= 10; });
  near.sort((a, b) => Math.hypot(a[0] - r.x, a[1] - r.y) - Math.hypot(b[0] - r.x, b[1] - r.y));
  for (const t of near.slice(0, 4000)) {
    const e = 4, gx = (gh(t[0] + e, t[1]) - gh(t[0] - e, t[1])) / (2 * e), gy = (gh(t[0], t[1] + e) - gh(t[0], t[1] - e)) / (2 * e);
    const g = Math.hypot(gx, gy); if (!(g > Math.tan(10 * Math.PI / 180) && g < Math.tan(30 * Math.PI / 180))) continue;
    const ux = -gx / g, uy = -gy / g;
    const clear = trees.every((o) => { if (o === t) return true; const px = o[0] - t[0], py = o[1] - t[1], along = -(px * ux + py * uy), side = Math.abs(px * uy - py * ux); return !(along > -3 && along < 42 && (side < 2.5 || Math.abs(side - 5) < 2)); });
    if (!clear) continue;
    return { tree: t, ux, uy, slopeDeg: Math.atan(g) * 180 / Math.PI };
  }
  return null;
});
console.log('spot', JSON.stringify(spot));
if (!spot) process.exit(1);

const ride = (speed, stopAt) => page.evaluate(([speed, sp, stopAt]) => {
  const s = window.__sim, r = s.rider, h = Math.atan2(sp.ux, sp.uy);
  for (let i = 0; i < 900 && (sp.tree[0] - r.x) * sp.ux + (sp.tree[1] - r.y) * sp.uy > stopAt; i++) { r.heading = h; r.vx = sp.ux * speed; r.vy = sp.uy * speed; r.edge = 0; window.__recStep(1 / 60); }
  const px = sp.tree[0] - r.x, py = sp.tree[1] - r.y;
  return { along: px * sp.ux + py * sp.uy, side: px * sp.uy - py * sp.ux, crashed: r.crashed };
}, [speed, spot, stopAt]);
const place = (back, side, mode) => page.evaluate(([back, side, mode, sp]) => {
  const s = window.__sim, r = s.rider, u = s.treeFadeUniforms;
  r.reset(sp.tree[0] - sp.ux * back + sp.uy * side, sp.tree[1] - sp.uy * back - sp.ux * side, Math.atan2(sp.ux, sp.uy));
  s.cam.mode = mode; s.cam.snapTo(r);
  // BUG-138's fresh lane: the fade off for a frame so the look-ahead snaps to the new line
  s.settings.seeThroughTrees = false; u.uFadeK.value = 0; window.__recStep(1e-6);
  s.settings.seeThroughTrees = true; u.uFadeK.value = mode === 'chase' ? 1 : 0;
}, [back, side, mode, spot]);

// the fade in TS's vertex shader (world/TreeFade.ts TREE_FADE_VERT), in JS on the frame's camera and uniforms
const fadesNow = () => page.evaluate((sp) => {
  const s = window.__sim, u = s.treeFadeUniforms, cam = s.cam.camera, V = cam.position.constructor;
  cam.updateMatrixWorld();
  const vm = cam.matrixWorldInverse.elements;
  const view = (p) => { const x = vm[0] * p[0] + vm[4] * p[1] + vm[8] * p[2] + vm[12], y = vm[1] * p[0] + vm[5] * p[1] + vm[9] * p[2] + vm[13], z = vm[2] * p[0] + vm[6] * p[1] + vm[10] * p[2] + vm[14]; const d = Math.max(-z, 0.05); return [x / d, y / d, -z]; };
  const cl = (x) => Math.min(1, Math.max(0, x));
  const ss = (a, b, x) => { const t = cl((x - a) / (b - a)); return t * t * (3 - 2 * t); };
  const segs = (p1, q1, p2, q2) => {
    const d1 = [q1[0] - p1[0], q1[1] - p1[1]], d2 = [q2[0] - p2[0], q2[1] - p2[1]], r = [p1[0] - p2[0], p1[1] - p2[1]];
    const dot = (a, b) => a[0] * b[0] + a[1] * b[1];
    const a = dot(d1, d1), e = dot(d2, d2), f = dot(d2, r); let sv = 0, t = 0;
    if (e < 1e-10) sv = a > 1e-10 ? cl(-dot(d1, r) / a) : 0;
    else if (a < 1e-10) t = cl(f / e);
    else { const c = dot(d1, r), b = dot(d1, d2), den = a * e - b * b; sv = den > 1e-12 ? cl((b * f - c * e) / den) : 0; t = (b * sv + f) / e; if (t < 0) { t = 0; sv = cl(-c / a); } else if (t > 1) { t = 1; sv = cl((b - c) / a); } }
    return [Math.hypot(p1[0] + d1[0] * sv - (p2[0] + d2[0] * t), p1[1] + d1[1] * sv - (p2[1] + d2[1] * t)), t];
  };
  const run = (tb, tt, crown, r, e) => { const [gap, t] = segs(tb, tt, r, e); const rd = r[2] + (e[2] - r[2]) * t, zt = Math.max(tb[2], 0.3); const gapM = gap * zt - crown - 0.75 * zt / rd; return (1 - ss(0, 0.75, gapM)) * (1 - ss(rd - 2, rd - 0.25, tb[2] - crown)); };
  const A = (v) => [v.x, v.y, v.z];
  const R = A(u.uFadeRider.value), N = A(u.uFadeNext.value), AH = A(u.uFadeAhead.value), AS = A(u.uFadeAheadSlow.value), K = u.uFadeK.value;
  const fade = (base, h, crown, localY) => {
    if (K <= 0) return 0;
    const tb = view(base), tt = view([base[0], base[1] + h, base[2]]);
    let f = 0;
    if (tb[2] + crown > 0.3) { const r = view(R), cw = crown * 0.8; f = Math.max(run(tb, tt, cw, r, view(AH)), run(tb, tt, cw, r, view(AS))); }
    const pn = [N[0] - R[0], N[2] - R[2]], bx = base[0] - R[0], bz = base[2] - R[2];
    const tn = cl((bx * pn[0] + bz * pn[1]) / Math.max(pn[0] * pn[0] + pn[1] * pn[1], 1e-4));
    const dk = Math.hypot(bx - pn[0] * tn, bz - pn[1] * tn);
    f *= ss(1, 3, dk);
    f *= 0.7 + 0.3 * ss(0.15, 0.4, localY);
    return f * K;
  };
  const out = [];
  const m = new cam.matrixWorld.constructor(), mm = new cam.matrixWorld.constructor();
  for (const mesh of s.veg.near[0].meshes) {
    if (!mesh || !mesh.visible) continue;
    mesh.updateMatrixWorld();
    for (let i = 0; i < mesh.count; i++) {
      mesh.getMatrixAt(i, m); mm.multiplyMatrices(mesh.matrixWorld, m);
      const e = mm.elements, base = [e[12], e[13], e[14]];
      if (Math.hypot(base[0] - R[0], base[2] - R[2]) > 70) continue;
      const crown = Math.hypot(e[0], e[1], e[2]), h = Math.hypot(e[4], e[5], e[6]);
      out.push({ base, h, crown, crownFade: fade(base, h, crown, 1), trunkFade: fade(base, h, crown, 0), spot: Math.hypot(base[0] - sp.tree[0], -base[2] - sp.tree[1]) < 0.05 });
    }
  }
  return { frame: window.__rec.length - 1, u: { rider: R, next: N, ahead: AH, aheadSlow: AS, k: K }, trees: out };
}, spot);

const shots = [];
async function shot(label) {
  // on: a frame with a near-zero step, then the canvas; off: the same with the fade strength at 0 for that frame
  const fades = await fadesNow();
  const res = await page.evaluate(() => {
    const s = window.__sim, u = s.treeFadeUniforms, now = performance.now, held = now.call(performance);
    performance.now = () => held; // hold the wind for the pair
    try {
      const k = u.uFadeK.value;
      window.__recStep(1e-6); const on = s.renderer.domElement.toDataURL('image/png'); const onFrame = window.__rec.length - 1;
      u.uFadeK.value = 0; window.__recStep(1e-6); const off = s.renderer.domElement.toDataURL('image/png'); const offFrame = window.__rec.length - 1;
      u.uFadeK.value = k; window.__recStep(1e-6);
      return { on, off, onFrame, offFrame };
    } finally { performance.now = now; }
  });
  fs.writeFileSync(path.join(outDir, `ts-${label}.png`), Buffer.from(res.on.split(',')[1], 'base64'));
  fs.writeFileSync(path.join(outDir, `ts-${label}-off.png`), Buffer.from(res.off.split(',')[1], 'base64'));
  const faded = fades.trees.filter((t) => t.crownFade > 0.01);
  const sp = fades.trees.find((t) => t.spot);
  console.log(`${label}: frame ${res.onFrame}, ${fades.trees.length} trees within 70 m, ${faded.length} faded; the spot tree ${sp ? sp.crownFade.toFixed(4) : 'not in LOD0'}`);
  shots.push({ label, onFrame: res.onFrame, offFrame: res.offFrame, fades });
}

// 1. 12 m short of the tree on the line, chase camera: the trees ahead turn see-through
await place(38, 0, 'chase'); await settle();
console.log('ahead', JSON.stringify(await ride(8, 12)));
await shot('ahead');
// 2. the crown between the camera and the rider (the trunk just passed, beside the line by 0.6 of its crown)
const sideM = Math.min(2, Math.max(0.6, 0.6 * spot.tree[4]));
await place(30, sideM, 'chase'); await settle();
console.log('crown', JSON.stringify(await ride(8, -2.5)));
await shot('crown');
// 3. right in the board's path, 3.5 m out: stays solid
await place(32, 0, 'chase'); await settle();
console.log('hit', JSON.stringify(await ride(8, 3.5)));
await shot('hit');
// 4. first person and the helmet cam on the line, 12 m short
for (const mode of ['fp', 'helmet']) {
  await place(38, 0, mode); await settle();
  console.log(mode, JSON.stringify(await ride(8, 12)));
  await shot(mode);
}

const rec = await page.evaluate(() => window.__rec);
fs.writeFileSync(path.join(outDir, 'ts-seethrough.json'), JSON.stringify({ spot, frames: rec, shots }));
console.log(`${rec.length} frames recorded; errors: ${errors.length ? errors.join(' | ') : 'none'}`);
await browser.close();
server.close();
