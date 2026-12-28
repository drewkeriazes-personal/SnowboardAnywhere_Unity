"""
Cuts the ride's stand-in recordings (unity/Assets/Game/Audio/Resources/RideSounds) from their CC0 sources.

    python make_takes.py <folder of sources> <RideSounds folder> [a|b|c, which ice]

The folder of sources holds, as downloaded: 667729.mp3 and 612663.mp3 to 612665.mp3 (Nox_Sound), 567839.mp3 (Lydmakeren) and
593623.mp3 (Rehanjo), all freesound.org previews, and 0595.ogg (bigsoundbank.com). Links and licences:
tools/release/asset-credits.json. A file of a real board dropped in a slot's folder replaces what is cut here; delete the
stand-ins beside it.
"""
import pathlib
import subprocess
import sys

import numpy as np

RATE = 48000
RIDE, SKI, WIND, BLADE = "667729.mp3", "567839.mp3", "0595.ogg", "593623.mp3"

# slot: (source, start s, length s), by what the numbers say is in the recording at that moment (level, brightness, evenness)
STEADY = {
    "powder": [(RIDE, 216.0, 7.0), (RIDE, 229.0, 7.0)],  # the quietest, evenest riding
    "powder-push": [(RIDE, 29.5, 3.5), (RIDE, 55.0, 3.0), (RIDE, 250.5, 3.5)],  # loud and dull: snow being moved
    "groomed": [("612663.mp3", 0.5, 6.0), ("612664.mp3", 3.5, 6.0), ("612665.mp3", 0.5, 6.0)],
    "carve": [(SKI, 104.0, 4.0), (SKI, 124.0, 4.0), (SKI, 92.0, 4.0)],  # long turns, the edge held
    "brake": [(RIDE, 144.8, 4.4), (RIDE, 104.3, 2.6), (RIDE, 269.0, 2.4)],  # the hard stops
    "wind": [(WIND, 24.0, 12.0)],
}
# ice is one scrape without a break: the evenest stretches of a ski's edge, and the loud middle of each stroke of a skate's blade
SCRAPES = [(165.5, 4.0), (111.7, 3.0), (135.5, 2.6)]
STROKES = [(0.34, 0.36), (2.17, 0.33), (3.27, 0.55), (4.78, 0.40), (6.06, 0.33)]
# a landing each: the low knock of the board coming down, with what the snow does after it
HITS = {
    "land-powder": [(RIDE, 3.48, 0.6), (RIDE, 97.98, 0.6), (RIDE, 202.03, 0.6), (RIDE, 58.15, 0.6)],
    "land-groomed": [(RIDE, 52.77, 0.5), (RIDE, 17.87, 0.55), (RIDE, 104.17, 0.5), (RIDE, 269.13, 0.5)],
    "land-ice": [(RIDE, 50.34, 0.35), (RIDE, 53.61, 0.35), (RIDE, 274.43, 0.35), (RIDE, 37.40, 0.35)],
}


def cut(source, start, length, out, filters, rate=RATE):
    out.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(start), "-t", str(length), "-i", str(source), "-ac", "1", "-ar", str(rate),
                    "-map_metadata", "-1", "-af", filters, "-c:a", "libvorbis", "-q:a", "6", str(out)], check=True)


def read(source, start, length):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-ss", str(start), "-t", str(length), "-i", str(source), "-ac", "1", "-ar", str(RATE),
                          "-af", "highpass=f=300", "-f", "f32le", "-"], check=True, capture_output=True).stdout
    return np.frombuffer(raw, np.float32).astype(float)


def even(x):
    """the same sound at one level all along, as heard over 40 ms"""
    n = RATE // 25
    level = np.sqrt(np.convolve(x * x, np.hanning(n) / np.hanning(n).sum(), "same"))
    return 0.1 * x / np.maximum(level, 0.05 * level.max())


def joined(parts, seconds=0.06):
    """the parts as one sound, each faded into the next at equal power"""
    n = int(seconds * RATE)
    up = np.sin(np.linspace(0, np.pi / 2, n))
    out = parts[0]
    for part in parts[1:]:
        out = np.concatenate([out[:-n], out[-n:] * up[::-1] + part[:n] * up, part[n:]])
    return out


def write(x, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-c:a", "libvorbis", "-q:a", "6",
                    str(path)], input=(x * 0.5 / np.abs(x).max()).astype(np.float32).tobytes(), check=True)


def ice(sources, version):
    """a: the ski's dry rasp. b: the skate's blade, hollow and lower. c: the rasp over the blade's body."""
    rasps = [even(read(sources / SKI, *cut)) for cut in SCRAPES]
    strokes = [even(read(sources / BLADE, *cut)) for cut in STROKES]
    # each from another stroke, so no two takes run through the strokes in step
    blades = [joined(strokes[n:] + strokes[:n]) for n in (0, 2, 3)]
    if version == "a":
        return rasps
    if version == "b":
        return blades
    return [rasp + 1.2 * np.resize(joined([blade] * 4), len(rasp)) for rasp, blade in zip(rasps, blades)]


def main(sources, out, version):
    for n, take in enumerate(ice(sources, version), 1):
        write(take, out / "ice" / f"ice-{n}.ogg")
    for slots, fades in ((STEADY, False), (HITS, True)):
        for slot, cuts in slots.items():
            for n, (source, start, length) in enumerate(cuts, 1):
                fade = f",afade=t=in:d=0.003,afade=t=out:st={length * 0.35}:d={length * 0.65}" if fades else ""
                cut(sources / source, start, length, out / slot / f"{slot}-{n}.ogg", f"highpass=f=30{fade}")


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), sys.argv[3] if len(sys.argv) > 3 else "c")
