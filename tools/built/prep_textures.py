"""Make the shared surface textures (wood, stone, stucco, steel) from CC0 photo sets on ambientCG.

    python -I tools/built/prep_textures.py <work folder outside the repo>

Each set is downloaded into its own folder under the work folder (kept, so a second run downloads nothing) and written to
unity/Assets/Game/World/Built/Resources/Built/, 1024 px and tileable:
  <name>_albedo.jpg  sRGB, its brightness evened out to a mean linear luminance of 0.35 and most of its own colour taken
                     out, so the mesh's vertex colour is the tint (the rock textures' method: game/tools/prep_textures.py)
  <name>_nrm.jpg     R, G = OpenGL normal x, y (z is rebuilt in the shader); B = roughness
wornpaint_albedo.png also has alpha: 1 is paint (tinted), 0 is the bare steel under it. Needs numpy, scipy and Pillow. The
files' .meta (written only when missing) says 2D and BC7: a .meta without textureShape imports as a cube map.
"""
import hashlib
import io
import os
import site
import sys
import urllib.request
import zipfile

sys.path.append(site.getusersitepackages())
import numpy as np  # noqa: E402
from PIL import Image  # noqa: E402
from scipy.ndimage import binary_dilation, find_objects, gaussian_filter, label  # noqa: E402

# name -> ambientCG set, share of its own colour kept, contrast kept, how much of its large blotches is evened out, quarter turns
SETS = {
    "siding": ("WoodSiding009", 0.12, 0.85, 0.6, 0),
    "timber": ("Wood049", 0.25, 0.9, 0.7, 0),
    "stucco": ("Plaster001", 0.2, 1.0, 0.3, 0),
    "stone": ("Bricks089", 0.35, 0.72, 0.6, 0),
    "shingle": ("WoodSiding013", 0.15, 0.85, 0.5, 0),
    "ribbed": ("CorrugatedSteel009", 0.1, 0.6, 0.8, 1),
    "enamel": ("Metal027", 0.0, 0.8, 0.5, 0),
    "galvanized": ("Metal055A", 0.2, 0.7, 0.2, 0),
    "concrete": ("Concrete034", 0.2, 0.9, 0.3, 0),
    "rubber": ("Rubber004", 0.0, 0.8, 0.5, 0),
    "wornpaint": ("PaintedMetal004", 0.0, 0.8, 0.5, 0),
}
MEAN = 0.35
SIZE = 1024
LUM = np.array([0.2126, 0.7152, 0.0722], np.float32)
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "unity", "Assets", "Game", "World", "Built", "Resources",
    "Built")

META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: {srgb}
  isReadable: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 2
    aniso: 8
    mipBias: 0
    wrapU: 0
    wrapV: 0
    wrapW: 0
  textureType: 0
  textureShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
  maxTextureSize: 1024
  textureFormat: 1
  textureCompression: 2
  compressionQuality: 50
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 1024
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 2
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
  - serializedVersion: 4
    buildTarget: Standalone
    maxTextureSize: 1024
    resizeAlgorithm: 0
    textureFormat: 25
    textureCompression: 2
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def fetch(asset, work):
    """{map name: image}, from the set's zip in a folder of its own"""
    folder = os.path.join(work, asset)
    path = os.path.join(folder, asset + ".zip")
    if not os.path.exists(path):
        os.makedirs(folder, exist_ok=True)
        req = urllib.request.Request(f"https://ambientcg.com/get?file={asset}_1K-JPG.zip",
                                     headers={"User-Agent": "SnowboardAnywhere-texture-prep/1.0"})
        with urllib.request.urlopen(req, timeout=120) as r:
            data = r.read()
        with open(path, "wb") as f:
            f.write(data)
    z = zipfile.ZipFile(path)
    maps = {}
    for n in z.namelist():
        key = os.path.splitext(n)[0].rsplit("_", 1)[-1]
        if n.endswith(".jpg"):
            maps[key] = Image.open(io.BytesIO(z.read(n)))
    return maps


def pixels(img, mode, turns):
    a = np.asarray(img.convert(mode).resize((SIZE, SIZE), Image.LANCZOS), np.float32) / 255
    return np.rot90(a, turns).copy()


