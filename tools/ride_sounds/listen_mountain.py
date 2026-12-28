"""
Renders the birds, a lodge and the other riders as they are heard from the snow to MP3s for Drew's ears, and measures them.

    python listen_mountain.py <output folder>

Each clip is stereo, through the shipped code; -riding has the board on groomed snow at 12 m/s under it. Needs ffmpeg, numpy,
scipy and the .NET SDK.
"""
import pathlib
import sys

from listen_lifts import render, write

if __name__ == "__main__":
    write(render("mountain"), pathlib.Path(sys.argv[1]))
