// What the Windows zip carries for the game's self-update (unity/Assets/Game/Packs/SelfUpdate/WindowsInstall.cs): the
// helper that swaps a new version in once the game has quit, and the list of the release's own files, by which the
// update knows a player's file from one of ours.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';

const FOLDER = 'SnowboardAnywhere_Data/update';

export function buildHelper(root) {
  const project = path.join(root, 'dotnet', 'SnowboardAnywhere.Updater');
  execFileSync('dotnet', ['build', project, '-c', 'Release', '--nologo', '-v', 'quiet'], { stdio: 'inherit' });
  return fs.readFileSync(path.join(project, 'bin', 'Release', 'net462', 'updater.exe'));
}

/** The zip entries to add under `top`, given all its others. */
export function updateEntries(helper, top, entries) {
  const added = [{ name: `${top}/${FOLDER}/`, dir: true }, { name: `${top}/${FOLDER}/updater.exe`, data: helper }];
  const files = [...entries, ...added].filter((e) => !e.dir).map((e) => e.name.slice(top.length + 1));
  const list = [...files, `${FOLDER}/files.txt`].sort().join('\n') + '\n';
  return [...added, { name: `${top}/${FOLDER}/files.txt`, data: Buffer.from(list) }];
}
