// The rider's seven voice slots, and the sound work between a microphone and a take: shared by the page (index.html), the
// server (booth.mjs) and the tests. Plain functions on Float32Array samples, mono.

/** takes a slot wants: with one he says it only every other time, with two they alternate */
export const WANTED = 4;

/**
 * slot: its folder under RideSounds/voice (SoundTakes.cs VoiceFolders, same order); gap: s of quiet that ends a take, longer
 * where a take has quiet inside it; ride: the clip in docs/compare/unity/audio/ride to hear it over, and the s into it the
 * game would say it (RiderVoice.cs); on foot there is none, so he is heard alone
 */
export const SLOTS = [
  {
    slot: 'breath', ride: ['brake', 3.6], title: 'Breath', gap: 0.6,
    when: 'You stop after a long stretch of hard riding.',
    say: 'One breath out through the mouth, like letting go of a run.',
  },
  {
    slot: 'grunt-small', ride: ['landing-groomed-medium', 1.93], title: 'Small grunt', gap: 0.4,
    when: 'A firm landing you ride away from.',
    say: 'A short "hm" or "hup" from the chest, mouth nearly closed.',
  },
  {
    slot: 'grunt-big', ride: ['landing-groomed-big', 2.43], title: 'Big grunt', gap: 0.4,
    when: 'A heavy landing you ride away from.',
    say: 'A hard "HUH" as the air is pushed out of you.',
  },
  {
    slot: 'hard-breathing', title: 'Hard breathing', gap: 1.5,
    when: 'Hiking uphill on foot, out of breath.',
    say: 'Three or four quick breaths, in and out, as one take.',
  },
  {
    slot: 'whoa', ride: ['carve', 2], title: 'Whoa', gap: 0.5,
    when: 'You nearly go over and save it.',
    say: 'A quiet "whoa", to yourself, not to a friend.',
  },
  {
    slot: 'oof', ride: ['brake', 1], title: 'Oof', gap: 0.5,
    when: 'You fall.',
    say: 'An "oof" as you hit the snow.',
  },
  {
    slot: 'laugh', ride: ['landing-groomed-small', 2.4], title: 'Laugh', gap: 0.9,
    when: 'You land a big jump.',
    say: 'A short, surprised laugh.',
  },
];

const FRAME = 0.01; // s
const SHORTEST = 0.08; // s: anything less is a click
const BEFORE = 0.03, AFTER = 0.15; // s kept round a take

const CLIPPED = 0.95; // at the microphone's ceiling, less what the browser's resampling takes off a flattened peak
const FAINT = 0.02; // -34 dB: levelled up, so is the hiss
const CLEAR = 10; // 20 dB: how far a take stands over the room

const peakOf = (x) => x.reduce((p, v) => Math.max(p, Math.abs(v)), 0);

/** the level of each 10 ms */
function levels(x, rate) {
  const n = Math.round(FRAME * rate);
  const out = new Float32Array(Math.floor(x.length / n));
  for (let f = 0; f < out.length; f++) {
    let sum = 0;
    for (let i = f * n; i < (f + 1) * n; i++) sum += x[i] * x[i];
    out[f] = Math.sqrt(sum / n);
  }
  return out;
}

/** a second order high-pass: handling and room rumble go, the voice stays */
export function highpass(x, rate, hz = 80) {
  const w = 2 * Math.PI * hz / rate, a = Math.sin(w) / Math.SQRT2, c = Math.cos(w), a0 = 1 + a;
  const b0 = (1 + c) / 2 / a0, b1 = -(1 + c) / a0, a1 = -2 * c / a0, a2 = (1 - a) / a0;
  const y = new Float32Array(x.length);
  let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
  for (let i = 0; i < x.length; i++) {
    const v = b0 * x[i] + b1 * x1 + b0 * x2 - a1 * y1 - a2 * y2;
    x2 = x1; x1 = x[i]; y2 = y1; y1 = v;
    y[i] = v;
  }
  return y;
}

/** where each take is, [from, to) in samples: the parts well over the `room`'s level, a pause of `gap` s between them */
function findTakes(x, rate, gap, level, room) {
  const loud = peakOf(level);
  const over = Math.min(Math.max(room * 4, loud * 0.02), loud * 0.25); // a recording with hardly a pause has no room to measure
  const found = [];
  level.forEach((v, f) => {
    if (v <= over) return;
    const last = found.at(-1);
    if (last && (f - last[1]) * FRAME < gap) last[1] = f + 1;
    else found.push([f, f + 1]);
  });
  const at = (s) => Math.max(0, Math.min(x.length, Math.round(s * rate)));
  return found.filter(([a, b]) => (b - a) * FRAME >= SHORTEST).map(([a, b]) => [at(a * FRAME - BEFORE), at(b * FRAME + AFTER)]);
}

/** a take ready for the game: faded at both ends, its peak at 0.9 */
export function finish(x, rate) {
  const y = Float32Array.from(x), fadeIn = Math.round(0.005 * rate), fadeOut = Math.round(0.06 * rate);
  const peak = peakOf(y);
  for (let i = 0; i < y.length; i++) y[i] *= 0.9 / (peak || 1) * Math.min(1, i / fadeIn, (y.length - 1 - i) / fadeOut);
  return y;
}

/** a whole recording cut into takes, each with what is wrong with it ('' for nothing) */
export function cut(x, rate, gap) {
  const clean = highpass(x, rate), level = levels(clean, rate);
  const room = Float32Array.from(level).sort()[Math.floor(level.length * 0.1)] ?? 0;
  return findTakes(clean, rate, gap, level, room).map(([a, b]) => {
    const peak = peakOf(x.subarray(a, b)), loud = peakOf(levels(clean.subarray(a, b), rate));
    const wrong = peak >= CLIPPED ? 'too loud, it broke up: move back' : peak < FAINT ? 'very quiet: move closer'
      : loud < room * CLEAR ? 'the room is noisy behind it' : '';
    return { seconds: (b - a) / rate, wrong, samples: finish(clean.subarray(a, b), rate) };
  });
}

/** 16 bit mono WAV */
export function wav(x, rate) {
  const out = new DataView(new ArrayBuffer(44 + 2 * x.length));
  const text = (at, s) => [...s].forEach((c, i) => out.setUint8(at + i, c.charCodeAt(0)));
  text(0, 'RIFF'); out.setUint32(4, 36 + 2 * x.length, true); text(8, 'WAVEfmt ');
  out.setUint32(16, 16, true); out.setUint16(20, 1, true); out.setUint16(22, 1, true);
  out.setUint32(24, rate, true); out.setUint32(28, 2 * rate, true); out.setUint16(32, 2, true); out.setUint16(34, 16, true);
  text(36, 'data'); out.setUint32(40, 2 * x.length, true);
  x.forEach((v, i) => out.setInt16(44 + 2 * i, Math.round(Math.max(-1, Math.min(1, v)) * 32767), true));
  return out.buffer;
}
