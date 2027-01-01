# The boards' art and shape

Draws every board in `unity/Assets/Game/Rider/Resources/Gear/`, in code (Python, numpy and Pillow): no photo, scan or
downloaded picture goes in, and every name, sticker and mark is invented.

```
python tools/gear_art/draw.py [Name ...]     # the pictures; about 2 minutes for all of them
python tools/gear_art/outline.py             # checks the shapes against the game's own list
blender --background --factory-startup --python tools/rider_model/build_gear.py -- --boards   # the meshes
```

| File | What |
| --- | --- |
| `outline.py` | Each board's length, widths and tips, its section and its mesh |
| `canvas.py` | A side to draw on in millimetres: colour, how much of the outfit's colour shows, gloss and relief; channels, inserts, stomp pads, wear, the base's structure |
| `boards.py`, `bases.py`, `stickers.py`, `dog.py`, `mini.py` | The designs |

A board is 2048 x 1024: 448 rows of top, 448 of base (320 mm across each), 96 of sidewall, 32 of steel. x runs from the nose
to the tail; the top is seen from above with a regular rider's toe edge up, the base from below with his heel edge up.

**A new board:** a row in `outline.py`'s `OUTLINES`, a function in `boards.py`, a `BoardArt` in `RiderLook.cs`, its sizes in
`BoardPlan.cs`, its main colour and type in `BoardShape.cs`, an option in `SettingsRows.BOARDS` and a place in `GearWall.Rack`; then the three commands.

The plain, teal and mini boards' lengths are estimates. `outline.py` says which of the other sizes are.
