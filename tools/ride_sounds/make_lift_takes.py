"""
Cuts the lifts' stand-in recordings (unity/Assets/Game/Audio/Resources/WorldSounds) from their CC0 sources.

    python make_lift_takes.py <folder of sources> <WorldSounds folder>

The folder of sources holds 819799.mp3 (SoundsLikeYukon), 519459.mp3 (andriiperevodchyk) and 223829.mp3 (indieground), all
freesound.org previews. Links and licences: tools/release/asset-credits.json. A better recording dropped in a slot's folder
replaces what is cut here; delete the stand-ins beside it.
"""
import pathlib
import sys

from make_takes import cut

STATION, TOWER, CLANKS = "819799.mp3", "519459.mp3", "223829.mp3"

# slot: (source, start s, length s)
# one machine at one speed, where nobody talks and nothing knocks: the takes are read as one endless sound
MOTOR = [(STATION, 53.0, 6.0), (STATION, 73.8, 5.5), (STATION, 1.0, 5.0), (STATION, 27.5, 4.0)]
# a grip over the wheels of a tower (four stretches of one passing, none shared), and one knocking through another lift's
CLUNK = [(TOWER, 8.09, 0.70), (TOWER, 8.82, 0.58), (TOWER, 9.41, 0.60), (TOWER, 10.01, 0.75),
         (CLANKS, 3.16, 0.80), (CLANKS, 17.21, 0.55), (CLANKS, 28.54, 1.00)]


def main(sources, out):
    for n, (source, start, length) in enumerate(MOTOR, 1):
        cut(sources / source, start, length, out / "lift-motor" / f"lift-motor-{n}.ogg", "highpass=f=60")
    for n, (source, start, length) in enumerate(CLUNK, 1):
        fade = f"afade=t=in:d=0.003,afade=t=out:st={length * 0.6}:d={length * 0.4}"
        cut(sources / source, start, length, out / "lift-clunk" / f"lift-clunk-{n}.ogg", f"highpass=f={400 if source == CLANKS else 180},{fade}")


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]))
