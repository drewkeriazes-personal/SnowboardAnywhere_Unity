"""
Cuts the mountain's stand-in recordings (birds, the lodges, other riders; unity/Assets/Game/Audio/Resources/WorldSounds) from
their CC0 sources.

    python make_mountain_takes.py <folder of sources> <WorldSounds folder>

The folder of sources holds the freesound.org previews named below, each as <sound id>.mp3. Links and licences:
tools/release/asset-credits.json. A better recording dropped in a slot's folder replaces what is cut here; delete the stand-ins
beside it.
"""
import pathlib
import sys

from make_takes import cut

# slot: (sound id, start s, length s), one phrase of one bird each, the air after it left out
CALLS = {
    "chickadee": [(703254, 0.02, 1.33), (684158, 18.55, 1.75), (684158, 42.65, 1.85), (616954, 33.45, 1.15)],
    "jay": [(703255, 5.15, 1.85), (703255, 7.80, 1.20), (703255, 9.50, 1.95)],
    "raven": [(519591, 3.85, 1.45), (519591, 5.65, 1.25), (519591, 7.30, 1.50)],
}
# Hz: the wind and traffic a call was recorded over are all lower than the bird
UNDER = {"chickadee": 1800, "jay": 1000, "raven": 350}
STEADY = {
    # people outdoors with nobody near the microphone, then a ski village in the Alps
    "murmur": [(834339, 1.5, 8.0), (834339, 9.5, 8.0), (834339, 28.4, 8.0), (419315, 128.0, 10.0), (419315, 164.0, 10.0)],
    # skis and boards going past somebody standing on the run
    "rider-pass": [(680075, 14.8, 2.5), (680075, 20.2, 2.2), (720302, 28.8, 4.6), (720302, 64.1, 2.1)],
}
# a shout or a glass put down close by would stand out of a murmur heard from the run: brought down to the rest
EVEN = ",dynaudnorm=f=100:g=5:p=0.5:m=8,acompressor=threshold=0.12:ratio=6:attack=2:release=80,alimiter=limit=0.4:level=false"
# whole tunes, 32 bars each at 130 and at 126 beats a minute
TUNES = [(565665, 0.0, 59.077), (576081, 0.0, 60.952)]


def main(sources, out):
    def take(slot, n, source, start, length, filters, rate=48000):
        cut(sources / f"{source}.mp3", start, length, out / slot / f"{slot}-{n}.ogg", filters, rate)

    for slot, calls in CALLS.items():
        for n, (source, start, length) in enumerate(calls, 1):
            fade = f"afade=t=in:d=0.01,afade=t=out:st={length - 0.12:.3f}:d=0.12"
            take(slot, n, source, start, length, f"highpass=f={UNDER[slot]},highpass=f={UNDER[slot]},{fade}")
    for slot, stretches in STEADY.items():
        for n, (source, start, length) in enumerate(stretches, 1):
            take(slot, n, source, start, length, f"highpass=f=120{EVEN if slot == 'murmur' else ''}")
    for n, (source, start, length) in enumerate(TUNES, 1):  # heard from outside, where nothing over 8 kHz is left
        take("lodge-music", n, source, start, length, "highpass=f=50", 16000)


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]))
