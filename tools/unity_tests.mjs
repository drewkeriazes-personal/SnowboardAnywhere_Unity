#!/usr/bin/env node
// FEAT-464 (U-90): run every Unity test assembly in batchmode on this PC and print one summary.
//
//   node tools/unity_tests.mjs [--platform EditMode|PlayMode] [--assembly <name>[,<name>...]]
//
// --assembly runs only those test assemblies (exact asmdef names; while building a card, run your area's and keep the full
// run for the PR's final commit). A run waits for one of the machine's Unity slots (tools/unity_lock.mjs, SBA_UNITY_SLOTS).
//
// Finds the test assemblies itself (every .asmdef under unity/Assets and unity/Packages that references
// UnityEngine.TestRunner): one whose includePlatforms is just Editor is EditMode, any other is PlayMode. Then, per
// platform that has one, runs the Editor of unity/ProjectSettings/ProjectVersion.txt (or UNITY_EDITOR) with
// -batchmode -runTests -testPlatform <p> -assemblyNames <those> and graphics on (some tests build textures), reads the
// NUnit XML and prints per-assembly counts and each failure. Results and logs go to unity/Logs/TestResults/.
// Exit 1 when a test fails, an assembly has no results, or Unity fails (compile error, project open in the Editor).
// Packs come from SBA_PACKS, else packs/ beside the checkout's folder, as the tests read them.
// Needs an active Unity license (`unity license status`). No dependencies; Node 18+.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { withUnitySlot } from './unity_lock.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const project = path.join(repo, 'unity');
const outDir = path.join(project, 'Logs', 'TestResults');

const args = process.argv.slice(2);
const i = args.indexOf('--platform');
const only = i >= 0 ? args[i + 1] : undefined;
const j = args.indexOf('--assembly');
const picked = j >= 0 ? (args[j + 1] ?? '').split(',').map(s => s.trim()).filter(Boolean) : null;
if (args.includes('-h') || args.includes('--help') || (only && !['EditMode', 'PlayMode'].includes(only)) || (picked && !picked.length)) {
  console.error('usage: node tools/unity_tests.mjs [--platform EditMode|PlayMode] [--assembly <name>[,<name>...]]');
  process.exit(2);
}

function asmdefs(dir) {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap(e => {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) return asmdefs(p);
    return e.name.endsWith('.asmdef') ? [p] : [];
  });
}

const platforms = { EditMode: [], PlayMode: [] };
for (const file of [...asmdefs(path.join(project, 'Assets')), ...asmdefs(path.join(project, 'Packages'))]) {
  const a = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')); // Unity accepts a UTF-8 BOM (BUG-196)
  const isTest = (a.references ?? []).includes('UnityEngine.TestRunner') || (a.optionalUnityReferences ?? []).includes('TestAssemblies');
  if (!isTest) continue;
  const editor = a.includePlatforms?.length === 1 && a.includePlatforms[0] === 'Editor';
  platforms[editor ? 'EditMode' : 'PlayMode'].push(a.name);
}
if (picked) {
  const all = [...platforms.EditMode, ...platforms.PlayMode];
  const unknown = picked.filter(n => !all.includes(n));
  if (unknown.length) {
    console.error(`no test assembly named ${unknown.join(', ')}; the test assemblies are:\n  ${all.sort().join('\n  ')}`);
    process.exit(2);
  }
  for (const k of Object.keys(platforms)) platforms[k] = platforms[k].filter(n => picked.includes(n));
  if (only && !platforms[only].length) {
    console.error(`none of ${picked.join(', ')} is a ${only} assembly`);
    process.exit(2);
  }
}


function editorPath() {
  if (process.env.UNITY_EDITOR) return process.env.UNITY_EDITOR;
  const version = fs.readFileSync(path.join(project, 'ProjectSettings', 'ProjectVersion.txt'), 'utf8').match(/m_EditorVersion: (\S+)/)[1];
  return process.platform === 'darwin'
    ? `/Applications/Unity/Hub/Editor/${version}/Unity.app/Contents/MacOS/Unity`
    : `C:\\Program Files\\Unity\\Hub\\Editor\\${version}\\Editor\\Unity.exe`;
}