def evened(lum, amount, where=None):
    """divide out the large blotches a tile would repeat, wrapping at the edges"""
    w = np.ones_like(lum) if where is None else where
    low = gaussian_filter(lum * w, SIZE / 7, mode="wrap") / np.maximum(gaussian_filter(w, SIZE / 7, mode="wrap"), 1e-3)
    return (np.average(lum, weights=w + 1e-6) / np.maximum(low, 1e-3)) ** amount


def scuffs(paint, longest=110, keep=26):
    """a park rail's paint: clean but for a few small chips, picked out of the set's many (the same ones every run)"""
    chipped = paint < 0.6
    spots, _ = label(binary_dilation(chipped, iterations=5))
    out = np.ones_like(paint)
    good = []
    for i, where in enumerate(find_objects(spots), 1):
        tall, wide = (w.stop - w.start for w in where)
        inside = (spots[where] == i) & chipped[where]
        # not the specks, not the big bald patches, and none cut by the tile's edge
        edge = any(w.start == 0 or w.stop == SIZE for w in where)
        if not edge and max(tall, wide) <= longest and inside.sum() > 90:
            good.append((where, inside))
    for k in np.random.default_rng(864).permutation(len(good))[:keep]:
        where, inside = good[k]
        out[where] = np.where(inside, paint[where], out[where])
    return out


def write_meta(path, is_srgb):
    if os.path.exists(path + ".meta"):
        return
    guid = hashlib.md5(("SnowboardAnywhere built " + os.path.basename(path)).encode()).hexdigest()
    with open(path + ".meta", "w", newline="\n") as f:
        f.write(META.format(guid=guid, srgb=int(is_srgb)))


def main():
    work = os.path.abspath(sys.argv[1])
    os.makedirs(OUT, exist_ok=True)
    for name, (asset, keep, contrast, even, turns) in SETS.items():
        maps = fetch(asset, work)
        col = linear(pixels(maps["Color"], "RGB", turns))
        if "AmbientOcclusion" in maps:
            col *= pixels(maps["AmbientOcclusion"], "L", turns)[..., None] ** 0.6
        paint = scuffs(1 - pixels(maps["Metalness"], "L", turns)) if name == "wornpaint" else None
        if paint is not None:  # the paint itself is plain: its long pale scratches read as a print
            col = np.where(paint[..., None] > 0.6, np.median(col, axis=(0, 1)) + 0.04 * (col - np.median(col, axis=(0, 1))), col)
        regions = [np.ones((SIZE, SIZE), np.float32)] if paint is None else [paint, 1 - paint]
        out = np.zeros_like(col)
        for r in regions:
            lum = col @ LUM
            c = lum[..., None] + (col - lum[..., None]) * keep
            c *= evened(lum, even, None if paint is None else r)[..., None]
            c *= MEAN / np.average(c @ LUM, weights=r + 1e-6)
            c = MEAN + (c - MEAN) * contrast
            out += c * r[..., None]
        rgb = (srgb(out) * 255 + 0.5).astype(np.uint8)
        albedo = os.path.join(OUT, name + ("_albedo.jpg" if paint is None else "_albedo.png"))
        if paint is None:
            Image.fromarray(rgb).save(albedo, quality=90, subsampling=0)
        else:
            Image.fromarray(np.dstack([rgb, (paint * 255 + 0.5).astype(np.uint8)])).save(albedo, optimize=True)
        n = pixels(maps["NormalGL"], "RGB", turns) * 2 - 1
        if turns % 4 == 1:  # the picture turned a quarter left: its normals turn with it
            n[..., 0], n[..., 1] = -n[..., 1].copy(), n[..., 0].copy()
        rough = pixels(maps["Roughness"], "L", turns)
        if paint is not None:
            n[..., :2] *= 1 - 0.9 * paint[..., None]
            rough = np.where(paint > 0.6, np.median(rough), rough)
        nrm = os.path.join(OUT, name + "_nrm.jpg")
        Image.fromarray((np.dstack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, rough]) * 255 + 0.5).astype(np.uint8)).save(
            nrm, quality=93, subsampling=0)
        write_meta(albedo, True)
        write_meta(nrm, False)
        print(f"{name:11} {asset:18} luminance {float(out.reshape(-1, 3).mean(0) @ LUM):.3f} roughness {rough.mean():.2f} "
              f"slope {np.abs(n[..., :2]).mean():.3f}" + ("" if paint is None else f" painted {paint.mean():.2f}"))


if __name__ == "__main__":
    main()
