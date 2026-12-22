"""Pack the 256 px Cycles renders into RGBA sheets without changing the game assets."""

import argparse
import sys
from pathlib import Path

import bpy
import numpy as np

SIZE = 256
COLS = 8
ROWS = 4


def read_pixels(path, width, height):
    image = bpy.data.images.load(str(path), check_existing=False)
    try:
        image.alpha_mode = "CHANNEL_PACKED"
        image.colorspace_settings.name = "Non-Color"
        if tuple(image.size) != (width, height) or image.depth != 32:
            raise ValueError(f"Expected {width}x{height} RGBA: {path}")
        pixels = np.empty(width * height * 4, dtype=np.float32)
        image.pixels.foreach_get(pixels)
        return pixels.reshape(height, width, 4)
    finally:
        bpy.data.images.remove(image)


def pack(source, destination, number, name):
    frames = []
    for index in range(number * 32 + 1, number * 32 + 33):
        path = source / f"{index:03}.png"
        tile = read_pixels(path, SIZE, SIZE)
        mask = tile[:, :, 3] > 0
        y, x = np.where(mask)
        if len(y) < 100 or min(y.min(), x.min()) < 1 or max(y.max(), x.max()) >= SIZE - 1:
            raise ValueError(f"Invalid silhouette: {path}")
        frames.append((tile, int(y.min())))
    # One vertical offset for the entire unit, preserving lift between poses.
    shift = min(frames[i][1] for i in range(COLS)) - 11
    shift = min(shift, min(y for _, y in frames) - 2)
    atlas = np.zeros((SIZE * ROWS, SIZE * COLS, 4), dtype=np.float32)
    for i, (tile, _) in enumerate(frames):
        row, col = divmod(i, COLS)
        y, x = SIZE * (ROWS - row - 1), SIZE * col
        if shift < 0 or np.any(tile[:shift, :, 3]):
            raise ValueError(f"Not enough foot margin for {name}")
        atlas[y : y + SIZE - shift, x : x + SIZE] = tile[shift:]
    path = destination / f"{name.replace(' ', '-')}.png"
    image = bpy.data.images.new(name, width=SIZE * COLS, height=SIZE * ROWS, alpha=True)
    try:
        image.alpha_mode = "CHANNEL_PACKED"
        image.colorspace_settings.name = "Non-Color"
        image.pixels.foreach_set(atlas.ravel())
        image.file_format = "PNG"
        image.filepath_raw = str(path)
        image.save()
    finally:
        bpy.data.images.remove(image)
    saved = read_pixels(path, SIZE * COLS, SIZE * ROWS)
    if np.max(np.abs(saved - atlas)) > 1.1 / 255:
        raise ValueError(f"RGBA round trip failed: {path}")
    print(name, "32 cells checked, vertical offset", shift)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("frames", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    args.output.mkdir(exist_ok=True, parents=True)
    for i, collection in enumerate(bpy.context.scene.collection.children):
        pack(args.frames.resolve(), args.output.resolve(), i, collection.name)
