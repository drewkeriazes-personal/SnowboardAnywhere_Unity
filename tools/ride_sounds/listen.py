"""
Renders the ride's sounds to MP3s for Drew's ears, and measures what sets each apart.

    python listen.py <output folder> [<RideSounds folder>]

Writes one labelled clip per sound (new and, as before-*, the browser game's), and a shuffled set, test-1.mp3 and on, with its
answers in answers.txt, for telling them apart with eyes closed. Needs ffmpeg, numpy and scipy.
"""
import pathlib
import random
import shutil
import subprocess
import sys
import tempfile

import numpy as np
from scipy import ndimage, signal

RATE = 48000
HERE = pathlib.Path(__file__).resolve().parent
TAKES = HERE.parents[1] / "unity/Assets/Game/Audio/Resources/RideSounds"
# the eyes-closed test: one clip a sound
TEST = ["powder-turns", "groomed-c-corduroy", "carve", "ice-turns", "brake", "landing-powder-big", "landing-groomed-big", "landing-ice-big"]


def db(x):
    return 20 * np.log10(max(x, 1e-7))


def envelope(x, hz=200):
    n = RATE // hz
    return np.sqrt((x[:len(x) // n * n].reshape(-1, n) ** 2).mean(1))


def measure(x):
    """level (dB, loudest 0.4 s), brightness (Hz), chatter (share of the level's swing at 10 to 45 Hz), fall (s to -12 dB)"""
    e = envelope(x)
    top = np.sqrt(np.convolve(e ** 2, np.ones(80) / 80, "valid").max())
    f, p = signal.welch(loudest(x), RATE, nperseg=4096)
    centre = (f * p).sum() / p.sum()
    sos = signal.butter(2, [10, 45], "band", fs=200, output="sos")
    chatter = signal.sosfilt(sos, e).std() / e.mean()
    peak = int(e.argmax())
    smooth = np.convolve(e, np.ones(4) / 4, "same")
    below = np.where(smooth[peak:] < smooth[peak] / 4)[0]
    fall = below[0] / 200 if len(below) else float("inf")
    return db(top), centre, chatter, fall, db(np.abs(x).max())


def scrape(x):
    """
    is it one scrape or a row of ticks, over 1 kHz: how far the level drops in its gaps (dB), ticks a second (5 dB over the level
    round them), and how far the level repeats itself at 2 to 20 Hz (1 a metronome; noise is about 0.1)
    """
    x = signal.sosfilt(signal.butter(2, 1000, "high", fs=RATE, output="sos"), x)[RATE // 10:]
    level = 20 * np.log10(envelope(x) + 1e-7)
    level = level[level > level.max() - 50]
    swing = level - ndimage.median_filter(level, 81)
    ticks = len(signal.find_peaks(swing, height=5, distance=3)[0]) / (len(level) / 200)
    n = len(swing)
    match = signal.correlate(swing, swing)[n - 1:] / (swing @ swing) * n / np.arange(n, 0, -1)
    beats = [k for k in signal.find_peaks(match[:102])[0] if k >= 10]
    return np.median(level) - np.percentile(level, 5), ticks, max(match[beats], default=0)


def loudest(x, seconds=0.5):
    n = int(seconds * RATE)
    at = int(np.convolve(envelope(x) ** 2, np.ones(int(seconds * 200)), "valid").argmax()) * RATE // 200
    return x[at:at + n]


def octaves(x):
    """a sound's loudest half second by ear: each octave's share of it, in dB, as a car speaker plays it (nothing under 120 Hz)"""
    f, p = signal.welch(loudest(x), RATE, nperseg=4096)
    bands = [p[(f >= lo) & (f < 2 * lo)].sum() for lo in (125, 250, 500, 1000, 2000, 4000, 8000)]
    return 10 * np.log10(np.array(bands) / sum(bands) + 1e-6)


def repeat(x):
    """how well a second of it matches the same sound 2 s later, 1 for a loop"""
    a, b = x[RATE // 2:RATE * 3 // 2], x[RATE * 5 // 2:RATE * 7 // 2]
    return abs((a * b).sum()) / np.sqrt((a * a).sum() * (b * b).sum())


def save(x, path):
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                    "-c:a", "libmp3lame", "-q:a", "2", str(path)],
                   input=x.astype(np.float32).tobytes(), check=True)


def render(takes):
    """every clip, by name; old-* are the browser game's"""
    with tempfile.TemporaryDirectory() as tmp:
        tmp = pathlib.Path(tmp)
        clunk = TAKES.parent / "WorldSounds/lift-clunk"  # your own chair over a tower
        found = [(ogg, "RideSounds" / ogg.relative_to(takes)) for ogg in takes.rglob("*.*")]
        for ogg, name in found + [(ogg, ogg.relative_to(TAKES.parent)) for ogg in clunk.iterdir()]:
            if ogg.suffix not in (".ogg", ".wav", ".mp3", ".aif", ".aiff"):
                continue
            raw = tmp / "takes" / name.with_suffix(".f32")
            raw.parent.mkdir(parents=True, exist_ok=True)
            subprocess.run(["ffmpeg", "-v", "error", "-i", str(ogg), "-ac", "1", "-ar", str(RATE), "-f", "f32le", str(raw)],
                           check=True)
        subprocess.run(["dotnet", "run", "-v", "q", "--project", str(HERE / "render"), "--",
                        str(tmp / "takes"), str(tmp / "out")], check=True)
        return {p.stem: np.fromfile(p, np.float32) for p in sorted((tmp / "out").glob("*.f32"))}


def ices(takes, clips):
    """each ice to pick from, flat and then in turns: c is the one in the game, a and b wait in this folder"""
    found = {"ice-c": clips}
    for version in "ab":
        with tempfile.TemporaryDirectory() as tmp:
            other = pathlib.Path(shutil.copytree(takes, tmp, dirs_exist_ok=True))
            shutil.rmtree(other / "ice")
            shutil.copytree(HERE / "ice" / version, other / "ice")
            found[f"ice-{version}"] = render(other)
    return {k: np.concatenate([c["ice"], c["ice-turns"]]) for k, c in sorted(found.items())}


def main(out, takes):
    out.mkdir(parents=True, exist_ok=True)
    clips = render(takes)
    picks = ices(takes, clips)
    new = {k: v for k, v in clips.items() if not k.startswith("old-")}
    print(f"{'':24}  level dB  bright Hz  chatter  fall s   peak dB")
    for k, x in new.items():
        for name, y in ((k, x), ("  before", clips["old-" + k])):
            level, centre, chatter, fall, peak = measure(y)
            print(f"{name:24} {level:9.1f} {centre:10.0f} {chatter:8.2f} {fall:7.2f} {peak:9.1f}")
    print("\none scrape or ticks: gaps dB, ticks/s, beat")
    for k in ("ice", "ice-turns", "brake-ice", "chop"):
        print(f"{k:22} {'%6.1f %6.1f %6.2f' % scrape(new[k])}")
    for k, x in picks.items():
        print(f"{k:22} {'%6.1f %6.1f %6.2f' % scrape(x)}")
        save(x, out / f"{k}.mp3")
    print("\nshape apart on a car speaker (dB, mean over octaves): new, and before")
    for i, a in enumerate(TEST):
        for b in TEST[i + 1:]:
            gap = [np.abs(octaves(clips[p + a]) - octaves(clips[p + b])).mean() for p in ("", "old-")]
            print(f"{a:22} {b:22} {gap[0]:6.1f} {gap[1]:6.1f}")
    print("\nmatch with itself 2 s later: new, before")
    for k in ("powder", "groomed-c-corduroy", "ice"):
        print(f"{k:22} {repeat(new[k]):6.2f} {repeat(clips['old-' + k]):6.2f}")
    for k, x in new.items():
        save(x, out / f"{k}.mp3")
    for k in TEST + ["lift-chair"]:
        save(clips["old-" + k], out / f"before-{k}.mp3")
    order = random.Random(911).sample(TEST, len(TEST))
    for n, k in enumerate(order, 1):
        save(new[k], out / f"test-{n}.mp3")
    (out / "answers.txt").write_text("".join(f"test-{n}: {k}\n" for n, k in enumerate(order, 1)), newline="\n")


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 else TAKES)
