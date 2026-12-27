"""
Cuts the ride's stand-in recordings (unity/Assets/Game/Audio/Resources/RideSounds) from their CC0 sources.

    python make_takes.py <folder of sources> <RideSounds folder>

The folder of sources holds, as downloaded: 667729.mp3 and 612663.mp3 to 612665.mp3 (Nox_Sound), 567839.mp3 (Lydmakeren), all
freesound.org previews, and 0595.ogg (bigsoundbank.com). Links and licences: tools/release/asset-credits.json. A file of a
real board dropped in a slot's folder replaces what is cut here; delete the stand-ins beside it.
"""
import pathlib
import subprocess
import sys

RIDE, SKI, WIND = "667729.mp3", "567839.mp3", "0595.ogg"

# slot: (source, start s, length s), by what the numbers say is in the recording at that moment (level, brightness, evenness)
STEADY = {
    "powder": [(RIDE, 216.0, 7.0), (RIDE, 229.0, 7.0)],  # the quietest, evenest riding
    "powder-push": [(RIDE, 29.5, 3.5), (RIDE, 55.0, 3.0), (RIDE, 250.5, 3.5)],  # loud and dull: snow being moved
    "groomed": [("612663.mp3", 0.5, 6.0), ("612664.mp3", 3.5, 6.0), ("612665.mp3", 0.5, 6.0)],
    "carve": [(SKI, 104.0, 4.0), (SKI, 124.0, 4.0), (SKI, 92.0, 4.0)],  # long turns, the edge held
    "ice": [(SKI, 28.0, 4.0), (SKI, 36.0, 4.0), (SKI, 44.5, 3.5)],  # the brightest
    "brake": [(RIDE, 144.8, 4.4), (RIDE, 104.3, 2.6), (RIDE, 269.0, 2.4)],  # the hard stops
    "wind": [(WIND, 24.0, 12.0)],
}
# a landing each: the low knock of the board coming down, with what the snow does after it
HITS = {
    "land-powder": [(RIDE, 3.48, 0.6), (RIDE, 97.98, 0.6), (RIDE, 202.03, 0.6), (RIDE, 58.15, 0.6)],
    "land-groomed": [(RIDE, 52.77, 0.5), (RIDE, 17.87, 0.55), (RIDE, 104.17, 0.5), (RIDE, 269.13, 0.5)],
    "land-ice": [(RIDE, 50.34, 0.35), (RIDE, 53.61, 0.35), (RIDE, 274.43, 0.35), (RIDE, 37.40, 0.35)],
}


def cut(source, start, length, out, filters):
    out.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(start), "-t", str(length), "-i", str(source), "-ac", "1", "-ar", "48000",
                    "-map_metadata", "-1", "-af", filters, "-c:a", "libvorbis", "-q:a", "6", str(out)], check=True)


def main(sources, out):
    for slots, fades in ((STEADY, False), (HITS, True)):
        for slot, cuts in slots.items():
            for n, (source, start, length) in enumerate(cuts, 1):
                fade = f",afade=t=in:d=0.003,afade=t=out:st={length * 0.35}:d={length * 0.65}" if fades else ""
                cut(sources / source, start, length, out / slot / f"{slot}-{n}.ogg", f"highpass=f=30{fade}")


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]))
