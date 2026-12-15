// The machine's Unity slots: at most SBA_UNITY_SLOTS (default 2) batchmode Unity runs at once across every checkout and
// session. More slow each other several times over: 5 at once on 12 threads ran the same 227 EditMode tests in 465 s,
// not 20 s. Each slot is a lock folder in the main checkout's office/ (gitignored); mkdir is atomic, so the first
// process to make one owns it. tools/unity_tests.mjs takes a slot for its whole run.

import fs from 'node:fs';
import path from 'node:path';

const UNITY_LOCK_WAIT_MS = 90 * 60 * 1000; // a cold worktree's first Unity import can take most of an hour
const UNITY_LOCK_EMPTY_MS = 60 * 1000;

function sleep(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

const readOwner = (lockDir) => {
  try {
    return Number(fs.readFileSync(path.join(lockDir, 'pid'), 'utf8')) || undefined;
  } catch {
    return undefined;
  }
};
const isAlive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === 'EPERM';
  }
};

// A lock is stale only when its owner process is gone, so a long Unity run is never taken over. A folder with no pid
// file yet is a lock being made, unless it is older than a minute (its owner died between mkdir and the write).
function staleOwner(lockDir) {
  const owner = readOwner(lockDir);
  if (owner !== undefined) return isAlive(owner) ? undefined : owner;
  const made = fs.statSync(lockDir, { throwIfNoEntry: false })?.mtimeMs ?? Date.now();
  return Date.now() - made > UNITY_LOCK_EMPTY_MS ? 0 : undefined;
}

// Moves a stale lock aside by an atomic rename, so only one session can move a given folder. If what got moved is not
// the dead owner's (another session took over first and made a fresh lock), it goes back.
function takeOver(lockDir, dead) {
  const aside = `${lockDir}.stale-${process.pid}-${Date.now()}`;
  try {
    fs.renameSync(lockDir, aside);
  } catch {
    return; // another session moved it first
  }
  const moved = readOwner(aside);
  if (moved !== undefined && moved !== dead && isAlive(moved)) {
    try {
      fs.renameSync(aside, lockDir);
      return;
    } catch {
      // lockDir was made again meanwhile; the live owner's run goes on, its release finds no lock
    }
  }
  fs.rmSync(aside, { recursive: true, force: true });
}

/** Takes lockDir if it is free or its owner is gone; false while a live process holds it. */
function tryLock(lockDir) {
  for (;;) {
    try {
      fs.mkdirSync(lockDir);
      fs.writeFileSync(path.join(lockDir, 'pid'), String(process.pid));
      return true;
    } catch (e) {
      if (e.code !== 'EEXIST') throw e;
      const dead = staleOwner(lockDir);
      if (dead === undefined) return false;
      takeOver(lockDir, dead);
    }
  }
}

function release(lockDir) {
  if (readOwner(lockDir) === process.pid) fs.rmSync(lockDir, { recursive: true, force: true });
}

/**
 * Runs fn holding one of the machine's Unity slots (`<officeDir>/unity-slot-<k>.lock`), waiting up to waitMs for one;
 * onWait is told once, with the pids that hold them. Gives { status: 1 } with the holders when the wait runs out. A
 * process killed mid-run leaves its slot, and the next run takes it over.
 */
export function withUnitySlot(officeDir, fn, { onWait = () => {}, slots = Number(process.env.SBA_UNITY_SLOTS) || 2,
  waitMs = UNITY_LOCK_WAIT_MS, pollMs = 5_000 } = {}) {
  fs.mkdirSync(officeDir, { recursive: true });
  const dirs = Array.from({ length: Math.max(1, slots) }, (_, k) => path.join(officeDir, `unity-slot-${k}.lock`));
  const start = Date.now();
  let held;
  for (let told = false; !(held = dirs.find(tryLock)); told = true) {
    if (!told) onWait(dirs.map(readOwner));
    if (Date.now() - start >= waitMs) {
      return { status: 1, stdout: '', stderr: `every Unity slot still held, by pids ${dirs.map(readOwner).join(', ')}` };
    }
    sleep(pollMs);
  }
  try {
    return fn();
  } finally {
    release(held);
  }
}
