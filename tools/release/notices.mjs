// THIRD-PARTY-NOTICES.txt for the release zips: every Unity package and vendored asset the player ships, with its
// licence and notices text. package.mjs calls it; on its own it prints the file for a Unity project (read only):
//   node tools/release/notices.mjs [unityProjectDir]
// Package sources come from Library/PackageCache, so Unity must have resolved the project on this machine.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const LICENCE_FILE = /^(licen[cs]e|copying|notice|ofl|third[ _-]?party[ _-]?notices)s?(\.(md|txt))?$/i;
// shipped files that are someone's work: each needs a licence file in its folder or above, or a credit in ASSET_CREDITS
const MEDIA = /\.(ttf|otf|dll|so|dylib|bundle|jpe?g|png|tga|psd|exr|hdr|wav|ogg|mp3|fbx|obj|blend)$/i;
const ASSET_CREDITS = JSON.parse(fs.readFileSync(path.join(HERE, 'asset-credits.json'), 'utf8'));
const HEADER = `SnowboardAnywhere: third-party notices

The game ships the third-party packages and assets below, each with its licence and notices as its authors provide them.
The Unity runtime (the engine, the built-in com.unity.modules.* packages and the Mono runtime the player carries) is
licensed under Unity's own terms and needs no entry here. Editor-only packages (no code or assets in the player) are
left out.
`;

export function thirdPartyNotices(project) {
  const sections = [...packageSections(project), ...assetSections(project), ...musicSections(project)];
  const rule = '='.repeat(100);
  const text = [HEADER, ...sections.map((s) => `${rule}\n${s.title}\n${rule}\n\n${s.body.trim()}\n`)].join('\n');
  return { text: text.replace(/\r?\n/g, '\r\n'), count: sections.length };
}

// The music is its own download (music.mjs) and carries its CREDITS.md; the game shows those credits, so they are here too
function musicSections(project) {
  const credits = path.join(project, '..', 'music', 'CREDITS.md');
  if (!fs.existsSync(credits)) return [];
  return [{ title: 'Music (the music bundle, downloaded separately: music/CREDITS.md)', body: fs.readFileSync(credits, 'utf8') }];
}

function packageSections(project) {
  const lock = JSON.parse(fs.readFileSync(path.join(project, 'Packages', 'packages-lock.json'), 'utf8')).dependencies;
  const cache = path.join(project, 'Library', 'PackageCache');
  if (!fs.existsSync(cache)) throw new Error(`no ${cache}: open the project in Unity once so it resolves the packages`);
  const cached = fs.readdirSync(cache);
  const out = [];
  for (const [name, pkg] of Object.entries(lock).sort(([a], [b]) => a.localeCompare(b))) {
    if (name.startsWith('com.unity.modules.') || name.startsWith('com.snowboardanywhere.')) continue;
    const dir = packageDir(cache, cached, name, pkg);
    if (!shipsInPlayer(dir)) continue;
    const manifest = JSON.parse(fs.readFileSync(path.join(dir, 'package.json'), 'utf8'));
    const files = licenceFiles(dir);
    let body = files.map((f) => `--- ${path.basename(f)} ---\n\n${fs.readFileSync(f, 'utf8').trim()}\n`).join('\n');
    if (!files.length) {
      if (!name.startsWith('com.unity.')) throw new Error(`${name} has no licence or notices file in ${dir}`);
      body = `Licence: ${manifest.license ?? 'Unity Companion License'} (the package carries no licence file).`;
    }
    out.push({ title: `${manifest.displayName ?? name} (${name} ${manifest.version})`, body });
  }
  return out;
}

function packageDir(cache, cached, name, pkg) {
  const dirs = cached.filter((d) => d.startsWith(`${name}@`)).map((d) => path.join(cache, d));
  const dir = dirs.find((d) => JSON.parse(fs.readFileSync(path.join(d, 'package.json'), 'utf8')).version === pkg.version);
  if (!dir) throw new Error(`${name} ${pkg.version} is not in ${cache}: open the project in Unity once so it resolves the packages`);
  return dir;
}

// A package is editor-only when it has code and all of it is: every asmdef Editor-only or test-only, every DLL enabled
// for the Editor alone (PluginImporter platformData). Anything unclear counts as shipped.
function shipsInPlayer(dir) {
  let code = false;
  for (const f of walk(dir)) {
    if (f.endsWith('.asmdef')) {
      code = true;
      const a = JSON.parse(fs.readFileSync(f, 'utf8'));
      const editor = a.includePlatforms?.length === 1 && a.includePlatforms[0] === 'Editor';
      if (!editor && !a.defineConstraints?.includes('UNITY_INCLUDE_TESTS')) return true;
    } else if (/\.dll$/i.test(f)) {
      code = true;
      const meta = fs.existsSync(`${f}.meta`) ? fs.readFileSync(`${f}.meta`, 'utf8') : 'enabled: 1';
      const enabled = [...meta.matchAll(/- first:\s*\n\s*'?([^:'\n]*)'?:[^\n]*\n\s*second:\s*\n\s*enabled: 1/g)];
      if (enabled.some((m) => m[1].trim() !== 'Editor')) return true;
    }
  }
  return !code;
}

function licenceFiles(dir) {
  return fs.readdirSync(dir).filter((f) => LICENCE_FILE.test(f)).sort().map((f) => path.join(dir, f));
}

// Vendored files under Assets: each licence file once, plus the credits for folders that carry none (CC0 textures)
export function assetSections(project) {
  const assets = path.join(project, 'Assets'), out = [], covered = new Set();
  for (const f of walk(assets)) {
    if (!MEDIA.test(f)) continue;
    let dir = path.dirname(f), rel;
    for (; dir.startsWith(assets); dir = path.dirname(dir)) {
      rel = path.relative(project, dir).replaceAll('\\', '/');
      if (licenceFiles(dir).length || ASSET_CREDITS[rel]) break;
    }
    if (!dir.startsWith(assets)) {
      throw new Error(`${f} has no licence file in its folder or above and no entry in tools/release/asset-credits.json`);
    }
    if (covered.has(rel)) continue;
    covered.add(rel);
    const files = licenceFiles(dir);
    out.push({ title: `${rel}/`, body: files.length
      ? files.map((l) => fs.readFileSync(l, 'utf8').trim()).join('\n\n')
      : ASSET_CREDITS[rel] });
  }
  return out;
}

// Unity skips hidden folders and names ending in ~, and so does the player
function* walk(dir) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (e.name.startsWith('.') || e.name.endsWith('~')) continue;
    const full = path.join(dir, e.name);
    if (e.isDirectory()) yield* walk(full);
    else yield full;
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const { text } = thirdPartyNotices(path.resolve(process.argv[2] ?? path.join(HERE, '..', '..', 'unity')));
  process.stdout.write(text);
}
