"""Blender's Python has no Pillow: pictures side by side with numpy and bpy's own image loader."""
import os
import sys

import bpy
import numpy as np

sys.path.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "rider_model"))


def read(path):
    im = bpy.data.images.load(path)
    im.colorspace_settings.name = "Non-Color"
    a = np.empty(len(im.pixels), np.float32)
    im.pixels.foreach_get(a)
    a = a.reshape(im.size[1], im.size[0], -1)[::-1, :, :3]
    bpy.data.images.remove(im)
    return a


def join(paths, out):
    import kit_bake
    kit_bake.write_png(out, np.concatenate([read(p) for p in paths], axis=1))
