"""
Renders the lifts as they are heard from the snow to MP3s for Drew's ears, and measures them.

    python listen_lifts.py <output folder>

Each clip is stereo, through the shipped code; -riding has the board on groomed snow at 12 m/s under it. clunk-a is the tower with
only the wheels' roll, clunk-b with only the knocks: the game plays both. Needs ffmpeg, numpy, scipy and the .NET SDK.
"""
import pathlib
import re
import subprocess
import sys
import tempfile

import numpy as np

from listen import HERE, RATE, TAKES, db

ROLL = {"lift-clunk-1", "lift-clunk-2", "lift-clunk-3", "lift-clunk-4"}


def render(world, keeps=lambda take: True):
    """every clip of `world` (lifts, mountain), left and right, with the takes `keeps` keeps"""
    with tempfile.TemporaryDirectory() as tmp:
        tmp = pathlib.Path(tmp)
        for ogg in TAKES.parent.glob("*Sounds/*/*.ogg"):
            if not keeps(ogg.stem):
                continue
            raw = tmp / "takes" / ogg.relative_to(TAKES.parent).with_suffix(".f32")
            raw.parent.mkdir(parents=True, exist_ok=True)
            subprocess.run(["ffmpeg", "-v", "error", "-i", str(ogg), "-ac", "1", "-ar", str(RATE), "-f", "f32le", str(raw)], check=True)
        subprocess.run(["dotnet", "run", "-c", "Release", "-v", "q", "--project", str(HERE / "render"), "--",
                        str(tmp / "takes"), str(tmp / "out"), world], check=True)
        return {p.stem: np.fromfile(p, np.float32).reshape(-1, 2) for p in sorted((tmp / "out").glob("*.f32"))}


def lufs(path):
    out = subprocess.run(["ffmpeg", "-hide_banner", "-i", str(path), "-af", "ebur128", "-f", "null", "-"], capture_output=True, text=True).stderr
    return float(re.findall(r"I:\s+(-?[\d.]+) LUFS", out)[-1])


def write(clips, out):
    """an MP3 of each clip in `out`, and what it measures"""
    out.mkdir(parents=True, exist_ok=True)
    print(f"{'':26}   LUFS  peak dB   left and right (dB) every tenth of the clip")
    for name, x in clips.items():
        path = out / f"{name}.mp3"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "2", "-i", "-", "-c:a", "libmp3lame",
                        "-q:a", "2", str(path)], input=x.tobytes(), check=True)
        sides = " ".join("%.0f/%.0f" % tuple(db(np.sqrt((part[:, c] ** 2).mean())) for c in (0, 1)) for part in np.array_split(x, 10))
        print(f"{name:26} {lufs(path):6.1f} {db(np.abs(x).max()):8.1f}   {sides}")


def main(out):
    clips = render("lifts")
    clips["clunk-a-roll"] = render("lifts", lambda take: "clunk" not in take or take in ROLL)["lift-tower-stand"]
    clips["clunk-b-knock"] = render("lifts", lambda take: take not in ROLL)["lift-tower-stand"]
    write(clips, out)


if __name__ == "__main__":
    main(pathlib.Path(sys.argv[1]))
