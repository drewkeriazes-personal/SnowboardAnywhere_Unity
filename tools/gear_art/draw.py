"""
Draws the boards into unity/Assets/Game/Rider/Resources/Gear/ (README.md).

    python tools/gear_art/draw.py [Name ...]
"""
import os
import sys

from boards import BOARDS
from mini import mini

BOARDS = {**BOARDS, "Mini": mini}
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "unity", "Assets", "Game", "Rider", "Resources", "Gear")

for name in sys.argv[1:] or BOARDS:
    BOARDS[name]().save(OUT)
    print(name)