const attr = (tag, name) => tag.match(new RegExp(`\\b${name}="([^"]*)"`))?.[1] ?? '';
const decode = s => s.replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');

function run(platform, names) {
  const results = path.join(outDir, `${platform}.xml`);
  const log = path.join(outDir, `${platform}.log`);
  fs.rmSync(results, { force: true });
  const cli = ['-batchmode', '-projectPath', project, '-runTests', '-testPlatform', platform,
    '-assemblyNames', names.join(';'), '-testResults', results, '-logFile', log];
  console.log(`\n${platform}: ${names.join(', ')}`);
  const t0 = Date.now();
  const r = spawnSync(editorPath(), cli, { stdio: 'inherit' });
  const secs = Math.round((Date.now() - t0) / 1000);
  if (r.error) { console.log(`  could not start Unity: ${r.error.message}`); return false; }
  if (!fs.existsSync(results)) {
    console.log(`  no results (Unity exit ${r.status}, ${secs}s); end of ${log}:`);
    const lines = fs.existsSync(log) ? fs.readFileSync(log, 'utf8').trimEnd().split(/\r?\n/) : [];
    for (const l of lines.slice(-30)) console.log(`    ${l}`);
    return false;
  }
  const xml = fs.readFileSync(results, 'utf8');
  const runTag = xml.match(/<test-run\b[^>]*>/)?.[0] ?? '';
  const n = k => Number(attr(runTag, k)) || 0;
  console.log(`  ${n('total')} tests: ${n('passed')} passed, ${n('failed')} failed, ${n('skipped') + n('inconclusive')} skipped (Unity exit ${r.status}, ${secs}s)`);
  let ok = r.status === 0 && n('failed') === 0;
  const seen = new Map([...xml.matchAll(/<test-suite\b[^>]*type="Assembly"[^>]*>/g)].map(([t]) => [attr(t, 'name').replace(/\.dll$/, ''), t]));
  for (const name of names) {
    const t = seen.get(name);
    if (!t) { console.log(`  ${name}: no results`); ok = false; continue; }
    console.log(`  ${name}: ${attr(t, 'passed')}/${attr(t, 'total')} passed${Number(attr(t, 'skipped')) ? `, ${attr(t, 'skipped')} skipped` : ''}`);
  }
  for (const m of xml.matchAll(/<test-case\b[^>]*result="Failed"[^>]*>([\s\S]*?)<\/test-case>/g)) {
    const message = m[1].match(/<message><!\[CDATA\[([\s\S]*?)\]\]><\/message>/)?.[1] ?? '';
    console.log(`  FAILED ${decode(attr(m[0], 'fullname'))}\n    ${message.trim().split(/\r?\n/).join('\n    ')}`);
  }
  return ok;
}

fs.mkdirSync(outDir, { recursive: true });
console.log(`Unity tests in ${project}, packs: ${process.env.SBA_PACKS || '(SBA_PACKS unset: packs/ beside the checkout)'}`);
const common = spawnSync('git', ['-C', repo, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' });
const office = path.join(path.dirname(common.stdout.trim()), 'office');
const waiting = pids => console.log(`waiting for a Unity slot (SBA_UNITY_SLOTS), held by pids ${pids.join(', ')}`);
const result = withUnitySlot(office, () => {
  let pass = true;
  for (const [platform, names] of Object.entries(platforms)) {
    if (only && platform !== only) continue;
    if (names.length === 0) { console.log(`\n${platform}: no test assemblies`); continue; }
    pass = run(platform, names) && pass;
  }
  return { status: pass ? 0 : 1 };
}, { onWait: waiting });
if (result.stderr) console.log(result.stderr);
console.log(result.status === 0 ? '\nUnity tests passed' : '\nUnity tests FAILED');
process.exit(result.status);
