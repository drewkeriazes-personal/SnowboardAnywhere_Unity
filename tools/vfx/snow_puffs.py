"""The snow spray's sprites: 16 puffs of snow from a noise volume, each with the light it lets through from six sides
(six-way lighting), and 16 tiles of loose grains.

    python tools/vfx/snow_puffs.py [out dir]      # default unity/Assets/Game/Vfx/Resources; needs numpy, scipy and Pillow

Two 512 px sheets of 4 x 4 tiles, read by SnowParticles.shader:
  SnowPuffsA.png  r light from the right, g from the left, b from above, a the puff's opacity
  SnowPuffsB.png  r light from below, g from the viewer's side, b from behind, a the grains' opacity
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

TILE, GRID, VOLUME, SEED = 128, 4, 96, 859
VIEW_DENSITY = 3.2   # optical depth across a solid volume, as the eye sees it
LIGHT_DENSITY = 2.6  # less for the light: snow scatters it on many times, so it reaches deeper than one path would
GRAINS = 60          # a tile


def noise(rng, octaves=5, base=3):
    """billowed fractal noise that tiles, stretched to 0..1, VOLUME cubed: round bumps with sharp creases, as snow dust has"""
    out, weight = np.zeros((VOLUME,) * 3), 0.0
    for o in range(octaves):
        n = base * 2 ** o
        fine = zoom(rng.random((n,) * 3), VOLUME / n, order=3, mode="grid-wrap", grid_mode=True)
        out += np.abs(2 * fine - 1) * 0.6 ** o
        weight += 0.6 ** o
    out /= weight
    return np.clip((out - np.percentile(out, 2)) / np.ptp(np.percentile(out, (2, 98))), 0, 1)


def puff(rng, billow):
    """density (z toward the viewer, y up, x right): soft lobes, torn into wisps by noise that bites deeper toward the skin"""
    axis = np.linspace(-1, 1, VOLUME)
    z, y, x = np.meshgrid(axis, axis, axis, indexing="ij")
    field = np.zeros_like(x)
    for _ in range(7):
        c = rng.normal(0, 0.3, 3)
        r = rng.uniform(0.36, 0.62)
        field = np.maximum(field, 1 - np.sqrt((x - c[0]) ** 2 + (y - c[1]) ** 2 + (z - c[2]) ** 2) / r)
    field = gaussian_filter(field, 4)
    torn = np.roll(billow, tuple(rng.integers(0, VOLUME, 3)), (0, 1, 2))
    edge = np.clip((1 - np.sqrt(x * x + y * y + z * z)) / 0.45, 0, 1)  # nothing reaches the tile's border
    return np.clip((field * 2.1 * edge - 1.25 * torn) * 1.5, 0, 1)


def through(density, axis, flip):
    """the share of light left at each voxel, coming in along `axis` from its high end (flip: the low one)"""
    d = density if flip else np.flip(density, axis)
    depth = (np.cumsum(d, axis) - 0.5 * d) * 2 / VOLUME * LIGHT_DENSITY
    t = np.exp(-depth)
    return t if flip else np.flip(t, axis)


def bake(rng, billow):
    d = puff(rng, billow)
    step = d * 2 / VOLUME * VIEW_DENSITY
    front = np.flip(np.cumsum(np.flip(step, 0), 0), 0) - 0.5 * step
    seen = np.exp(-front) * (1 - np.exp(-step))
    alpha = seen.sum(0)
    # each map spread past the puff's edge, so filtering and the mips never pull in the empty tile's black
    spread = lambda m: gaussian_filter(m, 6) / np.maximum(gaussian_filter(alpha, 6), 1e-6)
    lit = [(seen * through(d, a, f)).sum(0) for a, f in ((2, False), (2, True), (1, False), (1, True), (0, False), (0, True))]
    maps = [np.where(alpha > 0.03, m / np.maximum(alpha, 0.03), spread(m)) for m in lit]
    size = TILE / VOLUME
    # row 0 of the image is the top
    grow = lambda m: np.clip(zoom(np.flip(m, 0), size, order=1), 0, 1)
    return [grow(m) for m in maps], grow(alpha)


def grains(rng):
    """loose grains of mixed size, thinning toward the tile's edge"""
    y, x = np.mgrid[0:TILE, 0:TILE] + 0.5
    out = np.zeros((TILE, TILE))
    for _ in range(GRAINS):
        at = TILE / 2 + rng.normal(0, 0.2 * TILE, 2)
        if np.any(np.abs(at - TILE / 2) > TILE / 2 - 6):
            continue
        r = 0.7 + 1.8 * rng.random() ** 4
        out = np.maximum(out, np.clip(r + 0.7 - np.hypot(x - at[0], y - at[1]), 0, 1) * rng.uniform(0.6, 1))
    return out


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).parents[2] / "unity/Assets/Game/Vfx/Resources"
    rng = np.random.default_rng(SEED)
    a, b = np.zeros((TILE * GRID,) * 2 + (4,)), np.zeros((TILE * GRID,) * 2 + (4,))
    billow = noise(rng)
    for i in range(GRID * GRID):
        m, alpha = bake(rng, billow)
        at = np.s_[i // GRID * TILE:(i // GRID + 1) * TILE, i % GRID * TILE:(i % GRID + 1) * TILE]
        a[at] = np.stack([m[0], m[1], m[2], alpha], -1)
        b[at] = np.stack([m[3], m[4], m[5], grains(rng)], -1)
    for name, sheet in (("SnowPuffsA", a), ("SnowPuffsB", b)):
        Image.fromarray((sheet * 255 + 0.5).astype(np.uint8), "RGBA").save(out / f"{name}.png")


if __name__ == "__main__":
    main()
